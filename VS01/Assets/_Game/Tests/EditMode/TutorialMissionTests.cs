using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class TutorialMissionTests
    {
        private static MatchBalance Balance() => AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");

        [Test]
        public void TrollTutorialUsesDamageProgressShopAndSiege()
        {
            var match = new MatchSimulation(Balance(), new Arena());
            var lesson = new TutorialMission(match, Role.Troll);
            match.Advance(5);
            lesson.Update();
            Assert.That(lesson.Step, Is.Zero);
            Walk(match, Role.Troll, Vector2.up, .35);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(1));
            var mine = match.Buildings.Single(b => b.Kind == BuildingKind.Mine);
            Assert.That(match.SelectAttack(Role.Troll, mine.Id), Is.True);
            StandBy(match.Troll, mine);
            match.Advance(1.05);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(2));
            Assert.That(match.Troll.Earned, Is.Positive);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(2));
            match.Advance(1.05);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(3));
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(3));
            match.Advance(1.05);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(4));
            Assert.That(match.Learn(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Allowed));
            lesson.Update();
            Assert.That(match.Cast(Role.Troll, TrollAbility.Fury), Is.EqualTo(TrollOrder.Allowed));
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(6));
            match.Map.TryMerchant(Merchant.Smith, out var merchant);
            match.Troll.Position = merchant + Vector2.right * 2;
            var balance = Balance();
            var item = Enumerable.Range(0, balance.ShopItemCount).Select(balance.ItemAt)
                .First(stock => stock.merchant == Merchant.Smith);
            Assert.That(match.Purchase(Role.Troll, Merchant.Smith, item.id), Is.EqualTo(TrollOrder.Allowed));
            lesson.Update();
            var wall = match.Buildings.Single(b => b.Kind == BuildingKind.Wall);
            StandBy(match.Troll, wall);
            Assert.That(match.SelectAttack(Role.Troll, wall.Id), Is.True);
            match.Advance(8);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(8));
            var hall = match.Buildings.Single(b => b.Kind == BuildingKind.Hall);
            StandBy(match.Troll, hall);
            Assert.That(match.SelectAttack(Role.Troll, hall.Id), Is.True);
            match.Advance(6);
            lesson.Update();
            Assert.That(lesson.Complete);
        }

        [Test]
        public void ElfTutorialUsesTheNormalConstructionUpgradeRepairAndDefenseCommands()
        {
            var match = new MatchSimulation(Balance(), new Arena(true));
            var lesson = new TutorialMission(match, Role.Elf);
            Walk(match, Role.Elf, Vector2.right, .35);
            lesson.Update();
            var plot = match.NearbyPlot(match.Elf.Position);
            Assert.That(match.Claim(match.ActivePlayerId, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            lesson.Update();
            Build(match, plot, BuildingKind.Mine);
            lesson.Update();
            Assert.That(match.CheckPlacement(Role.Elf, BuildingKind.Wall, match.WallCell), Is.EqualTo(Placement.TutorialEnterBase));
            match.Elf.Position = plot.Respawn;
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, match.WallCell), Is.EqualTo(Placement.Allowed));
            match.Advance(12);
            lesson.Update();
            Build(match, plot, BuildingKind.Archer);
            lesson.Update();
            var wall = match.Buildings.Single(b => b.Kind == BuildingKind.Wall);
            Assert.That(match.Upgrade(Role.Elf, wall.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.Advance(30);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(6));
            match.Advance(.1);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(6));
            match.Elf.Position = wall.Area.center - plot.ExitDirection * 2;
            Assert.That(match.Repair(Role.Elf, wall.Id), Is.True);
            match.Advance(.25);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(7));
            var workshop = Build(match, plot, BuildingKind.Workshop);
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.Advance(20);
            lesson.Update();
            Assert.That(lesson.Step, Is.EqualTo(8));
            match.Advance(10);
            lesson.Update();
            Assert.That(lesson.Complete);
            Assert.That(match.Lives, Is.EqualTo(Balance().TrollLives - 1));
        }

        private static void Walk(MatchSimulation match, Role role, Vector2 direction, double seconds)
        {
            Assert.That(match.Move(role, direction), Is.True);
            match.Advance(seconds);
            match.Move(role, Vector2.zero);
        }

        private static void StandBy(HeroState hero, BuildingState building) =>
            hero.Position = new Vector2(building.Area.center.x, building.Area.yMin - 1.15f);

        private static BuildingState Build(MatchSimulation match, BasePlot plot, BuildingKind kind)
        {
            var center = Vector2Int.RoundToInt(plot.Respawn / 2);
            for (int x = -8; x <= 8; x++)
            for (int y = -8; y <= 8; y++)
            {
                var cell = center + new Vector2Int(x, y);
                if (match.CheckPlacement(Role.Elf, kind, cell) != Placement.Allowed) continue;
                Assert.That(match.Build(Role.Elf, kind, cell), Is.EqualTo(Placement.Allowed));
                match.Advance(18);
                return match.Buildings.Single(b => b.Kind == kind);
            }
            Assert.Fail("No legal training foundation for " + kind);
            return null;
        }
    }
}
