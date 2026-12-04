using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    public sealed class SimulationTests
    {
        private MatchBalance balance;
        private MatchSimulation match;
        private BuildingState Hall => match.Buildings.Single(building => building.Kind == BuildingKind.Hall);
        private static readonly Vector2Int MineCell = new Vector2Int(-8, 1);
        private static readonly Vector2Int TowerCell = new Vector2Int(4, 1);

        [SetUp]
        public void SetUp()
        {
            var asset = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");
            Assert.That(asset, Is.Not.Null);
            balance = Object.Instantiate(asset);
            match = new MatchSimulation(balance, new Arena());
        }

        [TearDown]
        public void TearDown()
        {
            if (balance != null) Object.DestroyImmediate(balance);
        }

        [Test]
        public void A01_A20_UrpScenesAndLocalDependencies()
        {
            Assert.That(GraphicsSettings.defaultRenderPipeline.GetType().Name, Is.EqualTo("UniversalRenderPipelineAsset"));
            string[] names = { "Bootstrap", "MainMenu", "Lobby", "GameMap", "Results", "Tutorial_Troll", "Tutorial_Elf", "TestArena" };
            Assert.That(EditorBuildSettings.scenes.Select(scene => System.IO.Path.GetFileNameWithoutExtension(scene.path)),
                Is.EqualTo(names));
            foreach (var scene in EditorBuildSettings.scenes)
            {
                Assert.That(scene.enabled);
                Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path), Is.Not.Null);
            }
            var manifest = System.IO.File.ReadAllText("Packages/manifest.json");
            StringAssert.Contains("com.unity.inputsystem", manifest);
            foreach (string sdk in new[] { "netcode", "services.", "multiplayer", "transport", "mirror", "photon" })
                StringAssert.DoesNotContain(sdk, manifest);
        }

        [Test]
        public void A02_MatchStartsWithOnlyHallAndTwoLivingHeroes()
        {
            Assert.That(match.Buildings.Count, Is.EqualTo(1));
            Assert.That(Hall.Complete(0));
            Assert.That(Hall.Hp, Is.EqualTo(600));
            Assert.That(match.Elf.Position, Is.EqualTo(match.Map.ElfSpawn));
            Assert.That(match.Troll.Position, Is.EqualTo(match.Map.TrollSpawn));
            Assert.That(match.Elf.Hp, Is.EqualTo(200));
            Assert.That(match.Troll.Hp, Is.EqualTo(1000));
            Assert.That(match.Elf.Gold, Is.EqualTo(150));
            Assert.That(match.Troll.Gold, Is.EqualTo(0));
            Assert.That(match.Lives, Is.EqualTo(3));
            Assert.That(match.Remaining, Is.EqualTo(1200));
        }

        [Test]
        public void A03_RoleSwitchClearsManualOrdersAndPreservesSimulation()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var originalElf = match.Elf;
            match.Advance(5);
            match.Elf.Position = new Vector2(1, -14.5f);
            wall.Hp = 100;
            Assert.That(match.Repair(Role.Elf, wall.Id));
            Assert.That(match.Move(Role.Elf, Vector2.right));
            Assert.That(match.SwitchRole(Role.Elf));
            var position = match.Elf.Position;
            Assert.That(match.SelectAttack(Role.Troll, wall.Id));
            match.Advance(1);
            Assert.That(match.Elf, Is.SameAs(originalElf));
            Assert.That(match.Elf.Position, Is.EqualTo(position));
            Assert.That(wall.Hp, Is.EqualTo(100));
            Assert.That(match.RepairTarget, Is.Zero);
            Assert.That(match.Move(Role.Elf, Vector2.up), Is.False);
            Assert.That(match.Move(Role.Troll, new Vector2(float.NaN, 0)), Is.False);
            Assert.That(match.SwitchRole(Role.Troll));
            Assert.That(match.PreferredTarget, Is.Zero);
            Assert.That(match.Elapsed, Is.EqualTo(6));
        }

        [Test]
        public void A04_PlacementChargesOnceAndRejectsBadCommands()
        {
            Reject(BuildingKind.Hall, match.Map.HallCell, Placement.InvalidType);
            Reject(BuildingKind.Archer, new Vector2Int(9, 0), Placement.OutsideBase);
            Reject(BuildingKind.Wall, new Vector2Int(-1, -8), Placement.WallAtEntrance);
            Reject(BuildingKind.Archer, match.Map.HallCell, Placement.Occupied);
            Reject(BuildingKind.Archer, new Vector2Int(0, -1), Placement.HeroInWay);
            var mine = Build(BuildingKind.Mine, MineCell);
            Assert.That(match.Elf.Gold, Is.EqualTo(120));
            Assert.That(mine.Hp, Is.EqualTo(150));
            Assert.That(mine.Complete(0), Is.False);
            Reject(BuildingKind.Archer, MineCell + Vector2Int.one, Placement.Occupied);
            var magic = Build(BuildingKind.Magic, TowerCell);
            Assert.That(magic.ReadyAt, Is.EqualTo(10));
            Reject(BuildingKind.Archer, new Vector2Int(6, 1), Placement.InsufficientGold);
            Assert.That(match.Build(Role.Troll, BuildingKind.Wall, match.Map.WallCell), Is.EqualTo(Placement.WrongRole));
            match.Advance(4.95);
            Assert.That(mine.Complete(match.Elapsed), Is.False);
            match.Advance(.05);
            Assert.That(mine.Complete(match.Elapsed));
        }

        [Test]
        public void A05_ConstructionCountsAgainstEveryLimit()
        {
            match.Elf.Gold = 2000;
            Build(BuildingKind.Wall, match.Map.WallCell);
            Reject(BuildingKind.Wall, match.Map.WallCell, Placement.SlotLimit);
            Build(BuildingKind.Mine, MineCell);
            Reject(BuildingKind.Mine, new Vector2Int(4, 3), Placement.SlotLimit);
            Build(BuildingKind.Magic, new Vector2Int(-8, -6));
            Build(BuildingKind.Magic, new Vector2Int(-5, -6));
            Reject(BuildingKind.Magic, new Vector2Int(-2, -6), Placement.SlotLimit);
            foreach (int x in new[] { -8, -5, -2, 1, 4, 7 })
                Build(BuildingKind.Archer, new Vector2Int(x, -3));
            Reject(BuildingKind.Ice, TowerCell, Placement.SlotLimit);
            Assert.That(match.Buildings.Count, Is.EqualTo(11));
        }

        [Test]
        public void A06_A19_MineIncomeStartsOnCompletionAndIsIndependentOfAdvancePartition()
        {
            var mine = Build(BuildingKind.Mine, MineCell);
            match.Advance(5);
            Assert.That(match.Elf.Gold, Is.EqualTo(120));
            for (int i = 0; i < 6000; i++) match.Advance(.01);
            Assert.That(match.Elf.Gold, Is.EqualTo(150).Within(1e-8));
            var alternate = new MatchSimulation(balance, new Arena());
            alternate.Build(Role.Elf, BuildingKind.Mine, MineCell);
            alternate.Advance(65);
            Assert.That(alternate.Elf.Gold, Is.EqualTo(match.Elf.Gold).Within(1e-8));
            match.Troll.Position = new Vector2(-9, 5);
            match.Advance(3);
            Assert.That(match.FindBuilding(mine.Id), Is.Null);
            double afterDestruction = match.Elf.Gold;
            match.Advance(10);
            Assert.That(match.Elf.Gold, Is.EqualTo(afterDestruction));
            match.Troll.Position = match.Map.TrollSpawn;
            var rebuilt = Build(BuildingKind.Mine, MineCell);
            Assert.That(rebuilt.Id, Is.Not.EqualTo(mine.Id));
            Assert.That(match.Elf.Gold, Is.EqualTo(afterDestruction - 30));
            match.Advance(65);
            Assert.That(match.Elf.Gold, Is.EqualTo(afterDestruction).Within(1e-8));
        }

        [Test]
        public void A03_TrollPrioritizesReachableSelectionFallsBackAndNeverChases()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            match.Troll.Position = new Vector2(1, -20);
            match.Elf.Position = new Vector2(2.6f, -20);
            Assert.That(match.SelectAttack(Role.Troll, MatchSimulation.TrollId), Is.False);
            Assert.That(match.SelectAttack(Role.Troll, wall.Id));
            match.Advance(.05);
            Assert.That(wall.Hp, Is.LessThan(wall.MaxHp));
            Assert.That(match.Elf.Hp, Is.EqualTo(200));

            match.Troll.Position = new Vector2(1, -22);
            match.Elf.Position = new Vector2(2.6f, -22);
            match.Advance(1);
            Assert.That(match.Elf.Hp, Is.EqualTo(150));
            Assert.That(match.PreferredTarget, Is.EqualTo(wall.Id));
            match.Elf.Position = match.Map.ElfSpawn;
            Assert.That(match.SelectAttack(Role.Troll, MatchSimulation.ElfId));
            var position = match.Troll.Position;
            match.Advance(2);
            Assert.That(match.Troll.Position, Is.EqualTo(position));
        }

        [Test]
        public void A07_PhysicalMagicAndOverkill()
        {
            Assert.That(MatchSimulation.ActualDamage(100, 50, 100, false), Is.EqualTo(25));
            Assert.That(MatchSimulation.ActualDamage(100, 50, 100, true), Is.EqualTo(50));
            Assert.That(MatchSimulation.ActualDamage(20, 50, 0, false), Is.EqualTo(20));
        }

        [Test]
        public void A08_A09_OverkillCapAndFirstDestructionPersistAcrossRepairAndRebuild()
        {
            OverrideInt("paidDamageCap", 22);
            match = new MatchSimulation(balance, new Arena());
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            wall.Hp = 20;
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(.05);
            Assert.That(wall.Hp, Is.Zero);
            Assert.That(match.PaidDamage, Is.EqualTo(20));
            Assert.That(match.Troll.Gold, Is.EqualTo(12));
            var next = Build(BuildingKind.Wall, match.Map.WallCell);
            Assert.That(next.Slot, Is.EqualTo(wall.Slot));
            Assert.That(next.Id, Is.Not.EqualTo(wall.Id));
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(5);
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(.05);
            Assert.That(match.PaidDamage, Is.EqualTo(22));
            Assert.That(match.Troll.Gold, Is.EqualTo(12.2).Within(1e-8));
            match.Elf.Position = new Vector2(1, -14.5f);
            Assert.That(match.Repair(Role.Elf, next.Id));
            match.Advance(.2);
            Assert.That(match.PaidDamage, Is.EqualTo(22));
            match.Repair(Role.Elf, MatchSimulation.NoTarget);
            match.Advance(7);
            Assert.That(match.FindBuilding(next.Id), Is.Null);
            Assert.That(match.Troll.Gold, Is.EqualTo(12.2).Within(1e-8));
        }

        [Test]
        public void A08_FractionalGoldForDamageAfterArmor()
        {
            Build(BuildingKind.Wall, match.Map.WallCell);
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(.05);
            Assert.That(match.Troll.Gold, Is.EqualTo(50d * 100 / 105 * .1).Within(1e-8));
        }

        [TestCase(BuildingKind.Archer)]
        [TestCase(BuildingKind.Ice)]
        [TestCase(BuildingKind.Magic)]
        public void A10_TowersUseConfiguredRangeAndAttackOnlyLivingTroll(BuildingKind kind)
        {
            var tower = Build(kind, TowerCell);
            var center = tower.Area.center;
            float radius = balance.Hero(Role.Troll).radius;
            match.Troll.Position = center + Vector2.right * (tower.Definition.range + radius + .05f);
            match.Advance(tower.ReadyAt);
            Assert.That(match.Troll.Hp, Is.EqualTo(1000));
            Assert.That(match.Elf.Hp, Is.EqualTo(200));
            match.Troll.Position -= Vector2.right * .1f;
            match.Advance(.05);
            double damage = tower.Definition.damage * (tower.Definition.magic ? 1 : 100d / 110);
            Assert.That(match.Troll.Hp, Is.EqualTo(1000 - damage).Within(1e-8));
            match.Troll.Hp = 1;
            match.Advance(tower.Definition.interval);
            Assert.That(match.Troll.Hp, Is.Zero);
            match.Advance(10);
            Assert.That(match.Troll.Hp, Is.Zero);
            Assert.That(match.Lives, Is.EqualTo(2));
        }

        [Test]
        public void A10_IceSlowsMovementAndEachHitRenewsEffect()
        {
            var tower = Build(BuildingKind.Ice, TowerCell);
            match.Advance(7);
            match.Troll.Position = tower.Area.center + Vector2.down * 5;
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, Vector2.left);
            var before = match.Troll.Position;
            match.Advance(.55);
            Assert.That(before.x - match.Troll.Position.x, Is.EqualTo(.25 + 1.75).Within(1e-4));
            double firstExpiry = match.Troll.SlowedUntil;
            match.Move(Role.Troll, Vector2.zero);
            match.Advance(1);
            Assert.That(match.Troll.SlowedUntil, Is.EqualTo(firstExpiry + 1.5).Within(1e-8));
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(3);
            before = match.Troll.Position;
            match.Move(Role.Troll, Vector2.right);
            match.Advance(.2);
            Assert.That(match.Troll.Position.x - before.x, Is.EqualTo(1).Within(1e-4));
        }

        [Test]
        public void DefaultBalanceMeasuresUnrepairedWallAndFullLifeUnderOneMagicTower()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var tower = Build(BuildingKind.Magic, TowerCell);
            match.Advance(10);
            Assert.That(wall.ReadyAt, Is.EqualTo(5));
            Assert.That(tower.ReadyAt, Is.EqualTo(10));
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(6);
            Assert.That(wall.Hp, Is.GreaterThan(0));
            match.Advance(.05);
            Assert.That(match.FindBuilding(wall.Id), Is.Null);
            var rebuilt = Build(BuildingKind.Wall, match.Map.WallCell);
            Assert.That(rebuilt.ReadyAt - match.Elapsed, Is.EqualTo(5));

            match.Troll.Position = tower.Area.center + Vector2.down * 6;
            Assert.That(match.Troll.Hp, Is.EqualTo(1000));
            double damage = tower.Definition.damage;
            double interval = tower.Definition.interval;
            double regeneration = balance.Hero(Role.Troll).regeneration * interval;
            double timeBeforeLastHit = System.Math.Ceiling((1000 - damage) / (damage - regeneration)) * interval;
            match.Advance(timeBeforeLastHit);
            Assert.That(match.Troll.Alive);
            match.Advance(.05);
            Assert.That(match.Troll.Alive, Is.False);
            Assert.That(match.Lives, Is.EqualTo(2));
        }

        [Test]
        public void A11_RepairWallWhileAttackedStopsOnReleaseRangeOrDestruction()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.Elf.Position = new Vector2(1, -14);
            Assert.That(match.Repair(Role.Elf, wall.Id), Is.False, "Scaffolding cannot be repaired");
            match.Advance(5);
            match.Troll.Position = new Vector2(1, -20);
            double gold = match.Elf.Gold;
            Assert.That(match.Repair(Role.Elf, wall.Id), "Exactly 2 m from footprint");
            match.Advance(.5);
            Assert.That(wall.Hp, Is.EqualTo(wall.MaxHp - 50d * 100 / 105 + 7.5).Within(1e-7));
            Assert.That(match.Elf.Gold, Is.EqualTo(gold));
            match.Repair(Role.Elf, MatchSimulation.NoTarget);
            double released = wall.Hp;
            match.Advance(.25);
            Assert.That(wall.Hp, Is.EqualTo(released));
            match.Troll.Position = match.Map.TrollSpawn;
            Assert.That(match.Repair(Role.Elf, wall.Id));
            match.Advance(5);
            Assert.That(wall.Hp, Is.EqualTo(wall.MaxHp));
            match.Elf.Position += Vector2.up * .01f;
            match.Advance(.05);
            Assert.That(match.RepairTarget, Is.Zero);
            Assert.That(match.Repair(Role.Elf, wall.Id), Is.False);
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(6);
            Assert.That(match.Repair(Role.Elf, wall.Id), Is.False);
        }

        [Test]
        public void A11_A17_HallProtectionAndRepairCooldown()
        {
            match.Troll.Position = new Vector2(6, 6);
            match.Advance(29.95);
            Assert.That(Hall.Hp, Is.EqualTo(600));
            Assert.That(match.Troll.Gold, Is.Zero);
            match.Advance(.05);
            double hit = Hall.Hp;
            Assert.That(hit, Is.EqualTo(600 - 50d * 100 / 110).Within(1e-8));
            Assert.That(match.Repair(Role.Elf, Hall.Id), Is.False);
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(2.95);
            Assert.That(match.Repair(Role.Elf, Hall.Id), Is.False);
            match.Advance(.05);
            Assert.That(match.Repair(Role.Elf, Hall.Id));
            match.Advance(1);
            Assert.That(Hall.Hp, Is.EqualTo(hit + 15).Within(1e-8));
            match.Troll.Position = new Vector2(6, 6);
            match.Advance(.05);
            Assert.That(match.RepairTarget, Is.Zero);
        }

        [Test]
        public void A12_A21_TrollCanCrossOpenEntranceButMustDestroyWall()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, Vector2.up);
            match.Advance(3.1);
            Assert.That(match.Troll.Position.y, Is.EqualTo(-19).Within(1e-4));
            Assert.That(wall.Hp, Is.LessThan(wall.MaxHp));
            match.Advance(6.4);
            Assert.That(match.FindBuilding(wall.Id), Is.Null);
            Assert.That(match.Map.Base.Contains(match.Troll.Position));
            match.Move(Role.Troll, Vector2.down);
            match.Advance((match.Troll.Position.y + 17) / 5);
            match.SwitchRole(Role.Troll);
            Assert.That(match.Troll.Position.y, Is.EqualTo(-17).Within(.26));
            Reject(BuildingKind.Wall, match.Map.WallCell, Placement.HeroInWay);
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, Vector2.down);
            match.Advance(1);
            match.SwitchRole(Role.Troll);
            var rebuilt = Build(BuildingKind.Wall, match.Map.WallCell);
            Assert.That(rebuilt.Hp, Is.EqualTo(rebuilt.MaxHp));
            Assert.That(match.Elf.Gold, Is.EqualTo(120));
        }

        [Test]
        public void A13_A14_TrollDeathsRespawnsAndThirdDeathFinalizesExactlyOnce()
        {
            var tower = Build(BuildingKind.Archer, TowerCell);
            match.Advance(5);
            match.Troll.Gold = 100;
            for (int expected = 2; expected >= 0; expected--)
            {
                match.Troll.Hp = 1;
                match.Troll.Position = tower.Area.center + Vector2.down * 5;
                match.Advance(.05);
                Assert.That(match.Lives, Is.EqualTo(expected));
                Assert.That(match.Troll.Hp, Is.Zero);
                Assert.That(match.Troll.SlowedUntil, Is.Zero);
                if (expected == 0) break;
                double before = match.Elapsed;
                Assert.That(match.Troll.Gold, Is.EqualTo(expected == 2 ? 90 : 81).Within(1e-8));
                match.SwitchRole(Role.Elf);
                Assert.That(match.Move(Role.Troll, Vector2.up), Is.False);
                Assert.That(match.SelectAttack(Role.Troll, Hall.Id), Is.False);
                match.Advance(14.95);
                Assert.That(match.Troll.Hp, Is.Zero);
                match.Advance(.05);
                Assert.That(match.Elapsed, Is.EqualTo(before + 15).Within(1e-8));
                Assert.That(match.Troll.Hp, Is.EqualTo(500));
                Assert.That(match.Troll.Position, Is.EqualTo(match.Map.TrollSpawn));
                match.SwitchRole(Role.Troll);
            }
            Assert.That(match.Result, Is.EqualTo(Outcome.ElfDefeatedTroll));
            match.Advance(100);
            Assert.That(match.Troll.Hp, Is.Zero);
            Assert.That(match.Troll.Gold, Is.EqualTo(81).Within(1e-8));
            Assert.That(match.Result, Is.EqualTo(Outcome.ElfDefeatedTroll));
        }

        [Test]
        public void A15_ElfDeathBlocksCommandsWhileFinishedBuildingsKeepWorking()
        {
            Build(BuildingKind.Mine, MineCell);
            var tower = Build(BuildingKind.Archer, TowerCell);
            match.Advance(5);
            match.Elf.Hp = 50;
            match.Elf.Position = new Vector2(7, 0);
            match.Troll.Position = new Vector2(7, -2);
            match.Advance(.05);
            Assert.That(match.Elf.Hp, Is.Zero);
            Assert.That(match.Move(Role.Elf, Vector2.up), Is.False);
            Assert.That(match.Repair(Role.Elf, Hall.Id), Is.False);
            Reject(BuildingKind.Wall, match.Map.WallCell, Placement.Dead);
            double gold = match.Elf.Gold;
            match.Troll.Position = tower.Area.center + Vector2.down * 5;
            match.Advance(14.95);
            Assert.That(match.Elf.Hp, Is.Zero);
            Assert.That(match.Elf.Gold, Is.EqualTo(gold + 15 * .5).Within(1e-8));
            Assert.That(match.Troll.Hp, Is.LessThan(960));
            match.Advance(.05);
            Assert.That(match.Elf.Position, Is.EqualTo(match.Map.ElfSpawn));
            Assert.That(match.Elf.Hp, Is.EqualTo(200));
        }

        [TestCase(true, true, Outcome.ElfDefeatedTroll)]
        [TestCase(false, true, Outcome.TrollDestroyedHall)]
        [TestCase(false, false, Outcome.ElfSurvived)]
        public void A16_A18_WinPriorityAndRestart(bool killTroll, bool destroyHall, Outcome expected)
        {
            var mine = Build(BuildingKind.Mine, MineCell);
            var tower = Build(BuildingKind.Archer, TowerCell);
            match.Advance(1199.95);
            var hall = Hall;
            if (destroyHall)
            {
                hall.Hp = 1;
                match.Troll.Position = new Vector2(6, 6);
            }
            if (killTroll)
            {
                // Reach the last life with normal combat before arranging simultaneous lethal hits.
                match = new MatchSimulation(balance, new Arena());
                tower = Build(BuildingKind.Archer, TowerCell);
                mine = Build(BuildingKind.Mine, MineCell);
                match.Advance(5);
                for (int i = 0; i < 2; i++)
                {
                    match.Troll.Position = new Vector2(6, 6);
                    match.Troll.Hp = 1;
                    match.Advance(15);
                    match.Advance(.05);
                }
                match.Advance(1199.95 - match.Elapsed);
                Assert.That(match.Lives, Is.EqualTo(1));
                hall = Hall;
                hall.Hp = 1;
                match.Troll.Hp = 1;
                match.Troll.Position = new Vector2(6, 6);
            }
            match.Advance(.05);
            Assert.That(match.Result, Is.EqualTo(expected));
            if (destroyHall) Assert.That(hall.Hp, Is.Zero);
            var gold = match.Elf.Gold;
            var trollGold = match.Troll.Gold;
            var elapsed = match.Elapsed;
            double towerHp = tower.Hp;
            Assert.That(match.Move(Role.Elf, Vector2.up), Is.False);
            Assert.That(match.SwitchRole(Role.Elf), Is.False);
            Reject(BuildingKind.Wall, match.Map.WallCell, Placement.MatchEnded);
            Assert.That(match.Repair(Role.Elf, tower.Id), Is.False);
            match.Advance(60);
            Assert.That(match.Elapsed, Is.EqualTo(elapsed));
            Assert.That(match.Elf.Gold, Is.EqualTo(gold));
            Assert.That(match.Troll.Gold, Is.EqualTo(trollGold));
            Assert.That(tower.Hp, Is.EqualTo(towerHp));
            Assert.That(match.Restart(Role.Elf));
            Assert.That(match.FindBuilding(mine.Id), Is.Null);
            Assert.That(match.Buildings.Count, Is.EqualTo(1));
            Assert.That(match.Result, Is.EqualTo(Outcome.Playing));
            Assert.That(match.PaidDamage, Is.Zero);
            Assert.That(match.Elapsed, Is.Zero);
            Assert.That(match.Lives, Is.EqualTo(3));
            Assert.That(match.Elf.Gold, Is.EqualTo(150));
            Assert.That(match.Troll.Gold, Is.Zero);
        }

        [Test]
        public void A20_A21_AssetMatchesBalanceAndAdd03()
        {
            Assert.That(new double[] { balance.MatchSeconds, balance.StartingElfGold, balance.StartingTrollGold,
                balance.MineGoldPerSecond, balance.GoldPerDamage, balance.PaidDamageCap, balance.TrollLives,
                balance.TrollRespawn, balance.RespawnHealthFraction, balance.DeathGoldFraction, balance.HallProtection,
                balance.ElfRespawn, balance.RepairRate, balance.RepairRange, balance.CellSize, balance.IceDuration,
                balance.HallRepairDelay, balance.TowerLimit, balance.MagicLimit },
                Is.EqualTo(new double[] { 1200, 150, 0, .5, .1, 15000, 3, 15, .5, .1, 30, 15, 15, 2, 2, 3, 3, 8, 2 }));
            Assert.That(balance.IceSlow, Is.EqualTo(.3f));
            CheckHero(Role.Troll, 1000, 10, 5, 50, 1, 2, 3, 4.5f);
            CheckHero(Role.Elf, 200, 0, 5, 0, 0, 0, 0, 2.2f);
            CheckBuilding(BuildingKind.Hall, 0, 600, 10, 0, 4, 4, 10);
            CheckBuilding(BuildingKind.Wall, 15, 300, 5, 5, 3, 1, 4, 10);
            CheckBuilding(BuildingKind.Mine, 30, 150, 0, 5, 3, 3, 5, 15);
            CheckBuilding(BuildingKind.Archer, 40, 180, 0, 5, 2, 2, 9, 20, 16.6656017f, 1, 8);
            CheckBuilding(BuildingKind.Ice, 65, 200, 0, 7, 2, 2, 9, 20, 11.1104002f, 1.5f, 8, true);
            CheckBuilding(BuildingKind.Magic, 110, 220, 0, 10, 2, 2, 10, 20, 41.6639977f, 2, 9, true);
            Assert.That(match.Area(BuildingKind.Wall, match.Map.WallCell).width, Is.EqualTo(6));
            Assert.That(match.Map.HasAttackApproach(Hall.Area, balance.Hero(Role.Troll).radius,
                balance.Hero(Role.Troll).range));
        }

        [Test]
        public void A21_TrollCanReachHallThroughOpenEntranceAtMeleeDistance()
        {
            match.Move(Role.Elf, Vector2.left);
            match.Advance(1);
            match.Move(Role.Elf, Vector2.zero);
            match.Advance(29);
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, Vector2.up);
            match.Advance(8);
            Assert.That(match.Map.Base.Contains(match.Troll.Position));
            Assert.That(Arena.Distance(match.Troll.Position, Hall.Area), Is.EqualTo(1).Within(.001));
            Assert.That(Hall.Hp, Is.LessThan(600));
        }

        private BuildingState Build(BuildingKind kind, Vector2Int cell)
        {
            Assert.That(match.Build(Role.Elf, kind, cell), Is.EqualTo(Placement.Allowed));
            return match.Buildings.Last();
        }

        private void Reject(BuildingKind kind, Vector2Int cell, Placement verdict)
        {
            double gold = match.Elf.Gold;
            int count = match.Buildings.Count;
            Assert.That(match.Build(Role.Elf, kind, cell), Is.EqualTo(verdict));
            Assert.That(match.Elf.Gold, Is.EqualTo(gold));
            Assert.That(match.Buildings.Count, Is.EqualTo(count));
        }

        private void OverrideInt(string property, int value)
        {
            var asset = new SerializedObject(balance);
            asset.FindProperty(property).intValue = value;
            asset.ApplyModifiedPropertiesWithoutUndo();
        }

        private void CheckHero(Role role, int hp, int armor, float speed, float damage, float interval,
            float range, float regeneration, float height)
        {
            var def = balance.Hero(role);
            Assert.That(new float[] { def.hp, def.armor, def.speed, def.damage, def.interval, def.range,
                def.regeneration, def.height },
                Is.EqualTo(new float[] { hp, armor, speed, damage, interval, range, regeneration, height }));
        }

        private void CheckBuilding(BuildingKind kind, int price, int hp, int armor, float seconds, int width,
            int depth, float height, int bounty = 0, float damage = 0, float interval = 0, float range = 0,
            bool magic = false)
        {
            var def = balance.Building(kind);
            Assert.That(def.kind, Is.EqualTo(kind));
            Assert.That(new float[] { def.price, def.hp, def.armor, def.constructionSeconds, def.footprint.x,
                def.footprint.y, def.height, def.firstDestructionGold, def.damage, def.interval, def.range },
                Is.EqualTo(new float[] { price, hp, armor, seconds, width, depth, height, bounty, damage, interval, range }));
            Assert.That(def.magic, Is.EqualTo(magic));
        }
    }
}
