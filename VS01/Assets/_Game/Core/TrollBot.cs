using System;
using UnityEngine;

namespace Vs01
{
    internal sealed partial class BotBrain
    {
        private readonly TrollRecon recon = new TrollRecon();
        private bool retreating;
        private Vector2? rally;
        private double rallyHealth;
        private int lastWithdrawnPlot, withdrawalsFromPlot;

        private string shoppingItem;
        private double nextShopping;
        private int purchasesThisVisit;

        private void ThinkTroll()
        {
            recon.Observe(sight.Buildings, hero.Position, match.Settings.World.trollSight);
            if (match.Elapsed >= 42)
                recon.InspectVisibleFoundations(match.Map.Plots, match.Map,
                    match.Settings.Building(BuildingKind.Hall).footprint, match.Settings.CellSize,
                    hero.Position, match.Settings.World.trollSight, match.Elapsed);
            var stats = match.TrollAttributes;
            double capacity = hero.Hp / stats.hp;
            int threateningTowers = 0;
            float nearbyDamage = 0;
            foreach (var b in sight.Buildings)
            {
                if (b.Ruin || !IsTower(b) || !b.Complete(match.Elapsed) ||
                    Vector2.Distance(hero.Position, b.Area.center) > b.Definition.range + 2) continue;
                threateningTowers++;
                nearbyDamage += (float)MatchSimulation.ActualDamage(hero.Hp, b.TowerDamage, stats.armor, b.Definition.magic)
                    / b.Definition.interval;
            }

            double emergency = profile.retreatHealth + (match.Lives == 1 ? .09 : 0);
            bool finalPush = match.Remaining <= 150 && match.Lives > 1 && currentPlot > 0 &&
                currentPlot == lastWithdrawnPlot && withdrawalsFromPlot >= 2;
            if (profile.defense >= 1 && threateningTowers >= 2 && !finalPush)
                emergency = Math.Max(emergency, match.Settings.Bots.DefendedRetreatBase + .04 * profile.defense);
            bool unsafeFight = capacity < emergency && (threateningTowers != 0 || sight.Enemies.Count > 0) ||
                nearbyDamage > 0 && hero.Hp / nearbyDamage < 5f && match.Remaining > 22;
            if (unsafeFight && !retreating)
            {
                retreating = true;
                Status.Retreats++;
                if (currentPlot > 0)
                {
                    withdrawalsFromPlot = currentPlot == lastWithdrawnPlot ? withdrawalsFromPlot + 1 : 1;
                    lastWithdrawnPlot = currentPlot;
                    avoidPlots[currentPlot] = match.Elapsed + 22;
                }
                rally = RallyPoint();
                rallyHealth = Math.Max(profile.resumeHealth, emergency + .11);
            }
            if (retreating && capacity >= rallyHealth && match.TrollMana >= stats.mana * .35)
            {
                retreating = false;
                rally = null;
                if (withdrawalsFromPlot >= 2 && HasOtherKnownBase())
                    avoidPlots[lastWithdrawnPlot] = match.Elapsed + 45;
            }
            if (retreating && match.Remaining > 15)
            {
                if (rally.HasValue && Vector2.Distance(hero.Position, rally.Value) < 6 && threateningTowers > 0)
                    rally = null;
                var safePoint = rally ?? match.Map.TrollSpawn;
                Set(BotState.Retreat, rally.HasValue ? "Позиция вне обстрела" : "Лагерь", "Отход", "Восстановление HP и маны");
                Command(() => match.SelectAttack(Role.Troll, MatchSimulation.NoTarget), false);
                if (Vector2.Distance(hero.Position, safePoint) <= 4 && threateningTowers == 0)
                {
                    if (!rally.HasValue && match.Elapsed >= nextShopping && Shop()) return;
                    Stay();
                }
                else
                {
                    if (!TryClearExit()) Travel(safePoint, 3.2f);
                    if (path.Count == 0 && wantsTravel && Vector2.Distance(hero.Position, safePoint) > 4)
                        rally = null;
                }
                return;
            }

            ImproveSkill(nearbyDamage);
            bool marketNearby = Vector2.Distance(hero.Position, match.Map.TrollSpawn) < 20;
            if (!marketNearby) purchasesThisVisit = 0;
            bool enoughForTrip = hero.Gold >= (Status.Purchases == 0 ? 110 : 130);
            if (hero.Gold >= 25 && match.Elapsed >= nextShopping && match.Remaining > 55 && threateningTowers == 0 &&
                (marketNearby || shoppingItem != null || enoughForTrip) && Shop())
                return;

            var plot = recon.Pick(match.Map.Plots, hero.Position, currentPlot, match.Elapsed,
                (float)capacity, avoidPlots, random, profile.mistakes);
            if (plot == null)
            {
                Stay();
                Set(BotState.Explore, "—", "Пауза разведки", "Проверенные участки или известная цель временно недоступна");
                return;
            }
            foreach (var location in match.Map.Plots)
                if (location.Id != plot.Id && location.Bounds.Contains(hero.Position) && TryClearExit())
                    return;
            currentPlot = plot.Id;
            BuildingState hall = null, wall = null, closestTower = null, blocker = null;
            float towerDistance = float.PositiveInfinity, blockerDistance = float.PositiveInfinity;
            int visibleNear = 0;
            foreach (var b in sight.Buildings)
            {
                if (b.Ruin || b.BaseId != plot.Id) continue;
                float distance = Arena.Distance(hero.Position, b.Area);
                if (distance < 4) visibleNear++;
                if (b.Kind == BuildingKind.Hall) hall = b;
                else if (b.Kind == BuildingKind.Wall) wall = b;
                else
                {
                    if (IsTower(b) && distance < towerDistance)
                    {
                        towerDistance = distance; closestTower = b;
                    }
                    if (distance < blockerDistance)
                    {
                        blockerDistance = distance; blocker = b;
                    }
                }
            }

            BuildingState target = null;
            if (wall != null && !plot.Bounds.Contains(hero.Position)) target = wall;
            else if (closestTower != null && (towerDistance <= 2.4f || hall == null || threateningTowers >= 2 && capacity < .75))
                target = closestTower;
            else if (hall != null && match.Elapsed >= hall.ReadyAt + match.Settings.HallProtection) target = hall;
            else if (blocker != null) target = blocker;

            // Prefer a nearby repairer or wounded elf when that interrupts defending the base.
            foreach (var enemy in sight.Enemies)
            {
                if (Vector2.Distance(hero.Position, enemy.position) > 2.4f ||
                    (enemy.id < 0 && enemy.hp > stats.damage * 1.6f)) continue;
                if (target != null && target.Kind == BuildingKind.Hall && target.Hp <= stats.damage * 2) continue;
                Set(BotState.Attack, $"Защитник {enemy.id}", "Атака", "Уязвимый видимый защитник");
                Stay();
                Command(() => match.SelectAttack(Role.Troll, enemy.id), false);
                CastCombatAbilities(enemy.id, visibleNear, false);
                return;
            }

            if (target != null)
            {
                Engage(target);
                CastCombatAbilities(target.Id, visibleNear, Arena.Distance(hero.Position, target.Area) > 3);
                if (path.Count == 0 && wantsTravel && blocker != null && blocker != target && blockerDistance < 5)
                    Engage(blocker);
                if (path.Count == 0 && wantsTravel) TryClearExit();
                return;
            }

            var center = plot.Bounds.center;
            if (Vector2.Distance(hero.Position, center) <= 12 && hall == null)
            {
                recon.Inspect(plot.Id, match.Elapsed);
                currentPlot = 0;
                Stay();
                Set(BotState.Explore, $"Участок {plot.Id}", "Осмотр завершён", "Постройки не обнаружены");
                return;
            }

            Set(BotState.Explore, $"Участок {plot.Id}", "Разведка",
                recon.IsKnownActive(plot.Id) ? "Последняя известная позиция базы" : "Проверка потенциального участка");
            Command(() => match.SelectAttack(Role.Troll, MatchSimulation.NoTarget), false);
            var entry = plot.Gate + plot.ExitDirection * 3;
            Travel(plot.Bounds.Contains(hero.Position) || Vector2.Distance(hero.Position, entry) < 5
                ? center : entry, 2.2f);
            if (path.Count == 0) TryClearExit();
            else if (Vector2.Distance(hero.Position, entry) > 36)
                Cast(TrollAbility.Fury, 0);
        }

