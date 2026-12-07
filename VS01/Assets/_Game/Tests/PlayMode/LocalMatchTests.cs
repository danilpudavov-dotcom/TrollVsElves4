using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Vs01
{
    public sealed class LocalMatchTests
    {
        private Keyboard keyboard;
        private Mouse mouse;
        private Touchscreen screen;
        private int touchId;
        private bool previousRunInBackground;
        private InputSettings.BackgroundBehavior previousBackgroundBehavior;
        private InputSettings.EditorInputBehaviorInPlayMode previousEditorInputBehavior;

        [SetUp]
        public void AllowSyntheticInputInBatchMode()
        {
            previousRunInBackground = Application.runInBackground;
            previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
            previousEditorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        [TearDown]
        public void RemoveDevices()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (screen != null && screen.added) InputSystem.RemoveDevice(screen);
            InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
            InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
            Application.runInBackground = previousRunInBackground;
        }

        [UnityTest]
        public IEnumerator A01_A03_TestArenaLoadsAndRoleSwitchClearsHeldKeyboard()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("TestArena");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("TestArena"));
            yield return null;

            var elf = Find("Elf").transform;
            var troll = Find("Troll").transform;
            var trollVisual = troll.Find("Visual");
            Assert.That(trollVisual, Is.Not.Null);
            Assert.That(trollVisual.GetComponentsInChildren<Renderer>().Length, Is.GreaterThan(0));
            Assert.That(trollVisual.Find("Troll_Game") != null || trollVisual.Find("Troll_Animated") != null,
                Is.True, "The match must instantiate the imported Troll visual.");
            var initial = elf.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.UpArrow));
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(Vector3.Distance(elf.position, initial), Is.GreaterThan(.2f));
            var trollStart = troll.position;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.UpArrow, Key.Tab));
            yield return new WaitForSecondsRealtime(.2f);
            var positionOnSwap = elf.position;
            Assert.That(troll.position, Is.EqualTo(trollStart));
            Assert.That(Find("Match status").GetComponentInChildren<Text>().text, Does.Contain("Тролль"));
            var cameraPoint = Camera.main.WorldToViewportPoint(new Vector3(troll.position.x, 0, troll.position.z));
            Assert.That(cameraPoint.x, Is.EqualTo(.5f).Within(.001));
            Assert.That(cameraPoint.y, Is.EqualTo(.5f).Within(.001));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.UpArrow));
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(Vector3.Distance(troll.position, trollStart), Is.GreaterThan(.2f));
            var trollDirection = (troll.position - trollStart).normalized;
            Assert.That(Vector3.Dot(trollVisual.forward, trollDirection), Is.GreaterThan(.9f));
            Assert.That(elf.position, Is.EqualTo(positionOnSwap));
        }

        [UnityTest]
        public IEnumerator A03_A04_TouchBuildsUsesJoystickAndHoldsRepair_MouseSelectsAndRoleSwitchCancelsPreview()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            mouse = InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync("TestArena");
            yield return null;
            Canvas.ForceUpdateCanvases();

            yield return TouchTap(ScreenCenter("Лучная башня  ·  40"));
            Vector2 location = Camera.main.WorldToScreenPoint(new Vector3(10, 0, 4));
            int id = ++touchId;
            QueueTouch(id, location + new Vector2(12, 12), TouchPhase.Began);
            yield return null;
            QueueTouch(id, location, TouchPhase.Moved);
            yield return null;
            QueueTouch(id, location, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.That(Find("Placement preview").GetComponent<Renderer>().sharedMaterial.color.a, Is.LessThan(1));
            Assert.That(Find("Placement preview").transform.position.x, Is.EqualTo(10).Within(.01));
            yield return TouchTap(ScreenCenter("Построить  [Enter]"));
            var archer = Find("Лучная башня").transform;
            Assert.That(archer.position, Is.EqualTo(new Vector3(10, 0, 4)));
            Assert.That(archer.localScale, Is.EqualTo(Vector3.one));
            Assert.That(archer.Find("Visual").localScale, Is.EqualTo(new Vector3(4, 9, 4)));
            Assert.That(archer.Find("Collision").GetComponent<BoxCollider>().size, Is.EqualTo(new Vector3(4, 9, 4)));
            StringAssert.Contains("110", Find("Match status").GetComponentsInChildren<Text>()[1].text);

            Vector2 hall = Camera.main.WorldToScreenPoint(new Vector3(0, 5, 6));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = hall }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = hall });
            yield return null;
            yield return null;
            Assert.That(Find("Selection marker"), Is.Not.Null);

            var repair = ScreenCenter("Hold repair");
            int repairId = ++touchId;
            QueueTouch(repairId, repair, TouchPhase.Began);
            yield return new WaitForSecondsRealtime(.16f);
            Assert.That(Find("Hold repair").GetComponentInChildren<Text>().text, Is.EqualTo("Ремонт выполняется"));
            QueueTouch(repairId, repair, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.That(Find("Hold repair").GetComponentInChildren<Text>().text, Does.Contain("удерживать"));

            var elf = Find("Elf").transform;
            var position = elf.position;
            var joystick = ScreenCenter("Joystick") + new Vector2(27, 0);
            int stickId = ++touchId;
            QueueTouch(stickId, joystick, TouchPhase.Began);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(Vector3.Distance(elf.position, position), Is.GreaterThan(.1f));
            QueueTouch(stickId, joystick, TouchPhase.Ended);
            yield return null;
            yield return null;
            position = elf.position;
            yield return new WaitForSecondsRealtime(.16f);
            Assert.That(elf.position, Is.EqualTo(position));

            yield return TouchTap(ScreenCenter("Стена  ·  15"));
            Assert.That(Find("Placement preview"), Is.Not.Null);
            yield return TouchTap(ScreenCenter("Сменить роль  [Tab]"));
            Assert.That(GameObject.Find("Placement preview"), Is.Null);
            Assert.That(GameObject.Find("Placement"), Is.Null);
            Assert.That(Find("Match status").GetComponentInChildren<Text>().text, Does.Contain("Тролль"));
        }

        [UnityTest]
        public IEnumerator VS02_BasePanelControlsUpgradesWorkshopAndAcademy()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            yield return SceneManager.LoadSceneAsync("TestArena");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var controller = Object.FindAnyObjectByType<MatchController>();
            var field = typeof(MatchController).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic);
            var match = (MatchSimulation)field.GetValue(controller);

            yield return TouchTap(ScreenCenter("Мастерская  ·  45"));
            var projected = Camera.main.WorldToScreenPoint(new Vector3(11, 0, 5));
            yield return TouchTap(projected);
            yield return TouchTap(ScreenCenter("Построить  [Enter]"));
            var workshop = match.Buildings.Single(building => building.Kind == BuildingKind.Workshop);
            Assert.That(workshop.Area.size, Is.EqualTo(new Vector2(6, 6)));
            match.Advance(7);
            yield return TouchTap(ScreenCenter("Состояние базы"));
            yield return TouchTap(ControlCenter("Base overview", "Мастерская · 1"));
            yield return TouchTap(ScreenCenter("Улучшить"));
            Assert.That(workshop.Upgrading);
            match.Advance(7);
            yield return null;
            Assert.That(workshop.Level, Is.EqualTo(2));
            Assert.That(Find("Мастерская").transform.Find("Visual").localScale, Is.EqualTo(new Vector3(6, 7, 6)));
            yield return TouchTap(ScreenCenter("Создать помощника"));
            match.Advance(5.1);
            yield return null;
            Assert.That(match.Workers.Count, Is.EqualTo(1));
            Assert.That(Find("Помощник").transform.Find("Visual").localScale, Is.EqualTo(new Vector3(1, 1.5f, 1)));

            Assert.That(match.Build(Role.Elf, BuildingKind.Mine, new Vector2Int(-8, 1)), Is.EqualTo(Placement.Allowed));
            match.Advance(165);
            Assert.That(match.Build(Role.Elf, BuildingKind.Academy, new Vector2Int(4, -5)), Is.EqualTo(Placement.Allowed));
            match.Advance(6);
            yield return null;
            yield return TouchTap(ControlCenter("Base overview", "Академия · 1"));
            yield return TouchTap(ScreenCenter("Здоровье стены"));
            Assert.That(match.ActiveResearch, Is.EqualTo(ResearchKind.WallHealth));
            Assert.That(Find("Броня зданий").GetComponent<Button>().interactable, Is.False);
            match.Advance(7);
            yield return null;
            Assert.That(match.Researched(ResearchKind.WallHealth));
        }

        [UnityTest]
        public IEnumerator VS03_TrollLearnsCastsAndTradesUsingTheHud()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            keyboard = InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("TestArena");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var controller = Object.FindAnyObjectByType<MatchController>();
            var field = typeof(MatchController).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic);
            var match = (MatchSimulation)field.GetValue(controller);
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, match.Map.WallCell), Is.EqualTo(Placement.Allowed));
            yield return TouchTap(ScreenCenter("Сменить роль  [Tab]"));
            match.Move(Role.Troll, Vector2.up);
            match.Advance(9);
            match.Move(Role.Troll, Vector2.zero);
            Assert.That(match.TrollLevel, Is.GreaterThanOrEqualTo(2));
            Assert.That(match.Troll.Gold, Is.EqualTo(40).Within(1e-8));
            yield return null;
            yield return TouchTap(ScreenCenter("Навыки"));
            yield return TouchTap(ScreenCenter("Изучить W"));
            Assert.That(match.SkillLevel(TrollAbility.Quake), Is.EqualTo(1));
            yield return TouchTap(ScreenCenter("Изучить E"));
            Assert.That(match.SkillLevel(TrollAbility.Fury), Is.EqualTo(1));
            yield return TouchTap(ScreenCenter("Навыки"));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSecondsRealtime(.18f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(match.TrollMana, Is.LessThan(80));
            Assert.That(match.CooldownUntil(TrollAbility.Quake), Is.GreaterThan(match.Elapsed));
            yield return TouchTap(ScreenCenter("E"));
            yield return new WaitForSecondsRealtime(.12f);
            Assert.That(match.FuryUntil, Is.GreaterThan(match.Elapsed));
            Assert.That(match.TrollMana, Is.LessThan(55));

            match.Map.TryMerchant(Merchant.Shaman, out var market);
            double distance = match.Troll.Position.y - (market.y + 2);
            match.Move(Role.Troll, Vector2.down);
            match.Advance(distance / match.TrollAttributes.speed + .01);
            match.Move(Role.Troll, Vector2.zero);
            yield return null;
            var counter = Find("Зелья и тотемы").transform.position + Vector3.up * 1.4f;
            yield return TouchTap(Camera.main.WorldToScreenPoint(counter));
            Assert.That(Find("Общий рынок"), Is.Not.Null);
            Assert.That(match.CheckPurchase(Role.Troll, Merchant.Shaman, "shaman_totem"), Is.EqualTo(TrollOrder.Allowed));
            yield return TouchTap(ControlPrefixCenter("Общий рынок", "Тотем родника"));
            Assert.That(match.Inventory[0], Is.EqualTo("shaman_totem"));
            Assert.That(match.Troll.Gold, Is.EqualTo(10).Within(1e-8));
            yield return TouchTap(ScreenCenter("Слот 1"));
            yield return TouchTap(ScreenCenter("Продать выбранный предмет"));
            Assert.That(match.Inventory[0], Is.Null);
            Assert.That(match.Troll.Gold, Is.EqualTo(25).Within(1e-8));
        }

        [UnityTest]
        public IEnumerator VS04_GameMapClaimsPlotsCyclesPlayersAndFiltersVisibleObjects()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            yield return SceneManager.LoadSceneAsync("GameMap");
            for (int i = 0; i < 20 && SceneManager.GetActiveScene().name != "GameMap"; i++) yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("GameMap"));
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var field = typeof(MatchController).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic);
            var match = (MatchSimulation)field.GetValue(controller);
            Assert.That(match.Map.FullMap);
            Assert.That(match.Elves.Count, Is.EqualTo(5));
            Assert.That(match.Buildings, Is.Empty);
            Assert.That(GameObject.Find("Troll"), Is.Null);
            Assert.That(GameObject.Find("Map marker -2"), Is.Null);
            var west = match.Map.Plots[3];
            SetPosition(match.Elf, west.Gate + west.ExitDirection * 3);
            yield return null;
            yield return TouchTap(ScreenCenter("Занять базу"));
            Assert.That(match.ActiveElf.BaseId, Is.EqualTo(west.Id));
            Assert.That(match.ActiveElf.Hall.OwnerId, Is.EqualTo(match.ActivePlayerId));
            Assert.That(Find("Главное здание").transform.position.y, Is.EqualTo(3));

            float zoom = Camera.main.orthographicSize;
            yield return TouchTap(ScreenCenter("+"));
            Assert.That(Camera.main.orthographicSize, Is.LessThan(zoom));
            yield return TouchTap(ScreenCenter("Камера"));
            Assert.That(Find("Камера").GetComponentInChildren<Text>().text, Is.EqualTo("Свободно"));

            for (int i = 0; i < 5; i++) yield return TouchTap(ScreenCenter("Сменить роль  [Tab]"));
            Assert.That(match.ActivePlayerId, Is.EqualTo(MatchSimulation.TrollId));
            Assert.That(GameObject.Find("Главное здание"), Is.Null);
            SetPosition(match.Troll, west.Bounds.center + Vector2.right * 8);
            yield return null;
            yield return null;
            Assert.That(Find("Главное здание"), Is.Not.Null);
            yield return TouchTap(ScreenCenter("Сменить роль  [Tab]"));
            Assert.That(Find("Map marker -2"), Is.Not.Null);
            SetPosition(match.Troll, match.Map.TrollSpawn);
            yield return null;
            yield return null;
            Assert.That(GameObject.Find("Map marker -2"), Is.Null);

            var directory = System.Environment.GetEnvironmentVariable("VS04_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(directory))
            {
                Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
                var east = match.Map.Plots[7];
                SetPosition(match.Elves[1].Hero, east.Gate + east.ExitDirection * 3);
                Assert.That(match.Claim(match.Elves[1].Id, east.Id), Is.EqualTo(ClaimStatus.Allowed));
                yield return null;
                System.IO.Directory.CreateDirectory(directory);
                var camera = Camera.main;
                CaptureView(camera, directory, "overview", new Vector3(0, 0, 0), Quaternion.Euler(90, 0, 0), 124, 190);
                CaptureView(camera, directory, "west-approach", new Vector3(west.Bounds.center.x, 2, west.Bounds.center.y),
                    Quaternion.Euler(38, 118, 0), 28, 73);
                CaptureView(camera, directory, "east-approach", new Vector3(east.Bounds.center.x, 2, east.Bounds.center.y),
                    Quaternion.Euler(38, 20, 0), 28, 73);
            }
        }

        [UnityTest]
        public IEnumerator VS05_ModeMenuHandsOffControlWithoutRestartingTheMatch()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var field = typeof(MatchController).GetField("match", BindingFlags.Instance | BindingFlags.NonPublic);
            var match = (MatchSimulation)field.GetValue(controller);
            var originalElf = match.Elf;
            yield return TouchTap(ScreenCenter("Режим ИИ"));
            yield return TouchTap(ScreenCenter("Играть за тролля"));
            Assert.That(match.Bots.Mode, Is.EqualTo(LocalMode.HumanTroll));
            Assert.That(match.HumanCanControl);
            Assert.That(Find("Match status").GetComponentInChildren<Text>().text, Does.Contain("Тролль"));

            yield return TouchTap(ScreenCenter("Режим ИИ"));
            yield return TouchTap(ScreenCenter("Играть за эльфа"));
            Assert.That(match.Bots.Mode, Is.EqualTo(LocalMode.HumanElf));
            Assert.That(match.Elf, Is.SameAs(originalElf));

            yield return TouchTap(ScreenCenter("Режим ИИ"));
            yield return TouchTap(ScreenCenter("Автоматический матч"));
            Assert.That(match.Bots.Mode, Is.EqualTo(LocalMode.Automatic));
            Assert.That(match.HumanCanControl, Is.False);
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(match.Bots.Decisions, Is.GreaterThan(0));

            yield return TouchTap(ScreenCenter("Режим ИИ"));
            yield return TouchTap(ScreenCenter("Ручной режим"));
            Assert.That(match.Bots.Mode, Is.EqualTo(LocalMode.Manual));
            Assert.That(match.HumanCanControl);
            Assert.That(match.Elf, Is.SameAs(originalElf));
        }

        [UnityTest]
        public IEnumerator VS06_BootstrapLobbyBothRolesResultsAndReplay()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            yield return SceneManager.LoadSceneAsync("Bootstrap");
            yield return WaitForScene("MainMenu");
            yield return TouchTap(ScreenCenter("Играть"));
            Assert.That(Find("PvP · доступно в VS07").GetComponent<Button>().interactable, Is.False);
            yield return TouchTap(ScreenCenter("PvE"));
            yield return WaitForScene("Lobby");
            yield return TouchTap(ScreenCenter("Тролль"));
            yield return TouchTap(ScreenCenter("Сложная"));
            yield return TouchTap(ScreenCenter("Начать матч"));
            yield return WaitForScene("GameMap");
            var first = CurrentSimulation();
            Assert.That(first.ActiveRole, Is.EqualTo(Role.Troll));
            Assert.That(first.Bots.Mode, Is.EqualTo(LocalMode.HumanTroll));
            Assert.That(first.Bots.Difficulty, Is.EqualTo(BotDifficulty.Hard));
            Assert.That(GameObject.Find("Режим ИИ"), Is.Null);

            var keys = new[] { "VS06.profile.Troll.matches", "VS06.profile.Troll.wins" };
            var prior = keys.Select(k => PlayerPrefs.GetInt(k, -1)).ToArray();
            try
            {
                typeof(MatchSimulation).GetProperty(nameof(MatchSimulation.Result)).SetValue(first, Outcome.ElfSurvived);
                yield return WaitForScene("Results");
                Assert.That(Find("Поражение").GetComponent<Text>().text, Is.EqualTo("Поражение"));
                Assert.That(Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(label =>
                    label.text.StartsWith("Эльф 5     +")), Is.True);
                Assert.That(PlayerPrefs.GetInt(keys[0]), Is.EqualTo(Mathf.Max(0, prior[0]) + 1));
                yield return TouchTap(ScreenCenter("Сыграть снова"));
                yield return WaitForScene("GameMap");
                var replay = CurrentSimulation();
                Assert.That(replay, Is.Not.SameAs(first));
                Assert.That(replay.Result, Is.EqualTo(Outcome.Playing));
                Assert.That(replay.ActiveRole, Is.EqualTo(Role.Troll));
                Assert.That(replay.Bots.Seed, Is.EqualTo(first.Bots.Seed));
                yield return TouchTap(ScreenCenter("Настройки"));
                yield return TouchTap(ScreenCenter("Выйти из матча"));
                yield return WaitForScene("MainMenu");
                yield return TouchTap(ScreenCenter("Играть"));
                yield return TouchTap(ScreenCenter("PvE"));
                yield return WaitForScene("Lobby");
                yield return TouchTap(ScreenCenter("Эльф"));
                yield return TouchTap(ScreenCenter("Лёгкая"));
                yield return TouchTap(ScreenCenter("Начать матч"));
                yield return WaitForScene("GameMap");
                var elf = CurrentSimulation();
                Assert.That(elf.ActiveRole, Is.EqualTo(Role.Elf));
                Assert.That(elf.Bots.Mode, Is.EqualTo(LocalMode.HumanElf));
                Assert.That(elf.Bots.Difficulty, Is.EqualTo(BotDifficulty.Easy));
                yield return StickAndDash(elf);
                typeof(ElfMember).GetProperty(nameof(ElfMember.Eliminated)).SetValue(elf.ActiveElf, true);
                typeof(HeroState).GetProperty(nameof(HeroState.Hp)).SetValue(elf.Elf, 0d);
                yield return null;
                int watched = elf.ViewHero.Id;
                yield return TouchTap(ScreenCenter("Сменить союзника [Tab]"));
                Assert.That(elf.ViewHero.Id, Is.Not.EqualTo(watched));
                Assert.That(elf.ViewHero.Id, Is.Not.EqualTo(MatchSimulation.TrollId));
                Assert.That(elf.Move(Role.Elf, Vector2.up), Is.False);
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (prior[i] < 0) PlayerPrefs.DeleteKey(keys[i]);
                    else PlayerPrefs.SetInt(keys[i], prior[i]);
            }
        }

        [UnityTest]
        public IEnumerator Release05_TrollCompletesPvECycle() => VerifyPvECycle(Role.Troll, 9017);

        [UnityTest]
        public IEnumerator Release05_ElfCompletesPvECycle() => VerifyPvECycle(Role.Elf, 9643);

        private IEnumerator VerifyPvECycle(Role role, int seed)
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            string[] keys = { $"VS06.profile.{role}.matches", $"VS06.profile.{role}.wins" };
            int[] prior = keys.Select(key => PlayerPrefs.GetInt(key, -1)).ToArray();
            try
            {
                yield return SceneManager.LoadSceneAsync("Bootstrap");
                yield return WaitForScene("MainMenu");
                yield return TouchTap(ScreenCenter("Играть"));
                yield return TouchTap(ScreenCenter("PvE"));
                yield return WaitForScene("Lobby");
                string side = role == Role.Troll ? "Тролль" : "Эльф";
                if (GameObject.Find("✓  " + side) == null)
                    yield return TouchTap(ControlPrefixCenter("Lobby page", side));
                if (GameObject.Find("✓  Средняя") == null)
                    yield return TouchTap(ScreenCenter("Средняя"));
                yield return TouchTap(ScreenCenter("Начать матч"));
                yield return WaitForScene("GameMap");

                var match = CurrentSimulation();
                Assert.That(match.ActiveRole, Is.EqualTo(role));
                Assert.That(match.HumanCanControl, Is.True);
                Assert.That(match.Bots.Mode, Is.EqualTo(role == Role.Troll ? LocalMode.HumanTroll : LocalMode.HumanElf));
                var trollAnimator = role == Role.Troll ? Find("Troll").GetComponentInChildren<Animator>() : null;
                if (trollAnimator != null)
                {
                    Assert.That(trollAnimator.applyRootMotion, Is.False);
                    CollectionAssert.AreEquivalent(new[] { "Idle", "Walk", "Run" },
                        trollAnimator.runtimeAnimatorController.animationClips.Select(clip => clip.name));
                }
                Vector2 before = match.ActiveHero.Position;
                var stick = ScreenCenter("Joystick") + new Vector2(32, 0);
                int finger = ++touchId;
                QueueTouch(finger, stick, TouchPhase.Began);
                yield return new WaitForSecondsRealtime(.32f);
                if (trollAnimator != null) Assert.That(trollAnimator.GetFloat("Speed"), Is.GreaterThan(.1f));
                string captureDirectory = System.Environment.GetEnvironmentVariable("VS_TROLL_CAPTURE");
                if (role == Role.Troll && !string.IsNullOrEmpty(captureDirectory) &&
                    SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    System.IO.Directory.CreateDirectory(captureDirectory);
                    var actor = Find("Troll").transform;
                    var camera = Camera.main;
                    CaptureView(camera, captureDirectory, "Troll-in-GameMap", actor.position + Vector3.up,
                        camera.transform.rotation, camera.orthographicSize, 80);
                }
                QueueTouch(finger, stick, TouchPhase.Ended);
                yield return null;
                Assert.That(Vector2.Distance(before, match.ActiveHero.Position), Is.GreaterThan(.3f));

                // Transfer control only in the test. The actual simulation decides the outcome.
                Assert.That(match.ConfigureBots(LocalMode.Automatic, BotDifficulty.Normal, seed));
                int updates = 0;
                while (match.Result == Outcome.Playing && updates++ < 250)
                    match.Advance(5);
                Assert.That(match.Result, Is.Not.EqualTo(Outcome.Playing));
                Assert.That(match.PaidDamage, Is.Positive);
                Assert.That(match.Elves.Any(elf => elf.Hall != null), Is.True);
                Debug.Log($"RELEASE-05 {role} seed {seed}: {match.Result} at {match.Elapsed:0.00}s");

                yield return WaitForScene("Results");
                bool trollWin = match.Result is Outcome.TrollAtTimeout or Outcome.TrollDestroyedHall;
                bool won = trollWin == (role == Role.Troll);
                string expectedTitle = won ? "Победа" : "Поражение";
                Assert.That(Find(expectedTitle).GetComponent<Text>().text, Is.EqualTo(expectedTitle));
                Assert.That(PlayerPrefs.GetInt(keys[0]), Is.EqualTo(Mathf.Max(0, prior[0]) + 1));
                Assert.That(PlayerPrefs.GetInt(keys[1]), Is.EqualTo(Mathf.Max(0, prior[1]) + (won ? 1 : 0)));

                yield return TouchTap(ScreenCenter("Сыграть снова"));
                yield return WaitForScene("GameMap");
                var replay = CurrentSimulation();
                Assert.That(replay, Is.Not.SameAs(match));
                Assert.That(replay.ActiveRole, Is.EqualTo(role));
                Assert.That(replay.HumanCanControl, Is.True);
                Assert.That(replay.Result, Is.EqualTo(Outcome.Playing));
                Assert.That(replay.Elapsed, Is.LessThan(5));
                yield return TouchTap(ScreenCenter("Настройки"));
                yield return TouchTap(ScreenCenter("Выйти из матча"));
                yield return WaitForScene("MainMenu");
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (prior[i] < 0) PlayerPrefs.DeleteKey(keys[i]);
                    else PlayerPrefs.SetInt(keys[i], prior[i]);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator VS06_TutorialEntryRestartSkipAndSettingPersistence()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            yield return SceneManager.LoadSceneAsync("MainMenu");
            yield return null;
            var key = "VS06.settings.alpha";
            float previous = PlayerPrefs.GetFloat(key, -1);
            try
            {
                yield return TouchTap(ScreenCenter("Настройки"));
                var slider = Find("Прозрачность кнопок slider").GetComponent<Slider>();
                slider.value = .62f;
                Assert.That(PlayerPrefs.GetFloat(key), Is.EqualTo(.62f).Within(.0001));
                yield return TouchTap(ScreenCenter("Назад"));
                yield return TouchTap(ScreenCenter("Обучение"));
                yield return TouchTap(ScreenCenter("За тролля"));
                yield return WaitForScene("Tutorial_Troll");
                var match = CurrentSimulation();
                Assert.That(match.ActiveRole, Is.EqualTo(Role.Troll));
                Assert.That(Find("Урок").GetComponentInChildren<Text>().text, Does.StartWith("1 / 9"));
                yield return TouchTap(ScreenCenter("Начать заново"));
                for (int frame = 0; frame < 100 && (CurrentSimulation() == null || CurrentSimulation() == match); frame++)
                    yield return null;
                Assert.That(CurrentSimulation(), Is.Not.Null.And.Not.SameAs(match));
                yield return WaitForScene("Tutorial_Troll");
                yield return TouchTap(ScreenCenter("Пропустить"));
                yield return WaitForScene("MainMenu");
                yield return TouchTap(ScreenCenter("Настройки"));
                Assert.That(Find("Прозрачность кнопок slider").GetComponent<Slider>().value, Is.EqualTo(.62f).Within(.0001));
                yield return TouchTap(ScreenCenter("Назад"));
                yield return TouchTap(ScreenCenter("Обучение"));
                yield return TouchTap(ScreenCenter("За эльфа"));
                yield return WaitForScene("Tutorial_Elf");
                Assert.That(CurrentSimulation().ActiveRole, Is.EqualTo(Role.Elf));
                Assert.That(Find("Строить"), Is.Not.Null);
                yield return TouchTap(ScreenCenter("Строить"));
                Assert.That(Find("Круговое меню строительства").GetComponentsInChildren<Button>().Length, Is.EqualTo(8));
                yield return TouchTap(ScreenCenter("В меню"));
                yield return WaitForScene("MainMenu");
            }
            finally
            {
                if (previous < 0) PlayerPrefs.DeleteKey(key);
                else PlayerPrefs.SetFloat(key, previous);
            }
        }

        [UnityTest]
        public IEnumerator AudioMenuCanExitAndMatchHasNoContinuousBed()
        {
            screen = InputSystem.AddDevice<Touchscreen>();
            string[] keys = { "VS06.settings.music", "VS06.settings.effects", "VS06.settings.ui" };
            var previous = keys.Select(k => PlayerPrefs.GetFloat(k, -1)).ToArray();
            try
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                yield return WaitForScene("MainMenu");
                var exit = Find("Выйти из игры").GetComponent<Button>();
                Assert.That(exit.interactable, Is.True);
                yield return TouchTap(ScreenCenter("Выйти из игры"));
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("MainMenu"));
                var music = Find("Музыка").GetComponent<AudioSource>();
                Assert.That(music.clip.name, Is.EqualTo("MenuHarp"));
                Assert.That(music.clip.length, Is.GreaterThan(45));
                yield return TouchTap(ScreenCenter("Настройки"));
                Find("Музыка slider").GetComponent<Slider>().value = .31f;
                Find("Музыка slider").GetComponent<Slider>().value = 0;
                Assert.That(music.volume, Is.Zero);
                Find("Игровые эффекты slider").GetComponent<Slider>().value = .37f;
                Assert.That(Find("Игровые сигналы").GetComponent<AudioSource>().volume, Is.EqualTo(.37f).Within(.0001));
                Find("Звуки интерфейса slider").GetComponent<Slider>().value = .61f;
                Assert.That(Find("Интерфейс").GetComponent<AudioSource>().volume, Is.EqualTo(.61f).Within(.0001));
                Assert.That(music.volume, Is.Zero);

                yield return SceneManager.LoadSceneAsync("Tutorial_Elf");
                yield return WaitForScene("Tutorial_Elf");
                var sources = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
                Assert.That(sources.Length, Is.EqualTo(4));
                Assert.That(sources.All(source => !source.playOnAwake && source.clip == null), Is.True);
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (previous[i] < 0) PlayerPrefs.DeleteKey(keys[i]);
                    else PlayerPrefs.SetFloat(keys[i], previous[i]);
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator VS06_CaptureLandscapeProfilesWhenRequested()
        {
            string folder = System.Environment.GetEnvironmentVariable("VS06_UI_CAPTURES");
            if (string.IsNullOrEmpty(folder)) yield break;
            System.IO.Directory.CreateDirectory(folder);
            yield return SceneManager.LoadSceneAsync("MainMenu");
            yield return WaitForScene("MainMenu");
            CaptureUi(folder, "01-menu-16x9", 1280, 720);
            CaptureUi(folder, "02-menu-19_5x9", 1560, 720);
            CaptureUi(folder, "03-menu-20x9", 1600, 720);
            yield return SceneManager.LoadSceneAsync("Lobby");
            yield return WaitForScene("Lobby");
            CaptureUi(folder, "04-lobby-20x9", 1600, 720);
            yield return SceneManager.LoadSceneAsync("Tutorial_Elf");
            yield return WaitForScene("Tutorial_Elf");
            CaptureUi(folder, "05-elf-16x9", 1280, 720);
            CaptureUi(folder, "06-elf-19_5x9", 1560, 720);
            yield return SceneManager.LoadSceneAsync("Tutorial_Troll");
            yield return WaitForScene("Tutorial_Troll");
            CaptureUi(folder, "07-troll-20x9", 1600, 720);
        }

        private static void CaptureUi(string folder, string name, int width, int height)
        {
            var canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Single(c => c.gameObject.name == "Interface" || c.gameObject.name == "VS01 HUD");
            Camera camera = Camera.main;
            bool separate = camera == null;
            if (separate) camera = new GameObject("Capture camera").AddComponent<Camera>();
            var texture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            var mode = canvas.renderMode;
            var target = camera.targetTexture;
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var scaler = canvas.GetComponent<CanvasScaler>();
            try
            {
                camera.targetTexture = texture;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                scaler.enabled = false;
                canvas.scaleFactor = height / scaler.referenceResolution.y;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = texture });
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                canvas.worldCamera = null;
                canvas.renderMode = mode;
                camera.targetTexture = target;
                scaler.enabled = true;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(texture);
                Object.Destroy(pixels);
                if (separate) Object.DestroyImmediate(camera.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator NearWallsAndTowersFadeOnlyWhenBlockingTheCamera()
        {
            yield return SceneManager.LoadSceneAsync("TestArena");
            yield return WaitForScene("TestArena");
            var match = CurrentSimulation();
            Assert.That(match.Build(Role.Elf, BuildingKind.Wall, match.WallCell), Is.EqualTo(Placement.Allowed));
            Assert.That(match.Build(Role.Elf, BuildingKind.Archer, new Vector2Int(4, -7)), Is.EqualTo(Placement.Allowed));
            match.Advance(12);
            Assert.That(match.SelectPlayer(match.ActivePlayerId, MatchSimulation.TrollId));
            var forward = Camera.main.transform.forward;
            var ground = new Vector2(forward.x, forward.z).normalized;
            var folder = System.Environment.GetEnvironmentVariable("VS06_UI_CAPTURES");
            foreach (var kind in new[] { BuildingKind.Wall, BuildingKind.Archer })
            {
                var building = match.Buildings.Single(b => b.Kind == kind);
                var edge = building.Area.max + new Vector2(0, .1f);
                SetPosition(match.Troll, edge + ground * 1.65f);
                yield return new WaitForSecondsRealtime(.32f);
                var anchor = Find(kind == BuildingKind.Wall ? "Стена" : "Лучная башня");
                var renderer = anchor.transform.Find("Visual").GetComponent<MeshRenderer>();
                var collider = anchor.transform.Find("Collision").GetComponent<BoxCollider>();
                Assert.That(collider.enabled, Is.True);
                Assert.That(renderer.sharedMaterial.name, Is.EqualTo("Camera occluder"), kind.ToString());
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                Assert.That(properties.GetColor("_BaseColor").a, Is.EqualTo(.28f).Within(.02f));
                if (!string.IsNullOrEmpty(folder))
                {
                    System.IO.Directory.CreateDirectory(folder);
                    CaptureUi(folder, "occluded-" + kind, 1280, 720);
                }
                SetPosition(match.Troll, building.Area.min - ground * 2.4f);
                yield return new WaitForSecondsRealtime(.36f);
                Assert.That(renderer.sharedMaterial.name, Is.Not.EqualTo("Camera occluder"), kind.ToString());
                Assert.That(collider.enabled, Is.True);
            }
        }

        private IEnumerator StickAndDash(MatchSimulation match)
        {
            var hero = match.Elf;
            var origin = hero.Position;
            int id = ++touchId;
            var stick = ScreenCenter("Joystick") + new Vector2(32, 0);
            QueueTouch(id, stick, TouchPhase.Began);
            yield return null;
            yield return TouchTap(ScreenCenter("Рывок"));
            double ready = (double)typeof(HeroState).GetField("DashReady", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(hero);
            Assert.That(ready, Is.GreaterThan(match.Elapsed));
            yield return new WaitForSecondsRealtime(.18f);
            Assert.That(Vector2.Distance(hero.Position, origin), Is.GreaterThan(.3f));
            QueueTouch(id, stick, TouchPhase.Ended);
            yield return null;
        }

        private static MatchSimulation CurrentSimulation()
        {
            var controller = Object.FindAnyObjectByType<MatchController>();
            return controller == null ? null : (MatchSimulation)typeof(MatchController)
                .GetField("match", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
        }

        private static IEnumerator WaitForScene(string name)
        {
            for (int frame = 0; frame < 160 && SceneManager.GetActiveScene().name != name; frame++)
                yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(name));
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        private static void SetPosition(HeroState hero, Vector2 position) =>
            typeof(HeroState).GetProperty(nameof(HeroState.Position)).SetValue(hero, position);

        private static void CaptureView(Camera camera, string directory, string name, Vector3 focus,
            Quaternion rotation, float size, float distance)
        {
            const int width = 1500, height = 1200;
            var texture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active;
            var oldPosition = camera.transform.position;
            var oldRotation = camera.transform.rotation;
            float oldSize = camera.orthographicSize;
            try
            {
                camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
                camera.orthographicSize = size;
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = texture });
                RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.orthographicSize = oldSize;
                RenderTexture.active = oldActive;
                Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(texture);
            }
        }

        private static Vector2 ControlPrefixCenter(string panel, string label)
        {
            var control = Find(panel).GetComponentsInChildren<Button>()
                .Single(button => button.GetComponentInChildren<Text>().text.StartsWith(label));
            var rect = (RectTransform)control.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private static Vector2 ControlCenter(string panel, string label)
        {
            var control = Find(panel).GetComponentsInChildren<Button>()
                .Single(button => button.GetComponentInChildren<Text>().text == label);
            var rect = (RectTransform)control.transform;
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        private IEnumerator TouchTap(Vector2 point)
        {
            int id = ++touchId;
            QueueTouch(id, point, TouchPhase.Began);
            yield return null;
            QueueTouch(id, point, TouchPhase.Ended);
            yield return null;
            yield return null;
        }

        private void QueueTouch(int id, Vector2 position, TouchPhase phase) => InputSystem.QueueStateEvent(screen,
            new TouchState { touchId = id, phase = phase, position = position });

        private static GameObject Find(string name)
        {
            var obj = GameObject.Find(name);
            Assert.That(obj, Is.Not.Null, name);
            return obj;
        }

        private static Vector2 ScreenCenter(string name)
        {
            var rect = Find(name).GetComponent<RectTransform>();
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }
    }
}
