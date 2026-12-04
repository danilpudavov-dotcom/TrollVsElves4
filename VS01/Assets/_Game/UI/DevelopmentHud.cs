using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private RectTransform baseToggle, basePanel, context;
        private Button massUpgrade, upgrade, train, assignTarget, autoTarget;
        private Text baseSummary, contextTitle, contextState;
        private Button[] researchButtons, buildingRows;
        private int[] rowIds;
        private bool baseOpen;
        private MatchBalance developmentBalance;

        private void CreateDevelopmentHud(MatchController controller, MatchBalance balance)
        {
            developmentBalance = balance;
            var topLeft = new Vector2(0, 1);
            var bottomRight = new Vector2(1, 0);
            baseToggle = ButtonAt(canvas, "Состояние базы", topLeft, new Vector2(18, -106),
                new Vector2(220, 32), topLeft, () => baseOpen = !baseOpen);
            basePanel = Dock(Block("Base overview", canvas, Panel, true), topLeft, new Vector2(18, -144),
                new Vector2(220, 82), topLeft);
            baseSummary = TextAt(basePanel, "", 14, TextAnchor.MiddleLeft, 9, -4, 202, 25, Accent);
            massUpgrade = ButtonAt(basePanel, "Улучшить доступные", topLeft, new Vector2(8, -31),
                new Vector2(204, 28), topLeft, controller.UpgradeBase).GetComponent<Button>();
            buildingRows = new Button[balance.TowerLimit + 5];
            rowIds = new int[buildingRows.Length];
            for (int i = 0; i < buildingRows.Length; i++)
            {
                int row = i;
                buildingRows[i] = ButtonAt(basePanel, "", topLeft, new Vector2(8, -65 - 22 * i),
                    new Vector2(204, 21), topLeft, () => controller.SelectTarget(rowIds[row])).GetComponent<Button>();
            }

            context = Dock(Block("Building development", canvas, Panel, true), bottomRight,
                new Vector2(-18, 264), new Vector2(322, 100), bottomRight);
            contextTitle = TextAt(context, "", 17, TextAnchor.MiddleLeft, 9, -4, 302, 26, Accent);
            contextState = TextAt(context, "", 14, TextAnchor.MiddleLeft, 9, -28, 302, 24);
            upgrade = ContextButton("Улучшить", 0, controller.UpgradeSelected);
            researchButtons = new Button[Enum.GetValues(typeof(ResearchKind)).Length];
            for (int i = 0; i < researchButtons.Length; i++)
            {
                var technology = (ResearchKind)i;
                researchButtons[i] = ContextButton(ResearchName(technology), i, () => controller.Research(technology));
            }
            train = ContextButton("Создать помощника", 1, controller.TrainWorker);
            assignTarget = ContextButton("Назначить цель", 0, controller.ChooseWorkerTarget);
            autoTarget = ContextButton("Авторемонт", 1, controller.ClearWorkerTarget);
        }

        private Button ContextButton(string label, int row, Action action) =>
            ButtonAt(context, label, new Vector2(0, 1), new Vector2(9, -55 - 31 * row),
                new Vector2(304, 28), new Vector2(0, 1), action).GetComponent<Button>();

        private void DrawDevelopment(MatchSimulation match, BuildingState building, WorkerState worker,
            bool showElf, bool placing)
        {
            baseToggle.gameObject.SetActive(showElf);
            basePanel.gameObject.SetActive(showElf && baseOpen);
            bool enabled = showElf && match.Elf.Alive && !placing;
            if (showElf && baseOpen)
            {
                var owned = match.Buildings.Where(item => item.OwnerId == match.ActiveElf.Id && !item.Ruin).ToArray();
                bool detailed = playerController?.PlayerFlow == true;
                int offset = detailed ? 54 : 0;
                var mine = owned.FirstOrDefault(b => b.Kind == BuildingKind.Mine && b.Complete(match.Elapsed));
                int towers = owned.Count(b => b.Kind == BuildingKind.Archer || b.Kind == BuildingKind.Ice || b.Kind == BuildingKind.Magic);
                int income = mine == null ? 0 : developmentBalance.MineGoldPerMinute(mine.Level);
                baseSummary.text = detailed
                    ? $"Золото {Math.Floor(match.Elf.Gold)}   +{income} / мин\nБашни {towers}/{developmentBalance.TowerLimit}   Помощники {match.OwnedWorkerCount}/{match.WorkerCapacity}\n{(match.ActiveResearch.HasValue ? ResearchName(match.ActiveResearch.Value) : "Исследования свободны")}"
                    : $"Постройки {owned.Length}   Помощники {match.OwnedWorkerCount}/{match.WorkerCapacity}";
                baseSummary.rectTransform.sizeDelta = new Vector2(202, 25 + offset);
                ((RectTransform)massUpgrade.transform).anchoredPosition = new Vector2(8, -31 - offset);
                bool available = false;
                for (int i = 0; i < buildingRows.Length; i++)
                {
                    ((RectTransform)buildingRows[i].transform).anchoredPosition = new Vector2(8, -65 - offset - 22 * i);
                    bool exists = i < owned.Length;
                    buildingRows[i].gameObject.SetActive(exists);
                    if (!exists) continue;
                    var item = owned[i];
                    rowIds[i] = item.Id;
                    string status = item.Upgrading ? " ↑" : item.Complete(match.Elapsed) ? "" : " • стройка";
                    ButtonLabel(buildingRows[i], $"{Name(item.Kind)} · {item.Level}{status}", enabled);
                    available |= match.CheckUpgrade(Role.Elf, item.Id) == DevelopmentStatus.Allowed;
                }
                massUpgrade.interactable = enabled && available;
                basePanel.sizeDelta = new Vector2(220, 72 + offset + 22 * owned.Length);
            }

            bool showContext = enabled && (building?.OwnerId == match.ActiveElf.Id || worker?.OwnerId == match.ActiveElf.Id);
            context.gameObject.SetActive(showContext);
            if (!showContext) return;

            bool academy = building?.Kind == BuildingKind.Academy;
            bool workshop = building?.Kind == BuildingKind.Workshop;
            BuildingUpgrade next = default;
            bool upgradeable = building != null && developmentBalance.TryUpgrade(building.Kind, building.Level + 1, out next);
            upgrade.gameObject.SetActive(upgradeable || workshop);
            train.gameObject.SetActive(workshop);
            assignTarget.gameObject.SetActive(worker != null);
            autoTarget.gameObject.SetActive(worker != null);
            foreach (var button in researchButtons) button.gameObject.SetActive(academy);
            context.sizeDelta = new Vector2(322, academy ? 185 : workshop || worker != null ? 123 : upgradeable ? 92 : 56);

            if (worker != null)
            {
                var destination = match.FindBuilding(worker.ManualTarget != MatchSimulation.NoTarget ? worker.ManualTarget : worker.Target);
                contextTitle.text = $"Помощник · {Math.Ceiling(worker.Hp)} HP";
                contextState.text = destination == null ? "Ожидает повреждённую постройку"
                    : $"{(worker.Repairing ? "Ремонтирует" : "Цель")} · {Name(destination.Kind)}";
                autoTarget.interactable = worker.ManualTarget != MatchSimulation.NoTarget;
                return;
            }

            contextTitle.text = $"{Name(building.Kind)} · ур. {building.Level} / {developmentBalance.MaxLevel(building.Kind)}";
            contextState.text = building.Upgrading ? $"Улучшение · {Seconds(building.UpgradeAt, match.Elapsed)}"
                : !building.Complete(match.Elapsed) ? $"Стройка · {Seconds(building.ReadyAt, match.Elapsed)}"
                : building.Kind == BuildingKind.Mine ? $"Доход {developmentBalance.MineGoldPerMinute(building.Level)} золота / мин"
                : $"HP {Math.Ceiling(building.Hp)}/{building.MaxHp}  ·  Броня {building.Armor}";
            if (upgradeable)
                DevelopmentButton(upgrade, $"Улучшить до {next.level} · {next.price} зол. · {next.seconds:0.#} с",
                    match.CheckUpgrade(Role.Elf, building.Id));
            else if (workshop)
                ButtonLabel(upgrade, "Максимальный уровень мастерской", false);

            if (workshop)
            {
                if (building.Complete(match.Elapsed))
                    contextState.text = $"Помощники {match.OwnedWorkerCount}/{match.WorkerCapacity}";
                if (building.Upgrading)
                    contextState.text += $" · улучшение {Seconds(building.UpgradeAt, match.Elapsed)}";
                var status = match.CheckTrainWorker(Role.Elf, building.Id);
                if (match.WorkerReadyAt > 0)
                    ButtonLabel(train, match.WorkerReadyAt > match.Elapsed
                        ? $"Создание · {Seconds(match.WorkerReadyAt, match.Elapsed)}" : "Ожидает свободный выход", false);
                else DevelopmentButton(train, $"Создать помощника · {developmentBalance.Worker.price} зол.", status);
            }
            if (academy)
            {
                for (int i = 0; i < researchButtons.Length; i++)
                {
                    var kind = (ResearchKind)i;
                    var definition = developmentBalance.Research(kind);
                    var status = match.CheckResearch(Role.Elf, building.Id, kind);
                    string unit = kind == ResearchKind.TowerDamage || kind == ResearchKind.RepairSpeed ? "%" : "";
                    string name = playerController?.PlayerFlow == true ? $"{ResearchName(kind)} +{definition.bonus}{unit}" : ResearchName(kind);
                    if (match.ActiveResearch == kind)
                        ButtonLabel(researchButtons[i], $"{name} · {Seconds(match.ResearchReadyAt, match.Elapsed)}", false);
                    else if (match.Researched(kind))
                        ButtonLabel(researchButtons[i], $"{name} · изучено", false);
                    else DevelopmentButton(researchButtons[i], $"{name} · {definition.price} зол.", status);
                }
            }
        }

        private static string Seconds(double deadline, double now) => $"{Math.Max(0, Math.Ceiling(deadline - now))} с";

        private static void DevelopmentButton(Button button, string label, DevelopmentStatus status)
        {
            string suffix = status switch
            {
                DevelopmentStatus.InsufficientGold => " / мало золота",
                DevelopmentStatus.NotReady => " / стройка",
                DevelopmentStatus.Capacity => " / лимит",
                DevelopmentStatus.Busy => " / занято",
                _ => ""
            };
            ButtonLabel(button, label + suffix, status == DevelopmentStatus.Allowed);
        }

        private static void ButtonLabel(Button button, string label, bool enabled)
        {
            button.GetComponentInChildren<Text>().text = label;
            button.interactable = enabled;
        }

        private static string ResearchName(ResearchKind kind) => kind switch
        {
            ResearchKind.TowerDamage => "Урон башен",
            ResearchKind.WallHealth => "Здоровье стены",
            ResearchKind.BuildingArmor => "Броня зданий",
            _ => "Скорость ремонта"
        };

        public static string Reason(DevelopmentStatus status) => status switch
        {
            DevelopmentStatus.Allowed => "Команда принята",
            DevelopmentStatus.MatchEnded => "Матч завершён",
            DevelopmentStatus.WrongRole => "Команда доступна эльфу",
            DevelopmentStatus.Dead => "Эльф возрождается",
            DevelopmentStatus.InvalidTarget => "Выберите подходящую цель",
            DevelopmentStatus.NotReady => "Дождитесь окончания стройки",
            DevelopmentStatus.Busy => "Действие уже выполняется",
            DevelopmentStatus.MaxLevel => "Достигнут максимальный уровень",
            DevelopmentStatus.InsufficientGold => "Недостаточно золота",
            DevelopmentStatus.Capacity => "Достигнут лимит помощников",
            DevelopmentStatus.AlreadyResearched => "Уже изучено",
            DevelopmentStatus.InvalidResearch => "Исследование недоступно",
            _ => "Выберите повреждённое здание"
        };
    }
}