        private bool HasOtherKnownBase()
        {
            foreach (var plot in match.Map.Plots)
                if (plot.Id != lastWithdrawnPlot && recon.IsKnownActive(plot.Id) && !Avoided(plot.Id)) return true;
            return false;
        }

        private Vector2? RallyPoint()
        {
            var plot = match.Map.PlotById(currentPlot);
            if (plot == null || match.Lives == 1) return null;
            var gate = plot.Gate;
            var side = new Vector2(-plot.ExitDirection.y, plot.ExitDirection.x);
            foreach (var lateral in new[] { 0f, -10f, 10f })
            {
                var point = gate + plot.ExitDirection * 20 + side * lateral;
                if (match.Map.PermanentSpace(point, match.Settings.Hero(Role.Troll).radius) &&
                    Arena.Distance(point, match.Map.ElfSafeZone) >= 2 &&
                    !sight.Buildings.Exists(b => !b.Ruin && IsTower(b) &&
                        Vector2.Distance(point, b.Area.center) <= b.Definition.range + 5))
                    return point;
            }
            return null;
        }

        private bool TryClearExit()
        {
            foreach (var plot in match.Map.Plots)
            {
                if (!plot.Bounds.Contains(hero.Position)) continue;
                var obstruction = sight.Buildings.Find(b => b.BaseId == plot.Id && b.Kind == BuildingKind.Wall);
                if (obstruction == null)
                    obstruction = sight.Buildings.Find(b => b.BaseId == plot.Id && b.Ruin &&
                        Arena.Distance(plot.Gate, b.Area) < 8);
                if (obstruction == null) return false;
                Engage(obstruction);
                CastCombatAbilities(obstruction.Id, 0, Arena.Distance(hero.Position, obstruction.Area) > 3);
                return true;
            }
            return false;
        }

