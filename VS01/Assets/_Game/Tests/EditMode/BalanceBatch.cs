using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    // Run in a batch editor via -executeMethod Vs01.BalanceBatch.Run.
    public static class BalanceBatch
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string output = Value(args, "-balanceOutput", "Logs/Balance.csv");
            int first = int.Parse(Value(args, "-balanceFirstSeed", "1800"));
            int count = int.Parse(Value(args, "-balanceCount", "24"));
            var difficulty = Enum.Parse<BotDifficulty>(Value(args, "-balanceDifficulty", "Normal"), true);
            var variants = Value(args, "-balanceVariants", "current").Split(',');
            int inspect = int.Parse(Value(args, "-balanceInspectSeed", "-1"));
            int stride = int.Parse(Value(args, "-balanceSeedStride", "1"));
            if (count < 1 || stride < 1) throw new ArgumentOutOfRangeException(count < 1 ? nameof(count) : nameof(stride));

            var original = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");
            using var csv = new StreamWriter(output);
            csv.WriteLine("variant,seed,difficulty,outcome,seconds,destroyed,deaths,retreats,lowest_live_hp_percent,troll_gold,troll_spent,elf_gold,elf_spent,troll_xp,casts,purchases,path_failures,idle,troll_x,troll_z,troll_state,distinct_items,max_item_copies,peak_item_copies,explore_seconds,first_structure_damage,peak_towers_per_base,peak_wall_level_mean,towers_mean_at_180,wall_level_mean_at_180,first_base_lost,attack_seconds,retreat_seconds,trade_seconds");
            using var siege = new StreamWriter(Path.Combine(Path.GetDirectoryName(output) ?? "", Path.GetFileNameWithoutExtension(output) + "-walls.csv"));
            siege.WriteLine("variant,loadout,wall_level,wall_hp,seconds,damage_ticks,casts");
            foreach (string variant in variants)
            {
                var balance = UnityEngine.Object.Instantiate(original);
                try
                {
                    Configure(balance, variant);
                    RunSieges(balance, variant, siege, args.Contains("-balanceExtendedSiege"));
                    if (args.Contains("-balanceOnlySieges")) continue;
                    var arena = new Arena(true);
                    var seeds = Enumerable.Range(0, count).Select(i => checked(first + i * stride));
                    if (inspect >= 0) seeds = seeds.Append(inspect).Distinct();
                    foreach (int seed in seeds)
                    {
                        var match = new MatchSimulation(balance, arena);
                        if (!match.ConfigureBots(LocalMode.Automatic, difficulty, seed))
                            throw new InvalidOperationException("Could not start automated match");
                        var troll = match.Bots.Status.Single(bot => bot.Player == MatchSimulation.TrollId);
                        double lowest = 1, explorationTime = 0;
                        double firstAttack = -1, towersAt180 = -1, wallAt180 = -1, firstBaseLost = -1;
                        double attackTime = 0, retreatTime = 0, tradeTime = 0;
                        var peakTowers = new int[match.Elves.Count];
                        var peakWall = new int[match.Elves.Count];
                        int purchasesSeen = 0, peakCopies = 0;
                        while (match.Result == Outcome.Playing)
                        {
                            double previous = match.Elapsed;
                            match.Advance(.5);
                            if (firstAttack < 0 && match.PaidDamage > 0) firstAttack = match.Elapsed;
                            if (match.Elapsed == Math.Truncate(match.Elapsed) || match.Result != Outcome.Playing)
                            {
                                int towersNow = 0, wallNow = 0;
                                for (int i = 0; i < match.Elves.Count; i++)
                                {
                                    int id = match.Elves[i].Id;
                                    var own = match.Buildings.Where(b => b.OwnerId == id && !b.Ruin);
                                    int towers = own.Count(b => b.Kind is BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic);
                                    int wall = own.FirstOrDefault(b => b.Kind == BuildingKind.Wall)?.Level ?? 0;
                                    peakTowers[i] = Math.Max(peakTowers[i], towers);
                                    peakWall[i] = Math.Max(peakWall[i], wall);
                                    towersNow += towers;
                                    wallNow += wall;
                                }
                                if (match.Elapsed == 180)
                                {
                                    towersAt180 = (double)towersNow / match.Elves.Count;
                                    wallAt180 = (double)wallNow / match.Elves.Count;
                                }
                            }
                            if (firstBaseLost < 0 && match.RemainingElves < match.Elves.Count) firstBaseLost = match.Elapsed;
                            double delta = match.Elapsed - previous;
                            switch (troll.State)
                            {
                                case BotState.Explore: explorationTime += delta; break;
                                case BotState.Attack: attackTime += delta; break;
                                case BotState.Retreat: retreatTime += delta; break;
                                case BotState.Trade: tradeTime += delta; break;
                            }
                            if (troll.Purchases != purchasesSeen)
                            {
                                purchasesSeen = troll.Purchases;
                                peakCopies = Math.Max(peakCopies, match.Inventory.Where(id => id != null)
                                    .GroupBy(id => id).Select(group => group.Count()).DefaultIfEmpty(0).Max());
                            }
                            if (seed == inspect && match.Elapsed % 120 == 0)
                            {
                                var observed = match.Bots.Status.Single(bot => bot.Player == MatchSimulation.TrollId);
                                Debug.Log($"TRACE {variant} t={match.Elapsed:0} {match.Troll.Position} {observed.State} " +
                                    $"{observed.Target} {observed.Action} {observed.Route} {observed.Failure} gold={match.Troll.Gold}");
                            }
                            if (match.Troll.Alive)
                                lowest = Math.Min(lowest, match.Troll.Hp / match.TrollAttributes.hp);
                        }

                        var bots = match.Bots.Status;
                        var gear = match.Inventory.Where(id => id != null).GroupBy(id => id).Select(group => group.Count()).ToArray();
                        string row = FormattableString.Invariant(
                            $"{variant},{seed},{difficulty},{match.Result},{match.Elapsed:0.##},{5 - match.RemainingElves},{balance.TrollLives - match.Lives},{troll.Retreats},{lowest * 100:0.##},{match.Troll.Earned:0.##},{match.Troll.Spent:0.##},{match.Elves.Sum(e => e.Hero.Earned):0.##},{match.Elves.Sum(e => e.Hero.Spent):0.##},{match.TrollExperience:0.##},{troll.Casts},{troll.Purchases},{bots.Sum(b => b.RouteFailures)},{bots.Sum(b => b.IdleEpisodes)},{match.Troll.Position.x:0.##},{match.Troll.Position.y:0.##},{troll.State},{gear.Length},{gear.DefaultIfEmpty(0).Max()},{peakCopies},{explorationTime:0.##},{firstAttack:0.##},{peakTowers.Average():0.##},{peakWall.Average():0.##},{towersAt180:0.##},{wallAt180:0.##},{firstBaseLost:0.##},{attackTime:0.##},{retreatTime:0.##},{tradeTime:0.##}");
                        csv.WriteLine(row);
                        csv.Flush();
                        Debug.Log($"{row} | {troll.Target} | {troll.Action} | {troll.Route} | {troll.Failure}");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(balance); }
            }
        }

        internal static void RunSieges(MatchBalance balance, string variant, TextWriter output, bool extended = false)
        {
            var loadouts = new[] { "basic", "early-crush", "mixed", "six-hammers" };
            if (extended) loadouts = loadouts.Concat(new[] { "mixed-no-fury", "six-clocks", "two-clocks", "two-hammers" }).ToArray();
            foreach (int level in new[] { 1, 3, 5 })
            foreach (var loadout in loadouts)
            {
                var match = new MatchSimulation(balance, new Arena());
                match.Elf.Gold = 3000;
                match.Build(Role.Elf, BuildingKind.Wall, match.Map.WallCell);
                var wall = match.Buildings.Single(building => building.Kind == BuildingKind.Wall);
                match.Advance(wall.ReadyAt);
                for (int rank = 2; rank <= level; rank++)
                {
                    Require(match.Upgrade(Role.Elf, wall.Id) == DevelopmentStatus.Allowed);
                    match.Advance(wall.UpgradeAt - match.Elapsed);
                }

                match.SwitchRole(Role.Elf);
                var stance = new Vector2(1, -20);
                bool useFury = loadout != "mixed-no-fury";
                if (loadout != "basic")
                {
                    bool early = loadout == "early-crush";
                    int points = early ? 1 : 9;
                    match.Troll.Position = stance;
                    while (match.SkillPoints < points && match.Remaining > 300)
                    {
                        match.Advance(1);
                        wall.Hp = wall.MaxHp;
                    }
                    Require(match.SkillPoints == points);
                    var skills = early ? new[] { TrollAbility.Crush } : new[] { TrollAbility.Crush, TrollAbility.Quake, TrollAbility.Fury };
                    foreach (var skill in skills.Where(skill => useFury || skill != TrollAbility.Fury))
                        for (int rank = 0; rank < (early ? 1 : 3); rank++)
                            Require(match.Learn(Role.Troll, skill) == TrollOrder.Allowed);

                    match.Troll.Gold = 1000;
                    var items = loadout switch
                    {
                        "early-crush" => Enumerable.Empty<int>(),
                        "six-hammers" => Enumerable.Repeat(0, 6),
                        "six-clocks" => Enumerable.Repeat(5, 6),
                        "two-hammers" => Enumerable.Repeat(0, 2),
                        "two-clocks" => Enumerable.Repeat(5, 2),
                        _ => new[] { 0, 0, 2, 3, 4, 5 }
                    };
                    foreach (int index in items)
                    {
                        var item = balance.ItemAt(index);
                        match.Map.TryMerchant(item.merchant, out var merchant);
                        match.Troll.Position = merchant;
                        Require(match.Purchase(Role.Troll, item.merchant, item.id) == TrollOrder.Allowed);
                    }
                    match.Troll.Position = match.Map.TrollSpawn;
                    match.Advance(30);
                }

                match.Troll.Position = stance;
                Require(match.SelectAttack(Role.Troll, wall.Id));
                double start = match.Elapsed;
                int damageTicks = 0, casts = 0;
                while (wall.Hp > 0 && match.Elapsed - start < 90)
                {
                    if (loadout != "basic")
                    {
                        if (match.Cast(Role.Troll, TrollAbility.Crush, wall.Id) == TrollOrder.Allowed ||
                            (useFury && match.Cast(Role.Troll, TrollAbility.Fury) == TrollOrder.Allowed) ||
                            match.Cast(Role.Troll, TrollAbility.Quake) == TrollOrder.Allowed)
                            casts++;
                    }
                    double before = wall.Hp;
                    match.Advance(.05);
                    if (wall.Hp < before) damageTicks++;
                }
                Require(wall.Hp == 0);
                output.WriteLine(FormattableString.Invariant(
                    $"{variant},{loadout},{level},{wall.MaxHp},{match.Elapsed - start:0.##},{damageTicks},{casts}"));
                output.Flush();
            }
        }

        private static void Require(bool expected)
        {
            if (!expected) throw new InvalidOperationException("Could not complete the siege benchmark");
        }

        private static string Value(string[] args, string key, string fallback)
        {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }

        private static void Configure(MatchBalance balance, string variant)
        {
            if (variant == "current") return;
            var data = new SerializedObject(balance);
            bool standing = variant.StartsWith("stand", StringComparison.Ordinal);
            bool economy = standing || variant.StartsWith("guard", StringComparison.Ordinal);
            if (variant == "resist")
            {
                data.FindProperty("buildings").GetArrayElementAtIndex((int)BuildingKind.Wall)
                    .FindPropertyRelative("armor").intValue = 8;
                var siege = data.FindProperty("trollProgress");
                siege.FindPropertyRelative("wallAbilityDamageFactor").floatValue = .18f;
                siege.FindPropertyRelative("wallItemDamageFactor").floatValue = .16f;
            }
            else if (variant is "speed45" or "speed525" or "hp900" or "damage42" or "wall380" or "steady" or "agile")
            {
                var hero = data.FindProperty("troll");
                var skills = data.FindProperty("trollProgress");
                if (variant is "speed45" or "speed525" or "steady" or "agile")
                    hero.FindPropertyRelative("speed").floatValue = variant switch
                    {
                        "speed45" => 4.5f,
                        "steady" => 4.75f,
                        _ => 5.25f
                    };
                if (variant is "hp900" or "steady" or "agile")
                    hero.FindPropertyRelative("hp").intValue = variant == "steady" ? 950 : 900;
                if (variant is "damage42" or "steady" or "agile")
                    hero.FindPropertyRelative("damage").floatValue = variant == "steady" ? 45 : 42;
                if (variant is "wall380" or "steady" or "agile")
                    data.FindProperty("buildings").GetArrayElementAtIndex((int)BuildingKind.Wall)
                        .FindPropertyRelative("hp").intValue = 380;
                if (variant is "steady" or "agile")
                {
                    skills.FindPropertyRelative("wallAbilityDamageFactor").floatValue = .22f;
                    skills.FindPropertyRelative("wallItemDamageFactor").floatValue = .20f;
                }
            }
            else if (economy || variant.StartsWith("fire", StringComparison.Ordinal))
            {
                float percent = float.Parse(variant.Substring(economy ? 5 : 4), CultureInfo.InvariantCulture);
                if (standing) data.FindProperty("bots").FindPropertyRelative("defendedRetreatBase").floatValue = .49f;
                var definitions = data.FindProperty("buildings");
                for (int kind = (int)BuildingKind.Archer; kind <= (int)BuildingKind.Magic; kind++)
                {
                    var damage = definitions.GetArrayElementAtIndex(kind).FindPropertyRelative("damage");
                    damage.floatValue *= 1 + percent / 100;
                }
                var upgrades = data.FindProperty("upgrades");
                for (int i = 0; i < upgrades.arraySize; i++)
                {
                    var item = upgrades.GetArrayElementAtIndex(i);
                    var kind = (BuildingKind)item.FindPropertyRelative("kind").enumValueIndex;
                    if (kind >= BuildingKind.Archer && kind <= BuildingKind.Magic)
                        item.FindPropertyRelative("damage").floatValue *= 1 + percent / 100;
                    if (economy && item.FindPropertyRelative("level").intValue <= 3 &&
                        (kind == BuildingKind.Wall || kind >= BuildingKind.Archer && kind <= BuildingKind.Magic))
                    {
                        var price = item.FindPropertyRelative("price");
                        price.intValue = Mathf.RoundToInt(price.intValue * .8f);
                    }
                }
            }
            else if (variant.StartsWith("tower", StringComparison.Ordinal))
            {
                float percent = float.Parse(variant.Substring(5), CultureInfo.InvariantCulture);
                var upgrades = data.FindProperty("upgrades");
                for (int i = 0; i < upgrades.arraySize; i++)
                {
                    var upgrade = upgrades.GetArrayElementAtIndex(i);
                    var kind = (BuildingKind)upgrade.FindPropertyRelative("kind").enumValueIndex;
                    if (kind < BuildingKind.Archer || kind > BuildingKind.Magic) continue;
                    var damage = upgrade.FindPropertyRelative("damage");
                    damage.floatValue *= 1 + percent / 100;
                }
            }
            else if (variant.StartsWith("xp", StringComparison.Ordinal))
            {
                float percent = float.Parse(variant.Substring(2), CultureInfo.InvariantCulture);
                var thresholds = data.FindProperty("trollProgress").FindPropertyRelative("experienceThresholds");
                for (int i = 2; i < thresholds.arraySize; i++)
                {
                    var threshold = thresholds.GetArrayElementAtIndex(i);
                    threshold.intValue = Mathf.RoundToInt(threshold.intValue * (1 + percent / 100));
                }
            }
            else if (variant is "siegeModerate" or "siegeStrong" or "siegeGuard" || variant.StartsWith("siegeGuardTowers", StringComparison.Ordinal))
            {
                bool strong = variant != "siegeModerate";
                bool towerSupport = variant.StartsWith("siegeGuardTowers", StringComparison.Ordinal);
                bool guard = variant == "siegeGuard" || towerSupport;
                var suffix = towerSupport ? variant.Substring("siegeGuardTowers".Length) : "0";
                float towerFactor = suffix.Length == 0 ? 1.25f : 1 + float.Parse(suffix, CultureInfo.InvariantCulture) / 100;
                if (guard)
                    data.FindProperty("buildings").GetArrayElementAtIndex((int)BuildingKind.Wall)
                        .FindPropertyRelative("hp").intValue = 300;
                if (towerSupport)
                {
                    var definitions = data.FindProperty("buildings");
                    for (int kind = (int)BuildingKind.Archer; kind <= (int)BuildingKind.Magic; kind++)
                        definitions.GetArrayElementAtIndex(kind).FindPropertyRelative("damage").floatValue *= towerFactor;
                }
                var troll = data.FindProperty("trollProgress");
                troll.FindPropertyRelative("wallAbilityDamageFactor").floatValue = strong ? .30f : .45f;
                troll.FindPropertyRelative("wallItemDamageFactor").floatValue = strong ? .25f : .50f;
                var hp = strong ? new[] { 410, 600, 790, 1000 } : new[] { 350, 480, 620, 780 };
                var upgrades = data.FindProperty("upgrades");
                for (int i = 0; i < upgrades.arraySize; i++)
                {
                    var entry = upgrades.GetArrayElementAtIndex(i);
                    int kind = entry.FindPropertyRelative("kind").enumValueIndex;
                    if (kind == (int)BuildingKind.Wall)
                    {
                        int level = entry.FindPropertyRelative("level").intValue;
                        entry.FindPropertyRelative("hp").intValue = hp[level - 2];
                    }
                    else if (towerSupport && kind >= (int)BuildingKind.Archer && kind <= (int)BuildingKind.Magic)
                        entry.FindPropertyRelative("damage").floatValue *= towerFactor;
                }
            }
            else throw new ArgumentException($"Unknown balance variant: {variant}");
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
