using System;
using UnityEngine;

namespace Vs01
{
    internal sealed partial class BotBrain
    {
        private static readonly ResearchKind[] ResearchPlan =
            { ResearchKind.TowerDamage, ResearchKind.WallHealth, ResearchKind.RepairSpeed, ResearchKind.BuildingArmor };

        private void ThinkElf()
        {
            var owner = match.FindElf(hero.Id);
            var plot = match.Map.PlotById(owner.BaseId);
            if (plot == null)
            {
                ClaimPlot();
                return;
            }

            var mine = Own(BuildingKind.Mine);
            var wall = Own(BuildingKind.Wall);
            var academy = Own(BuildingKind.Academy);
            var workshop = Own(BuildingKind.Workshop);
            float entranceDepth = Vector2.Dot(plot.Gate - hero.Position, plot.ExitDirection);
            if (wall == null && (!plot.Bounds.Contains(hero.Position) || entranceDepth < 3.5f))
            {
                Set(BotState.Develop, $"База {plot.Id}", "Вход на базу", "Занять позицию до постройки стены");
                Travel(plot.Respawn, 2.2f);
                if (mine == null) TryBuild(plot, BuildingKind.Mine);
                return;
            }
            int towers = 0, iceTowers = 0, magicTowers = 0;
            bool underAttack = false;
            foreach (var b in sight.Buildings)
            {
                if (b.OwnerId != hero.Id || b.Ruin) continue;
                if (IsTower(b)) towers++;
                if (b.Kind == BuildingKind.Ice) iceTowers++;
                if (b.Kind == BuildingKind.Magic) magicTowers++;
                underAttack |= match.Elapsed - b.LastDamage <= 5;
                Status.HighestBuildingLevel = Math.Max(Status.HighestBuildingLevel, b.Level);
            }

            bool spotted = sight.Enemies.Count != 0;
            float dangerDistance = spotted ? Vector2.Distance(hero.Position, sight.Enemies[0].position) : float.PositiveInfinity;
            bool danger = underAttack || spotted && Arena.Distance(sight.Enemies[0].position, plot.Bounds) < 10;
            if (danger) Status.ThreatResponses++;
            bool behindWall = spotted && wall != null && wall.Complete(match.Elapsed) &&
                plot.Bounds.Contains(hero.Position) && !plot.Bounds.Contains(sight.Enemies[0].position);
            float fleeDistance = behindWall ? match.Settings.Hero(Role.Troll).range + match.Settings.Hero(Role.Elf).radius + .8f
                : 5f + profile.defense;
            if (dangerDistance < fleeDistance && match.Elapsed >= threatResponseAt)
            {
                if (Status.State != BotState.Defend && profile.reactionSeconds > 0 && threatResponseAt < 0)
                    threatResponseAt = match.Elapsed + profile.reactionSeconds;
                else
                {
                    threatResponseAt = match.Elapsed + profile.reactionSeconds;
                    var away = (owner.Hall.Area.center - sight.Enemies[0].position).normalized;
                    if (away == Vector2.zero) away = -plot.ExitDirection;
                    Set(BotState.Defend, $"База {plot.Id}", "Отход", "Тролль рядом с эльфом");
                    Command(() => match.Repair(Role.Elf, MatchSimulation.NoTarget), false);
                    Travel(owner.Hall.Area.center + away * 7, 2.2f);
                    if (waypoint < path.Count)
                    {
                        var direction = path[waypoint] - hero.Position;
                        Command(() => match.Dash(Role.Elf, direction), false);
                    }
                    return;
                }
            }
            if (dangerDistance >= 8) threatResponseAt = -1;

            var damaged = RepairCandidate(owner, false);
            if (damaged != null && (danger || damaged.Kind == BuildingKind.Wall || damaged.Kind == BuildingKind.Hall ||
                hero.Gold < 25))
            {
                RepairBuilding(damaged, false);
                if (danger && wall == null) TryBuild(plot, BuildingKind.Wall);
                else if (danger && wall != null && !(towers < 3 && TryBuild(plot, BuildingKind.Archer))) Upgrade(wall);
                return;
            }

            Command(() => match.Repair(Role.Elf, MatchSimulation.NoTarget), false);
            Stay();
            Set(danger ? BotState.Defend : BotState.Develop, $"База {plot.Id}", "План развития",
                danger ? "Обнаружена атака базы" : "Экономика и оборона");
            if (danger && wall == null && TryBuild(plot, BuildingKind.Wall)) return;
            if (mine == null && TryBuild(plot, BuildingKind.Mine)) return;
            if (wall == null && TryBuild(plot, BuildingKind.Wall)) return;

            int desired = Mathf.Clamp(Mathf.RoundToInt(5 * profile.defense), 3, match.Settings.TowerLimit);
            int openingWallLevel = profile.defense >= 1 ? 3 : 2;
            if (towers == 0 && ReserveForBuild(plot, BuildingKind.Archer)) return;
            if (wall != null && wall.Level < 2 && ReserveForUpgrade(wall)) return;
            if (towers < 2 && ReserveForBuild(plot, BuildingKind.Archer)) return;
            if (danger && (towers < 3 && TryBuild(plot, BuildingKind.Archer) || Upgrade(wall))) return;
            if (!danger && towers >= 2 && wall != null && SendEmergencySupport(owner)) return;
            if (towers < 3 && ReserveForBuild(plot, BuildingKind.Archer)) return;
            if (wall != null && wall.Level < openingWallLevel && ReserveForUpgrade(wall)) return;
            if (!danger && mine != null && mine.Level < 2 && ReserveForUpgrade(mine)) return;
            if (towers < Math.Min(desired, 4) && ReserveForBuild(plot, iceTowers == 0 && profile.defense >= 1
                ? BuildingKind.Ice : BuildingKind.Archer)) return;
            if (!danger && mine != null && mine.Level < 3 && ReserveForUpgrade(mine)) return;
            if (workshop == null && ReserveForBuild(plot, BuildingKind.Workshop)) return;
            if (workshop != null && Command(() => match.TrainWorker(Role.Elf, workshop.Id), DevelopmentStatus.WrongRole) == DevelopmentStatus.Allowed)
            {
                Status.Action = "Создание помощника";
                return;
            }

            if (wall != null && profile.defense >= 1 &&
                wall.Level < (profile.defense > 1 ? 5 : 4) && ReserveForUpgrade(wall)) return;
            if (towers < desired && ReserveForBuild(plot, magicTowers == 0 ? BuildingKind.Magic : BuildingKind.Archer))
                return;
            if (academy == null && ReserveForBuild(plot, BuildingKind.Academy)) return;

            if (!danger && hero.Gold >= 50 && random.NextDouble() < profile.teamwork / 3)
            {
                var allyDamage = RepairCandidate(owner, true);
                if (allyDamage != null)
                {
                    RepairBuilding(allyDamage, true);
                    return;
                }
                foreach (var ally in match.Elves)
                {
                    if (ally.Id == hero.Id || ally.Eliminated || ally.BaseId == 0 || ally.Hero.Gold >= 20 ||
                        hero.Gold < 150 || match.Elapsed < owner.NextTransfer) continue;
                    if (Command(() => match.TransferGold(hero.Id, ally.Id, 25, owner.LastTransferSequence + 1),
                        TransferStatus.WrongPlayer) == TransferStatus.Allowed)
                    {
                        Status.Action = $"Перевод эльфу {ally.Number}";
                        return;
                    }
                }
            }

            if (!danger && random.NextDouble() <= profile.upgrades * .7)
            {
                foreach (var technology in ResearchPlan)
                    if (academy != null && Command(() => match.StartResearch(Role.Elf, academy.Id, technology),
                        DevelopmentStatus.WrongRole) == DevelopmentStatus.Allowed)
                    {
                        Status.Action = $"Исследование {technology}";
                        return;
                    }
                if (Upgrade(wall) || Upgrade(workshop)) return;
                foreach (var b in sight.Buildings)
                    if (b.OwnerId == hero.Id && IsTower(b) && Upgrade(b)) return;
            }

            if (damaged != null) RepairBuilding(damaged, false);
            else Status.Action = "Копит золото";
        }

