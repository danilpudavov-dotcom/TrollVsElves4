using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public sealed class WorldTests
    {
        private MatchBalance balance;
        private MatchSimulation match;
        private Arena map;

        [SetUp]
        public void SetUp()
        {
            balance = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");
            map = new Arena(true);
            match = new MatchSimulation(balance, map);
        }

        [Test]
        public void TenUniqueAsymmetricPlotsFitTheFullSetAndCanBeReachedFromCamp()
        {
            Assert.That(map.Bounds.size, Is.EqualTo(new Vector2(300, 240)));
            Assert.That(map.Plots.Select(plot => plot.Id).Distinct().Count(), Is.EqualTo(10));
            Assert.That(map.Plots.GroupBy(plot => plot.Group).Select(group => group.Count()), Is.EqualTo(new[] { 3, 2, 3, 2 }));
            Assert.That(map.Plots.Select(plot => plot.Side).Distinct().Count(), Is.EqualTo(4));
            Assert.That(balance.CellSize, Is.EqualTo(2));
            Assert.That(map.Bridges.Count, Is.EqualTo(3));
            Assert.That(map.Water.Any(water => !map.PermanentSpace(water.center, 1)));
            Assert.That(map.Bridges.All(bridge => map.PermanentSpace(bridge.center, 1)));

            var reachable = Flood(map.Bounds, Vector2Int.RoundToInt(map.TrollSpawn), null);
            foreach (var plot in map.Plots)
            {
                Assert.That(plot.Area, Is.InRange(1100, 1300), $"Area of plot {plot.Id}");
                Assert.That(map.SurfaceHeight(plot.Bounds.center), Is.EqualTo(3));
                Assert.That(map.SurfaceHeight(plot.Gate + plot.ExitDirection * 4), Is.EqualTo(1.5).Within(.00001));
                var gate = Vector2Int.RoundToInt(plot.Gate - plot.ExitDirection * 2);
                Assert.That(reachable.Contains(gate), $"Approach to plot {plot.Id}");
                var wall = map.Footprint(plot.WallCell, plot.WallRotated ? new Vector2Int(1, 3) : new Vector2Int(3, 1), 2);
                Assert.That(wall.size, Is.EqualTo(plot.WallRotated ? new Vector2(2, 6) : new Vector2(6, 2)));
                Assert.That(wall.center, Is.EqualTo(plot.Gate + plot.ExitDirection));
                var zone = new Rect(plot.Bounds.position - Vector2.one * 6, plot.Bounds.size + Vector2.one * 12);
                var outside = Vector2Int.RoundToInt(plot.Gate + plot.ExitDirection * 4);
                Assert.That(Flood(zone, outside, wall).Any(position => plot.Bounds.Contains(position)), Is.False,
                    $"Bypass around wall at plot {plot.Id}");

                var local = new MatchSimulation(balance, map);
                local.Elf.Position = plot.Gate + plot.ExitDirection * 3;
                local.Elf.Gold = 2000;
                Assert.That(local.Claim(local.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
                Assert.That(local.Build(Role.Elf, BuildingKind.Wall, plot.WallCell), Is.EqualTo(Placement.Allowed));
                foreach (var kind in new[] { BuildingKind.Mine, BuildingKind.Academy, BuildingKind.Workshop,
                    BuildingKind.Magic, BuildingKind.Magic, BuildingKind.Archer, BuildingKind.Archer,
                    BuildingKind.Archer, BuildingKind.Ice, BuildingKind.Ice, BuildingKind.Ice })
                {
                    bool placed = false;
                    for (int z = (int)plot.Bounds.yMin / 2; z < plot.Bounds.yMax / 2 && !placed; z++)
                    for (int x = (int)plot.Bounds.xMin / 2; x < plot.Bounds.xMax / 2 && !placed; x++)
                        placed = local.Build(Role.Elf, kind, new Vector2Int(x, z)) == Placement.Allowed;
                    Assert.That(placed, $"Plot {plot.Id}, {kind}");
                }
                Assert.That(local.Buildings.Count, Is.EqualTo(13));
            }
        }

        [TestCase(Role.Elf)]
        [TestCase(Role.Troll)]
        public void BothBanksCanBeReachedThroughEveryBridge(Role role)
        {
            if (role == Role.Troll)
                Assert.That(match.SwitchRole(Role.Elf), Is.True);
            var hero = role == Role.Elf ? match.Elf : match.Troll;
            foreach (Rect bridge in map.Bridges)
            {
                foreach (float direction in new[] { 1f, -1f })
                {
                    float start = direction > 0 ? bridge.xMin - 1 : bridge.xMax + 1;
                    float finish = direction > 0 ? bridge.xMax + .5f : bridge.xMin - .5f;
                    hero.Position = new Vector2(start, bridge.center.y);
                    Assert.That(match.Move(role, Vector2.right * direction), Is.True);
                    for (int step = 0; step < 60 && direction * (hero.Position.x - finish) < 0; step++)
                        match.Advance(.1);
                    Assert.That(direction * (hero.Position.x - finish), Is.GreaterThanOrEqualTo(0),
                        $"{role} crossing at Z={bridge.center.y}, direction={direction}");
                }
            }
        }

        [Test]
        public void FiveIndependentOwnersCanClaimOnceAndSerializeContestedClaims()
        {
            Assert.That(match.Elves.Count, Is.EqualTo(5));
            Assert.That(match.Buildings, Is.Empty);
            Assert.That(match.Elves.All(elf => map.ElfSafeZone.Contains(elf.Hero.Position)));
            Assert.That(match.Build(Role.Elf, BuildingKind.Mine, Vector2Int.zero), Is.EqualTo(Placement.NoBase));
            Assert.That(match.Claim(match.Elf.Id, 1), Is.EqualTo(ClaimStatus.TooFar));
            var a = match.Elves[0];
            var b = match.Elves[1];
            a.Hero.Position = b.Hero.Position = map.Plots[0].Gate;
            Assert.That(match.CheckClaim(a.Id, 1), Is.EqualTo(ClaimStatus.Allowed));
            Assert.That(match.CheckClaim(b.Id, 1), Is.EqualTo(ClaimStatus.Allowed));
            Assert.That(match.Claim(a.Id, 1), Is.EqualTo(ClaimStatus.Allowed));
            Assert.That(match.Claim(b.Id, 1), Is.EqualTo(ClaimStatus.Taken));
            Assert.That(match.Claim(a.Id, 2), Is.EqualTo(ClaimStatus.AlreadyHasBase));
            for (int i = 1; i < match.Elves.Count; i++) Claim(match.Elves[i], i + 1);
            Assert.That(match.Buildings.Select(building => building.OwnerId).Distinct().Count(), Is.EqualTo(5));

            var old = match.ActivePlayerId;
            for (int i = 1; i < 6; i++)
            {
                Assert.That(match.SelectNextPlayer(match.ActivePlayerId));
                Assert.That(match.ActivePlayerId, Is.EqualTo(i == 5 ? MatchSimulation.TrollId : match.Elves[i].Id));
            }
            Assert.That(match.SelectNextPlayer(match.ActivePlayerId));
            Assert.That(match.ActivePlayerId, Is.EqualTo(old));
        }

        [Test]
        public void BasesKeepIndependentEconomyResearchAndWorkersAndPermitOnlyAlliedManualRepair()
        {
            var a = match.Elves[0];
            var b = match.Elves[1];
            Claim(a, 1);
            Claim(b, 4);
            var first = map.Plots[0];
            var second = map.Plots[3];
            a.Hero.Gold = b.Hero.Gold = 1000;
            var mine = BuildAt(BuildingKind.Mine, first);
            var academy = BuildAt(BuildingKind.Academy, first);
            var workshop = BuildAt(BuildingKind.Workshop, first);
            Assert.That(match.Build(Role.Elf, BuildingKind.Archer, second.HallCell), Is.EqualTo(Placement.OutsideBase));
            match.SelectPlayer(a.Id, b.Id);
            var otherWorkshop = BuildAt(BuildingKind.Workshop, second);
            Assert.That(match.CheckUpgrade(Role.Elf, mine.Id), Is.EqualTo(DevelopmentStatus.InvalidTarget));
            match.Advance(10);
            Assert.That(match.StartResearch(Role.Elf, academy.Id, ResearchKind.BuildingArmor), Is.EqualTo(DevelopmentStatus.InvalidTarget));
            Assert.That(match.TrainWorker(Role.Elf, otherWorkshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.SelectPlayer(b.Id, a.Id);
            Assert.That(match.StartResearch(Role.Elf, academy.Id, ResearchKind.BuildingArmor), Is.EqualTo(DevelopmentStatus.Allowed));
            Assert.That(match.TrainWorker(Role.Elf, workshop.Id), Is.EqualTo(DevelopmentStatus.Allowed));
            match.Advance(10);
            Assert.That(mine.Armor, Is.EqualTo(8));
            Assert.That(otherWorkshop.Armor, Is.Zero);
            Assert.That(match.Workers.Select(worker => worker.OwnerId), Is.EquivalentTo(new[] { a.Id, b.Id }));
            Assert.That(a.Hero.Gold, Is.GreaterThan(810));
            Assert.That(b.Hero.Gold, Is.EqualTo(935));

            a.Hero.Position = new Vector2(otherWorkshop.Area.xMin - 1.5f, otherWorkshop.Area.center.y);
            otherWorkshop.Hp = 100;
            Assert.That(match.Repair(Role.Elf, otherWorkshop.Id));
            match.Advance(.4);
            Assert.That(otherWorkshop.Hp, Is.GreaterThanOrEqualTo(106));
        }

        [Test]
        public void GoldTransferIsAtomicAndDuplicateSequencesRemainRejectedAfterCooldown()
        {
            int a = match.Elves[0].Id, b = match.Elves[1].Id;
            Assert.That(match.TransferGold(a, b, 25, 1), Is.EqualTo(TransferStatus.Allowed));
            Assert.That(match.Elves[0].Hero.Gold, Is.EqualTo(125));
            Assert.That(match.Elves[1].Hero.Gold, Is.EqualTo(175));
            Assert.That(match.TransferGold(a, b, 25, 1), Is.EqualTo(TransferStatus.Duplicate));
            Assert.That(match.TransferGold(a, b, 25, 2), Is.EqualTo(TransferStatus.Cooldown));
            Assert.That(match.TransferGold(b, a, 15, 1), Is.EqualTo(TransferStatus.Allowed));
            match.Advance(30);
            Assert.That(match.TransferGold(a, b, 200, 3), Is.EqualTo(TransferStatus.InsufficientFunds));
            Assert.That(match.TransferGold(a, b, -5, 3), Is.EqualTo(TransferStatus.InvalidAmount));
            Assert.That(match.TransferGold(a, b, 5, 1), Is.EqualTo(TransferStatus.Duplicate));
            Assert.That(match.TransferGold(a, b, 25, 3), Is.EqualTo(TransferStatus.Allowed));
            Assert.That(match.Elves[0].Hero.Gold + match.Elves[1].Hero.Gold, Is.EqualTo(300));
        }

        [Test]
        public void SharedVisibilityLosesTrollImmediatelyAndHidesUnknownOwnership()
        {
            var owner = match.Elves[1];
            Claim(owner, 1);
            var plot = map.Plots[0];
            Assert.That(match.IsOccupancyVisible(Role.Troll, plot), Is.False);
            owner.Hero.Position = match.Troll.Position + Vector2.right * 5;
            Assert.That(match.IsHeroVisible(Role.Elf, match.Troll));
            owner.Hero.Position = new Vector2(-85, -20);
            Assert.That(match.IsHeroVisible(Role.Elf, match.Troll), Is.False);
            match.Troll.Position = owner.Hall.Area.center + Vector2.right * 13;
            Assert.That(match.IsHeroVisible(Role.Elf, match.Troll), "Shared building visibility");
            Assert.That(match.IsOccupancyVisible(Role.Troll, plot));
            match.Troll.Position = map.TrollSpawn;
            Assert.That(match.IsOccupancyVisible(Role.Troll, plot), Is.False);
            Assert.That(match.IsHeroVisible(Role.Elf, match.Troll), Is.False);
            match.SelectPlayer(match.ActivePlayerId, MatchSimulation.TrollId);
            Assert.That(match.SelectAttack(Role.Troll, owner.Hall.Id), Is.False, "Cannot select a hidden enemy ID");
        }

        [Test]
        public void ActiveWallBlocksMovementThenFreesItAndCannotBeRebuiltUnderTroll()
        {
            var plot = map.Plots[0];
            Claim(match.ActiveElf, plot.Id);
            match.Elf.Position = plot.Respawn;
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, plot.WallCell), Is.EqualTo(Placement.Allowed));
            var wall = match.Buildings.Last();
            match.Troll.Position = plot.Gate + plot.ExitDirection * 7;
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, -plot.ExitDirection);
            match.Advance(1.4);
            Assert.That(Arena.Distance(match.Troll.Position, wall.Area), Is.EqualTo(1).Within(.3));
            Assert.That(Arena.Contains(plot.Bounds, new Rect(match.Troll.Position, Vector2.zero)), Is.False);
            wall.Hp = 1;
            match.Move(Role.Troll, Vector2.zero);
            match.Advance(1);
            Assert.That(match.FindBuilding(wall.Id), Is.Null);
            match.Move(Role.Troll, -plot.ExitDirection);
            match.Advance(.4);
            Assert.That(Arena.Distance(match.Troll.Position, wall.Area), Is.LessThan(1));
            match.SwitchRole(Role.Troll);
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, plot.WallCell), Is.EqualTo(Placement.HeroInWay));
            match.SwitchRole(Role.Elf);
            match.Move(Role.Troll, -plot.ExitDirection);
            match.Advance(.9);
            Assert.That(plot.Bounds.Contains(match.Troll.Position));
            match.SwitchRole(Role.Troll);
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, plot.WallCell), Is.EqualTo(Placement.Allowed));
        }

        [Test]
        public void HallProtectionStartsAtClaimAndEliminationLeavesRuinsAndSpectatesOnlyLiveAllies()
        {
            var member = match.ActiveElf;
            match.Advance(12);
            Claim(member, 1);
            var mine = BuildAt(BuildingKind.Mine, map.Plots[0]);
            member.Hero.Position = map.Plots[0].Respawn;
            var hall = member.Hall;
            match.Troll.Position = hall.Area.center + Vector2.left * 6;
            match.Advance(29.95);
            Assert.That(hall.Hp, Is.EqualTo(600));
            hall.Hp = 1;
            match.Advance(.05);
            Assert.That(member.Eliminated);
            Assert.That(member.Hero.Gold, Is.Zero);
            Assert.That(mine.Ruin);
            Assert.That(match.RemainingElves, Is.EqualTo(4));
            Assert.That(match.Result, Is.EqualTo(Outcome.Playing));
            Assert.That(match.ViewHero, Is.SameAs(match.Elves[1].Hero));
            Assert.That(match.Claim(member.Id, 2), Is.EqualTo(ClaimStatus.Dead));
            match.Advance(30);
            Assert.That(member.Hero.Alive, Is.False);
            Assert.That(member.Hero.Gold, Is.Zero);
        }

        [Test]
        public void ElfRespawnsAtOwnedBaseOrSafeStartWithoutStoppingTheBase()
        {
            var owner = match.ActiveElf;
            Claim(owner, 1);
            var mine = BuildAt(BuildingKind.Mine, map.Plots[0]);
            match.Advance(5);
            owner.Hero.Hp = 1;
            match.Troll.Position = owner.Hero.Position + Vector2.down * 1.65f;
            match.Advance(.05);
            Assert.That(owner.Hero.Alive, Is.False);
            double gold = owner.Hero.Gold;
            var homeless = match.Elves[1];
            homeless.Hero.Position = new Vector2(-55, -65);
            homeless.Hero.Hp = 1;
            match.Troll.Position = homeless.Hero.Position + Vector2.right * 1.65f;
            match.Advance(1);
            Assert.That(homeless.Hero.Alive, Is.False);
            match.Troll.Position = map.TrollSpawn;
            match.Advance(14);
            Assert.That(owner.Hero.Position, Is.EqualTo(map.Plots[0].Respawn));
            Assert.That(owner.Hero.Hp, Is.EqualTo(200));
            Assert.That(owner.Hero.Gold, Is.GreaterThan(gold));
            Assert.That(mine.Ruin, Is.False);
            match.Advance(1);
            Assert.That(homeless.Hero.Alive);
            Assert.That(map.ElfSafeZone.Contains(homeless.Hero.Position));
        }

        [TestCase(true, Outcome.ElfSurvived)]
        [TestCase(false, Outcome.TrollAtTimeout)]
        public void TimeLimitUsesAnActualSurvivingBase(bool claim, Outcome outcome)
        {
            if (claim) Claim(match.ActiveElf, 1);
            match.Advance(1199);
            Assert.That(match.Result, Is.EqualTo(Outcome.Playing));
            match.Advance(1);
            Assert.That(match.Result, Is.EqualTo(outcome));
            match.Advance(30);
            Assert.That(match.Elapsed, Is.EqualTo(1200));
        }

        [Test]
        public void DestructionOfAllFiveHallsIsRequiredForAnEarlyTrollVictory()
        {
            for (int i = 0; i < 5; i++)
            {
                Claim(match.Elves[i], i + 1);
                match.Elves[i].Hero.Position = map.ElfSafeZone.center;
            }
            match.Advance(30);
            for (int i = 0; i < 5; i++)
            {
                var hall = match.Elves[i].Hall;
                hall.Hp = 1;
                match.Troll.Position = hall.Area.center + Vector2.right * 6;
                match.Advance(1.05);
                Assert.That(match.RemainingElves, Is.EqualTo(4 - i));
                Assert.That(match.Result, Is.EqualTo(i == 4 ? Outcome.TrollDestroyedHall : Outcome.Playing));
            }
        }

        private void Claim(ElfMember elf, int id)
        {
            var plot = map.PlotById(id);
            elf.Hero.Position = plot.Gate + plot.ExitDirection * 3;
            Assert.That(match.Claim(elf.Id, id), Is.EqualTo(ClaimStatus.Allowed));
        }

        private BuildingState BuildAt(BuildingKind kind, BasePlot plot)
        {
            for (int z = (int)plot.Bounds.yMin / 2; z < plot.Bounds.yMax / 2; z++)
            for (int x = (int)plot.Bounds.xMin / 2; x < plot.Bounds.xMax / 2; x++)
                if (match.Build(Role.Elf, kind, new Vector2Int(x, z)) == Placement.Allowed)
                    return match.Buildings.Last();
            Assert.Fail($"No valid placement for {kind} on plot {plot.Id}");
            return null;
        }

        private HashSet<Vector2Int> Flood(Rect area, Vector2Int start, Rect? wall)
        {
            var queue = new Queue<Vector2Int>();
            var reached = new HashSet<Vector2Int> { start };
            var directions = new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            bool Pass(Vector2 point) => area.Contains(point) && map.PermanentSpace(point, 1) &&
                (!wall.HasValue || Arena.Distance(point, wall.Value) >= 1);
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var direction in directions)
                {
                    var next = current + direction;
                    if (reached.Contains(next) || !Pass(next) || !Pass(((Vector2)current + (Vector2)next) / 2)) continue;
                    reached.Add(next);
                    queue.Enqueue(next);
                }
            }
            return reached;
        }
    }
}
