using System;
using UnityEngine;

namespace Vs01
{
    public enum LocalMode { Manual, HumanTroll, HumanElf, Automatic }
    public enum BotDifficulty { Easy, Normal, Hard }

    [Serializable]
    public struct BotProfile
    {
        public float decisionSeconds, reactionSeconds, retreatHealth, resumeHealth;
        public float economy, defense, upgrades, abilities, shopping, mistakes, teamwork;
    }

    [Serializable]
    public struct BotBalance
    {
        public BotProfile[] profiles;
        public float dashSpeed, dashSeconds, dashCooldown;
        [SerializeField] private float defendedRetreatBase;
        public double DefendedRetreatBase => defendedRetreatBase > 0 ? defendedRetreatBase : .57;
        public BotProfile Profile(BotDifficulty difficulty) => profiles[(int)difficulty];
    }

    public sealed partial class MatchSimulation
    {
        public BotDirector Bots { get; private set; }
        public bool HumanCanControl => Bots == null || !Bots.IsBot(ActiveHero.Id);
        internal MatchBalance Settings => balance;

        public bool ConfigureBots(LocalMode mode, BotDifficulty difficulty, int seed)
        {
            if (!Map.FullMap || Result != Outcome.Playing || (int)mode < 0 || (int)mode > 3 ||
                (int)difficulty < 0 || (int)difficulty > 2) return false;
            StopOrders(Troll);
            foreach (var member in elves) StopOrders(member.Hero);
            if (mode == LocalMode.HumanTroll || mode == LocalMode.HumanElf)
                SelectPlayer(ActivePlayerId, mode == LocalMode.HumanTroll ? TrollId : ElfId);
            Bots = new BotDirector(this, mode, difficulty, seed);
            return true;
        }

        public bool Dash(Role issuer, Vector2 direction)
        {
            if (issuer != Role.Elf || !CanIssue(issuer) || !Elf.Alive ||
                !float.IsFinite(direction.x) || !float.IsFinite(direction.y) ||
                direction.sqrMagnitude < .01f || Elapsed < Elf.DashReady) return false;
            Elf.DashDirection = direction.normalized;
            Elf.DashUntil = Elapsed + balance.Bots.dashSeconds;
            Elf.DashReady = Elapsed + balance.Bots.dashCooldown;
            Elf.RepairOrder = NoTarget;
            return true;
        }

        // Calls the same validators as local input, with a temporary authoritative actor.
        // MatchSimulation has one writer. No cross-thread player or camera state changes occur.
        internal T AsBot<T>(int playerId, Func<T> command, T rejected = default)
        {
            if (Result != Outcome.Playing || commandPlayer != null || Bots?.IsBot(playerId) != true) return rejected;
            var hero = playerId == TrollId ? Troll : FindElf(playerId)?.Hero;
            if (hero == null || !hero.Alive) return rejected;
            commandPlayer = hero;
            try { return command(); }
            finally { commandPlayer = null; }
        }

        internal bool MoveBot(HeroState hero, Vector2 direction) =>
            Result == Outcome.Playing && Bots?.IsBot(hero.Id) == true && TrySetMovement(hero, direction);

        internal void ClearControlFor(int player)
        {
            var hero = player == TrollId ? Troll : FindElf(player)?.Hero;
            if (hero != null) StopOrders(hero);
        }

        internal bool CanRepairNow(HeroState hero, BuildingState building) =>
            CanRepair(hero, building, FindAttackTarget());
    }
}
