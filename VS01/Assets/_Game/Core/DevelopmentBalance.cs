using System;

namespace Vs01
{
    public enum ResearchKind { TowerDamage, WallHealth, BuildingArmor, RepairSpeed }

    [Serializable]
    public struct BuildingUpgrade
    {
        public BuildingKind kind;
        public int level, price;
        public float seconds;
        public int hp, armor;
        public float height, damage;
    }

    [Serializable]
    public struct ResearchDefinition
    {
        public int price, bonus;
        public float seconds;
    }

    [Serializable]
    public struct WorkerDefinition
    {
        public int price, hp, armor, limit, perTarget;
        public float seconds, speed, repairRate, repairRange, height, radius;
    }

    public enum DevelopmentStatus
    {
        Allowed, MatchEnded, WrongRole, Dead, InvalidTarget, NotReady, Busy, MaxLevel,
        InsufficientGold, Capacity, AlreadyResearched, InvalidResearch, NotDamaged
    }
}
