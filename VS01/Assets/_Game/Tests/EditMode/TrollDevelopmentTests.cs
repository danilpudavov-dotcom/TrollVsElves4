using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class TrollDevelopmentTests
    {
        private MatchBalance balance;
        private MatchSimulation match;

        [SetUp]
        public void SetUp()
        {
            balance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset"));
            match = new MatchSimulation(balance, new Arena());
            match.Elf.Gold = 3000;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(balance);

        [Test]
        public void GoldAndExperienceUseActualDamageAndKeepIndependentCapsAcrossRebuild()
        {
            var data = new SerializedObject(balance);
            var progress = data.FindProperty("trollProgress");
            progress.FindPropertyRelative("experienceDamageCap").doubleValue = 22;
            data.FindProperty("paidDamageCap").intValue = 25;
            data.ApplyModifiedPropertiesWithoutUndo();
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            wall.Hp = 20;
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(.05);
            Assert.That(match.TrollExperience, Is.EqualTo(20));
            Assert.That(match.Troll.Gold, Is.EqualTo(12));
            var rebuilt = Build(BuildingKind.Wall, match.Map.WallCell);
            rebuilt.Hp = 20;
            match.Advance(1);
            Assert.That(match.TrollExperience, Is.EqualTo(22));
            Assert.That(match.ExperienceDamage, Is.EqualTo(22));
            Assert.That(match.PaidDamage, Is.EqualTo(25));
            Assert.That(match.Troll.Gold, Is.EqualTo(12.5));
            match.Elf.Position = new Vector2(2.6f, -20);
            match.Advance(1);
            Assert.That(match.Elf.Hp, Is.LessThan(200));
            Assert.That(match.TrollExperience, Is.EqualTo(22));
            Assert.That(match.Troll.Gold, Is.EqualTo(12.5));
        }

        [Test]
        public void FullyDestroyedWallCreditsExactGoldAndHelpersGiveNoRewards()
        {
            Build(BuildingKind.Wall, match.Map.WallCell);
            var workshop = Build(BuildingKind.Workshop, new Vector2Int(4, 1));
            match.Troll.Position = new Vector2(1, -20);
            match.Advance(7);
            Assert.That(match.Troll.Gold, Is.EqualTo(40));
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.Advance(5);
            var worker = match.Workers.Single();
            var experience = match.TrollExperience;
            match.Troll.Position = worker.Position + Vector2.down * 1.65f;
            match.SwitchRole(Role.Elf);
            Assert.That(match.SelectAttack(Role.Troll, worker.Id));
            match.Advance(1.05);
            Assert.That(worker.Hp, Is.Zero);
            Assert.That(match.TrollExperience, Is.EqualTo(experience));
            Assert.That(match.Troll.Gold, Is.EqualTo(40));
            Near(Merchant.Shaman);
            Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.Troll.Gold, Is.EqualTo(10));
        }

        [TestCase(TrollAbility.Crush)]
        [TestCase(TrollAbility.Quake)]
        [TestCase(TrollAbility.Fury)]
        [TestCase(TrollAbility.ThickSkin)]
        public void LevelCapAwardsNinePointsAndEachSkillCapsAtThree(TrollAbility ability)
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            Assert.That(match.Learn(Role.Troll, ability), Is.EqualTo(TrollOrder.NoSkillPoints));
            EarnExperience(wall);
            Assert.That(match.TrollLevel, Is.EqualTo(10));
            Assert.That(match.SkillPoints, Is.EqualTo(9));
            Assert.That(match.TrollExperience, Is.EqualTo(2375));
            for (int rank = 1; rank <= 3; rank++)
            {
                Assert.That(match.Learn(Role.Troll, ability), Is.EqualTo(TrollOrder.Allowed));
                Assert.That(match.SkillLevel(ability), Is.EqualTo(rank));
                Assert.That(match.SkillPoints, Is.EqualTo(9 - rank));
            }
            Assert.That(match.Learn(Role.Troll, ability), Is.EqualTo(TrollOrder.MaxRank));
            EarnExperience(wall, 1);
            Assert.That(match.SkillPoints, Is.EqualTo(6));
            Assert.That(match.TrollLevel, Is.EqualTo(10));
            if (ability == TrollAbility.ThickSkin) Assert.That(match.TrollAttributes.armor, Is.EqualTo(32));
        }

        [Test]
        public void CrushChecksTargetAndManaWhileQuakeUsesSharedDamageForEachNearbyEnemy()
        {
            var hall = match.Buildings[0];
            var mine = Build(BuildingKind.Mine, new Vector2Int(3, 0));
            var tower = Build(BuildingKind.Archer, new Vector2Int(3, 3));
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            Assert.That(match.Cast(Role.Troll, TrollAbility.Crush), Is.EqualTo(TrollOrder.Unlearned));
            EarnExperience(wall, 5);
            Assert.That(match.Learn(Role.Troll, TrollAbility.Crush), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.Learn(Role.Troll, TrollAbility.Quake), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.Cast(Role.Troll, TrollAbility.Crush, mine.Id), Is.EqualTo(TrollOrder.OutOfRange));
            Assert.That(match.TrollMana, Is.EqualTo(100));
            match.Troll.Position = new Vector2(5, 6);
            Assert.That(match.Cast(Role.Troll, TrollAbility.Crush, hall.Id), Is.EqualTo(TrollOrder.NoTarget));
            match.SelectAttack(Role.Troll, tower.Id);
            double xp = match.TrollExperience;
            Assert.That(match.Cast(Role.Troll, TrollAbility.Crush, tower.Id), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.TrollMana, Is.EqualTo(70));
            Assert.That(match.Cast(Role.Troll, TrollAbility.Quake), Is.EqualTo(TrollOrder.Busy));
            match.Advance(.05);
            Assert.That(tower.Hp, Is.LessThanOrEqualTo(100));
            Assert.That(mine.Hp, Is.EqualTo(150));
            Assert.That(hall.Hp, Is.EqualTo(600));
            Assert.That(match.TrollExperience, Is.GreaterThanOrEqualTo(xp + 80));
            Assert.That(match.Cast(Role.Troll, TrollAbility.Crush, tower.Id), Is.EqualTo(TrollOrder.Cooldown));

            double gold = match.Troll.Gold;
            var before = tower.Hp;
            Assert.That(match.Cast(Role.Troll, TrollAbility.Quake), Is.EqualTo(TrollOrder.Allowed));
            match.Advance(.05);
            Assert.That(tower.Hp, Is.EqualTo(before - 45));
            Assert.That(mine.Hp, Is.EqualTo(105));
            Assert.That(hall.Hp, Is.EqualTo(600));
            Assert.That(match.Troll.Gold, Is.EqualTo(gold + 9).Within(1e-8));
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(20);
            Assert.That(match.TrollMana, Is.EqualTo(100));
            Assert.That(match.CooldownUntil(TrollAbility.Quake), Is.LessThan(match.Elapsed));
        }

        [Test]
        public void FuryExpiresAndSlowsUseStrongestActiveMagnitude()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            EarnExperience(wall);
            match.Learn(Role.Troll, TrollAbility.Fury);
            Assert.That(match.Cast(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.TrollMana, Is.EqualTo(75));
            match.Advance(.05);
            Assert.That(match.TrollAttributes.speed, Is.EqualTo(5.75f).Within(1e-6));
            Assert.That(match.TrollAttributes.damage, Is.EqualTo(60).Within(1e-5));
            match.Learn(Role.Troll, TrollAbility.Fury);
            Assert.That(match.TrollAttributes.damage, Is.EqualTo(60).Within(1e-5));
            match.ApplyTrollSlow(.2f, 4);
            match.ApplyTrollSlow(.4f, 1);
            match.ApplyTrollSlow(.4f, 2);
            Assert.That(match.SlowAt(match.Elapsed), Is.EqualTo(.4f));
            var position = match.Troll.Position;
            match.Move(Role.Troll, Vector2.right);
            match.Advance(1);
            Assert.That(match.Troll.Position.x - position.x, Is.EqualTo(5.75f * .6f).Within(.0001));
            match.Move(Role.Troll, Vector2.zero);
            match.Advance(1);
            Assert.That(match.SlowAt(match.Elapsed), Is.EqualTo(.2f));
            match.Advance(2);
            Assert.That(match.SlowAt(match.Elapsed), Is.Zero);
            Assert.That(match.FuryUntil, Is.Zero);
            Assert.That(match.TrollAttributes.speed, Is.EqualTo(5));
            Assert.That(match.TrollAttributes.damage, Is.EqualTo(50));
            Assert.That(match.Cast(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Cooldown));
        }

        [Test]
        public void ManaCannotBeSpentBelowZero()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            match.SwitchRole(Role.Elf);
            EarnExperience(wall);
            for (int rank = 0; rank < 3; rank++)
            {
                match.Learn(Role.Troll, TrollAbility.Quake);
                match.Learn(Role.Troll, TrollAbility.Fury);
            }
            Assert.That(match.Cast(Role.Troll, TrollAbility.Quake), Is.EqualTo(TrollOrder.Allowed));
            match.Advance(.05);
            Assert.That(match.Cast(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Allowed));
            match.Advance(.05);
            Assert.That(match.TrollMana, Is.EqualTo(2.4).Within(1e-8));
            match.Advance(8);
            double mana = match.TrollMana;
            Assert.That(match.Cast(Role.Troll, TrollAbility.Quake), Is.EqualTo(TrollOrder.Mana));
            Assert.That(match.TrollMana, Is.EqualTo(mana));
        }

        [Test]
        public void ShopRejectsInvalidTradesAndStacksSixItemsBeforeRemovingSoldBonuses()
        {
            Assert.That(match.Purchase(Role.Elf, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.WrongRole));
            match.SwitchRole(Role.Elf);
            Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.OutOfRange));
            Near(Merchant.Shaman);
            Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.Gold));
            match.Troll.Gold = 500;
            Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "smith_iron_maul"), Is.EqualTo(TrollOrder.Invalid));
            for (int slot = 0; slot < 6; slot++)
                Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.TrollAttributes.mana, Is.EqualTo(310));
            Assert.That(match.TrollAttributes.manaRegen, Is.EqualTo(10));
            Assert.That(match.Troll.Gold, Is.EqualTo(320));
            Assert.That(match.Purchase(Role.Troll, Merchant.Shaman, "shaman_bark"), Is.EqualTo(TrollOrder.InventoryFull));
            match.Advance(30);
            Assert.That(match.TrollMana, Is.EqualTo(310));
            Assert.That(match.Sell(Role.Troll, Merchant.Artifacts, 0), Is.EqualTo(TrollOrder.OutOfRange));
            Assert.That(match.Sell(Role.Troll, Merchant.Shaman, 0), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.Troll.Gold, Is.EqualTo(335));
            Assert.That(match.TrollMana, Is.EqualTo(275));
            Assert.That(match.Inventory[0], Is.Null);
            Assert.That(match.Sell(Role.Troll, Merchant.Shaman, 0), Is.EqualTo(TrollOrder.EmptySlot));
            Near(Merchant.Artifacts);
            Assert.That(match.Purchase(Role.Troll, Merchant.Artifacts, "goblin_clock"), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.TrollAttributes.attackRate, Is.EqualTo(1.2f).Within(1e-6));
            Assert.That(match.Sell(Role.Troll, Merchant.Artifacts, 0), Is.EqualTo(TrollOrder.Allowed));
            Assert.That(match.Troll.Gold, Is.EqualTo(312.5));
        }

        [Test]
        public void DeathLosesOnlyLevelProgressAndRespawnsWithEquipmentAndHalfResources()
        {
            var wall = Build(BuildingKind.Wall, match.Map.WallCell);
            var bow = Build(BuildingKind.Archer, new Vector2Int(4, 1));
            match.SwitchRole(Role.Elf);
            EarnExperience(wall, 3);
            match.Advance(2);
            Assert.That(match.TrollLevel, Is.EqualTo(2));
            match.Learn(Role.Troll, TrollAbility.Fury);
            Near(Merchant.Shaman);
            match.Troll.Gold = 165;
            match.Purchase(Role.Troll, Merchant.Shaman, "shaman_bark");
            match.Purchase(Role.Troll, Merchant.Shaman, "shaman_totem");
            match.Cast(Role.Troll, TrollAbility.Fury);
            match.Advance(.05);
            double xp = match.TrollExperience;
            Assert.That(match.FuryUntil, Is.GreaterThan(match.Elapsed));
            for (int expected = 2; expected >= 0; expected--)
            {
                match.Troll.Position = bow.Area.center + Vector2.down * 6;
                match.Troll.Hp = 1;
                match.Advance(.05);
                Assert.That(match.Lives, Is.EqualTo(expected));
                Assert.That(match.TrollMana, Is.Zero);
                Assert.That(match.FuryUntil, Is.Zero);
                Assert.That(match.Inventory[0], Is.EqualTo("shaman_bark"));
                if (expected == 0) break;
                double lastDeath = match.Elapsed;
                Assert.That(match.Cast(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Dead));
                Assert.That(match.TrollLevel, Is.EqualTo(2));
                xp = 70 + (xp - 70) * .9;
                Assert.That(match.TrollExperience, Is.EqualTo(xp).Within(1e-8));
                Assert.That(match.Troll.Gold, Is.EqualTo(expected == 2 ? 90 : 81));
                match.Advance(14.95);
                Assert.That(match.Troll.Alive, Is.False);
                Assert.That(match.TrollMana, Is.Zero);
                match.Advance(.05);
                Assert.That(match.Elapsed, Is.EqualTo(lastDeath + 15).Within(1e-8));
                Assert.That(match.Troll.Position, Is.EqualTo(match.Map.TrollSpawn));
                Assert.That(match.Troll.Hp, Is.EqualTo(575));
                Assert.That(match.TrollMana, Is.EqualTo(67.5));
            }
            Assert.That(match.Result, Is.EqualTo(Outcome.ElfDefeatedTroll));
            match.Advance(40);
            Assert.That(match.Lives, Is.Zero);
            Assert.That(match.Troll.Hp, Is.Zero);
            Assert.That(match.Restart(Role.Troll));
            Assert.That(match.Inventory.All(id => id == null));
            Assert.That(match.TrollLevel, Is.EqualTo(1));
            Assert.That(match.ExperienceDamage, Is.Zero);
            Assert.That(match.TrollMana, Is.EqualTo(100));
        }

        private BuildingState Build(BuildingKind kind, Vector2Int cell)
        {
            Assert.That(match.Build(Role.Elf, kind, cell), Is.EqualTo(Placement.Allowed));
            return match.Buildings.Last();
        }

        private void EarnExperience(BuildingState wall, int hits = 54)
        {
            match.Troll.Position = new Vector2(1, -20);
            for (int hit = 0; hit < hits; hit++)
            {
                match.Advance(1);
                wall.Hp = wall.MaxHp;
            }
            match.Troll.Position = match.Map.TrollSpawn;
        }

        private void Near(Merchant merchant)
        {
            Assert.That(match.Map.TryMerchant(merchant, out var position));
            match.Troll.Position = position + Vector2.up;
        }
    }
}
