using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private MatchController playerController;
        private RectTransform settingsUi, settingsCanvas, settingsSafe, buildWheel, tutorialPanel, communication, actionRing;
        private RectTransform openBuild, dashButton, spectatorButton, commsToggle;
        private Image playerHp;
        private Text tutorialText, teamMessage, alertText;
        private Button[] buildOptions;
        private Button ringUpgrade, ringRepair;
        private BuildingKind[] wheelKinds;
        private bool wheelOpen, commsOpen, pingArmed;
        private double pingUntil, alertUntil, messageUntil;
        private int lastAlertId;
        private bool lastAlertCritical;
        private double lastAlertDamage, nextAlertScan;
        private Vector2 pingPoint;
        private InputField chatInput;
        private PointerSurface ringHoldInput;
        private float appliedScale, appliedAlpha;

        private static readonly string[] TrollLessons =
        {
            "Пошевелите джойстик или используйте стрелки, чтобы пройти несколько шагов.",
            "Нажмите на рудник впереди и подойдите к нему. Тролль атакует автоматически.",
            "Останьтесь у рудника до следующего удара. Урон постройкам приносит золото.",
            "Нанесите ещё один удар. Урон постройкам повышает опыт тролля.",
            "Откройте «Навыки» и улучшите любую активную способность.",
            "Примените изученную способность. Для сокрушения подойдите к выбранной цели.",
            "Вернитесь в лагерь и купите предмет в одной из трёх секций лавки у точки появления.",
            "Вернитесь ко входу на базу и разрушьте стену.",
            "Пройдите на базу и разрушьте главное здание."
        };

        private static readonly string[] ElfLessons =
        {
            "Пошевелите джойстик или используйте WASD, чтобы пройти несколько шагов.",
            "Подойдите к воротам рядом и нажмите «Занять базу».",
            "Откройте «Строить», выберите рудник, укажите место внутри базы и подтвердите.",
            "Сначала войдите на базу. Затем выберите стену и подтвердите установку у входа.",
            "Постройте любую башню внутри базы. Разместите её ближе к входу.",
            "Выберите здание и нажмите «Улучшить». Дождитесь окончания работ.",
            "Подойдите к повреждённой стене, выберите её и удерживайте «Ремонт» или R.",
            "Постройте мастерскую, выберите её и создайте ремонтного помощника.",
            "Башни откроют огонь по троллю. Ваша задача — пережить учебную атаку."
        };

        private void CreatePlayerHud(MatchController controller, MatchBalance balance, Transform root, BuildingKind[] kinds)
        {
            playerController = controller;
            if (!controller.PlayerFlow) return;
            wheelKinds = kinds;
            var center = Vector2.one * .5f;
            var downRight = new Vector2(1, 0);
            var upRight = Vector2.one;
            ButtonAt(canvas, "Настройки", upRight, new Vector2(-18, -16),
                new Vector2(134, 45), upRight, () => ShowSettings(true));
            var statusRoot = (RectTransform)role.transform.parent;
            var healthTrack = Dock(Block("Health track", statusRoot, new Color(.04f, .08f, .10f)), Vector2.zero,
                new Vector2(15, 5), new Vector2(297, 8), Vector2.zero);
            playerHp = Dock(Block("Health", healthTrack, Accent), Vector2.zero,
                Vector2.zero, new Vector2(297, 8), Vector2.zero).GetComponent<Image>();

            openBuild = ButtonAt(canvas, "Строить", downRight, new Vector2(-18, 19),
                new Vector2(147, 54), downRight, () => wheelOpen = !wheelOpen);
            dashButton = ButtonAt(canvas, "Рывок", downRight, new Vector2(-180, 19),
                new Vector2(127, 54), downRight, controller.TouchDash);
            spectatorButton = ButtonAt(canvas, "Сменить союзника [Tab]", Vector2.right * .5f, new Vector2(0, 84),
                new Vector2(232, 48), Vector2.right * .5f, controller.Switch);

            buildWheel = Dock(Block("Круговое меню строительства", canvas, new Color(0, 0, 0, 0)), downRight,
                new Vector2(-22, 126), new Vector2(354, 334), downRight);
            ButtonAt(buildWheel, "Закрыть", center, Vector2.zero, new Vector2(104, 49), center, () => wheelOpen = false);
            buildOptions = new Button[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                var kind = kinds[i];
                float angle = (90f - 360f * i / kinds.Length) * Mathf.Deg2Rad;
                buildOptions[i] = ButtonAt(buildWheel, Name(kind), center,
                    new Vector2(Mathf.Cos(angle) * 115, Mathf.Sin(angle) * 130), new Vector2(94, 48), center,
                    () => { controller.StartBuild(kind); wheelOpen = false; }).GetComponent<Button>();
                buildOptions[i].GetComponentInChildren<Text>().fontSize = 12;
            }

            actionRing = Dock(Rect("Круговые действия постройки", canvas), downRight,
                new Vector2(-420, 184), new Vector2(160, 122), downRight);
            var middle = Dock(Block("Selected building", actionRing, Panel), center, Vector2.zero, new Vector2(33, 33), center);
            var selected = Label(middle, "◆", 19, TextAnchor.MiddleCenter);
            Stretch(selected.rectTransform);
            ringUpgrade = ButtonAt(actionRing, "Улучшить ↑", center, new Vector2(0, 46), new Vector2(124, 37),
                center, controller.UpgradeSelected).GetComponent<Button>();
            var ringHold = Dock(Block("Ремонт постройки", actionRing, ActionColor, true), center, new Vector2(0, -46),
                new Vector2(124, 37), center);
            Stretch(Label(ringHold, "Удерж. ремонт", 14, TextAnchor.MiddleCenter).rectTransform);
            ringHoldInput = ringHold.gameObject.AddComponent<PointerSurface>();


            tutorialPanel = Dock(Block("Урок", canvas, Panel), new Vector2(.5f, 0), new Vector2(-60, 20),
                new Vector2(545, 126), new Vector2(.5f, 0));
            tutorialText = TextAt(tutorialPanel, "", 17, TextAnchor.MiddleCenter, 10, -5, 525, 66);
            ButtonAt(tutorialPanel, "Начать заново", center, new Vector2(-168, -34), new Vector2(145, 39),
                center, controller.RestartTutorial);
            ButtonAt(tutorialPanel, "Пропустить", center, new Vector2(0, -34), new Vector2(145, 39),
                center, SceneFlow.Menu);
            ButtonAt(tutorialPanel, "В меню", center, new Vector2(168, -34), new Vector2(145, 39), center, SceneFlow.Menu);

            var top = new Vector2(.5f, 1);
            alertText = Label(Dock(Rect("Game alerts", canvas), top, new Vector2(0, -70),
                new Vector2(530, 34), top), "", 17, TextAnchor.MiddleCenter);
            alertText.color = new Color(1, .77f, .42f);
            Stretch(alertText.rectTransform);
            teamMessage = Label(Dock(Rect("Team message", canvas), Vector2.zero, new Vector2(24, 225),
                new Vector2(290, 40), Vector2.zero), "", 15, TextAnchor.MiddleLeft);
            Stretch(teamMessage.rectTransform);
            commsToggle = ButtonAt(canvas, "Чат и метки", Vector2.zero, new Vector2(216, 178),
                new Vector2(119, 36), Vector2.zero, () => commsOpen = !commsOpen);
            communication = Dock(Block("Командный чат", canvas, Panel, true), Vector2.zero, new Vector2(236, 224),
                new Vector2(253, 192), Vector2.zero);
            var field = Dock(Block("Сообщение", communication, ActionColor, true), new Vector2(0, 1),
                new Vector2(8, -8), new Vector2(237, 34), new Vector2(0, 1));
            chatInput = field.gameObject.AddComponent<InputField>();
            chatInput.targetGraphic = field.GetComponent<Image>();
            chatInput.textComponent = TextAt(field, "", 15, TextAnchor.MiddleLeft, 7, 0, 222, 34);
            chatInput.placeholder = TextAt(field, "Введите сообщение", 14, TextAnchor.MiddleLeft, 7, 0, 222, 34);
            chatInput.characterLimit = 64;
            ButtonAt(communication, "Отправить", center, new Vector2(0, 32), new Vector2(235, 29), center,
                () => { Post(chatInput.text); chatInput.text = ""; });
            ButtonAt(communication, "Нужна помощь", center, new Vector2(0, -1), new Vector2(235, 29), center,
                () => Post("Нужна помощь"));
            ButtonAt(communication, "Защищаем базу", center, new Vector2(0, -34), new Vector2(235, 29), center,
                () => Post("Защищаем базу"));
            ButtonAt(communication, "Поставить метку", center, new Vector2(0, -67), new Vector2(235, 29), center, () =>
            {
                pingArmed = true;
                commsOpen = false;
                Post("Выберите точку на мини-карте");
            });
            var mapInput = minimap.gameObject.AddComponent<PointerSurface>();
            minimap.GetComponent<Image>().raycastTarget = true;
            mapInput.Released = data =>
            {
                if (!pingArmed || !CanUseTeam || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    minimap, data.position, null, out var point) || !minimap.rect.Contains(point)) return;
                pingArmed = false;
                pingPoint = UnityEngine.Rect.PointToNormalized(minimap.rect, point);
                pingUntil = Time.unscaledTimeAsDouble + 12;
                Post("Метка поставлена");
            };
            settingsCanvas = InterfaceLayout.Canvas(root, 70, out settingsSafe);
            settingsCanvas.gameObject.SetActive(false);
            ringUpgrade.gameObject.SetActive(false);
        }

        private bool CanUseTeam { get; set; }
        internal bool Typing => chatInput != null && chatInput.isFocused;

        private void Post(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            teamMessage.text = message.Trim();
            messageUntil = Time.unscaledTimeAsDouble + 6;
        }

        internal void ShowSettings(bool visible)
        {
            if (settingsCanvas == null) return;
            playerController.Pause(visible);
            settingsCanvas.gameObject.SetActive(visible);
            if (!visible) return;
            if (settingsUi != null)
            {
                settingsUi.gameObject.SetActive(false);
                Object.Destroy(settingsUi.gameObject);
            }
            settingsUi = InterfaceLayout.Rect(settingsSafe, "Match settings");
            InterfaceLayout.Stretch(settingsUi);
            InterfaceLayout.Image(settingsUi, new Color(.025f, .065f, .075f, .99f), true);
            UiPreferences.Draw(settingsUi, () => ShowSettings(false), () => ShowSettings(true));
            InterfaceLayout.Button(settingsUi, "Выйти из матча", 0, -425, 320, 52, SceneFlow.Menu);
        }

        private void DrawPlayerHud(MatchSimulation match, BuildingState target, bool playing, bool placing)
        {
            if (playerController?.PlayerFlow != true) return;
            var hero = match.ActiveHero;
            bool elf = match.ActiveRole == Role.Elf;
            bool canAct = playing && hero.Alive && match.HumanCanControl;
            float max = elf ? developmentBalance.Hero(Role.Elf).hp : match.TrollAttributes.hp;
            playerHp.rectTransform.sizeDelta = new Vector2(297 * Mathf.Clamp01((float)hero.Hp / max), 8);

            palette.SetActive(false);
            if (!canAct || placing) wheelOpen = false;
            buildWheel.gameObject.SetActive(wheelOpen && elf);
            if (wheelOpen) repair.SetActive(false);
            openBuild.gameObject.SetActive(canAct && elf && !placing);
            dashButton.gameObject.SetActive(canAct && elf && !placing);
            spectatorButton.gameObject.SetActive(playing && elf && match.ActiveElf.Eliminated && match.ViewHero != null);
            if (wheelOpen)
            {
                var own = match.Buildings.Where(b => b.OwnerId == match.ActivePlayerId && !b.Ruin).ToArray();
                int towers = own.Count(b => b.Kind == BuildingKind.Archer || b.Kind == BuildingKind.Ice ||
                    b.Kind == BuildingKind.Magic);
                for (int i = 0; i < wheelKinds.Length; i++)
                {
                    var kind = wheelKinds[i];
                    int count = own.Count(b => b.Kind == kind);
                    int limit = kind == BuildingKind.Magic ? developmentBalance.MagicLimit :
                        kind == BuildingKind.Archer || kind == BuildingKind.Ice ? developmentBalance.TowerLimit : 1;
                    bool isTower = kind == BuildingKind.Magic || kind == BuildingKind.Archer || kind == BuildingKind.Ice;
                    int cost = developmentBalance.Building(kind).price;
                    bool allowed = match.ActiveElf.BaseId != 0 && hero.Gold >= cost && count < limit &&
                        (!isTower || towers < developmentBalance.TowerLimit);
                    ButtonLabel(buildOptions[i], $"{(allowed ? "◆" : "×")} {Name(kind)}\n{cost} зол. · {(isTower && kind != BuildingKind.Magic ? towers : count)}/{limit}", allowed);
                }
            }

            bool contextVisible = !wheelOpen && canAct && elf && !placing && target != null &&
                target.OwnerId == match.ActivePlayerId && !target.Ruin;
            actionRing.gameObject.SetActive(contextVisible);
            if (contextVisible)
                ringUpgrade.interactable = match.CheckUpgrade(Role.Elf, target.Id) == DevelopmentStatus.Allowed;
            if (contextVisible || wheelOpen) context.gameObject.SetActive(contextVisible);

            var mission = playerController.Mission;
            tutorialPanel.gameObject.SetActive(mission != null);
            if (mission != null)
            {
                tutorialPanel.anchoredPosition = new Vector2(elf ? -60 : -115, 20);
                tutorialText.text = mission.Complete ? "Обучение завершено"
                    : !playing ? "Миссия прервана. Нажмите «Начать заново»"
                    : $"{mission.Step + 1} / 9   {(elf ? ElfLessons : TrollLessons)[mission.Step]}";
            }

            CanUseTeam = canAct && elf && match.Map.FullMap && mission == null;
            communication.gameObject.SetActive(CanUseTeam && commsOpen);
            commsToggle.gameObject.SetActive(CanUseTeam);
            double now = Time.unscaledTimeAsDouble;
            teamMessage.gameObject.SetActive(CanUseTeam && now < messageUntil && !teamOpen);
            if (match.Map.FullMap && elf)
            {
                var bounds = match.Map.Bounds;
                MiniMarker(match.Map, int.MaxValue, bounds.min + Vector2.Scale(bounds.size, pingPoint),
                    new Vector2(12, 12), new Color(1, .73f, .18f), CanUseTeam && now < pingUntil);
            }
            if (CanUseTeam && now >= nextAlertScan)
            {
                nextAlertScan = now + .3;
                foreach (var b in match.Buildings)
                {
                    bool critical = b.Hp < b.MaxHp * .3;
                    if (b.OwnerId != match.ActivePlayerId || b.Ruin || match.Elapsed - b.LastHitAt > 1 ||
                        b.Id == lastAlertId && b.LastHitAt <= lastAlertDamage + 8 && (!critical || lastAlertCritical)) continue;
                    lastAlertId = b.Id;
                    lastAlertDamage = b.LastHitAt;
                    lastAlertCritical = critical;
                    alertText.text = critical ? $"Критическое состояние · {Name(b.Kind)}"
                        : $"Вашу постройку атакуют · {Name(b.Kind)}";
                    alertUntil = now + 4;
                    InterfaceAudio.Alert(critical);
                    break;
                }
            }
            alertText.gameObject.SetActive(CanUseTeam && now < alertUntil);
            if (appliedScale != UiPreferences.Scale || appliedAlpha != UiPreferences.Alpha)
            {
                appliedScale = UiPreferences.Scale;
                appliedAlpha = UiPreferences.Alpha;
                AdaptButtons(joystick, openBuild, dashButton, (RectTransform)repair.transform, trollBar);
            }
        }

        private static void AdaptButtons(params RectTransform[] controls)
        {
            float scale = UiPreferences.Scale;
            float alpha = UiPreferences.Alpha;
            foreach (var control in controls)
            {
                control.localScale = Vector3.one * scale;
                if (!control.TryGetComponent<CanvasGroup>(out var group)) group = control.gameObject.AddComponent<CanvasGroup>();
                group.alpha = alpha;
            }
        }
    }
}
