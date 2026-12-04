using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Vs01
{
    public enum ClaimStatus { Allowed, Unavailable, WrongPlayer, Dead, AlreadyHasBase, Taken, TooFar }
    public enum TransferStatus { Allowed, WrongPlayer, InvalidRecipient, InvalidAmount, InsufficientFunds, Cooldown, Duplicate }

    public sealed class ElfMember
    {
        public HeroState Hero { get; }
        public int Id => Hero.Id;
        public int Number { get; }
        public int BaseId { get; internal set; }
        public bool Eliminated { get; internal set; }
        public BuildingState Hall { get; internal set; }
        public double NextTransfer { get; internal set; }
        internal long LastTransferSequence;
        internal readonly bool[] Research = new bool[Enum.GetValues(typeof(ResearchKind)).Length];
        internal readonly bool[] DestructionPaid;
        internal double PaidDamage, ExperienceDamage;
        internal ResearchKind? ActiveResearch;
        internal double ResearchReadyAt, WorkerReadyAt;

        internal ElfMember(HeroState hero, int number, int slots)
        {
            Hero = hero;
            Number = number;
            DestructionPaid = new bool[slots];
        }
    }

    public sealed partial class MatchSimulation
    {
        private const int FullElfCount = 5;
        private readonly List<ElfMember> elves = new List<ElfMember>();
        private int activeElfIndex, spectatorId;
        private bool tutorialTroll, tutorialHallAvailable, tutorialElf;
        public ReadOnlyCollection<ElfMember> Elves { get; }
        public ElfMember ActiveElf => commandPlayer != null && commandPlayer.Id != TrollId ? FindElf(commandPlayer.Id) : elves[activeElfIndex];
        public int ActivePlayerId => ActiveHero.Id;
        public int RemainingElves => elves.FindAll(member => !member.Eliminated).Count;

        private static int ElfPlayerId(int index) => index == 0 ? ElfId : -2 - index;

        public ElfMember FindElf(int id) => elves.Find(member => member.Id == id);
        public ElfMember BaseOwner(int baseId) => baseId > 0 ? elves.Find(member => member.BaseId == baseId) : null;

        private void ResetElves()
        {
            elves.Clear();
            activeElfIndex = 0;
            spectatorId = NoTarget;
            int count = Map.FullMap ? FullElfCount : 1;
            for (int i = 0; i < count; i++)
            {
                var hero = new HeroState(ElfPlayerId(i), ElfStart(i), balance.Hero(Role.Elf).hp)
                    { Gold = balance.StartingElfGold };
                elves.Add(new ElfMember(hero, i + 1, FirstTowerSlot + balance.TowerLimit));
            }
            if (!Map.FullMap)
            {
                ActiveElf.BaseId = 1;
                ActiveElf.Hall = AddBuilding(ActiveElf, BuildingKind.Hall, 0, Map.HallCell);
            }
        }

        private Vector2 ElfStart(int index) => Map.ElfSpawn + new Vector2(index * 2.25f, 0);

        public bool SelectPlayer(int issuer, int player)
        {
            if (Result != Outcome.Playing || issuer != ActivePlayerId) return false;
            ClearManualInput();
            if (player != TrollId)
            {
                int index = elves.FindIndex(member => member.Id == player);
                if (index < 0) return false;
                activeElfIndex = index;
            }
            ActiveRole = player == TrollId ? Role.Troll : Role.Elf;
            return true;
        }

        public bool SelectNextPlayer(int issuer)
        {
            int target = ActiveRole == Role.Troll ? ElfId :
                activeElfIndex + 1 < elves.Count ? elves[activeElfIndex + 1].Id : TrollId;
            return SelectPlayer(issuer, target);
        }

        public HeroState ViewHero
        {
            get
            {
                if (ActiveRole == Role.Troll || !ActiveElf.Eliminated) return ActiveHero;
                var selected = FindElf(spectatorId);
                if (selected != null && !selected.Eliminated && selected.Hero.Alive) return selected.Hero;
                return elves.Find(member => !member.Eliminated && member.Hero.Alive)?.Hero;
            }
        }

        public bool CycleSpectator()
        {
            if (ActiveRole != Role.Elf || !ActiveElf.Eliminated) return false;
            var current = ViewHero;
            if (current == null) return false;
            int index = elves.FindIndex(member => member.Id == current.Id);
            for (int offset = 1; offset <= elves.Count; offset++)
            {
                var member = elves[(index + offset) % elves.Count];
                if (member.Eliminated || !member.Hero.Alive) continue;
                spectatorId = member.Id;
                return true;
            }
            return false;
        }

        public BasePlot NearbyPlot(Vector2 position)
        {
            BasePlot best = null;
            float distance = float.PositiveInfinity;
            foreach (var plot in Map.Plots)
            {
                float candidate = Vector2.Distance(position, plot.Gate);
                if (candidate > balance.World.claimRange || candidate >= distance) continue;
                best = plot;
                distance = candidate;
            }
            return best;
        }

        public ClaimStatus CheckClaim(int playerId, int baseId)
        {
            if (!Map.FullMap || Result != Outcome.Playing) return ClaimStatus.Unavailable;
            var member = FindElf(playerId);
            var plot = Map.PlotById(baseId);
            if (member == null || plot == null || (commandPlayer == null && Bots?.IsBot(playerId) == true)) return ClaimStatus.WrongPlayer;
            if (member.Eliminated || !member.Hero.Alive) return ClaimStatus.Dead;
            if (member.BaseId != 0) return ClaimStatus.AlreadyHasBase;
            if (BaseOwner(baseId) != null) return ClaimStatus.Taken;
            if (Vector2.Distance(member.Hero.Position, plot.Gate) > balance.World.claimRange) return ClaimStatus.TooFar;
            var footprint = Area(BuildingKind.Hall, plot.HallCell);
            if (HeroOverlaps(Troll, Role.Troll, footprint) ||
                elves.Exists(elf => HeroOverlaps(elf.Hero, Role.Elf, footprint)))
                return ClaimStatus.Unavailable;
            return ClaimStatus.Allowed;
        }

        // Simulation commands run serially. Claim validates availability again at commit.
        public ClaimStatus Claim(int playerId, int baseId)
        {
            var verdict = CheckClaim(playerId, baseId);
            if (verdict != ClaimStatus.Allowed) return verdict;
            var member = FindElf(playerId);
            member.BaseId = baseId;
            member.Hall = AddBuilding(member, BuildingKind.Hall, 0, Map.PlotById(baseId).HallCell);
            return verdict;
        }

        public TransferStatus TransferGold(int fromId, int toId, int amount, long sequence)
        {
            var from = FindElf(fromId);
            var to = FindElf(toId);
            if (Result != Outcome.Playing || from == null || from.Eliminated || !from.Hero.Alive ||
                (commandPlayer == null && Bots?.IsBot(fromId) == true))
                return TransferStatus.WrongPlayer;
            if (to == null || to == from || to.Eliminated) return TransferStatus.InvalidRecipient;
            if (sequence <= from.LastTransferSequence) return TransferStatus.Duplicate;
            if (amount <= 0) return TransferStatus.InvalidAmount;
            if (Elapsed < from.NextTransfer) return TransferStatus.Cooldown;
            if (from.Hero.Gold < amount) return TransferStatus.InsufficientFunds;
            from.Hero.ChangeGold(-amount);
            to.Hero.ChangeGold(amount);
            from.NextTransfer = Elapsed + balance.World.goldTransferSeconds;
            from.LastTransferSequence = sequence;
            return TransferStatus.Allowed;
        }

        public bool IsHeroVisible(Role observer, HeroState hero)
        {
            if (!hero.Alive) return false;
            if (!Map.FullMap) return true;
            if (observer == Role.Elf) return hero.Id != TrollId || ElfTeamSees(Troll.Position);
            return hero.Id == TrollId || TrollSees(hero.Position);
        }

        public bool IsBuildingVisible(Role observer, BuildingState building) =>
            !Map.FullMap || observer == Role.Elf ||
            (Troll.Alive && Arena.Distance(Troll.Position, building.Area) <= balance.World.trollSight);

        public bool IsWorkerVisible(Role observer, WorkerState worker) =>
            !Map.FullMap || observer == Role.Elf || TrollSees(worker.Position);

        public bool IsOccupancyVisible(Role observer, BasePlot plot)
        {
            if (observer == Role.Elf) return true;
            return buildings.Exists(building => building.BaseId == plot.Id && IsBuildingVisible(observer, building));
        }

        private bool ElfTeamSees(Vector2 point) =>
            elves.Exists(member => member.Hero.Alive && Vector2.Distance(member.Hero.Position, point) <= balance.World.elfSight) ||
            buildings.Exists(building => !building.Ruin && building.Complete(Elapsed) &&
                Arena.Distance(point, building.Area) <= balance.World.buildingSight);

        private bool TrollSees(Vector2 point) => Troll.Alive &&
            Vector2.Distance(Troll.Position, point) <= balance.World.trollSight;

        private bool Protected(BuildingState building) =>
            building != null && building.Kind == BuildingKind.Hall && (tutorialTroll
                ? !tutorialHallAvailable : Elapsed < building.ReadyAt + balance.HallProtection);

        private bool IsValidTrollTarget(int id)
        {
            var member = FindElf(id);
            if (member != null) return member.Hero.Alive &&
                (!Map.FullMap || (!Map.ElfSafeZone.Contains(member.Hero.Position) && IsHeroVisible(Role.Troll, member.Hero)));
            var worker = FindWorker(id);
            if (worker != null) return IsWorkerVisible(Role.Troll, worker);
            var building = FindBuilding(id);
            return building != null && IsBuildingVisible(Role.Troll, building);
        }

        private void Eliminate(ElfMember member)
        {
            member.Eliminated = true;
            member.Hero.Hp = 0;
            member.Hero.Gold = 0;
            member.Hero.RespawnAt = 0;
            member.ActiveResearch = null;
            member.ResearchReadyAt = member.WorkerReadyAt = 0;
            workers.RemoveAll(worker => worker.OwnerId == member.Id);
            foreach (var building in buildings)
            {
                if (building.OwnerId != member.Id) continue;
                building.Ruin = true;
                building.UpgradeAt = 0;
            }
            StopOrders(member.Hero);
        }
    }
}