        private bool SendEmergencySupport(ElfMember owner)
        {
            if (profile.teamwork < .6f || hero.Gold < 45 || match.Elapsed < owner.NextTransfer ||
                sight.Enemies.Count == 0) return false;
            var troll = sight.Enemies[0].position;
            foreach (var ally in match.Elves)
            {
                if (ally.Id == hero.Id || ally.Eliminated || ally.Hall == null || ally.Hero.Gold >= 40) continue;
                var plot = match.Map.PlotById(ally.BaseId);
                if (Arena.Distance(troll, plot.Bounds) > 5) continue;
                if (Command(() => match.TransferGold(hero.Id, ally.Id, 25, owner.LastTransferSequence + 1),
                    TransferStatus.WrongPlayer) != TransferStatus.Allowed) continue;
                Status.Action = $"Поддержка эльфа {ally.Number}";
                return true;
            }
            return false;
        }

        private bool ReserveForBuild(BasePlot plot, BuildingKind kind)
        {
            if (hero.Gold >= match.Settings.Building(kind).price) return TryBuild(plot, kind);
            Status.Action = $"Готовит стройку {kind}";
            return true;
        }

        private bool ReserveForUpgrade(BuildingState building)
        {
            if (building.Upgrading || !building.Complete(match.Elapsed) ||
                !match.Settings.TryUpgrade(building.Kind, building.Level + 1, out var upgrade)) return false;
            if (hero.Gold >= upgrade.price) return Upgrade(building);
            Status.Action = $"Готовит улучшение {building.Kind}";
            return true;
        }

