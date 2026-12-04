using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MatchSimulation
    {
        public const int InventorySize = 6;
        private readonly string[] inventory = new string[InventorySize];
        private readonly int[] skillRanks = new int[4];
        private readonly double[] skillCooldown = new double[3];
        private readonly List<int> quakeTargets = new List<int>();
        private readonly List<(float strength, double expires)> trollSlows = new List<(float, double)>();
        private TrollAbility? pendingCast;
        private int pendingTarget;
        private SkillRank pendingRank, furyEffect;

        public ReadOnlyCollection<string> Inventory { get; }
        public int TrollLevel { get; private set; }
        public double TrollExperience { get; private set; }
        public double ExperienceDamage { get; private set; }
        public int SkillPoints { get; private set; }
        public double TrollMana { get; private set; }
        public double FuryUntil { get; private set; }
        public int MaxTrollLevel => balance.TrollProgress.experienceThresholds.Length;
        public int CurrentExperienceFloor => balance.TrollProgress.experienceThresholds[TrollLevel - 1];
        public int NextLevelExperience => TrollLevel == MaxTrollLevel ? CurrentExperienceFloor
            : balance.TrollProgress.experienceThresholds[TrollLevel];

        public int SkillLevel(TrollAbility ability) =>
            ValidAbility(ability) ? skillRanks[(int)ability] : 0;

        public double CooldownUntil(TrollAbility ability) =>
            ValidAbility(ability) && ability != TrollAbility.ThickSkin ? skillCooldown[(int)ability] : 0;

        public TrollStats TrollAttributes => ComputeTrollAttributes(Elapsed);

        private TrollStats ComputeTrollAttributes(double time, float itemDamageFactor = 1)
        {
            var hero = balance.Hero(Role.Troll);
            var settings = balance.TrollProgress;
            var stats = new TrollStats
            {
                hp = hero.hp, hpRegen = hero.regeneration, armor = hero.armor, damage = hero.damage,
                speed = hero.speed, attackRate = 1 / hero.interval, mana = settings.mana, manaRegen = settings.manaRegen
            };
            foreach (var id in inventory)
                if (id != null && balance.TryItem(id, out var item))
                {
                    var bonus = item.bonus;
                    bonus.damage *= itemDamageFactor;
                    stats.Add(bonus);
                }
            if (settings.TrySkill(TrollAbility.ThickSkin, SkillLevel(TrollAbility.ThickSkin), out var skin))
                stats.armor += skin.armor;
            if (time < FuryUntil)
            {
                stats.speed *= 1 + furyEffect.speedPercent / 100;
                stats.damage *= 1 + furyEffect.damagePercent / 100;
            }
            return stats;
        }

        public TrollOrder CheckLearn(Role issuer, TrollAbility ability)
        {
            var verdict = TrollCommand(issuer);
            if (verdict != TrollOrder.Allowed) return verdict;
            if (!ValidAbility(ability)) return TrollOrder.Invalid;
            if (!balance.TrollProgress.TrySkill(ability, SkillLevel(ability) + 1, out _)) return TrollOrder.MaxRank;
            return SkillPoints > 0 ? TrollOrder.Allowed : TrollOrder.NoSkillPoints;
        }

        public TrollOrder Learn(Role issuer, TrollAbility ability)
        {
            var verdict = CheckLearn(issuer, ability);
            if (verdict != TrollOrder.Allowed) return verdict;
            skillRanks[(int)ability]++;
            SkillPoints--;
            return verdict;
        }

        public TrollOrder CheckCast(Role issuer, TrollAbility ability, int target = NoTarget)
        {
            var verdict = TrollCommand(issuer);
            if (verdict != TrollOrder.Allowed) return verdict;
            if (!ValidAbility(ability) || ability == TrollAbility.ThickSkin) return TrollOrder.Invalid;
            if (!balance.TrollProgress.TrySkill(ability, SkillLevel(ability), out var rank)) return TrollOrder.Unlearned;
            if (pendingCast.HasValue) return TrollOrder.Busy;
            if (Elapsed + TimeTolerance < CooldownUntil(ability)) return TrollOrder.Cooldown;
            if (TrollMana + TimeTolerance < rank.mana) return TrollOrder.Mana;
            if (ability != TrollAbility.Crush) return TrollOrder.Allowed;

            if (target == NoTarget) target = FindAttackTarget(rank.radius);
            if (target == NoTarget || !CanHit(target, float.PositiveInfinity)) return TrollOrder.NoTarget;
            return CanHit(target, rank.radius) ? TrollOrder.Allowed : TrollOrder.OutOfRange;
        }

        public TrollOrder Cast(Role issuer, TrollAbility ability, int target = NoTarget)
        {
            var verdict = CheckCast(issuer, ability, target);
            if (verdict != TrollOrder.Allowed) return verdict;
            balance.TrollProgress.TrySkill(ability, SkillLevel(ability), out var rank);
            pendingCast = ability;
            pendingRank = rank;
            pendingTarget = ability == TrollAbility.Crush && target == NoTarget ? FindAttackTarget(rank.radius) : target;
            TrollMana = Math.Max(0, TrollMana - rank.mana);
            skillCooldown[(int)ability] = Elapsed + rank.cooldown;
            return verdict;
        }

        private void ResolvePendingCast()
        {
            if (!pendingCast.HasValue) return;
            var ability = pendingCast.Value;
            pendingCast = null;
            var rank = pendingRank;
            switch (ability)
            {
                case TrollAbility.Crush:
                    if (CanHit(pendingTarget, rank.radius)) DealTrollDamage(pendingTarget, rank.damage, ability: true);
                    break;
                case TrollAbility.Quake:
                    quakeTargets.Clear();
                    foreach (var elf in elves)
                        if (CanHit(elf.Id, rank.radius)) quakeTargets.Add(elf.Id);
                    foreach (var worker in workers)
                        if (CanHit(worker.Id, rank.radius)) quakeTargets.Add(worker.Id);
                    foreach (var building in buildings)
                        if (CanHit(building.Id, rank.radius)) quakeTargets.Add(building.Id);
                    foreach (var target in quakeTargets)
                        if (CanHit(target, rank.radius)) DealTrollDamage(target, rank.damage, ability: true);
                    break;
                case TrollAbility.Fury:
                    furyEffect = rank;
                    FuryUntil = Elapsed + rank.duration;
                    break;
            }
        }

        private bool CanHit(int target, float range)
        {
            float distance = TargetDistance(target);
            return float.IsFinite(distance) && distance <= range + .001f &&
                !Protected(FindBuilding(target));
        }

        public TrollOrder CheckMerchant(Role issuer, Merchant merchant)
        {
            var verdict = TrollCommand(issuer);
            if (verdict != TrollOrder.Allowed) return verdict;
            if (!Map.TryMerchant(merchant, out var position)) return TrollOrder.Invalid;
            return Vector2.Distance(Troll.Position, position) <= balance.TrollProgress.merchantRange
                ? TrollOrder.Allowed : TrollOrder.OutOfRange;
        }

        public TrollOrder CheckPurchase(Role issuer, Merchant merchant, string id)
        {
            var verdict = CheckMerchant(issuer, merchant);
            if (verdict != TrollOrder.Allowed) return verdict;
            if (!balance.TryItem(id, out var item) || item.merchant != merchant) return TrollOrder.Invalid;
            if (Array.IndexOf(inventory, null) < 0) return TrollOrder.InventoryFull;
            return Troll.Gold >= item.price ? TrollOrder.Allowed : TrollOrder.Gold;
        }

        public TrollOrder Purchase(Role issuer, Merchant merchant, string id)
        {
            var verdict = CheckPurchase(issuer, merchant, id);
            if (verdict != TrollOrder.Allowed) return verdict;
            balance.TryItem(id, out var item);
            inventory[Array.IndexOf(inventory, null)] = item.id;
            Troll.ChangeGold(-item.price);
            return verdict;
        }

        public TrollOrder Sell(Role issuer, Merchant merchant, int slot)
        {
            var verdict = CheckMerchant(issuer, merchant);
            if (verdict != TrollOrder.Allowed) return verdict;
            if (slot < 0 || slot >= InventorySize) return TrollOrder.Invalid;
            if (!balance.TryItem(inventory[slot], out var item)) return TrollOrder.EmptySlot;
            inventory[slot] = null;
            Troll.ChangeGold(item.price * (decimal)balance.TrollProgress.resaleFraction);
            var stats = TrollAttributes;
            Troll.Hp = Math.Min(Troll.Hp, stats.hp);
            TrollMana = Math.Min(TrollMana, stats.mana);
            return verdict;
        }

        private TrollOrder TrollCommand(Role issuer)
        {
            if (Result != Outcome.Playing) return TrollOrder.MatchEnded;
            if (issuer != Role.Troll || !CanIssue(issuer)) return TrollOrder.WrongRole;
            return Troll.Alive ? TrollOrder.Allowed : TrollOrder.Dead;
        }

        private static bool ValidAbility(TrollAbility ability) =>
            ability >= TrollAbility.Crush && ability <= TrollAbility.ThickSkin;

        private void CreditExperience(ElfMember owner, double damage)
        {
            var settings = balance.TrollProgress;
            double paid = Math.Min(damage, Math.Max(0, settings.experienceDamageCap - owner.ExperienceDamage));
            owner.ExperienceDamage += paid;
            ExperienceDamage += paid;
            GainExperience(paid * settings.experiencePerHp);
        }

        private void GainExperience(double earned)
        {
            TrollExperience = Math.Min(balance.TrollProgress.experienceThresholds[MaxTrollLevel - 1], TrollExperience + earned);
            while (TrollLevel < MaxTrollLevel && TrollExperience + TimeTolerance >= NextLevelExperience)
            {
                TrollExperience = Math.Max(TrollExperience, NextLevelExperience);
                TrollLevel++;
                SkillPoints++;
            }
        }

        private void ResetTrollDevelopment()
        {
            Array.Clear(inventory, 0, inventory.Length);
            Array.Clear(skillRanks, 0, skillRanks.Length);
            Array.Clear(skillCooldown, 0, skillCooldown.Length);
            SkillPoints = 0;
            TrollLevel = 1;
            TrollExperience = 0;
            ExperienceDamage = 0;
            TrollMana = balance.TrollProgress.mana;
            ClearTrollEffects();
        }

        private void ClearTrollEffects()
        {
            pendingCast = null;
            FuryUntil = 0;
            trollSlows.Clear();
            Troll.SlowedUntil = 0;
        }

        private void UpdateTrollResources(double previous)
        {
            if (!Troll.Alive) return;
            var stats = ComputeTrollAttributes(previous);
            Troll.Hp = Math.Min(stats.hp, Troll.Hp + stats.hpRegen * Step);
            TrollMana = Math.Min(stats.mana, TrollMana + stats.manaRegen * Step);
            if (Elapsed >= FuryUntil) FuryUntil = 0;
            trollSlows.RemoveAll(effect => effect.expires <= Elapsed);
            Troll.SlowedUntil = 0;
            foreach (var effect in trollSlows)
                Troll.SlowedUntil = Math.Max(Troll.SlowedUntil, effect.expires);
        }

        internal void ApplyTrollSlow(float strength, double duration)
        {
            int existing = trollSlows.FindIndex(effect => effect.strength == strength);
            if (existing < 0) trollSlows.Add((strength, Elapsed + duration));
            else trollSlows[existing] = (strength, Math.Max(trollSlows[existing].expires, Elapsed + duration));
            Troll.SlowedUntil = Math.Max(Troll.SlowedUntil, Elapsed + duration);
        }

        internal float SlowAt(double time)
        {
            float strongest = 0;
            foreach (var effect in trollSlows)
                if (effect.expires > time) strongest = Math.Max(strongest, effect.strength);
            return strongest;
        }
    }
}
