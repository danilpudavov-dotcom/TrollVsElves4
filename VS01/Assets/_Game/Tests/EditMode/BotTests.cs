using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class BotTests
    {
        private MatchBalance balance;

        [SetUp]
        public void SetUp() =>
            balance = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");

        private MatchSimulation NewMatch() => new MatchSimulation(balance, new Arena(true));

        [Test]
        public void ThreeNormalMatchesEndAndRecordActualActivity()
        {
            int casts = 0, purchases = 0, repairs = 0, threatened = 0, destroyed = 0;
            foreach (int seed in new[] { 1705, 1706, 1707 })
            {
                var match = NewMatch();
                Assert.That(match.ConfigureBots(LocalMode.Automatic, BotDifficulty.Normal, seed));
                match.Advance(145);
                Assert.That(match.Elves.Select(elf => elf.BaseId).Distinct().Count(), Is.EqualTo(5), Report(match));
                Assert.That(match.Elves.All(elf => elf.BaseId != 0), Report(match));
                Assert.That(match.Buildings.Count(b => b.Kind == BuildingKind.Mine), Is.GreaterThanOrEqualTo(4), Report(match));

                match.Advance(1200);
                string report = Report(match);
                Debug.Log(report);
                Assert.That(match.Result, Is.Not.EqualTo(Outcome.Playing), report);
                Assert.That(match.Elapsed, Is.LessThanOrEqualTo(1200));
                var troll = match.Bots.Status.Single(bot => bot.Player == MatchSimulation.TrollId);
                casts += troll.Casts;
                purchases += troll.Purchases;
                repairs += match.Bots.Status.Sum(bot => bot.Repairs);
                threatened += match.Bots.Status.Sum(bot => bot.ThreatResponses);
                destroyed += 5 - match.RemainingElves;
                Assert.That(match.TrollExperience, Is.GreaterThan(0), report);
                Assert.That(match.Bots.Status.Max(bot => bot.HighestBuildingLevel), Is.GreaterThan(1), report);
                foreach (var member in match.Elves)
                {
                    Assert.That(member.Hero.Gold, Is.GreaterThanOrEqualTo(0));
                    var owned = match.Buildings.Where(b => b.OwnerId == member.Id).ToArray();
                    Assert.That(owned.Count(b => b.Kind is BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic), Is.LessThanOrEqualTo(8));
                    Assert.That(owned.Count(b => b.Kind == BuildingKind.Magic), Is.LessThanOrEqualTo(2));
                    foreach (var kind in new[] { BuildingKind.Mine, BuildingKind.Wall, BuildingKind.Academy, BuildingKind.Workshop })
                        Assert.That(owned.Count(b => b.Kind == kind), Is.LessThanOrEqualTo(1));
                    Assert.That(match.Workers.Count(worker => worker.OwnerId == member.Id), Is.LessThanOrEqualTo(3));
                }
                int decisions = match.Bots.Decisions;
                double elapsed = match.Elapsed;
                match.Advance(100);
                Assert.That(match.Bots.Decisions, Is.EqualTo(decisions));
                Assert.That(match.Elapsed, Is.EqualTo(elapsed));
            }

            Assert.That(casts, Is.GreaterThan(0));
            Assert.That(purchases, Is.GreaterThan(0));
            Assert.That(repairs, Is.GreaterThan(0));
            Assert.That(threatened, Is.GreaterThan(0));
            Assert.That(destroyed, Is.GreaterThan(0));
        }

        [Test]
        public void EasyAndHardBothStartAndHardMakesDecisionsMoreOften()
        {
            var easy = NewMatch();
            var hard = NewMatch();
            easy.ConfigureBots(LocalMode.Automatic, BotDifficulty.Easy, 1705);
            hard.ConfigureBots(LocalMode.Automatic, BotDifficulty.Hard, 1705);
            easy.Advance(100);
            hard.Advance(100);
            Assert.That(easy.Elves.Count(elf => elf.BaseId != 0), Is.GreaterThanOrEqualTo(4), Report(easy));
            Assert.That(hard.Elves.Count(elf => elf.BaseId != 0), Is.GreaterThanOrEqualTo(4), Report(hard));
            Assert.That(hard.Bots.Decisions, Is.GreaterThan(easy.Bots.Decisions));
        }

        [Test]
        public void LocalModesUseExclusiveAuthorityAndHandoverClearsMovementWithoutResettingGold()
        {
            var match = NewMatch();
            var initial = match.Elf;
            Assert.That(match.Move(Role.Elf, Vector2.up));
            match.ConfigureBots(LocalMode.HumanTroll, BotDifficulty.Normal, 1705);
            Assert.That(match.ActivePlayerId, Is.EqualTo(MatchSimulation.TrollId));
            Assert.That(match.Bots.Status.Count, Is.EqualTo(5));
            Assert.That(initial.MoveOrder, Is.EqualTo(Vector2.zero));
            Assert.That(match.Move(Role.Troll, Vector2.up));
            match.ConfigureBots(LocalMode.HumanElf, BotDifficulty.Normal, 1705);
            Assert.That(match.ActivePlayerId, Is.EqualTo(initial.Id));
            Assert.That(match.Bots.Status.Count, Is.EqualTo(5));
            Assert.That(match.Troll.MoveOrder, Is.EqualTo(Vector2.zero));
            Assert.That(match.Claim(match.Elves[1].Id, 1), Is.EqualTo(ClaimStatus.WrongPlayer));
            Assert.That(match.TransferGold(match.Elves[1].Id, initial.Id, 10, 1), Is.EqualTo(TransferStatus.WrongPlayer));
            Assert.That(match.TransferGold(initial.Id, match.Elves[1].Id, 10, 1), Is.EqualTo(TransferStatus.Allowed));
            match.ConfigureBots(LocalMode.Automatic, BotDifficulty.Normal, 1705);
            Assert.That(match.Move(Role.Elf, Vector2.up), Is.False);
            Assert.That(match.Bots.Status.Count, Is.EqualTo(6));
            Assert.That(match.Bots.SetAuthority(initial.Id, false));
            Assert.That(match.HumanCanControl);
            Assert.That(match.Move(Role.Elf, Vector2.up));
            match.ConfigureBots(LocalMode.Manual, BotDifficulty.Normal, 1705);
            Assert.That(match.Bots.Status, Is.Empty);
            Assert.That(initial.Gold, Is.EqualTo(140));
            Assert.That(initial.MoveOrder, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void TrollPerceptionDoesNotRevealHiddenHallOrItsOwner()
        {
            var match = NewMatch();
            var plot = match.Map.Plots[0];
            match.Elf.Position = plot.Gate + plot.ExitDirection * 3;
            Assert.That(match.Claim(match.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            var sight = new BotSight();
            sight.Observe(match, Role.Troll);
            Assert.That(sight.Buildings, Is.Empty);
            Assert.That(sight.Enemies, Is.Empty);
            match.Troll.Position = plot.Gate;
            sight.Observe(match, Role.Troll);
            Assert.That(sight.Buildings.Single().BaseId, Is.EqualTo(plot.Id));
            Assert.That(sight.Enemies.Single().id, Is.EqualTo(match.Elf.Id));
            match.Troll.Position = match.Map.TrollSpawn;
            sight.Observe(match, Role.Troll);
            Assert.That(sight.Buildings, Is.Empty);
            Assert.That(sight.Enemies, Is.Empty);
        }

        [Test]
        public void NavigationReplansAfterVisibleWallIsRemoved()
        {
            var match = NewMatch();
            var plot = match.Map.Plots[3];
            var outside = plot.Gate + plot.ExitDirection * 5;
            match.Elf.Position = outside;
            Assert.That(match.Claim(match.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, plot.WallCell), Is.EqualTo(Placement.Allowed));
            var wall = match.Buildings.Last();
            match.Troll.Position = outside;
            var navigation = new BotNavigation(match.Map, .55f, 1);
            var path = new List<Vector2>();
            var visible = match.Buildings.ToList();
            var goal = new Rect(plot.Respawn, Vector2.zero);
            Assert.That(navigation.Plan(outside, true, visible, goal, 2, 1, path), Is.False);
            Assert.That(navigation.Plan(outside, true, visible, wall.Area, 2.005f, 1, path));
            match.Troll.Position = path.Last();
            wall.Hp = 1;
            match.SwitchRole(Role.Elf);
            Assert.That(match.SelectAttack(Role.Troll, wall.Id));
            match.Advance(.05);
            Assert.That(match.FindBuilding(wall.Id), Is.Null);
            visible.Remove(wall);
            Assert.That(navigation.Plan(match.Troll.Position, true, visible, goal, 2, 1, path));
        }

        [Test]
        public void LowHealthUnderTowerFireTriggersRetreatAndRecovery()
        {
            var match = NewMatch();
            var plot = match.Map.Plots[3];
            match.Elf.Position = plot.Gate + plot.ExitDirection * 3;
            Assert.That(match.Claim(match.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            var cell = plot.HallCell + new Vector2Int(5, 0);
            Assert.That(match.Build(Role.Elf, BuildingKind.Archer, cell), Is.EqualTo(Placement.Allowed));
            match.Advance(6);
            var tower = match.Buildings.Last();
            match.Troll.Position = tower.Area.center + Vector2.right * 6;
            match.Troll.Hp = 270;
            Assert.That(match.ConfigureBots(LocalMode.HumanElf, BotDifficulty.Normal, 1705));
            match.Advance(4);
            var bot = match.Bots.Status.Single(state => state.Player == MatchSimulation.TrollId);
            Assert.That(bot.Retreats, Is.GreaterThan(0));
            Assert.That(bot.State, Is.EqualTo(BotState.Retreat));
            Assert.That(match.Troll.Alive);
            match.Troll.Position = match.Map.TrollSpawn;
            match.Advance(170);
            Assert.That(match.Troll.Hp, Is.GreaterThan(500));
            Assert.That(bot.State, Is.Not.EqualTo(BotState.Retreat));
        }

        [Test]
        public void ElfDashConsumesCooldownAndUsesExistingCollision()
        {
            var match = NewMatch();
            var start = match.Elf.Position;
            Assert.That(match.Dash(Role.Elf, Vector2.up));
            Assert.That(match.Dash(Role.Elf, Vector2.up), Is.False);
            match.Advance(.3);
            Assert.That(Vector2.Distance(match.Elf.Position, start), Is.EqualTo(3.9).Within(.01));
            match.Advance(9);
            Assert.That(match.Dash(Role.Elf, Vector2.up));
        }

        private static string Report(MatchSimulation match)
        {
            var troll = match.Bots.Status.Single(bot => bot.Player == MatchSimulation.TrollId);
            var elves = match.Bots.Status.Where(bot => bot.Player != MatchSimulation.TrollId).ToArray();
            string occupancy = string.Join("/", match.Elves.Select(elf => elf.BaseId));
            string levels = string.Join("/", elves.Select(bot => bot.HighestBuildingLevel));
            string debug = string.Join("; ", match.Bots.Status.Select(bot => $"{bot.Player}={bot.State}/{bot.Target}/{bot.Action}/{bot.Failure}/nav:{bot.RouteFailures}"));
            return $"VS05 seed={match.Bots.Seed} mode={match.Bots.Difficulty} outcome={match.Result} seconds={match.Elapsed:0.##} " +
                $"claims={occupancy} destroyed={5 - match.RemainingElves} deaths={3 - match.Lives} xp={match.TrollExperience:0.##} " +
                $"position={match.Troll.Position} trollGold={match.Troll.Earned:0.##}/{match.Troll.Spent:0.##} " +
                $"elfGold={match.Elves.Sum(elf => elf.Hero.Earned):0.##}/{match.Elves.Sum(elf => elf.Hero.Spent):0.##} " +
                $"levels={levels} casts={troll.Casts} purchases={troll.Purchases} retreats={troll.Retreats} " +
                $"repairs={elves.Sum(bot => bot.Repairs)} threatened={elves.Sum(bot => bot.ThreatResponses)} " +
                $"navigation={match.Bots.Status.Sum(bot => bot.RouteFailures)} idle={match.Bots.Status.Sum(bot => bot.IdleEpisodes)} | {debug}";
        }
    }
}
