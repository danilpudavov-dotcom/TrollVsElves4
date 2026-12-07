using System;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private RectTransform trollMeters, trollBar, trollTraining, trollShop;
        private RectTransform hpFill, manaFill, xpFill;
        private Text hpMeter, manaMeter, xpMeter, shopTitle;
        private Text[] merchantLabels;
        private Button[] skillButtons, learnButtons, inventorySlots, itemButtons;
        private Button skillsToggle, sellItem;
        private string[] buyIds;
        private RawImage[] shopIcons;
        private Texture2D[] iconTextures;
        private bool trainingOpen;
        private int inventorySelection = -1;
        private Merchant? lastMerchant;

        private void CreateTrollHud(MatchController controller, MatchBalance data)
        {
            var topRight = new Vector2(1, 1);
            var bottomRight = new Vector2(1, 0);
            var topLeft = new Vector2(0, 1);
            trollMeters = Dock(Block("Troll resources", canvas, Panel), topRight, new Vector2(-18, -73),
                new Vector2(240, 98), topRight);
            hpMeter = TrollMeter("HP", 5, new Color(.56f, .22f, .26f), out hpFill);
            manaMeter = TrollMeter("Мана", 35, new Color(.20f, .43f, .74f), out manaFill);
            xpMeter = TrollMeter("Опыт", 65, new Color(.52f, .38f, .21f), out xpFill);

            merchantLabels = new Text[3];
            for (int i = 0; i < merchantLabels.Length; i++)
            {
                var rect = Dock(Block("Merchant label", bars, Panel), new Vector2(.5f, .5f),
                    Vector2.zero, new Vector2(148, 21), new Vector2(.5f, .5f));
                merchantLabels[i] = Label(rect, MerchantName((Merchant)i), 13, TextAnchor.MiddleCenter);
                Stretch(merchantLabels[i].rectTransform);
            }

            trollBar = Dock(Block("Troll controls", canvas, Panel), bottomRight, new Vector2(-18, 19),
                new Vector2(396, 114), bottomRight);
            skillButtons = new Button[3];
            for (int i = 0; i < skillButtons.Length; i++)
            {
                var skill = (TrollAbility)i;
                skillButtons[i] = ButtonAt(trollBar, SkillKey(skill), topLeft, new Vector2(8 + i * 128, -7),
                    new Vector2(124, 36), topLeft, () => controller.CastAbility(skill)).GetComponent<Button>();
            }
            skillsToggle = ButtonAt(trollBar, "Навыки", topLeft, new Vector2(8, -47),
                new Vector2(380, 25), topLeft, () => trainingOpen = !trainingOpen).GetComponent<Button>();

            inventorySlots = new Button[MatchSimulation.InventorySize];
            for (int i = 0; i < inventorySlots.Length; i++)
            {
                int slot = i;
                inventorySlots[i] = ButtonAt(trollBar, $"Слот {slot + 1}", topLeft, new Vector2(8 + slot * 64, -77),
                    new Vector2(60, 28), topLeft, () => inventorySelection = slot).GetComponent<Button>();
            }

            trollTraining = Dock(Block("Troll skill training", canvas, Panel, true), bottomRight, new Vector2(-18, 142),
                new Vector2(396, 144), bottomRight);
            learnButtons = new Button[4];
            for (int i = 0; i < learnButtons.Length; i++)
            {
                var skill = (TrollAbility)i;
                learnButtons[i] = ButtonAt(trollTraining, $"Изучить {SkillKey(skill)}", topLeft,
                    new Vector2(8, -6 - i * 34), new Vector2(380, 30), topLeft,
                    () => controller.LearnAbility(skill)).GetComponent<Button>();
            }

            trollShop = Dock(Block("Общий рынок", canvas, Panel, true), bottomRight, new Vector2(-18, 142),
                new Vector2(396, 170), bottomRight);
            shopTitle = TextAt(trollShop, "", 16, TextAnchor.MiddleLeft, 8, -5, 270, 27, Accent);
            ButtonAt(trollShop, "Закрыть", topRight, new Vector2(-8, -5), new Vector2(91, 28), topRight, controller.CloseShop);

            itemButtons = new Button[data.ShopItemCount];
            shopIcons = new RawImage[itemButtons.Length];
            iconTextures = new Texture2D[itemButtons.Length];
            buyIds = new string[itemButtons.Length];
            for (int i = 0; i < itemButtons.Length; i++)
            {
                int index = i;
                itemButtons[i] = ButtonAt(trollShop, "", topLeft, new Vector2(8, -39),
                    new Vector2(380, 30), topLeft, () => controller.BuyItem(buyIds[index])).GetComponent<Button>();
                if (!controller.PlayerFlow) continue;
                var icon = Dock(Rect("Item icon", (RectTransform)itemButtons[i].transform), topLeft,
                    new Vector2(5, -4), new Vector2(23, 23), topLeft);
                shopIcons[i] = icon.gameObject.AddComponent<RawImage>();
                shopIcons[i].raycastTarget = false;
                iconTextures[i] = Resources.Load<Texture2D>("VS06/ItemIcons/" + data.ItemAt(i).id);
            }
            sellItem = ButtonAt(trollShop, "Продать выбранный предмет", new Vector2(0, 0), new Vector2(8, 8),
                new Vector2(380, 30), new Vector2(0, 0), () => controller.SellItem(inventorySelection)).GetComponent<Button>();
        }

        private Text TrollMeter(string name, float y, Color fill, out RectTransform value)
        {
            var anchor = new Vector2(0, 1);
            var background = Dock(Block(name, trollMeters, ActionColor), anchor, new Vector2(8, -y),
                new Vector2(224, 25), anchor);
            value = Dock(Block("Fill", background, fill), anchor, Vector2.zero, new Vector2(224, 25), anchor);
            var label = Label(background, "", 15, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            return label;
        }

        private void DrawTroll(MatchSimulation match, Camera camera, bool show, Merchant? merchant)
        {
            trollMeters.gameObject.SetActive(show);
            trollBar.gameObject.SetActive(show && match.Troll.Alive);
            trollTraining.gameObject.SetActive(show && match.Troll.Alive && !merchant.HasValue && trainingOpen);
            trollShop.gameObject.SetActive(show && merchant.HasValue && match.Troll.Alive);
            Merchant highlighted = merchant ?? NearestCounter(match);
            for (int i = 0; i < merchantLabels.Length; i++)
            {
                var label = merchantLabels[i];
                var point = MatchView.MarketCounter(match.Map, (Merchant)i, match.Map.FullMap ? 4.18f : 2.8f);
                var screen = camera.WorldToScreenPoint(point);
                bool visible = show && highlighted == (Merchant)i && screen.z > 0 && screen.x > 0 && screen.x < Screen.width &&
                    screen.y > 0 && screen.y < Screen.height;
                label.transform.parent.gameObject.SetActive(visible);
                if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var local))
                    ((RectTransform)label.transform.parent).anchoredPosition = local;
            }
            if (!show)
            {
                trainingOpen = false;
                lastMerchant = null;
                inventorySelection = -1;
                return;
            }

            var stats = match.TrollAttributes;
            double offset = match.TrollExperience - match.CurrentExperienceFloor;
            int needed = match.NextLevelExperience - match.CurrentExperienceFloor;
            hpMeter.text = $"HP {Math.Ceiling(match.Troll.Hp)} / {stats.hp:0}";
            manaMeter.text = $"Мана {Math.Floor(match.TrollMana)} / {stats.mana:0}";
            xpMeter.text = needed > 0 ? $"Ур. {match.TrollLevel} · {Math.Floor(offset)} / {needed} XP"
                : $"Ур. {match.TrollLevel} · максимум";
            FillMeter(hpFill, match.Troll.Hp / stats.hp);
            FillMeter(manaFill, match.TrollMana / stats.mana);
            FillMeter(xpFill, needed > 0 ? offset / needed : 1);

            bool shopChanged = lastMerchant != merchant;
            lastMerchant = merchant;
            if (shopChanged) inventorySelection = -1;
            for (int i = 0; i < skillButtons.Length; i++)
            {
                var ability = (TrollAbility)i;
                int rank = match.SkillLevel(ability);
                double cooldown = match.CooldownUntil(ability) - match.Elapsed;
                string status = rank == 0 ? "—" : cooldown > .001 ? $"{Math.Ceiling(cooldown)} с" : $"ур. {rank}";
                var cast = match.CheckCast(Role.Troll, ability, match.PreferredTarget);
                if (playerController?.PlayerFlow == true)
                    status = cast switch
                    {
                        TrollOrder.Unlearned => "не изучено",
                        TrollOrder.Mana => "нет маны",
                        TrollOrder.NoTarget => "нет цели",
                        TrollOrder.OutOfRange => "далеко",
                        TrollOrder.Busy => "занят",
                        _ => status
                    };
                ButtonLabel(skillButtons[i], $"{SkillKey(ability)} · {status}", cast == TrollOrder.Allowed);
            }
            ButtonLabel(skillsToggle, $"Навыки · {match.SkillPoints} оч.   Толстая кожа · {match.SkillLevel(TrollAbility.ThickSkin)}", true);
            for (int i = 0; i < learnButtons.Length; i++)
            {
                var ability = (TrollAbility)i;
                ButtonLabel(learnButtons[i], $"{SkillName(ability)} · {match.SkillLevel(ability)}/3",
                    match.CheckLearn(Role.Troll, ability) == TrollOrder.Allowed);
            }

            for (int i = 0; i < inventorySlots.Length; i++)
            {
                bool hasItem = developmentBalance.TryItem(match.Inventory[i], out var item);
                string label = hasItem ? item.title.Split(' ')[0] : $"{i + 1} —";
                ButtonLabel(inventorySlots[i], i == inventorySelection ? $"● {label}" : label, merchant.HasValue && hasItem);
                inventorySlots[i].GetComponentInChildren<Text>().fontSize = 12;
            }

            if (!merchant.HasValue) return;
            var vendor = merchant.Value;
            shopTitle.text = playerController?.PlayerFlow == true
                ? $"{MerchantName(vendor)} · {Math.Floor(match.Troll.Gold)} зол." : MerchantName(vendor);
            int visibleItems = 0;
            for (int index = 0; index < itemButtons.Length; index++)
            {
                var item = developmentBalance.ItemAt(index);
                bool sameVendor = item.merchant == vendor;
                itemButtons[index].gameObject.SetActive(sameVendor);
                if (!sameVendor) continue;
                buyIds[index] = item.id;
                ((RectTransform)itemButtons[index].transform).anchoredPosition = new Vector2(8, -39 - visibleItems++ * 34);
                var order = match.CheckPurchase(Role.Troll, vendor, item.id);
                bool detailed = playerController?.PlayerFlow == true;
                string icon = detailed && iconTextures[index] == null ? (vendor == Merchant.Smith ? "◆ " :
                    vendor == Merchant.Shaman ? "✦ " : "● ") : "";
                if (detailed)
                {
                    shopIcons[index].texture = iconTextures[index];
                    shopIcons[index].enabled = iconTextures[index] != null;
                    itemButtons[index].GetComponentInChildren<Text>().fontSize = 13;
                }
                string title = $"{icon}{item.title} · {item.description} · {item.price} зол.";
                if (detailed && order != TrollOrder.Allowed) title += $"\n{TrollReason(order)}";
                ButtonLabel(itemButtons[index], title, order == TrollOrder.Allowed);
            }
            trollShop.sizeDelta = new Vector2(396, 84 + 34 * visibleItems);
            ShopItem sale = default;
            bool canSell = inventorySelection >= 0 && developmentBalance.TryItem(match.Inventory[inventorySelection], out sale);
            ButtonLabel(sellItem, canSell
                ? $"Продать {sale.title} · {sale.price * developmentBalance.TrollProgress.resaleFraction:0.##}"
                : "Выберите предмет в инвентаре", canSell);
        }

        private static Merchant NearestCounter(MatchSimulation match)
        {
            Merchant nearest = Merchant.Smith;
            float closest = float.PositiveInfinity;
            for (int i = (int)Merchant.Smith; i <= (int)Merchant.Artifacts; i++)
            {
                var section = (Merchant)i;
                match.Map.TryMerchant(section, out var point);
                float distance = (point - match.Troll.Position).sqrMagnitude;
                if (distance < closest)
                {
                    nearest = section;
                    closest = distance;
                }
            }
            return nearest;
        }

        private static void FillMeter(RectTransform meter, double fraction) =>
            meter.sizeDelta = new Vector2(224 * Mathf.Clamp01((float)fraction), meter.sizeDelta.y);

        private static string SkillKey(TrollAbility skill) => skill switch
        {
            TrollAbility.Crush => "Q",
            TrollAbility.Quake => "W",
            TrollAbility.Fury => "E",
            _ => "Пассивная"
        };

        private static string SkillName(TrollAbility skill) => skill switch
        {
            TrollAbility.Crush => "Q · Сокрушительный удар",
            TrollAbility.Quake => "W · Землетрясение",
            TrollAbility.Fury => "E · Ярость",
            _ => "Толстая кожа"
        };

        internal static string MerchantName(Merchant merchant) => merchant switch
        {
            Merchant.Smith => "Кузница",
            Merchant.Shaman => "Зелья и тотемы",
            _ => "Артефакты"
        };

        internal static string TrollReason(TrollOrder verdict) => verdict switch
        {
            TrollOrder.Allowed => "Готово",
            TrollOrder.MatchEnded => "Матч завершён",
            TrollOrder.WrongRole => "Переключитесь на тролля",
            TrollOrder.Dead => "Тролль возрождается",
            TrollOrder.Unlearned => "Сначала изучите способность",
            TrollOrder.MaxRank => "Максимальный ранг",
            TrollOrder.NoSkillPoints => "Нет очков навыков",
            TrollOrder.Cooldown => "Способность перезаряжается",
            TrollOrder.Mana => "Не хватает маны",
            TrollOrder.NoTarget => "Нет доступной цели",
            TrollOrder.OutOfRange => "Подойдите ближе",
            TrollOrder.Busy => "Дождитесь применения способности",
            TrollOrder.Gold => "Не хватает золота",
            TrollOrder.InventoryFull => "Инвентарь заполнен",
            TrollOrder.EmptySlot => "Слот пуст",
            _ => "Действие недоступно"
        };
    }
}