        private void ClaimPlot()
        {
            var current = match.Map.PlotById(ReservedPlot);
            if (current == null || match.BaseOwner(current.Id) != null || Avoided(current.Id))
            {
                current = null;
                float best = float.PositiveInfinity;
                foreach (var plot in match.Map.Plots)
                {
                    if (match.BaseOwner(plot.Id) != null || Avoided(plot.Id) || director.Reserved(plot.Id, hero.Id)) continue;
                    float score = Vector2.Distance(hero.Position, plot.Gate) + (float)random.NextDouble() * 9;
                    if (score >= best) continue;
                    current = plot;
                    best = score;
                }
                ReservedPlot = current?.Id ?? 0;
            }
            if (current == null)
            {
                Stay();
                Set(BotState.Claim, "—", "Ожидание", "Маршруты к свободным участкам временно отложены");
                return;
            }
            currentPlot = current.Id;
            Set(BotState.Claim, $"Участок {current.Id}", "Подход", "Ближайший свободный участок");
            if (Vector2.Distance(hero.Position, current.Gate) <= match.Settings.World.claimRange)
            {
                int id = current.Id;
                var result = Command(() => match.Claim(hero.Id, id), ClaimStatus.WrongPlayer);
                if (result == ClaimStatus.Allowed) { ReservedPlot = 0; Stay(); return; }
                if (result == ClaimStatus.Taken || result == ClaimStatus.Unavailable)
                {
                    avoidPlots[id] = match.Elapsed + 9;
                    ReservedPlot = currentPlot = 0;
                }
                Status.Failure = result.ToString();
            }
            Travel(current.Gate + current.ExitDirection * 3, 1.8f);
        }

        private BuildingState Own(BuildingKind kind) =>
            sight.Buildings.Find(b => b.OwnerId == hero.Id && b.Kind == kind && !b.Ruin);

        private static bool IsTower(BuildingState b) =>
            b.Kind == BuildingKind.Archer || b.Kind == BuildingKind.Ice || b.Kind == BuildingKind.Magic;