        private void Engage(BuildingState building)
        {
            Set(BotState.Attack, $"{building.Kind} #{building.Id}", "Атака",
                building.Kind == BuildingKind.Wall ? "Видимая стена перекрывает вход" : "Видимая цель на пути к базе");
            bool correctTarget = Command(() => match.SelectAttack(Role.Troll, building.Id), false);
            if (!correctTarget)
            {
                Status.Failure = "Цель больше не видна";
                return;
            }
            if (Arena.Distance(hero.Position, building.Area) <= match.Settings.Hero(Role.Troll).range)
                Stay();
            else Travel(building.Area, AttackApproachRange);
        }

        private const float AttackApproachRange = 2.005f;

        private void ImproveSkill(float danger)
        {
            if (match.SkillPoints == 0) return;
            var first = danger > 20 ? TrollAbility.ThickSkin : TrollAbility.Crush;
            if (match.SkillLevel(first) == 0 && Learn(first)) return;
            if (match.SkillLevel(TrollAbility.Quake) == 0 && Learn(TrollAbility.Quake)) return;
            if (match.SkillLevel(TrollAbility.Fury) == 0 && Learn(TrollAbility.Fury)) return;
            if (match.SkillLevel(TrollAbility.ThickSkin) == 0 && Learn(TrollAbility.ThickSkin)) return;
            if (Learn(first) || Learn(TrollAbility.Quake) || Learn(TrollAbility.Fury)) return;
            Learn(TrollAbility.ThickSkin);
        }

        private bool Learn(TrollAbility ability) =>
            Command(() => match.Learn(Role.Troll, ability), TrollOrder.Invalid) == TrollOrder.Allowed;

        private void CastCombatAbilities(int target, int near, bool approach)
        {
            if (random.NextDouble() > profile.abilities) return;
            if (near >= 2 && Cast(TrollAbility.Quake, 0)) return;
            if (Cast(TrollAbility.Crush, target)) return;
            if (!approach && near > 0 && Cast(TrollAbility.Quake, 0)) return;
            if (approach || near >= 1) Cast(TrollAbility.Fury, 0);
        }

