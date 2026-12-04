using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Vs01
{
    public enum BotState { Idle, Claim, Develop, Defend, Repair, Help, Explore, Attack, Retreat, Trade, Respawn, Eliminated }

    public sealed class BotStatus
    {
        public int Player { get; internal set; }
        public BotState State { get; internal set; }
        public string Target { get; internal set; }
        public string Action { get; internal set; }
        public string Reason { get; internal set; }
        public string Failure { get; internal set; }
        public string Route { get; internal set; }
        public int RouteFailures { get; internal set; }
        public int IdleEpisodes { get; internal set; }
        public int Casts { get; internal set; }
        public int Purchases { get; internal set; }
        public int Retreats { get; internal set; }
        public int Repairs { get; internal set; }
        public int ThreatResponses { get; internal set; }
        public int HighestBuildingLevel { get; internal set; }
    }

    public sealed class BotDirector
    {
        private readonly MatchSimulation match;
        private readonly List<BotBrain> brains = new List<BotBrain>();
        private readonly List<BotStatus> status = new List<BotStatus>();
        private BotNavigation navigation;
        public LocalMode Mode { get; }
        public BotDifficulty Difficulty { get; }
        public int Seed { get; }
        public ReadOnlyCollection<BotStatus> Status { get; }
        public int Decisions { get; private set; }

        internal BotDirector(MatchSimulation match, LocalMode mode, BotDifficulty difficulty, int seed)
        {
            this.match = match;
            Mode = mode;
            Difficulty = difficulty;
            Seed = seed;
            Status = status.AsReadOnly();
            Reset();
        }

        internal void Reset()
        {
            brains.Clear();
            status.Clear();
            Decisions = 0;
            if (Mode == LocalMode.Manual) return;
            foreach (var member in match.Elves)
                if (Mode != LocalMode.HumanElf || member.Id != MatchSimulation.ElfId)
                    SetAuthority(member.Id, true);
            if (Mode != LocalMode.HumanTroll) SetAuthority(MatchSimulation.TrollId, true);
        }

        public bool IsBot(int player) => brains.Exists(brain => brain.Status.Player == player);

        // Entry point for future local/remote controller handover, called by the authority.
        internal bool SetAuthority(int player, bool bot)
        {
            if (match.Result != Outcome.Playing || (player != MatchSimulation.TrollId && match.FindElf(player) == null))
                return false;
            var existing = brains.Find(brain => brain.Status.Player == player);
            if ((existing != null) == bot) return true;
            match.ClearControlFor(player);
            if (existing != null)
            {
                status.Remove(existing.Status);
                brains.Remove(existing);
                return true;
            }
            if (navigation == null)
                navigation = new BotNavigation(match.Map, match.Settings.Hero(Role.Elf).radius, match.Settings.Hero(Role.Troll).radius);
            var brain = new BotBrain(this, match, player, match.Settings.Bots.Profile(Difficulty),
                new System.Random(unchecked(Seed * 397 + player)), navigation);
            brains.Add(brain);
            status.Add(brain.Status);
            return true;
        }

        internal bool Reserved(int plot, int requester) =>
            brains.Exists(brain => brain.Status.Player != requester && brain.ReservedPlot == plot);

        internal void Step()
        {
            foreach (var brain in brains)
                if (brain.Step()) Decisions++;
        }
    }

    internal sealed partial class BotBrain
    {
        private readonly BotDirector director;
        private readonly MatchSimulation match;
        private readonly BotProfile profile;
        private readonly System.Random random;
        private readonly BotNavigation navigation;
        private readonly BotSight sight = new BotSight();
        private readonly List<Vector2> path = new List<Vector2>();
        private readonly Role role;
        private HeroState hero;
        private double nextDecision, nextPlan, watchdogAt, lastProgress, threatResponseAt = -1;
        private Vector2 watchdogPosition;
        private Rect targetArea;
        private float targetRange;
        private int waypoint, progressFailures;
        private bool wantsTravel, idleLogged;
        private readonly Dictionary<int, double> avoidPlots = new Dictionary<int, double>();
        private int currentPlot;

        public BotStatus Status { get; }
        public int ReservedPlot { get; private set; }

        internal BotBrain(BotDirector director, MatchSimulation match, int player, BotProfile profile,
            System.Random random, BotNavigation navigation)
        {
            this.director = director;
            this.match = match;
            this.profile = profile;
            this.random = random;
            this.navigation = navigation;
            role = player == MatchSimulation.TrollId ? Role.Troll : Role.Elf;
            Status = new BotStatus { Player = player, Route = "—", Action = "—", Target = "—" };
            nextDecision = match.Elapsed + Math.Abs(player) * .1;
        }

        internal bool Step()
        {
            double now = match.Elapsed;
            hero = role == Role.Troll ? match.Troll : match.FindElf(Status.Player).Hero;
            if (!hero.Alive)
            {
                if (Status.State != BotState.Respawn && Status.State != BotState.Eliminated)
                {
                    ReservedPlot = 0;
                    currentPlot = 0;
                    wantsTravel = false;
                    path.Clear();
                    nextDecision = now;
                    watchdogAt = 0;
                    Set(match.FindElf(hero.Id)?.Eliminated == true ? BotState.Eliminated : BotState.Respawn,
                        "—", "Ожидание", "Герой выведен из боя");
                }
                return false;
            }
            if (Status.State == BotState.Respawn)
            {
                nextDecision = now + profile.reactionSeconds;
                retreating = false;
                Set(BotState.Idle, "—", "Возобновление", "Возрождение");
            }

            bool decided = now + .00001 >= nextDecision;
            if (decided)
            {
                nextDecision = now + profile.decisionSeconds;
                sight.Observe(match, role);
                if (role == Role.Elf) ThinkElf();
                else ThinkTroll();
            }
            FollowRoute();
            return decided;
        }

        private T Command<T>(Func<T> order, T rejected) => match.AsBot(Status.Player, order, rejected);

        private void Set(BotState state, string target, string action, string reason)
        {
            if (Status.State != state || Status.Target != target || Status.Action != action)
                Status.Failure = "";
            Status.State = state;
            Status.Target = target;
            Status.Action = action;
            Status.Reason = reason;
        }

        private void Travel(Rect area, float range)
        {
            wantsTravel = true;
            if (targetArea == area && Mathf.Approximately(targetRange, range) && waypoint < path.Count)
                return;
            if (match.Elapsed + .00001 < nextPlan) return;
            targetArea = area;
            targetRange = range;
            nextPlan = match.Elapsed + Mathf.Max(.65f, profile.reactionSeconds);
            waypoint = 0;
            if (Arena.Distance(hero.Position, area) <= range)
            {
                path.Clear();
                Status.Route = "У цели";
                return;
            }
            float radius = match.Settings.Hero(role).radius;
            if (!navigation.Plan(hero.Position, role == Role.Troll, sight.Buildings, area, range, radius, path))
            {
                RouteFailure("Нет пути с учётом видимых препятствий");
                return;
            }
            Status.Route = $"Маршрут · {path.Count} точек";
        }

        private void Travel(Vector2 point, float range = 1.65f) => Travel(new Rect(point, Vector2.zero), range);

        private void Stay()
        {
            wantsTravel = false;
            path.Clear();
            Status.Route = "На месте";
        }

        private void FollowRoute()
        {
            var direction = Vector2.zero;
            if (wantsTravel)
            {
                while (waypoint < path.Count &&
                    Vector2.Distance(hero.Position, path[waypoint]) <= (waypoint + 1 == path.Count ? .002f : .38f)) waypoint++;
                if (waypoint < path.Count)
                {
                    float speed = role == Role.Troll ? match.TrollAttributes.speed * (1 - match.SlowAt(match.Elapsed))
                        : match.Settings.Hero(role).speed;
                    var offset = path[waypoint] - hero.Position;
                    direction = Vector2.ClampMagnitude(offset * (MatchSimulation.TicksPerSecond / speed), 1);
                }
            }
            if (direction != hero.MoveOrder)
                match.MoveBot(hero, direction);

            double now = match.Elapsed;
            if (now < watchdogAt) return;
            watchdogAt = now + 2.5;
            if (Vector2.Distance(hero.Position, watchdogPosition) > .8f || hero.RepairOrder != 0 ||
                Status.State == BotState.Develop || Status.State == BotState.Attack && !wantsTravel ||
                Status.State == BotState.Retreat && !wantsTravel)
            {
                lastProgress = now;
                idleLogged = false;
                if (direction != Vector2.zero) progressFailures = 0;
            }
            else if (direction != Vector2.zero) RouteFailure("Перемещение остановилось");
            if (!idleLogged && now - lastProgress >= 22)
            {
                Status.IdleEpisodes++;
                idleLogged = true;
            }
            watchdogPosition = hero.Position;
        }

        private void RouteFailure(string reason)
        {
            path.Clear();
            Status.RouteFailures++;
            Status.Failure = reason;
            Status.Route = "Перестроение";
            if (++progressFailures < 3) return;
            if (currentPlot > 0) avoidPlots[currentPlot] = match.Elapsed + 14;
            if (Status.State == BotState.Trade) { shoppingItem = null; nextShopping = match.Elapsed + 20; }
            progressFailures = 0;
            currentPlot = ReservedPlot = 0;
        }

        private bool Avoided(int id) => avoidPlots.TryGetValue(id, out double until) && until > match.Elapsed;
    }
}
