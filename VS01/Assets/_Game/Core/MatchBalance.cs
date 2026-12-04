using System;
using UnityEngine;

namespace Vs01
{
    public enum BuildingKind { Hall, Wall, Mine, Archer, Ice, Magic, Academy, Workshop }

    [Serializable]
    public struct BuildingDefinition
    {
        public BuildingKind kind;
        public int price, hp, armor;
        public float constructionSeconds;
        public Vector2Int footprint;
        public float height;
        public float damage, interval, range;
        public bool magic;
        public int firstDestructionGold;
    }

    [Serializable]
    public struct HeroDefinition
    {
        public int hp, armor;
        public float speed, damage, interval, range, regeneration;
        public float height, radius;
    }

    public sealed class MatchBalance : ScriptableObject
    {
        [SerializeField] private int matchSeconds, elfGold, trollGold, paidDamageCap, trollLives;
        [SerializeField] private int hallProtection, hallRepairDelay, towerLimit, magicLimit;
        [SerializeField] private float goldPerDamage, trollRespawn, elfRespawn;
        [SerializeField] private float respawnHealthFraction, deathGoldFraction, repairRate, repairRange;
        [SerializeField] private float cellSize, iceSlow, iceDuration;
        [SerializeField] private HeroDefinition elf, troll;
        [SerializeField] private BuildingDefinition[] buildings;
        [SerializeField] private BuildingUpgrade[] upgrades;
        [SerializeField] private ResearchDefinition[] research;
        [SerializeField] private int[] mineGoldPerMinute;
        [SerializeField] private WorkerDefinition worker;
        [SerializeField] private TrollBalance trollProgress;
        [SerializeField] private ShopItem[] shopItems;
        [SerializeField] private WorldBalance world;
        [SerializeField] private BotBalance bots;

        public int MatchSeconds => matchSeconds;
        public int StartingElfGold => elfGold;
        public int StartingTrollGold => trollGold;
        public int PaidDamageCap => paidDamageCap;
        public int TrollLives => trollLives;
        public int HallProtection => hallProtection;
        public int HallRepairDelay => hallRepairDelay;
        public int TowerLimit => towerLimit;
        public int MagicLimit => magicLimit;
        public double MineGoldPerSecond => MineGoldPerMinute(1) / 60d;
        public double GoldPerDamage => (double)(decimal)goldPerDamage;
        public float TrollRespawn => trollRespawn;
        public float ElfRespawn => elfRespawn;
        public double RespawnHealthFraction => respawnHealthFraction;
        public double DeathGoldFraction => (double)(decimal)deathGoldFraction;
        public float RepairRate => repairRate;
        public float RepairRange => repairRange;
        public float CellSize => cellSize;
        public float IceSlow => iceSlow;
        public float IceDuration => iceDuration;
        public HeroDefinition Hero(Role role) => role == Role.Elf ? elf : troll;
        public BuildingDefinition Building(BuildingKind kind) => buildings[(int)kind];
        public int MineGoldPerMinute(int level) => mineGoldPerMinute[level - 1];
        public WorkerDefinition Worker => worker;
        public TrollBalance TrollProgress => trollProgress;
        public WorldBalance World => world;
        public BotBalance Bots => bots;
        public int ShopItemCount => shopItems.Length;
        public ShopItem ItemAt(int index) => shopItems[index];

        public bool TryItem(string id, out ShopItem result)
        {
            foreach (var item in shopItems)
                if (item.id == id)
                {
                    result = item;
                    return true;
                }
            result = default;
            return false;
        }
        public ResearchDefinition Research(ResearchKind kind) => research[(int)kind];

        public int MaxLevel(BuildingKind kind)
        {
            int level = 1;
            while (TryUpgrade(kind, level + 1, out _)) level++;
            return level;
        }

        public bool TryUpgrade(BuildingKind kind, int level, out BuildingUpgrade upgrade)
        {
            foreach (var entry in upgrades)
                if (entry.kind == kind && entry.level == level)
                {
                    upgrade = entry;
                    return true;
                }
            upgrade = default;
            return false;
        }
    }
}
