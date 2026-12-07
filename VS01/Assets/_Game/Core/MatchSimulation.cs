using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Vs01
{
    public enum Role { Elf, Troll }
    public enum Outcome { Playing, TrollDestroyedHall, ElfDefeatedTroll, ElfSurvived, TrollAtTimeout }
    public enum Placement
    {
        Allowed, MatchEnded, WrongRole, Dead, InvalidType, OutsideBase, WallAtEntrance,
        SlotLimit, Occupied, HeroInWay, NoAttackRoute, InsufficientGold, NoBase, TutorialEnterBase
    }

    public sealed class HeroState
    {
        internal HeroState(int id, Vector2 position, int hp)
        {
            Id = id;
            Position = position;
            Hp = hp;
        }

        public int Id { get; }
        public Vector2 Position { get; internal set; }
        public double Hp { get; internal set; }
        public bool Alive => Hp > 0;
        private decimal gold;
        public double Gold
        {
            get => (double)gold;
            internal set => gold = (decimal)value;
        }
        internal void ChangeGold(decimal amount) { gold += amount; if (amount > 0) Earned += (double)amount; else Spent -= (double)amount; }
        public double Earned { get; private set; }
        public double Spent { get; private set; }
        internal Vector2 MoveOrder, DashDirection;
        internal double DashUntil, DashReady;
        internal int RepairOrder;
        public bool IsDashing(double time) => Alive && time < DashUntil;
        public int RepairTarget => RepairOrder;
        internal void LoseGoldFraction(decimal fraction) => gold *= 1 - fraction;
        public double RespawnAt { get; internal set; }
        public double SlowedUntil { get; internal set; }
        internal double NextAttack { get; set; }
    }

    public sealed class BuildingState
    {
        internal BuildingState(int id, int slot, int ownerId, int baseId, BuildingDefinition definition, Rect area, double readyAt)
        {
            Id = id;
            Slot = slot;
            OwnerId = ownerId;
            BaseId = baseId;
            Definition = definition;
            Area = area;
            Hp = MaxHp = definition.hp;
            Armor = definition.armor;
            TowerDamage = definition.damage;
            ReadyAt = readyAt;
        }

        public int Id { get; }
        public int Slot { get; }
        public int OwnerId { get; }
        public int BaseId { get; }
        public bool Ruin { get; internal set; }
        public BuildingDefinition Definition { get; internal set; }
        public BuildingKind Kind => Definition.kind;
        public Rect Area { get; }
        public int Level { get; internal set; } = 1;
        public int MaxHp { get; internal set; }
        public int Armor { get; internal set; }
        public float TowerDamage { get; internal set; }
        public double UpgradeAt { get; internal set; }
        public bool Upgrading => UpgradeAt > 0;
        internal int MineTicks { get; set; }
        internal long MineYieldUnits { get; set; }
        public double Hp { get; internal set; }
        public double ReadyAt { get; }
        public bool Complete(double time) => time >= ReadyAt;
        public double LastHitAt => LastDamage;
        internal double LastDamage { get; set; } = double.NegativeInfinity;
        internal double NextAttack { get; set; }
        public double LastShotAt { get; internal set; } = double.NegativeInfinity;
    }

    public sealed partial class MatchSimulation
    {
        public const int ElfId = -1;
        public const int TrollId = -2;
        public const int NoTarget = 0;
        public const int TicksPerSecond = 20;
        private const double Step = 1d / TicksPerSecond;
        private const double TimeTolerance = 1e-8;
        private const int WallSlot = 1, MineSlot = 2, AcademySlot = 3, WorkshopSlot = 4, FirstTowerSlot = 5;

        private readonly MatchBalance balance;
        private readonly List<BuildingState> buildings = new List<BuildingState>();
        private readonly bool attackRoute;
        private int nextBuildingId, ticks, preferredTarget;
        private double accumulated;
        private HeroState commandPlayer;
        private Role localRole;

        public MatchSimulation(MatchBalance balance, Arena arena)
        {
            this.balance = balance;
            Map = arena;
            Buildings = buildings.AsReadOnly();
            Elves = elves.AsReadOnly();
            Workers = workers.AsReadOnly();
            Inventory = Array.AsReadOnly(inventory);
            attackRoute = balance.Hero(Role.Troll).range >= balance.Hero(Role.Troll).radius && (arena.FullMap || arena.HasAttackApproach(arena.Footprint(arena.HallCell, balance.Building(BuildingKind.Hall).footprint, balance.CellSize),
                balance.Hero(Role.Troll).radius, balance.Hero(Role.Troll).range));
            Restart(Role.Elf);
        }

        public Arena Map { get; }
        public ReadOnlyCollection<BuildingState> Buildings { get; }
        public HeroState Elf => ActiveElf.Hero;
        public HeroState Troll { get; private set; }
        public Role ActiveRole { get => commandPlayer == null ? localRole : commandPlayer.Id == TrollId ? Role.Troll : Role.Elf; private set => localRole = value; }
        public HeroState ActiveHero => ActiveRole == Role.Elf ? Elf : Troll;
        public int Lives { get; private set; }
        public double Elapsed => (double)ticks / TicksPerSecond;
        public double Remaining => Math.Max(0, balance.MatchSeconds - Elapsed);
        public double PaidDamage { get; private set; }
        public double LastTrollStrikeAt { get; private set; }
        public Outcome Result { get; private set; }
        public int PreferredTarget => preferredTarget;
        public int RepairTarget => ActiveHero.RepairOrder;

        public bool Restart(Role issuer)
        {
            if (issuer != ActiveRole)
                return false;
            ticks = 0;
            accumulated = 0;
            PaidDamage = 0;
            LastTrollStrikeAt = double.NegativeInfinity;
            Result = Outcome.Playing;
            ActiveRole = Role.Elf;
            Lives = balance.TrollLives;
            preferredTarget = NoTarget;
            Troll = new HeroState(TrollId, Map.TrollSpawn, balance.Hero(Role.Troll).hp) { Gold = balance.StartingTrollGold };
            ResetTrollDevelopment();
            buildings.Clear();
            workers.Clear();
            ResetElves();
            if (Bots?.Mode == LocalMode.HumanTroll) ActiveRole = Role.Troll;
            Bots?.Reset();
            return true;
        }

        public bool SwitchRole(Role issuer)
        {
            if (!CanIssue(issuer))
                return false;
            ClearManualInput();
            ActiveRole = issuer == Role.Elf ? Role.Troll : Role.Elf;
            return true;
        }

        public bool Move(Role issuer, Vector2 direction) =>
            CanIssue(issuer) && TrySetMovement(ActiveHero, direction);

        private static bool TrySetMovement(HeroState hero, Vector2 direction)
        {
            if (!hero.Alive || !float.IsFinite(direction.x) || !float.IsFinite(direction.y) ||
                Mathf.Abs(direction.x) > 1 || Mathf.Abs(direction.y) > 1)
                return false;
            hero.MoveOrder = Vector2.ClampMagnitude(direction, 1);
            return true;
        }

        public bool SelectAttack(Role issuer, int target)
        {
            if (!CanIssue(issuer) || issuer != Role.Troll || !Troll.Alive ||
                (target != NoTarget && !IsValidTrollTarget(target)))
                return false;
            preferredTarget = target;
            return true;
        }

        public bool Repair(Role issuer, int target)
        {
            if (!CanIssue(issuer) || issuer != Role.Elf || !Elf.Alive)
                return false;
            if (target != NoTarget && !CanRepair(Elf, FindBuilding(target), FindAttackTarget()))
                return false;
            Elf.RepairOrder = target;
            return true;
        }

        public Vector2Int WallCell => Map.PlotById(ActiveElf.BaseId)?.WallCell ?? Map.WallCell;

        public Rect Area(BuildingKind kind, Vector2Int cell) => Area(ActiveElf, kind, cell);

        private Rect Area(ElfMember owner, BuildingKind kind, Vector2Int cell)
        {
            var size = balance.Building(kind).footprint;
            if (kind == BuildingKind.Wall && Map.PlotById(owner.BaseId)?.WallRotated == true)
                size = new Vector2Int(size.y, size.x);
            return Map.Footprint(cell, size, balance.CellSize);
        }

        public Placement CheckPlacement(Role issuer, BuildingKind kind, Vector2Int cell)
        {
            if (Result != Outcome.Playing) return Placement.MatchEnded;
            if (!CanIssue(issuer) || issuer != Role.Elf) return Placement.WrongRole;
            if (!Elf.Alive) return Placement.Dead;
            if (ActiveElf.BaseId == 0) return Placement.NoBase;
            if (kind < BuildingKind.Wall || kind > BuildingKind.Workshop) return Placement.InvalidType;
            var area = Area(kind, cell);
            if (kind == BuildingKind.Wall)
            {
                if (tutorialElf && !Map.PlotById(ActiveElf.BaseId).Bounds.Contains(Elf.Position))
                    return Placement.TutorialEnterBase;
                if (cell != WallCell) return Placement.WallAtEntrance;
            }
            else if (!(Map.PlotById(ActiveElf.BaseId)?.Contains(area) ?? Arena.Contains(Map.Base, area)))
            {
                return Placement.OutsideBase;
            }

            if (FreeSlot(ActiveElf, kind) < 0) return Placement.SlotLimit;
            foreach (var obstacle in Map.Obstacles)
                if (obstacle.Overlaps(area))
                    return Placement.Occupied;
            foreach (var building in buildings)
                if (building.Area.Overlaps(area))
                    return Placement.Occupied;
            if (elves.Exists(member => HeroOverlaps(member.Hero, Role.Elf, area)) || HeroOverlaps(Troll, Role.Troll, area) ||
                workers.Exists(worker => Arena.Distance(worker.Position, area) < balance.Worker.radius))
                return Placement.HeroInWay;
            if (!attackRoute) return Placement.NoAttackRoute;
            if (Elf.Gold < balance.Building(kind).price) return Placement.InsufficientGold;
            return Placement.Allowed;
        }

        public Placement Build(Role issuer, BuildingKind kind, Vector2Int cell)
        {
            var verdict = CheckPlacement(issuer, kind, cell);
            if (verdict == Placement.Allowed)
            {
                AddBuilding(ActiveElf, kind, FreeSlot(ActiveElf, kind), cell);
                Elf.ChangeGold(-balance.Building(kind).price);
            }
            return verdict;
        }

        public BuildingState FindBuilding(int id) => buildings.Find(building => building.Id == id);

        public void Advance(double seconds)
        {
            if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (Result != Outcome.Playing) return;
            accumulated += seconds;
            while (accumulated + TimeTolerance >= Step && Result == Outcome.Playing)
            {
                accumulated -= Step;
                Tick();
            }
        }

        public static double ActualDamage(double hp, double damage, int armor, bool magic) =>
            Math.Min(hp, damage * (magic ? 1 : 100d / (100d + armor)));

        private bool CanIssue(Role issuer) => Result == Outcome.Playing && issuer == ActiveRole && (commandPlayer != null || HumanCanControl);

        private void ClearManualInput()
        {
            if (HumanCanControl) StopOrders(ActiveHero);
        }

        private void StopOrders(HeroState hero)
        {
            hero.MoveOrder = Vector2.zero;
            hero.RepairOrder = NoTarget;
            hero.DashUntil = 0;
            if (hero.Id == TrollId)
            {
                preferredTarget = NoTarget;
                pendingCast = null;
            }
        }

        private BuildingState AddBuilding(ElfMember owner, BuildingKind kind, int slot, Vector2Int cell)
        {
            var definition = balance.Building(kind);
            var building = new BuildingState(++nextBuildingId, slot, owner.Id, owner.BaseId, definition, Area(owner, kind, cell),
                Elapsed + definition.constructionSeconds);
            RefreshStats(building);
            buildings.Add(building);
            return building;
        }

        private int FreeSlot(ElfMember owner, BuildingKind kind)
        {
            int unique = kind switch
            {
                BuildingKind.Wall => WallSlot,
                BuildingKind.Mine => MineSlot,
                BuildingKind.Academy => AcademySlot,
                BuildingKind.Workshop => WorkshopSlot,
                _ => -1
            };
            if (unique >= 0)
                return buildings.Exists(building => building.OwnerId == owner.Id && building.Slot == unique) ? -1 : unique;

            if (kind == BuildingKind.Magic &&
                buildings.FindAll(building => building.OwnerId == owner.Id && building.Kind == BuildingKind.Magic).Count >= balance.MagicLimit)
                return -1;
            for (int slot = FirstTowerSlot; slot < owner.DestructionPaid.Length; slot++)
                if (!buildings.Exists(building => building.OwnerId == owner.Id && building.Slot == slot))
                    return slot;
            return -1;
        }

        private bool HeroOverlaps(HeroState hero, Role role, Rect area) =>
            hero.Alive && Arena.Distance(hero.Position, area) < balance.Hero(role).radius;

        private void Tick()
        {
            double previous = Elapsed;
            ticks++;
            Bots?.Step();
            MoveHero(Troll, Role.Troll, previous);
            foreach (var member in elves) MoveHero(member.Hero, Role.Elf, previous);
            CreditMineIncome(previous);
            UpdateTrollResources(previous);

            // Resolve the troll strike and all already-ready tower strikes as one combat phase.
            int trollTarget = FindAttackTarget();
            ResolveCombat(trollTarget);
            if (Lives == 0) Finish(Outcome.ElfDefeatedTroll);
            else if (RemainingElves == 0) Finish(Outcome.TrollDestroyedHall);
            else if (Remaining <= 0) Finish(!Map.FullMap || elves.Exists(member => member.Hall != null && !member.Eliminated)
                ? Outcome.ElfSurvived : Outcome.TrollAtTimeout);
            if (Result != Outcome.Playing) return;


            foreach (var member in elves)
            {
                var hero = member.Hero;
                if (hero.RepairOrder == NoTarget) continue;
                var building = FindBuilding(hero.RepairOrder);
                if (CanRepair(hero, building, trollTarget) && building.Complete(previous))
                    RestoreHp(building, balance.RepairRate, member);
                else hero.RepairOrder = NoTarget;
            }

            AdvanceDevelopment(trollTarget);
            RespawnHeroes();
        }

        private void Finish(Outcome outcome)
        {
            Result = outcome;
            StopOrders(Troll);
            foreach (var member in elves) StopOrders(member.Hero);
            ClearTrollEffects();
        }

        private void MoveHero(HeroState hero, Role role, double previous)
        {
            bool dashing = role == Role.Elf && previous < hero.DashUntil;
            var order = dashing ? hero.DashDirection : hero.MoveOrder;
            if (!hero.Alive || order == Vector2.zero) return;
            var definition = balance.Hero(role);
            float speed = role == Role.Troll ? ComputeTrollAttributes(previous).speed * (1 - SlowAt(previous)) :
                dashing ? balance.Bots.dashSpeed : definition.speed;
            var displacement = order * (speed * (float)Step);
            Vector2 x = hero.Position + new Vector2(displacement.x, 0);
            if (CanStand(x, definition.radius, hero.Id)) hero.Position = x;
            Vector2 y = hero.Position + new Vector2(0, displacement.y);
            if (CanStand(y, definition.radius, hero.Id)) hero.Position = y;
        }

        private bool CanStand(Vector2 point, float radius, int movingId)
        {
            return Map.PermanentSpace(point, radius) &&
                (movingId != TrollId || !Map.FullMap || Arena.Distance(point, Map.ElfSafeZone) >= radius) &&
                (movingId == TrollId || !Troll.Alive ||
                    Vector2.Distance(point, Troll.Position) >= radius + balance.Hero(Role.Troll).radius) &&
                !elves.Exists(member => member.Id != movingId && member.Hero.Alive &&
                    Vector2.Distance(point, member.Hero.Position) < radius + balance.Hero(Role.Elf).radius) &&
                !buildings.Exists(building => Arena.Distance(point, building.Area) < radius) &&
                !workers.Exists(worker => Vector2.Distance(point, worker.Position) < radius + balance.Worker.radius);
        }

        private float TargetDistance(int target)
        {
            if (!IsValidTrollTarget(target)) return float.PositiveInfinity;
            var member = FindElf(target);
            if (member != null)
                return Mathf.Max(0, Vector2.Distance(Troll.Position, member.Hero.Position) - balance.Hero(Role.Elf).radius);
            var worker = FindWorker(target);
            if (worker != null)
                return Mathf.Max(0, Vector2.Distance(Troll.Position, worker.Position) - balance.Worker.radius);
            var building = FindBuilding(target);
            return building == null ? float.PositiveInfinity : Arena.Distance(Troll.Position, building.Area);
        }

        private int FindAttackTarget() => FindAttackTarget(balance.Hero(Role.Troll).range);

        private int FindAttackTarget(float range)
        {
            if (!Troll.Alive) return NoTarget;
            if (CanHit(preferredTarget, range))
                return preferredTarget;

            int nearest = NoTarget;
            float best = float.PositiveInfinity;
            foreach (var member in elves)
            {
                float distance = TargetDistance(member.Id);
                if (distance > range || distance >= best) continue;
                nearest = member.Id;
                best = distance;
            }
            foreach (var worker in workers)
            {
                float distance = TargetDistance(worker.Id);
                if (distance > range || distance >= best) continue;
                nearest = worker.Id;
                best = distance;
            }
            foreach (var building in buildings)
            {
                if (building.Ruin || Protected(building) || !IsValidTrollTarget(building.Id)) continue;
                float distance = Arena.Distance(Troll.Position, building.Area);
                if (distance > range || distance >= best) continue;
                nearest = building.Id;
                best = distance;
            }
            return nearest;
        }

        private void ResolveCombat(int target)
        {
            double towerDamage = 0;
            bool slowed = false;
            int armor = TrollAttributes.armor;
            if (Troll.Alive)
            {
                foreach (var building in buildings)
                {
                    var weapon = building.Definition;
                    if (building.Ruin || weapon.damage <= 0 || !building.Complete(Elapsed) || Elapsed < building.NextAttack ||
                        Vector2.Distance(Troll.Position, building.Area.center) - balance.Hero(Role.Troll).radius > weapon.range)
                        continue;
                    building.NextAttack = Elapsed + weapon.interval;
                    building.LastShotAt = Elapsed;
                    towerDamage += ActualDamage(Troll.Hp, building.TowerDamage, armor, weapon.magic);
                    slowed |= building.Kind == BuildingKind.Ice;
                }
            }

            if (pendingCast.HasValue)
            {
                ResolvePendingCast();
                target = FindAttackTarget();
            }
            if (target != NoTarget && Elapsed + TimeTolerance >= Troll.NextAttack)
            {
                var stats = FindBuilding(target)?.Kind == BuildingKind.Wall
                    ? ComputeTrollAttributes(Elapsed, balance.TrollProgress.wallItemDamageFactor) : TrollAttributes;
                Troll.NextAttack = Elapsed + 1d / stats.attackRate;
                LastTrollStrikeAt = Elapsed;
                DealTrollDamage(target, stats.damage);
            }
            if (towerDamage <= 0) return;

            Troll.Hp = Math.Max(0, Troll.Hp - towerDamage);
            if (Troll.Alive)
            {
                if (slowed) ApplyTrollSlow(balance.IceSlow, balance.IceDuration);
                return;
            }
            Lives--;
            ClearTrollEffects();
            TrollMana = 0;
            Troll.NextAttack = 0;
            preferredTarget = NoTarget;
            StopOrders(Troll);
            if (Lives > 0)
            {
                Troll.LoseGoldFraction((decimal)balance.DeathGoldFraction);
                TrollExperience -= (TrollExperience - CurrentExperienceFloor) * balance.TrollProgress.experienceLoss;
                Troll.RespawnAt = Elapsed + balance.TrollRespawn;
            }
        }

        private void DealTrollDamage(int target, float rawDamage, bool ability = false)
        {
            var member = FindElf(target);
            if (member != null)
            {
                var hero = member.Hero;
                hero.Hp -= ActualDamage(hero.Hp, rawDamage, balance.Hero(Role.Elf).armor, false);
                if (!hero.Alive)
                {
                    hero.RespawnAt = Elapsed + balance.ElfRespawn;
                    if (preferredTarget == target) preferredTarget = NoTarget;
                    StopOrders(hero);
                }
                return;
            }

            var worker = FindWorker(target);
            if (worker != null)
            {
                worker.Hp -= ActualDamage(worker.Hp, rawDamage, balance.Worker.armor, false);
                if (worker.Hp <= 0)
                {
                    workers.Remove(worker);
                    if (preferredTarget == target) preferredTarget = NoTarget;
                }
                return;
            }

            var building = FindBuilding(target);
            if (ability && building.Kind == BuildingKind.Wall)
                rawDamage *= balance.TrollProgress.wallAbilityDamageFactor;
            double damage = ActualDamage(building.Hp, rawDamage, building.Armor, false);
            if (tutorialTroll && !tutorialHallAvailable && building.Kind == BuildingKind.Mine)
                damage = Math.Min(damage, Math.Max(0, building.Hp - 1));
            building.Hp -= damage;
            building.LastDamage = Elapsed;
            // A disabled structure remains a physical obstruction. Demolition pays no rewards.
            if (building.Ruin)
            {
                if (building.Hp <= 0)
                {
                    buildings.Remove(building);
                    if (preferredTarget == target) preferredTarget = NoTarget;
                }
                return;
            }
            var owner = FindElf(building.OwnerId);
            CreditExperience(owner, damage);
            decimal previousPaid = (decimal)owner.PaidDamage;
            owner.PaidDamage = Math.Min(owner.PaidDamage + damage, balance.PaidDamageCap);
            decimal credited = (decimal)owner.PaidDamage - previousPaid;
            PaidDamage += (double)credited;
            Troll.ChangeGold(credited * (decimal)balance.GoldPerDamage);
            if (building.Hp > 0) return;

            buildings.Remove(building);
            OnBuildingDestroyed(owner, building);
            if (building.Kind == BuildingKind.Hall) Eliminate(owner);
            if (preferredTarget == target) preferredTarget = NoTarget;
            foreach (var elf in elves)
                if (elf.Hero.RepairOrder == target) elf.Hero.RepairOrder = NoTarget;
            if (owner.DestructionPaid[building.Slot]) return;
            owner.DestructionPaid[building.Slot] = true;
            Troll.ChangeGold(building.Definition.firstDestructionGold);
        }

        private bool CanRepair(HeroState hero, BuildingState building, int trollTarget) =>
            hero.Alive && RepairAllowed(building, trollTarget) &&
            Arena.Distance(hero.Position, building.Area) <= balance.RepairRange;

        private void RespawnHeroes()
        {
            if (!Troll.Alive && Elapsed + TimeTolerance >= Troll.RespawnAt &&
                TryRespawnPosition(Map.TrollSpawn, TrollId, Map.Bounds, out var trollPosition))
            {
                Troll.Position = trollPosition;
                var stats = TrollAttributes;
                Troll.Hp = stats.hp * balance.RespawnHealthFraction;
                TrollMana = stats.mana * balance.RespawnHealthFraction;
                Troll.RespawnAt = 0;
            }
            foreach (var member in elves)
            {
                var hero = member.Hero;
                if (member.Eliminated || hero.Alive || Elapsed + TimeTolerance < hero.RespawnAt) continue;
                var plot = Map.PlotById(member.BaseId);
                var preferred = plot?.Respawn ?? ElfStart(member.Number - 1);
                var area = plot?.Bounds ?? (Map.FullMap ? Map.ElfSafeZone : Map.Base);
                if (!TryRespawnPosition(preferred, hero.Id, area, out var position)) continue;
                hero.Position = position;
                hero.Hp = balance.Hero(Role.Elf).hp;
                hero.RespawnAt = 0;
            }
        }

        private bool TryRespawnPosition(Vector2 preferred, int playerId, Rect area, out Vector2 position)
        {
            float radius = balance.Hero(playerId == TrollId ? Role.Troll : Role.Elf).radius;
            // Keep the hero near its spawn marker, even if the preferred point is occupied.
            for (int ring = 0; ring <= 12; ring++)
                for (int y = -ring; y <= ring; y++)
                    for (int x = -ring; x <= ring; x++)
                    {
                        if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                        position = preferred + new Vector2(x, y);
                        if (area.Contains(position) && CanStand(position, radius, playerId)) return true;
                    }
            position = preferred;
            return false;
        }
    }
}
