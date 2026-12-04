using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MatchSimulation
    {
        public ResearchKind? ActiveResearch => ActiveElf.ActiveResearch;
        public double ResearchReadyAt => ActiveElf.ResearchReadyAt;
        public double WorkerReadyAt => ActiveElf.WorkerReadyAt;
        public int OwnedWorkerCount => workers.FindAll(worker => worker.OwnerId == ActiveElf.Id).Count;
        public ReadOnlyCollection<WorkerState> Workers { get; }
        public int WorkerCapacity => Capacity(ActiveElf);

        private int Capacity(ElfMember owner)
        {
            var workshop = buildings.Find(building => building.OwnerId == owner.Id && building.Kind == BuildingKind.Workshop);
            return workshop != null && !workshop.Ruin && workshop.Complete(Elapsed)
                ? Math.Min(workshop.Level, balance.Worker.limit) : 0;
        }

        public bool Researched(ResearchKind kind) =>
            ValidResearch(kind) && ActiveElf.Research[(int)kind];

        public DevelopmentStatus CheckUpgrade(Role issuer, int target)
        {
            var status = CheckElfCommand(issuer);
            if (status != DevelopmentStatus.Allowed) return status;
            var building = FindBuilding(target);
            if (building == null || building.OwnerId != ActiveElf.Id || building.Ruin) return DevelopmentStatus.InvalidTarget;
            if (!balance.TryUpgrade(building.Kind, building.Level + 1, out var upgrade))
                return DevelopmentStatus.MaxLevel;
            if (!building.Complete(Elapsed)) return DevelopmentStatus.NotReady;
            if (building.Upgrading) return DevelopmentStatus.Busy;
            return Elf.Gold < upgrade.price ? DevelopmentStatus.InsufficientGold : DevelopmentStatus.Allowed;
        }

        public DevelopmentStatus Upgrade(Role issuer, int target)
        {
            var result = CheckUpgrade(issuer, target);
            if (result != DevelopmentStatus.Allowed) return result;
            var building = FindBuilding(target);
            balance.TryUpgrade(building.Kind, building.Level + 1, out var upgrade);
            Elf.ChangeGold(-upgrade.price);
            building.UpgradeAt = Elapsed + upgrade.seconds;
            return result;
        }

        public int UpgradeAvailable(Role issuer)
        {
            if (CheckElfCommand(issuer) != DevelopmentStatus.Allowed) return 0;
            int started = 0;
            foreach (var building in buildings)
                if (Upgrade(issuer, building.Id) == DevelopmentStatus.Allowed)
                    started++;
            return started;
        }

        public DevelopmentStatus CheckResearch(Role issuer, int academyId, ResearchKind kind)
        {
            var status = CheckBuildingCommand(issuer, academyId, BuildingKind.Academy);
            if (status != DevelopmentStatus.Allowed) return status;
            if (!ValidResearch(kind)) return DevelopmentStatus.InvalidResearch;
            if (Researched(kind)) return DevelopmentStatus.AlreadyResearched;
            if (ActiveResearch.HasValue) return DevelopmentStatus.Busy;
            return Elf.Gold < balance.Research(kind).price
                ? DevelopmentStatus.InsufficientGold : DevelopmentStatus.Allowed;
        }

        public DevelopmentStatus StartResearch(Role issuer, int academyId, ResearchKind kind)
        {
            var status = CheckResearch(issuer, academyId, kind);
            if (status != DevelopmentStatus.Allowed) return status;
            var technology = balance.Research(kind);
            Elf.ChangeGold(-technology.price);
            ActiveElf.ActiveResearch = kind;
            ActiveElf.ResearchReadyAt = Elapsed + technology.seconds;
            return status;
        }

        public DevelopmentStatus CheckTrainWorker(Role issuer, int workshopId)
        {
            var status = CheckBuildingCommand(issuer, workshopId, BuildingKind.Workshop);
            if (status != DevelopmentStatus.Allowed) return status;
            if (WorkerReadyAt > 0) return DevelopmentStatus.Busy;
            if (OwnedWorkerCount >= WorkerCapacity) return DevelopmentStatus.Capacity;
            return Elf.Gold < balance.Worker.price ? DevelopmentStatus.InsufficientGold : DevelopmentStatus.Allowed;
        }

        public DevelopmentStatus TrainWorker(Role issuer, int workshopId)
        {
            var status = CheckTrainWorker(issuer, workshopId);
            if (status != DevelopmentStatus.Allowed) return status;
            Elf.ChangeGold(-balance.Worker.price);
            ActiveElf.WorkerReadyAt = Elapsed + balance.Worker.seconds;
            return status;
        }

        private DevelopmentStatus CheckElfCommand(Role issuer)
        {
            if (Result != Outcome.Playing) return DevelopmentStatus.MatchEnded;
            if (issuer != Role.Elf || !CanIssue(issuer)) return DevelopmentStatus.WrongRole;
            return Elf.Alive ? DevelopmentStatus.Allowed : DevelopmentStatus.Dead;
        }

        private DevelopmentStatus CheckBuildingCommand(Role issuer, int id, BuildingKind kind)
        {
            var status = CheckElfCommand(issuer);
            if (status != DevelopmentStatus.Allowed) return status;
            var building = FindBuilding(id);
            if (building == null || building.Kind != kind || building.OwnerId != ActiveElf.Id || building.Ruin) return DevelopmentStatus.InvalidTarget;
            return building.Complete(Elapsed) ? DevelopmentStatus.Allowed : DevelopmentStatus.NotReady;
        }

        private static bool ValidResearch(ResearchKind kind) =>
            kind >= ResearchKind.TowerDamage && kind <= ResearchKind.RepairSpeed;

        private int Bonus(ElfMember owner, ResearchKind kind) => owner.Research[(int)kind] ? balance.Research(kind).bonus : 0;

        private void RefreshStats(BuildingState building)
        {
            var definition = building.Definition;
            var owner = FindElf(building.OwnerId);
            int maxHp = definition.hp + (building.Kind == BuildingKind.Wall ? Bonus(owner, ResearchKind.WallHealth) : 0);
            building.Hp = Math.Min(maxHp, building.Hp + maxHp - building.MaxHp);
            building.MaxHp = maxHp;
            building.Armor = definition.armor + Bonus(owner, ResearchKind.BuildingArmor);
            building.TowerDamage = definition.damage * (1 + Bonus(owner, ResearchKind.TowerDamage) / 100f);
        }

        private void CreditMineIncome(double previous)
        {
            foreach (var mine in buildings)
            {
                if (mine.Ruin || mine.Kind != BuildingKind.Mine || !mine.Complete(previous) ||
                    ++mine.MineTicks < TicksPerSecond) continue;
                mine.MineTicks = 0;
                decimal previousYield = mine.MineYieldUnits / 60m;
                mine.MineYieldUnits += balance.MineGoldPerMinute(mine.Level);
                FindElf(mine.OwnerId).Hero.ChangeGold(mine.MineYieldUnits / 60m - previousYield);
            }
        }

        private bool RepairAllowed(BuildingState building, int trollTarget) =>
            building != null && !building.Ruin && building.Complete(Elapsed) &&
            (building.Kind != BuildingKind.Hall || (trollTarget != building.Id && Elapsed - building.LastDamage >= balance.HallRepairDelay));

        private void RestoreHp(BuildingState building, float rate, ElfMember repairer) =>
            building.Hp = Math.Min(building.MaxHp, building.Hp + rate * (1 + Bonus(repairer, ResearchKind.RepairSpeed) / 100d) * Step);

        private void OnBuildingDestroyed(ElfMember owner, BuildingState building)
        {
            if (building.Kind == BuildingKind.Academy)
            {
                owner.ActiveResearch = null;
                owner.ResearchReadyAt = 0;
            }
            if (building.Kind == BuildingKind.Workshop)
            {
                owner.WorkerReadyAt = 0;
                if (FindWorker(preferredTarget)?.OwnerId == owner.Id) preferredTarget = NoTarget;
                workers.RemoveAll(worker => worker.OwnerId == owner.Id);
            }
        }

        private void AdvanceDevelopment(int trollTarget)
        {
            foreach (var building in buildings)
            {
                if (building.Ruin || !building.Upgrading || Elapsed + TimeTolerance < building.UpgradeAt) continue;
                balance.TryUpgrade(building.Kind, building.Level + 1, out var upgrade);
                var definition = building.Definition;
                definition.hp = upgrade.hp;
                definition.armor = upgrade.armor;
                definition.height = upgrade.height;
                definition.damage = upgrade.damage;
                building.Definition = definition;
                building.Level++;
                building.UpgradeAt = 0;
                RefreshStats(building);
            }

            foreach (var owner in elves)
            {
                if (owner.Eliminated) continue;
                if (owner.ActiveResearch.HasValue && Elapsed + TimeTolerance >= owner.ResearchReadyAt)
                {
                    owner.Research[(int)owner.ActiveResearch.Value] = true;
                    owner.ActiveResearch = null;
                    owner.ResearchReadyAt = 0;
                    foreach (var building in buildings)
                        if (building.OwnerId == owner.Id) RefreshStats(building);
                }

                double ready = owner.WorkerReadyAt;
                if (ready > 0 && Elapsed + TimeTolerance >= ready &&
                    (Elapsed - Step + TimeTolerance < ready || ticks % ReplanTicks == 0))
                    CompleteWorkerOrder(owner);
            }

            AdvanceWorkers(trollTarget);
        }
    }
}
