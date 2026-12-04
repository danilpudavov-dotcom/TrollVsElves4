using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class DevelopmentTests
    {
        private MatchSimulation match;
        private MatchBalance balance;

        [SetUp]
        public void SetUp()
        {
            balance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset"));
            match = new MatchSimulation(balance, new Arena());
            match.Elf.Gold = 3000;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(balance);

        [TestCase(BuildingKind.Wall, 5, 6)]
        [TestCase(BuildingKind.Mine, 3, 7)]
        [TestCase(BuildingKind.Archer, 5, 11)]
        [TestCase(BuildingKind.Ice, 5, 11)]
        [TestCase(BuildingKind.Magic, 5, 12)]
        [TestCase(BuildingKind.Workshop, 3, 8)]
        public void AllUpgradeLevelsSpendOnceAndKeepFootprint(BuildingKind kind, int max, float finalHeight)
        {
            var building = Build(kind, kind == BuildingKind.Wall ? match.Map.WallCell : new Vector2Int(4, 1));
            Assert.That(match.CheckUpgrade(Role.Elf, building.Id), Is.EqualTo(DevelopmentStatus.NotReady));
            match.Advance(building.ReadyAt);
            Rect area = building.Area;
            building.Hp -= 10;
            for (int level = 2; level <= max; level++)
            {
                double before = match.Elf.Gold;
                Assert.That(balance.TryUpgrade(kind, level, out var step));
                Assert.That(match.Upgrade(Role.Troll, building.Id), Is.EqualTo(DevelopmentStatus.WrongRole));
                Assert.That(match.Upgrade(Role.Elf, building.Id), Is.EqualTo(DevelopmentStatus.Allowed));
                Assert.That(match.Elf.Gold, Is.EqualTo(before - step.price));
                Assert.That(match.Upgrade(Role.Elf, building.Id), Is.EqualTo(DevelopmentStatus.Busy));
                match.Advance(step.seconds - .05);
                Assert.That(building.Level, Is.EqualTo(level - 1));
                match.Advance(.05);
                Assert.That(building.Level, Is.EqualTo(level));
                Assert.That(building.Area, Is.EqualTo(area));
                Assert.That(building.MaxHp, Is.EqualTo(step.hp));
                Assert.That(building.Armor, Is.EqualTo(step.armor));
                Assert.That(building.TowerDamage, Is.EqualTo(step.damage));
                Assert.That(building.Hp, Is.EqualTo(step.hp - 10));
            }
            Assert.That(building.Definition.height, Is.EqualTo(finalHeight));
            Assert.That(match.Upgrade(Role.Elf, building.Id), Is.EqualTo(DevelopmentStatus.MaxLevel));
        }

        [Test]
        public void MineCreditsOperatingSecondsAndPreservesFractionsAcrossUpgrades()
        {
            var mine = Build(BuildingKind.Mine, new Vector2Int(-8, 1));
            match.Advance(5);
            double gold = match.Elf.Gold;
            for (int level = 1; level <= 3; level++)
            {
                int rate = new[] { 30, 50, 80 }[level - 1];
                Assert.That(mine.Level, Is.EqualTo(level));
                match.Advance(.95);
                Assert.That(match.Elf.Gold, Is.EqualTo(gold).Within(1e-9));
                match.Advance(.05);
                Assert.That(match.Elf.Gold, Is.EqualTo(gold + rate / 60d).Within(1e-9));
                match.Advance(59);
                Assert.That(match.Elf.Gold, Is.EqualTo(gold + rate).Within(1e-9));
                if (!balance.TryUpgrade(BuildingKind.Mine, level + 1, out var upgrade)) continue;
                Assert.That(match.Upgrade(Role.Elf, mine.Id), Is.EqualTo(DevelopmentStatus.Allowed));
                match.Advance(upgrade.seconds);
                gold += rate - upgrade.price + rate * upgrade.seconds / 60d;
                Assert.That(match.Elf.Gold, Is.EqualTo(gold).Within(1e-9));
            }
        }

        [Test]
        public void UniqueBuildingsReserveSlotsAndAffordableMassUpgradeUsesExistingOrder()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var archer = Build(BuildingKind.Archer, new Vector2Int(4, 1));
            var academy = Build(BuildingKind.Academy, new Vector2Int(-8, 1));
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(5, -5));
            Assert.That(academy.Area.size, Is.EqualTo(new Vector2(6, 6)));
            Assert.That(workshop.Definition.height, Is.EqualTo(6));
            Assert.That(academy.Definition.height, Is.EqualTo(7));
            foreach (var kind in new[] { BuildingKind.Academy, BuildingKind.Workshop })
                Assert.That(match.Build(Role.Elf, kind, new Vector2Int(-8, -5)), Is.EqualTo(Placement.SlotLimit));
            match.Advance(10);
            Assert.That(match.CheckUpgrade(Role.Elf, academy.Id), Is.EqualTo(DevelopmentStatus.MaxLevel));
            Assert.That(match.CheckUpgrade(Role.Elf, match.Buildings[0].Id), Is.EqualTo(DevelopmentStatus.MaxLevel));
            Assert.That(balance.TryUpgrade(BuildingKind.Wall, 2, out var firstWallUpgrade));
            match.Elf.Gold = firstWallUpgrade.price;
            Assert.That(match.CheckUpgrade(Role.Elf, archer.Id), Is.EqualTo(DevelopmentStatus.InsufficientGold));
            Assert.That(match.UpgradeAvailable(Role.Elf), Is.EqualTo(1));
            Assert.That(wall.Upgrading);
            Assert.That(archer.Upgrading, Is.False);
            Assert.That(match.Elf.Gold, Is.Zero);
            Assert.That(match.UpgradeAvailable(Role.Elf), Is.Zero);
        }

        [Test]
        public void ResearchIsSerializedAndChangesExistingFutureAndRebuiltBuildings()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var tower = Build(BuildingKind.Archer, new Vector2Int(4, 1));
            var academy = Build(BuildingKind.Academy, new Vector2Int(-8, 1));
            Assert.That(match.StartResearch(Role.Elf, academy.Id, ResearchKind.TowerDamage), Is.EqualTo(DevelopmentStatus.NotReady));
            match.Advance(10);
            foreach (ResearchKind kind in System.Enum.GetValues(typeof(ResearchKind)))
            {
                var definition = balance.Research(kind);
                double gold = match.Elf.Gold;
                Assert.That(match.StartResearch(Role.Elf, academy.Id, kind), Is.EqualTo(DevelopmentStatus.Allowed));
                Assert.That(match.Elf.Gold, Is.EqualTo(gold - definition.price));
                Assert.That(match.StartResearch(Role.Elf, academy.Id, ResearchKind.RepairSpeed), Is.EqualTo(DevelopmentStatus.Busy));
                match.Advance(definition.seconds - .05);
                Assert.That(match.Researched(kind), Is.False);
                match.Advance(.05);
                Assert.That(match.Researched(kind));
                Assert.That(match.StartResearch(Role.Elf, academy.Id, kind), Is.EqualTo(DevelopmentStatus.AlreadyResearched));
            }
            Assert.That(wall.MaxHp, Is.EqualTo(380));
            Assert.That(wall.Armor, Is.EqualTo(13));
            double researchedDamage = balance.Building(BuildingKind.Archer).damage * 1.2;
            Assert.That(tower.TowerDamage, Is.EqualTo(researchedDamage).Within(1e-5));
            match.Troll.Position = tower.Area.center + Vector2.down * 6;
            match.Advance(.05);
            Assert.That(1000 - match.Troll.Hp, Is.EqualTo(researchedDamage * 100 / 110).Within(1e-5));

            wall.Hp = 100;
            match.Elf.Position = new Vector2(1, -14.5f);
            Assert.That(match.Repair(Role.Elf, wall.Id));
            match.Advance(1);
            Assert.That(wall.Hp, Is.EqualTo(119.5).Within(1e-8));

            var mine = Build(BuildingKind.Mine, new Vector2Int(-8, -5));
            Assert.That(mine.Armor, Is.EqualTo(8));
            wall.Hp = 1;
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(1.05);
            Assert.That(match.FindBuilding(wall.Id), Is.Null);
            var replacement = Build(BuildingKind.Wall, match.Map.WallCell);
            Assert.That(replacement.Level, Is.EqualTo(1));
            Assert.That(replacement.MaxHp, Is.EqualTo(380));
            Assert.That(replacement.Armor, Is.EqualTo(13));
            match.Restart(Role.Elf);
            Assert.That(match.Researched(ResearchKind.BuildingArmor), Is.False);
        }

        [Test]
        public void DestroyedAcademyAndWorkshopCancelPaidWorkAndFreeTheirSlots()
        {
            var academy = Build(BuildingKind.Academy, new Vector2Int(-8, 1));
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            match.Advance(7);
            Assert.That(match.StartResearch(Role.Elf, academy.Id, ResearchKind.BuildingArmor), Is.EqualTo(DevelopmentStatus.Allowed));
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            var gold = match.Elf.Gold;
            academy.Hp = workshop.Hp = 1;
            match.Troll.Position = new Vector2(-9, 5);
            match.Advance(.05);
            Assert.That(match.ActiveResearch, Is.Null);
            match.Troll.Position = new Vector2(7, 5);
            match.Advance(1);
            Assert.That(match.WorkerReadyAt, Is.Zero);
            Assert.That(match.Elf.Gold, Is.EqualTo(gold));
            match.Troll.Position = match.Map.TrollSpawn;
            Assert.That(Build(BuildingKind.Academy, new Vector2Int(-8, 1)).Level, Is.EqualTo(1));
            Assert.That(Build(BuildingKind.Workshop, new Vector2Int(4, 1)).Level, Is.EqualTo(1));
            match.Advance(10);
            Assert.That(match.Workers, Is.Empty);
            Assert.That(match.Researched(ResearchKind.BuildingArmor), Is.False);
        }

        [Test]
        public void WorkshopCapacityGrowsAndTrollCanDestroyTargetedWorker()
        {
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            Assert.That(match.WorkerCapacity, Is.Zero);
            match.Advance(7);
            for (int level = 1; level <= 3; level++)
            {
                Assert.That(match.WorkerCapacity, Is.EqualTo(level));
                Train(workshop);
                Assert.That(match.Workers.Count, Is.EqualTo(level));
                Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Capacity));
                if (!balance.TryUpgrade(BuildingKind.Workshop, level + 1, out var upgrade)) continue;
                Assert.That(match.Upgrade(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
                match.Advance(upgrade.seconds);
            }

            var worker = match.Workers[0];
            worker.Position = new Vector2(-6, -8);
            match.Troll.Position = new Vector2(-6, -10);
            match.SwitchRole(Role.Elf);
            Assert.That(match.SelectAttack(Role.Troll, worker.Id));
            match.Advance(1.05);
            Assert.That(worker.Hp, Is.Zero);
            Assert.That(match.FindWorker(worker.Id), Is.Null);
            Assert.That(match.PreferredTarget, Is.Zero);
            Assert.That(match.Troll.Gold, Is.Zero);
            match.SwitchRole(Role.Troll);
            Train(workshop);
            Assert.That(match.Workers.Count, Is.EqualTo(3));

            workshop.Hp = 1;
            match.Troll.Position = new Vector2(7, 5);
            match.SwitchRole(Role.Elf);
            Assert.That(match.SelectAttack(Role.Troll, workshop.Id));
            match.Advance(1);
            Assert.That(match.Workers, Is.Empty);
            Assert.That(match.WorkerCapacity, Is.Zero);
        }

        [Test]
        public void HelperWalksAroundObstaclesAndRepairsWallDuringElfDeathAndAttack()
        {
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            Build(BuildingKind.Mine, new Vector2Int(2, -4));
            Build(BuildingKind.Academy, new Vector2Int(-3, -5));
            match.Advance(7);
            Train(workshop);
            var worker = match.Workers.Single();
            var initial = worker.Position;
            wall.Hp = 160;
            double gold = match.Elf.Gold;
            bool repairs = false;
            for (int i = 0; i < 260 && !repairs; i++)
            {
                match.Advance(.05);
                Assert.That(match.Map.PermanentSpace(worker.Position, balance.Worker.radius));
                foreach (var building in match.Buildings)
                    Assert.That(Arena.Distance(worker.Position, building.Area) + .00001f, Is.GreaterThanOrEqualTo(balance.Worker.radius));
                repairs = worker.Repairing;
            }
            Assert.That(repairs);
            Assert.That(Vector2.Distance(initial, worker.Position), Is.GreaterThan(8));
            Assert.That(wall.Hp, Is.GreaterThan(160));
            Assert.That(match.Elf.Gold, Is.GreaterThanOrEqualTo(gold));

            match.Elf.Hp = 50;
            match.Elf.Position = new Vector2(-8, -13);
            match.Troll.Position = new Vector2(-8, -15);
            match.Advance(.05);
            Assert.That(match.Elf.Alive, Is.False);
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(1);
            double hp = wall.Hp;
            match.Advance(.5);
            Assert.That(wall.Hp, Is.EqualTo(hp + 5).Within(1e-8));
            Assert.That(worker.Repairing);
        }

        [Test]
        public void ManualAssignmentOverridesPriorityAndHallWaitsUntilSafe()
        {
            var hall = match.Buildings[0];
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var tower = Build(BuildingKind.Archer, new Vector2Int(-8, 1));
            var mine = Build(BuildingKind.Mine, new Vector2Int(-8, -5));
            match.Advance(30);
            Train(workshop);
            var worker = match.Workers.Single();
            hall.Hp = 500;
            wall.Hp = 100;
            tower.Hp = 120;
            mine.Hp = 100;
            match.Advance(.5);
            Assert.That(worker.Target, Is.EqualTo(hall.Id));

            worker.Position = new Vector2(1, -14.5f);
            Assert.That(match.AssignWorker(Role.Elf, worker.Id, wall.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.Advance(1);
            Assert.That(worker.Target, Is.EqualTo(wall.Id));
            Assert.That(wall.Hp, Is.GreaterThan(100));
            Assert.That(hall.Hp, Is.EqualTo(500));

            Assert.That(match.AssignWorker(Role.Elf, worker.Id, hall.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            worker.Position = new Vector2(-5.5f, 6);
            match.Troll.Position = new Vector2(6, 6);
            match.Advance(.05);
            double afterHit = hall.Hp;
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(2.95);
            Assert.That(hall.Hp, Is.EqualTo(afterHit));
            match.Advance(1);
            Assert.That(hall.Hp, Is.GreaterThan(afterHit));
            Assert.That(match.AssignWorker(Role.Elf, worker.Id, MatchSimulation.NoTarget), Is.EqualTo(DevelopmentStatus.Allowed));
            hall.Hp = hall.MaxHp;
            wall.Hp = wall.MaxHp;
            match.Advance(.5);
            Assert.That(worker.Target, Is.EqualTo(tower.Id));
            tower.Hp = tower.MaxHp;
            match.Advance(.5);
            Assert.That(worker.Target, Is.EqualTo(mine.Id));
        }

        [Test]
        public void WorkerAssignmentsRespectConfiguredTargetCapAndResearchSpeedsRepair()
        {
            var asset = new SerializedObject(balance);
            asset.FindProperty("worker").FindPropertyRelative("perTarget").intValue = 1;
            asset.ApplyModifiedPropertiesWithoutUndo();
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            var academy = Build(BuildingKind.Academy, new Vector2Int(-8, 1));
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.Advance(7);
            Train(workshop);
            match.Upgrade(Role.Elf, workshop.Id);
            match.Advance(workshop.UpgradeAt - match.Elapsed);
            Train(workshop);
            match.StartResearch(Role.Elf, academy.Id, ResearchKind.RepairSpeed);
            match.Advance(balance.Research(ResearchKind.RepairSpeed).seconds);
            var first = match.Workers[0];
            var second = match.Workers[1];
            wall.Hp = 100;
            first.Position = new Vector2(1, -14.5f);
            Assert.That(match.AssignWorker(Role.Elf, first.Id, wall.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            Assert.That(match.AssignWorker(Role.Elf, second.Id, wall.Id), Is.EqualTo(DevelopmentStatus.Capacity));
            match.Advance(.5);
            double hp = wall.Hp;
            match.Advance(1);
            Assert.That(second.Target, Is.Zero);
            Assert.That(wall.Hp, Is.EqualTo(hp + 13).Within(1e-8));
        }

        private BuildingState Build(BuildingKind type, Vector2Int cell)
        {
            Assert.That(match.Build(Role.Elf, type, cell), Is.EqualTo(Placement.Allowed), type.ToString());
            return match.Buildings.Last();
        }

        private void Train(BuildingState workshop)
        {
            double before = match.Elf.Gold;
            int count = match.Workers.Count;
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            Assert.That(match.Elf.Gold, Is.EqualTo(before - balance.Worker.price));
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Busy));
            match.Advance(balance.Worker.seconds - .05);
            Assert.That(match.Workers.Count, Is.EqualTo(count));
            match.Advance(.05);
            Assert.That(match.Workers.Count, Is.EqualTo(count + 1));
        }
    }
}
