using System;

namespace Vs01
{
    public enum TrollAbility { Crush, Quake, Fury, ThickSkin }
    public enum Merchant { Smith, Shaman, Artifacts }
    public enum TrollOrder
    {
        Allowed, MatchEnded, WrongRole, Dead, Invalid, Unlearned, MaxRank, NoSkillPoints,
        Cooldown, Mana, NoTarget, OutOfRange, Busy, Gold, InventoryFull, EmptySlot
    }

    [Serializable]
    public struct TrollStats
    {
        public float hp, hpRegen, damage, speed, attackRate, mana, manaRegen;
        public int armor;

        internal void Add(TrollStats bonus)
        {
            hp += bonus.hp;
            hpRegen += bonus.hpRegen;
            damage += bonus.damage;
            speed += bonus.speed;
            attackRate += bonus.attackRate;
            mana += bonus.mana;
            manaRegen += bonus.manaRegen;
            armor += bonus.armor;
        }
    }

    [Serializable]
    public struct SkillRank
    {
        public TrollAbility ability;
        public int rank;
        public float mana, cooldown, damage, radius, duration, damagePercent, speedPercent;
        public int armor;
    }

    [Serializable]
    public struct ShopItem
    {
        public string id, title, description;
        public Merchant merchant;
        public int price;
        public TrollStats bonus;
    }

    [Serializable]
    public struct TrollBalance
    {
        public int[] experienceThresholds;
        public double experiencePerHp, experienceDamageCap;
        public float mana, manaRegen, merchantRange, wallAbilityDamageFactor, wallItemDamageFactor;
        public double experienceLoss, resaleFraction;
        public SkillRank[] skills;

        public bool TrySkill(TrollAbility ability, int rank, out SkillRank result)
        {
            foreach (var skill in skills)
                if (skill.ability == ability && skill.rank == rank)
                {
                    result = skill;
                    return true;
                }
            result = default;
            return false;
        }
    }
}