        private bool TryBuild(BasePlot plot, BuildingKind kind)
        {
            if (hero.Gold < match.Settings.Building(kind).price) return false;
            if (kind == BuildingKind.Wall)
                return OnBuild(kind, plot.WallCell);

            return Command(() =>
            {
                Vector2Int selected = default;
                float best = float.PositiveInfinity;
                bool tower = kind is BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic;
                Vector2 edge = plot.Gate - plot.ExitDirection * 2.5f;
                float corridorHalf = tower ? 1.8f : 3.8f;
                var center = plot.Bounds.center;
                for (int z = (int)plot.Bounds.yMin / 2; z < plot.Bounds.yMax / 2; z++)
                for (int x = (int)plot.Bounds.xMin / 2; x < plot.Bounds.xMax / 2; x++)
                {
                    var cell = new Vector2Int(x, z);
                    var area = match.Area(kind, cell);
                    var offset = area.center - plot.Gate;
                    float cross = Mathf.Abs(offset.x * plot.ExitDirection.y - offset.y * plot.ExitDirection.x);
                    float inward = -Vector2.Dot(offset, plot.ExitDirection);
                    if (inward < 18 && cross < corridorHalf + Mathf.Min(area.width, area.height) / 2) continue;
                    Vector2 desired = tower ? edge : center - plot.ExitDirection * 10;
                    float score = (area.center - desired).sqrMagnitude;
                    if (score >= best || match.CheckPlacement(Role.Elf, kind, cell) != Placement.Allowed) continue;
                    best = score;
                    selected = cell;
                }
                if (float.IsPositiveInfinity(best)) { Status.Failure = "Нет допустимой клетки"; return false; }
                var verdict = match.Build(Role.Elf, kind, selected);
                if (verdict == Placement.Allowed) Status.Action = $"Стройка {kind}";
                else Status.Failure = verdict.ToString();
                return verdict == Placement.Allowed;
            }, false);
        }

        private bool OnBuild(BuildingKind kind, Vector2Int cell)
        {
            var result = Command(() => match.Build(Role.Elf, kind, cell), Placement.WrongRole);
            if (result == Placement.Allowed) Status.Action = $"Стройка {kind}";
            else Status.Failure = result.ToString();
            return result == Placement.Allowed;
        }

        private bool Upgrade(BuildingState building)
        {
            if (building == null || building.Upgrading) return false;
            var result = Command(() => match.Upgrade(Role.Elf, building.Id), DevelopmentStatus.WrongRole);
            if (result != DevelopmentStatus.Allowed) return false;
            Status.Action = $"Улучшение {building.Kind}";
            return true;
        }

        private BuildingState RepairCandidate(ElfMember owner, bool ally)
        {
            BuildingState best = null;
            float score = float.PositiveInfinity;
            foreach (var b in sight.Buildings)
            {
                if (b.Ruin || (b.OwnerId != owner.Id) != ally || !b.Complete(match.Elapsed) || b.Hp >= b.MaxHp - 2)
                    continue;
                float distance = Arena.Distance(hero.Position, b.Area);
                if (ally && distance > 36) continue;
                if (b.Kind == BuildingKind.Hall && (match.Elapsed - b.LastDamage < match.Settings.HallRepairDelay ||
                    sight.Enemies.Count != 0 && Arena.Distance(sight.Enemies[0].position, b.Area) <= 2)) continue;
                float candidate = (b.Kind == BuildingKind.Wall ? 0 : b.Kind == BuildingKind.Hall ? 8 : IsTower(b) ? 18 : 30)
                    + distance * .25f - (float)(1 - b.Hp / b.MaxHp) * 5;
                if (candidate >= score) continue;
                best = b;
                score = candidate;
            }
            return best;
        }

        private void RepairBuilding(BuildingState building, bool ally)
        {
            Set(ally ? BotState.Help : BotState.Repair, $"{building.Kind} #{building.Id}", "Ремонт",
                ally ? "Повреждена союзная постройка" : "Повреждена своя постройка");
            if (match.CanRepairNow(hero, building))
            {
                Stay();
                if (Command(() => match.Repair(Role.Elf, building.Id), false)) Status.Repairs++;
                else Status.Failure = "Ремонт сейчас недоступен";
            }
            else Travel(building.Area, match.Settings.RepairRange + .005f);
        }
    }
}
