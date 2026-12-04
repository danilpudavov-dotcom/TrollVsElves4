using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private static readonly Color Ink = new Color(.90f, .95f, .92f);
        private static readonly Color Panel = new Color(.09f, .16f, .17f, .95f);
        private static readonly Color ActionColor = new Color(.20f, .33f, .33f, .98f);
        private static readonly Color Accent = new Color(.62f, .89f, .67f);
        private readonly RectTransform canvas, world, bars, joystick, knob;
        private readonly GraphicRaycaster raycaster;
        private readonly Font font;
        private readonly Text role, stats, timer, instructions, detail, ending, repairLabel;
        private readonly GameObject palette, placementPanel, repair, results, swap;
        private readonly PointerSurface worldInput, stickInput, repairInput;
        private readonly Dictionary<int, BuildingBar> health = new Dictionary<int, BuildingBar>();
        private readonly List<int> removed = new List<int>();
        private readonly List<RaycastResult> hits = new List<RaycastResult>();

        public MatchHud(MatchController controller, MatchBalance balance, Transform root)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var obj = new GameObject("VS01 HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            obj.transform.SetParent(root, false);
            var physical = obj.GetComponent<RectTransform>();
            canvas = Rect("Safe area", physical);
            Stretch(canvas);
            canvas.gameObject.AddComponent<SafeViewport>();
            obj.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            raycaster = obj.GetComponent<GraphicRaycaster>();

            world = Block("World pointer surface", canvas, new Color(0, 0, 0, 0), true);
            Stretch(world);
            worldInput = world.gameObject.AddComponent<PointerSurface>();
            worldInput.Pressed = data => controller.BeginWorldPointer(data.position);
            worldInput.Dragged = data => controller.DragWorldPointer(data.position, data.delta);
            worldInput.Released = data => controller.SelectWorld(data.position);
            bars = Rect("Building health bars", canvas);
            Stretch(bars);

            var status = Dock(Block("Match status", canvas, Panel), new Vector2(0, 1),
                new Vector2(18, -16), new Vector2(330, 86), new Vector2(0, 1));
            role = TextAt(status, "Роль", 21, TextAnchor.MiddleLeft, 15, -8, 298, 30, Accent);
            stats = TextAt(status, "", 17, TextAnchor.MiddleLeft, 15, -42, 298, 33);
            var clock = Dock(Block("Clock", canvas, Panel), new Vector2(.5f, 1),
                new Vector2(0, -16), new Vector2(120, 48), new Vector2(.5f, 1));
            timer = Label(clock, "", 24, TextAnchor.MiddleCenter);
            Stretch(timer.rectTransform);
            swap = ButtonAt(canvas, "Сменить роль  [Tab]", new Vector2(1, 1), new Vector2(-18, -16),
                new Vector2(202, 48), new Vector2(1, 1), controller.Switch).gameObject;

            var guidance = Dock(Block("Controls and status", canvas, Panel), new Vector2(.5f, 1),
                new Vector2(0, -112), new Vector2(610, 72), new Vector2(.5f, 1));
            instructions = TextAt(guidance, "", 16, TextAnchor.MiddleCenter, 10, -3, 590, 28);
            detail = TextAt(guidance, "", 16, TextAnchor.MiddleCenter, 10, -31, 590, 37, Accent);

            joystick = Dock(Block("Joystick", canvas, new Color(.09f, .16f, .17f, .83f), true),
                new Vector2(0, 0), new Vector2(24, 25), new Vector2(140, 140), Vector2.zero);
            var caption = TextAt(joystick, "Движение", 13, TextAnchor.MiddleCenter, 0, -111, 140, 22);
            caption.color = Ink;
            knob = Dock(Block("Stick", joystick, Accent), new Vector2(.5f, .5f), Vector2.zero,
                new Vector2(42, 42), new Vector2(.5f, .5f));
            stickInput = joystick.gameObject.AddComponent<PointerSurface>();
            void MoveStick(PointerEventData data)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(joystick, data.position, null, out var point);
                Vector2 direction = Vector2.ClampMagnitude((point - joystick.rect.center) / 46, 1);
                knob.anchoredPosition = direction * 46;
                controller.SetJoystick(direction);
            }
            stickInput.Pressed = MoveStick;
            stickInput.Dragged = MoveStick;
            stickInput.Released = _ =>
            {
                knob.anchoredPosition = Vector2.zero;
                controller.SetJoystick(Vector2.zero);
            };

            var build = Dock(Block("Build palette", canvas, Panel), new Vector2(1, 0),
                new Vector2(-18, 19), new Vector2(322, 175), new Vector2(1, 0));
            palette = build.gameObject;
            TextAt(build, "Строительство", 17, TextAnchor.MiddleLeft, 12, -3, 298, 29, Accent);
            var kinds = new[] { BuildingKind.Wall, BuildingKind.Mine, BuildingKind.Archer, BuildingKind.Ice, BuildingKind.Magic, BuildingKind.Academy, BuildingKind.Workshop };
            for (int i = 0; i < kinds.Length; i++)
            {
                BuildingKind kind = kinds[i];
                ButtonAt(build, $"{Name(kind)}  ·  {balance.Building(kind).price}", new Vector2(0, 1),
                    new Vector2(12 + i % 2 * 151, -35 - i / 2 * 34), new Vector2(146, 30),
                    new Vector2(0, 1), () => controller.StartBuild(kind));
            }

            var placement = Dock(Block("Placement", canvas, Panel), new Vector2(1, 0),
                new Vector2(-18, 204), new Vector2(322, 51), new Vector2(1, 0));
            placementPanel = placement.gameObject;
            ButtonAt(placement, "Построить  [Enter]", new Vector2(0, 1), new Vector2(9, -7),
                new Vector2(175, 37), new Vector2(0, 1), controller.ConfirmBuild);
            ButtonAt(placement, "Отмена  [Esc]", new Vector2(1, 1), new Vector2(-9, -7),
                new Vector2(122, 37), new Vector2(1, 1), controller.CancelBuild);

            var repairArea = Dock(Block("Hold repair", canvas, ActionColor, true), new Vector2(1, 0),
                new Vector2(-18, 204), new Vector2(322, 47), new Vector2(1, 0));
            repair = repairArea.gameObject;
            repairLabel = Label(repairArea, "Ремонт · удерживать [R]", 17, TextAnchor.MiddleCenter);
            Stretch(repairLabel.rectTransform);
            repairInput = repair.AddComponent<PointerSurface>();


            CreateDevelopmentHud(controller, balance);
            CreateTrollHud(controller, balance);
            CreateWorldHud(controller);
            CreateBotHud(controller);
            CreatePlayerHud(controller, balance, root, kinds);

            var resultPanel = Dock(Block("Match result", canvas, Panel, true), new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(510, 154), new Vector2(.5f, .5f));
            results = resultPanel.gameObject;
            ending = TextAt(resultPanel, "", 24, TextAnchor.MiddleCenter, 10, -16, 490, 58, Accent);
            ButtonAt(resultPanel, "Новый матч", new Vector2(.5f, 0), new Vector2(0, 18),
                new Vector2(226, 45), new Vector2(.5f, 0), controller.Restart);
        }

        internal bool RepairHeld => repairInput.IsPressed || ringHoldInput?.IsPressed == true;

        public void ClearPointers()
        {
            worldInput.Cancel();
            stickInput.Cancel();
            repairInput.Cancel();
            ringHoldInput?.Cancel();
            knob.anchoredPosition = Vector2.zero;
        }

        public bool IsWorldPointer(EventSystem events, Vector2 position)
        {
            hits.Clear();
            raycaster.Raycast(new PointerEventData(events) { position = position }, hits);
            return hits.Count > 0 && hits[0].gameObject == world.gameObject;
        }

        public void Draw(MatchSimulation match, Camera camera, BuildingKind? kind, Placement? verdict,
            int selected, string notice, bool choosingWorkerTarget, Merchant? merchant, bool cameraFollows)
        {
            bool isElf = match.ActiveRole == Role.Elf;
            bool playing = match.Result == Outcome.Playing;
            var hero = match.ActiveHero;
            role.text = isElf ? (match.Map.FullMap ? $"Эльф {match.ActiveElf.Number} · осталось {match.RemainingElves}" : "Эльф")
                : $"Тролль · жизни {match.Lives}";
            stats.text = $"Здоровье {Math.Ceiling(hero.Hp)}     Золото {Math.Floor(hero.Gold)}";
            int time = (int)Math.Ceiling(match.Remaining);
            timer.text = $"{time / 60:00}:{time % 60:00}";
            palette.SetActive(playing && isElf && hero.Alive && match.HumanCanControl);
            placementPanel.SetActive(playing && kind.HasValue);
            repair.SetActive(playing && isElf && hero.Alive && match.HumanCanControl && !kind.HasValue);
            joystick.gameObject.SetActive(playing && hero.Alive && match.HumanCanControl);
            swap.SetActive(playing && match.Bots?.Mode != LocalMode.HumanElf && match.Bots?.Mode != LocalMode.HumanTroll);
            results.SetActive(!playing && playerController?.PlayerFlow != true);
            repairLabel.text = match.RepairTarget == MatchSimulation.NoTarget
                ? "Ремонт · удерживать [R]" : "Ремонт выполняется";

            instructions.text = isElf
                ? "WASD / стрелки · нажмите на здание, чтобы выбрать его для ремонта"
                : "Стрелки / джойстик · Q/W/E · торговцы у лагеря";
            var target = match.FindBuilding(selected);
            var worker = match.FindWorker(selected);
            DrawDevelopment(match, target, worker, playing && isElf, kind.HasValue);
            DrawTroll(match, camera, playing && !isElf, merchant);
            DrawWorld(match, cameraFollows, playing, kind.HasValue);
            DrawBots(match);
            if (playerController?.PlayerFlow == true)
            {
                swap.SetActive(false);
                aiToggle.gameObject.SetActive(false);
                aiPanel.gameObject.SetActive(false);
                aiDiagnostics.gameObject.SetActive(false);
            }
            DrawPlayerHud(match, target, playing, kind.HasValue);
            if (!playing) detail.text = "";
            else if (isElf && match.ActiveElf.Eliminated)
                detail.text = match.ViewHero == null ? "Ожидание живого союзника" : "Наблюдение за живым союзником";
            else if (!hero.Alive)
                detail.text = $"Возрождение через {Math.Max(0, Math.Ceiling(hero.RespawnAt - match.Elapsed))} с";
            else if (kind.HasValue)
                detail.text = verdict.HasValue ? $"{(verdict.Value == Placement.Allowed ? "✓" : "×")} {Name(kind.Value)} · {Reason(verdict.Value)}"
                    : $"{Name(kind.Value)} · укажите место на базе";
            else if (choosingWorkerTarget && string.IsNullOrEmpty(notice)) detail.text = "Выберите повреждённое здание для помощника · Esc — отмена";
            else if (!string.IsNullOrEmpty(notice)) detail.text = notice;
            else if (target != null) detail.text = $"{Name(target.Kind)} · ур. {target.Level} · {Math.Ceiling(target.Hp)}/{target.MaxHp} HP";
            else if (worker != null) detail.text = $"Помощник · {Math.Ceiling(worker.Hp)} HP";
            else detail.text = match.FindElf(selected)?.Hero.Alive == true ? "Цель · Эльф" : "";

            if (!playing)
                ending.text = match.Result switch
                {
                    Outcome.TrollDestroyedHall => match.Map.FullMap ? "Тролль победил · уничтожены все базы" : "Тролль победил · главное здание разрушено",
                    Outcome.TrollAtTimeout => "Тролль победил · к концу матча базы не осталось",
                    Outcome.ElfDefeatedTroll => "Эльф победил · тролль потерял три жизни",
                    _ => "Эльф победил · база устояла"
                };

            foreach (var building in match.Buildings)
            {
                if (!health.TryGetValue(building.Id, out var bar))
                {
                    bar = new BuildingBar(this, bars);
                    health.Add(building.Id, bar);
                }
                if (building.Ruin && isElf || !match.IsBuildingVisible(match.ActiveRole, building))
                    bar.Root.gameObject.SetActive(false);
                else bar.Display(canvas, camera, building, match.Elapsed, match.Map.SurfaceHeight(building.Area.center));
            }
            removed.Clear();
            foreach (var pair in health)
                if (match.FindBuilding(pair.Key) == null)
                {
                    pair.Value.Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(pair.Value.Root.gameObject);
                    removed.Add(pair.Key);
                }
            foreach (var id in removed) health.Remove(id);
        }

        public static string Name(BuildingKind kind) => kind switch
        {
            BuildingKind.Hall => "Главное здание",
            BuildingKind.Wall => "Стена",
            BuildingKind.Mine => "Рудник",
            BuildingKind.Archer => "Лучная башня",
            BuildingKind.Ice => "Ледяная башня",
            BuildingKind.Academy => "Академия",
            BuildingKind.Workshop => "Мастерская",
            _ => "Магич. башня"
        };

        public static string Reason(Placement verdict) => verdict switch
        {
            Placement.Allowed => "Можно построить",
            Placement.MatchEnded => "Матч завершён",
            Placement.WrongRole => "Строит только активный эльф",
            Placement.Dead => "Эльф возрождается",
            Placement.InvalidType => "Этот тип недоступен",
            Placement.OutsideBase => "Основание должно быть внутри базы",
            Placement.WallAtEntrance => "Стена ставится только на входе",
            Placement.SlotLimit => "Достигнут лимит построек",
            Placement.Occupied => "Клетки уже заняты",
            Placement.HeroInWay => "Персонаж занимает место стройки",
            Placement.NoBase => "Сначала займите базу",
            Placement.TutorialEnterBase => "Сначала войдите на базу",
            Placement.NoAttackRoute => "Нет доступного маршрута атаки",
            _ => "Недостаточно золота"
        };

        private sealed class BuildingBar
        {
            public RectTransform Root { get; }
            private readonly RectTransform fill;
            private readonly Text info;
            public BuildingBar(MatchHud hud, RectTransform parent)
            {
                Root = Dock(Block("Building health", parent, Panel), new Vector2(.5f, .5f),
                    Vector2.zero, new Vector2(104, 22), new Vector2(.5f, .5f));
                fill = Dock(Block("HP fill", Root, Accent), new Vector2(0, 0),
                    new Vector2(3, 3), new Vector2(98, 3), Vector2.zero);
                info = hud.TextAt(Root, "", 12, TextAnchor.MiddleCenter, 0, 0, 104, 16);
            }

            public void Display(RectTransform canvas, Camera camera, BuildingState building, double elapsed, float elevation)
            {
                var screen = camera.WorldToScreenPoint(MatchView.ToWorld(building.Area.center, building.Definition.height + .4f + elevation));
                bool visible = screen.z > 0 && screen.x > 0 && screen.x < Screen.width &&
                    screen.y > 0 && screen.y < Screen.height;
                Root.gameObject.SetActive(visible);
                if (!visible) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var position);
                Root.anchoredPosition = position;
                fill.sizeDelta = new Vector2(98 * (float)(building.Hp / building.MaxHp), 3);
                info.text = building.Complete(elapsed)
                    ? building.Upgrading ? $"Ул. {building.Level + 1} · {Math.Ceiling(building.UpgradeAt - elapsed)} с"
                        : $"Ур. {building.Level} · {Math.Ceiling(building.Hp)}/{building.MaxHp}"
                    : $"Стройка {Math.Ceiling(building.ReadyAt - elapsed)} с";
            }
        }

        private RectTransform ButtonAt(RectTransform parent, string text, Vector2 anchor, Vector2 position,
            Vector2 size, Vector2 pivot, Action accept)
        {
            var rect = Dock(Block(text, parent, ActionColor, true), anchor, position, size, pivot);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => { InterfaceAudio.Click(); accept(); });
            var label = Label(rect, text, 15, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            return rect;
        }

        private Text TextAt(RectTransform parent, string text, int size, TextAnchor alignment,
            float x, float y, float width, float height, Color? color = null)
        {
            var label = Label(parent, text, size, alignment);
            if (color.HasValue) label.color = color.Value;
            Dock(label.rectTransform, new Vector2(0, 1), new Vector2(x, y), new Vector2(width, height), new Vector2(0, 1));
            return label;
        }

        private Text Label(RectTransform parent, string text, int size, TextAnchor alignment)
        {
            var rect = Rect("Label", parent);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = Ink;
            label.text = text;
            label.raycastTarget = false;
            return label;
        }

        private static RectTransform Block(string name, RectTransform parent, Color color, bool input = false)
        {
            var rect = Rect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = input;
            return rect;
        }

        private static RectTransform Rect(string name, RectTransform parent)
        {
            var element = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            element.SetParent(parent, false);
            return element;
        }

        private static RectTransform Dock(RectTransform element, Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot)
        {
            element.anchorMin = anchor;
            element.anchorMax = anchor;
            element.pivot = pivot;
            element.anchoredPosition = position;
            element.sizeDelta = size;
            return element;
        }

        private static void Stretch(RectTransform element)
        {
            element.anchorMin = Vector2.zero;
            element.anchorMax = Vector2.one;
            element.offsetMin = Vector2.zero;
            element.offsetMax = Vector2.zero;
        }
    }
}
