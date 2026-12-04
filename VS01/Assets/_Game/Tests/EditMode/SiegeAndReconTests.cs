using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class SiegeAndReconTests
    {
        private MatchBalance balance;

        [SetUp]
        public void SetUp() =>
            balance = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");

        [Test]
        public void ReconKeepsObservedActiveBaseAfterVisionLossAndRetiresTheDestroyedHall()
        {
            var match = new MatchSimulation(balance, new Arena(true));
            var plots = match.Map.Plots;
            var target = plots[0];
            var hidden = plots[7];
            match.Elf.Position = target.Gate + target.ExitDirection * 3;
            Assert.That(match.Claim(match.Elf.Id, target.Id), Is.EqualTo(ClaimStatus.Allowed));
            var hall = match.Buildings.Single();
            var otherElf = match.Elves[1].Hero;
            otherElf.Position = hidden.Gate + hidden.ExitDirection * 3;
            Assert.That(match.Claim(otherElf.Id, hidden.Id), Is.EqualTo(ClaimStatus.Allowed));

            var sight = new BotSight();
            var recon = new TrollRecon();
            var excluded = new Dictionary<int, double>();
            match.Troll.Position = target.Gate;
            sight.Observe(match, Role.Troll);
            recon.Observe(sight.Buildings, match.Troll.Position, balance.World.trollSight);
            Assert.That(recon.IsKnownActive(target.Id));
            Assert.That(recon.IsKnownActive(hidden.Id), Is.False);
            match.Troll.Position = hidden.Gate + hidden.ExitDirection * 70;
            sight.Observe(match, Role.Troll);
            recon.Observe(sight.Buildings, match.Troll.Position, balance.World.trollSight);
            Assert.That(recon.Pick(plots, match.Troll.Position, hidden.Id, 300, 1, excluded, new System.Random(5), .1f),
                Is.SameAs(target), "A remembered base has priority even after several minutes away");
            excluded[target.Id] = 330;
            Assert.That(recon.Pick(plots, match.Troll.Position, target.Id, 310, 1, excluded, new System.Random(5), .1f),
                Is.Null, "A temporary routing problem should not trigger another sweep");
            excluded.Clear();

            match.Advance(35);
            match.SelectPlayer(match.ActivePlayerId, MatchSimulation.TrollId);
            match.Troll.Position = new Vector2(hall.Area.xMax + 1.5f, hall.Area.center.y);
            hall.Hp = 1;
            Assert.That(match.SelectAttack(Role.Troll, hall.Id));
            match.Advance(.05);
            sight.Observe(match, Role.Troll);
            Assert.That(sight.Buildings, Is.Empty, "No ruins at this site");
            recon.Observe(sight.Buildings, match.Troll.Position, balance.World.trollSight);
            Assert.That(recon.IsKnownActive(target.Id), Is.False);
            var next = recon.Pick(plots, match.Troll.Position, target.Id, 500, 1, excluded, new System.Random(5), .1f);
            Assert.That(next, Is.Not.Null);
            Assert.That(next.Id, Is.Not.EqualTo(target.Id));
        }

        [Test]
        public void ReconKeepsUnvisitedDestinationThroughDetoursAndCanDiscoverNewOccupancy()
        {
            var map = new Arena(true);
            var recon = new TrollRecon();
            var intended = map.Plots[3];
            var position = map.Plots[0].Gate;
            var excluded = new Dictionary<int, double>();
            Assert.That(recon.Pick(map.Plots, position, intended.Id, 20, 1, excluded, new System.Random(5), .5f),
                Is.SameAs(intended));
            recon.Inspect(intended.Id, 20);
            Assert.That(recon.Pick(map.Plots, intended.Gate, intended.Id, 25, 1, excluded, new System.Random(5), 0).Id,
                Is.Not.EqualTo(intended.Id));
        }

        [Test]
        public void TrollBotSpendsGoldAcrossSeveralItemsAndNeverBuysAThirdCopy()
        {
            var match = new MatchSimulation(balance, new Arena(true));
            match.Troll.Gold = 450;
            Assert.That(match.ConfigureBots(LocalMode.HumanElf, BotDifficulty.Normal, 2210));
            foreach (var member in match.Elves) match.Bots.SetAuthority(member.Id, false);
            match.Advance(180);
            var purchases = match.Inventory.Where(id => id != null).GroupBy(id => id).Select(g => g.Count()).ToArray();
            Assert.That(purchases.Sum(), Is.EqualTo(MatchSimulation.InventorySize));
            Assert.That(purchases.Length, Is.GreaterThanOrEqualTo(3));
            Assert.That(purchases.Max(), Is.LessThanOrEqualTo(2));
        }

        [Test]
        public void ElfBotsCoverTheWallApproachWithTheirFirstTower()
        {
            var match = new MatchSimulation(balance, new Arena(true));
            Assert.That(match.ConfigureBots(LocalMode.HumanTroll, BotDifficulty.Normal, 2210));
            match.Advance(100);
            foreach (var member in match.Elves)
            {
                var plot = match.Map.PlotById(member.BaseId);
                Assert.That(plot, Is.Not.Null);
                var archer = match.Buildings.First(b => b.OwnerId == member.Id && b.Kind == BuildingKind.Archer);
                var attacker = plot.Gate + plot.ExitDirection * 4;
                Assert.That(Vector2.Distance(attacker, archer.Area.center) - balance.Hero(Role.Troll).radius,
                    Is.LessThanOrEqualTo(archer.Definition.range), $"Plot {plot.Id}");
                Assert.That(Arena.Distance(plot.Gate - plot.ExitDirection * 3, archer.Area), Is.GreaterThan(1),
                    $"Tower does not block the central lane on plot {plot.Id}");
            }
        }

        [Test]
        public void ElfBotsUpgradeAndReinforceBeforeTrollArrives()
        {
            var match = new MatchSimulation(balance, new Arena(true));
            Assert.That(match.ConfigureBots(LocalMode.HumanTroll, BotDifficulty.Normal, 2401));
            match.Advance(165);
            foreach (var member in match.Elves)
            {
                var wall = match.Buildings.SingleOrDefault(b => b.OwnerId == member.Id && b.Kind == BuildingKind.Wall);
                var status = match.Bots.Status.Single(bot => bot.Player == member.Id);
                string context = $"Elf {member.Number}, plot {member.BaseId}, {member.Hero.Position}: {status.Action}, {status.Route}, {status.Failure}";
                Assert.That(wall, Is.Not.Null, context);
                Assert.That(wall.Level, Is.GreaterThanOrEqualTo(2), context);
                Assert.That(match.Buildings.Count(b => b.OwnerId == member.Id && b.Kind == BuildingKind.Archer),
                    Is.GreaterThanOrEqualTo(2), $"Elf {member.Number}");
            }
            match.Advance(155);
            foreach (var member in match.Elves)
            {
                var own = match.Buildings.Where(b => b.OwnerId == member.Id);
                Assert.That(own.Single(b => b.Kind == BuildingKind.Wall).Level, Is.GreaterThanOrEqualTo(3));
                Assert.That(own.Count(b => b.Kind is BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic),
                    Is.GreaterThanOrEqualTo(3));
            }
        }

        [Test]
        public void TrollKeepsPressureWithOnlyEnoughGoldForOneRemotePurchase()
        {
            var match = new MatchSimulation(balance, new Arena(true));
            var plot = match.Map.PlotById(4);
            match.Elf.Position = plot.Gate + plot.ExitDirection * 5;
            Assert.That(match.Claim(match.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            match.Advance(34);
            match.Troll.Position = plot.Gate + plot.ExitDirection * 6;
            match.Troll.Gold = 60;
            Assert.That(match.ConfigureBots(LocalMode.HumanElf, BotDifficulty.Normal, 2401));
            foreach (var member in match.Elves) match.Bots.SetAuthority(member.Id, false);
            match.Advance(2);
            var troll = match.Bots.Status.Single();
            Assert.That(troll.State, Is.EqualTo(BotState.Attack));
            Assert.That(troll.Purchases, Is.Zero);
        }

        [Test]
        public void UpgradedWallsSurviveBurstWithMixedAndExtremeDamageLoadouts()
        {
            using var output = new StringWriter();
            BalanceBatch.RunSieges(balance, "asset", output);
            var rows = output.ToString().Split('\n').Select(row => row.Trim()).Where(row => row.Length > 0)
                .Select(row => row.Split(',')).ToArray();
            Assert.That(rows, Has.Length.EqualTo(12));
            var early = rows.Single(row => row[1] == "early-crush" && row[2] == "1");
            Assert.That(double.Parse(early[4], CultureInfo.InvariantCulture), Is.GreaterThanOrEqualTo(5));
            foreach (var row in rows.Where(row => (row[1] == "mixed" || row[1] == "six-hammers") && row[2] != "1"))
            {
                double time = double.Parse(row[4], CultureInfo.InvariantCulture);
                Assert.That(time, Is.GreaterThanOrEqualTo(row[2] == "3" ? 5.5 : 10),
                    $"Wall {row[2]}, loadout {row[1]}");
            }
        }
    }
}