        private bool Cast(TrollAbility ability, int target)
        {
            if (Command(() => match.Cast(Role.Troll, ability, target), TrollOrder.Invalid) != TrollOrder.Allowed)
                return false;
            Status.Casts++;
            Status.Action = $"Способность {ability}";
            return true;
        }

        private bool Shop()
        {
            var balance = match.Settings;
            float hpFraction = (float)(hero.Hp / match.TrollAttributes.hp);
            ShopItem item = default;
            float best = float.NegativeInfinity;
            int saleSlot = -1;
            int free = 0;
            for (int slot = 0; slot < match.Inventory.Count; slot++)
                if (match.Inventory[slot] == null) free++;

            for (int i = 0; i < balance.ShopItemCount; i++)
            {
                var candidate = balance.ItemAt(i);
                int copies = ItemCopies(candidate.id);
                if (copies >= 2) continue;
                float utility = MarginalUtility(candidate, hpFraction, copies);
                int swap = -1;
                float improvement = utility;

                if (free > 0)
                {
                    if (candidate.price > hero.Gold) continue;
                }
                else
                {
                    improvement = float.NegativeInfinity;
                    for (int slot = 0; slot < match.Inventory.Count; slot++)
                    {
                        if (!balance.TryItem(match.Inventory[slot], out var owned) || owned.id == candidate.id ||
                            candidate.price > hero.Gold + owned.price * balance.TrollProgress.resaleFraction) continue;
                        float lost = MarginalUtility(owned, hpFraction, ItemCopies(owned.id) - 1);
                        if (utility <= lost * 1.33f || utility - lost <= improvement) continue;
                        swap = slot;
                        improvement = utility - lost;
                    }
                    if (swap < 0) continue;
                }

                // Preserve a planned purchase while it remains legal.
                if (candidate.id == shoppingItem)
                {
                    item = candidate;
                    saleSlot = swap;
                    break;
                }
                if (improvement <= best) continue;
                best = improvement;
                item = candidate;
                saleSlot = swap;
            }
            if (item.id == null) { shoppingItem = null; return false; }
            shoppingItem = item.id;
            match.Map.TryMerchant(item.merchant, out var point);
            Set(BotState.Trade, item.title, "Поход на рынок", "Доступное усиление под текущую ситуацию");
            if (Vector2.Distance(hero.Position, point) > balance.TrollProgress.merchantRange)
            {
                if (!TryClearExit()) Travel(point, 2.4f);
                return true;
            }
            Stay();
            if (saleSlot >= 0)
                Command(() => match.Sell(Role.Troll, item.merchant, saleSlot), TrollOrder.Invalid);
            var result = Command(() => match.Purchase(Role.Troll, item.merchant, item.id), TrollOrder.Invalid);
            if (result == TrollOrder.Allowed)
            {
                Status.Purchases++;
                purchasesThisVisit++;
                Status.Action = "Покупка";
            }
            else Status.Failure = result.ToString();
            shoppingItem = null;
            nextShopping = match.Elapsed + (hero.Gold >= 25 && purchasesThisVisit < 2 ? 3 : 55) / profile.shopping;
            return true;
        }

        private int ItemCopies(string id)
        {
            int copies = 0;
            foreach (var item in match.Inventory)
                if (item == id) copies++;
            return copies;
        }

        private static float MarginalUtility(ShopItem item, float health, int existingCopies) =>
            ItemUtility(item, health) / (1 + existingCopies * 1.3f);

        private static float ItemUtility(ShopItem item, float health) =>
            item.bonus.damage * 1.6f + item.bonus.armor * 1.4f + item.bonus.attackRate * 95 +
            item.bonus.speed * 22 + item.bonus.hp * (health < .65f ? .16f : .07f) +
            item.bonus.hpRegen * (health < .65f ? 12 : 5) + item.bonus.mana * .3f + item.bonus.manaRegen * 3;
    }
}
