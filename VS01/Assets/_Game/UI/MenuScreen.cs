using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed class MenuScreen : MonoBehaviour
    {
        private RectTransform canvas, safe, page;
        private string screen;

        private void Awake()
        {
            gameObject.AddComponent<EventSystem>();
            gameObject.AddComponent<InputSystemUIInputModule>();
            var sound = gameObject.AddComponent<InterfaceAudio>();
            UiPreferences.Apply();
            canvas = InterfaceLayout.Canvas(transform, 0, out safe);
            var background = InterfaceLayout.Rect(canvas, "Menu landscape");
            InterfaceLayout.Stretch(background);
            var art = background.gameObject.AddComponent<RawImage>();
            art.texture = Resources.Load<Texture2D>("VS06/MenuLandscape");
            art.color = art.texture != null ? Color.white : InterfaceLayout.Panel;
            art.raycastTarget = false;
            if (art.texture != null)
            {
                var fit = background.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = (float)art.texture.width / art.texture.height;
            }
            var tint = InterfaceLayout.Rect(canvas, "Dim landscape");
            InterfaceLayout.Stretch(tint);
            InterfaceLayout.Image(tint, new Color(.015f, .045f, .055f, .5f));
            safe.SetAsLastSibling();
            var scene = SceneManager.GetActiveScene().name;
            Show(scene);
            if (scene == "MainMenu" || scene == "Lobby") sound.StartMenuMusic();
            if (scene == "Results" && SceneFlow.Report != null)
                InterfaceAudio.PlayCue(SceneFlow.Report.Victory ? GameCue.Victory : GameCue.Defeat);
        }

        private void Show(string name)
        {
            screen = name;
            if (page != null)
            {
                page.gameObject.SetActive(false);
                Destroy(page.gameObject);
            }
            page = InterfaceLayout.Rect(safe, name + " page");
            InterfaceLayout.Stretch(page);
            switch (name)
            {
                case "MainMenu":
                    Home();
                    break;
                case "Mode":
                    Card("Режим игры", "Локальный матч с ботами");
                    Button("PvE", 110, () => SceneFlow.Load("Lobby"));
                    Button("PvP · доступно в VS07", 25, null);
                    Button("Обучение", -60, () => Show("Training"));
                    Button("Назад", -210, () => Show("MainMenu"));
                    break;
                case "Training":
                    Card("Обучение", "Выберите сторону");
                    Button("За тролля", 105, () => SceneFlow.Load("Tutorial_Troll"));
                    Button("За эльфа", 20, () => SceneFlow.Load("Tutorial_Elf"));
                    Button("Назад", -210, () => Show("MainMenu"));
                    break;
                case "Lobby":
                    Lobby();
                    break;
                case "Results":
                    Results();
                    break;
                case "Profile":
                case "Achievements":
                    Profile(name == "Achievements");
                    break;
                case "Settings":
                    MakePanel(860, 850);
                    UiPreferences.Draw(page, () => Show("MainMenu"), () => Show(screen));
                    break;
            }
        }

        private void Home()
        {
            RectTransform outer = page;
            page = InterfaceLayout.Place(outer, "Main menu panel", -480, 0, 680, 854);
            InterfaceLayout.Image(page, new Color(.035f, .08f, .09f, .95f));
            InterfaceLayout.Text(page, "Troll vs\nElves 4", 86, 0, 226, 600, 235, TextAnchor.MiddleCenter);
            InterfaceLayout.Text(page, "Гость", 26, 0, 91, 500, 48, TextAnchor.MiddleCenter).color = InterfaceLayout.Mint;
            Button("Играть", 16, () => Show("Mode"));
            Button("Обучение", -60, () => Show("Training"));
            Button("Профиль", -136, () => Show("Profile"));
            Button("Настройки", -212, () => Show("Settings"));
            Button("Достижения", -288, () => Show("Achievements"));
#if UNITY_STANDALONE || UNITY_EDITOR
            Button("Выйти из игры", -364, Application.Quit);
#endif
            page = outer;
        }

        private void Lobby()
        {
            MakePanel(1100, 934);
            Title("Лобби PvE", 385);
            Role[] roles = { Role.Troll, Role.Elf };
            for (int i = 0; i < roles.Length; i++)
            {
                var role = roles[i];
                InterfaceLayout.Button(page, (SceneFlow.RoleChoice == role ? "✓  " : "") +
                    (role == Role.Troll ? "Тролль" : "Эльф"), (i * 2 - 1) * 157, 297, 300, 58, () =>
                {
                    SceneFlow.RoleChoice = role;
                    Show("Lobby");
                });
            }
            string[] levels = { "Лёгкая", "Средняя", "Сложная" };
            for (int i = 0; i < levels.Length; i++)
            {
                var level = (BotDifficulty)i;
                InterfaceLayout.Button(page, (SceneFlow.Difficulty == level ? "✓  " : "") + levels[i],
                    (i - 1) * 219, 217, 208, 54, () =>
                    {
                        SceneFlow.Difficulty = level;
                        Show("Lobby");
                    });
            }
            for (int slot = 0; slot < 6; slot++)
            {
                bool human = slot == (SceneFlow.RoleChoice == Role.Troll ? 0 : 1);
                string name = slot == 0 ? "Тролль" : $"Эльф {slot}";
                var row = InterfaceLayout.Place(page, name, 0, 140 - 64 * slot, 650, 54);
                InterfaceLayout.Image(row, new Color(.09f, .18f, .19f));
                InterfaceLayout.Text(row, name, 26, -140, 0, 320, 52);
                var state = InterfaceLayout.Text(row, human ? "Вы" : "Бот", 26, 180, 0, 225, 52, TextAnchor.MiddleRight);
                if (human) state.color = InterfaceLayout.Mint;
            }
            InterfaceLayout.Button(page, "Начать матч", 164, -283, 305, 66, () => SceneFlow.StartMatch());
            InterfaceLayout.Button(page, "В главное меню", -164, -283, 305, 66, SceneFlow.Menu);
            Line("Локальная игра · код комнаты и статусы подключения появятся в PvP", -389);
        }

        private void Results()
        {
            var report = SceneFlow.Report;
            MakePanel(1120, 940);
            if (report == null)
            {
                Title("Матч ещё не сыгран", 160);
                Button("В главное меню", -150, SceneFlow.Menu);
                return;
            }
            Title(report.Victory ? "Победа" : "Поражение", 375);
            Line(report.Reason, 287);
            Line($"Время  {report.Duration}     Базы целы  {report.LivingBases}     Уничтожено  {report.LostBases}     Смерти тролля  {report.TrollDeaths}", 223);
            for (int i = 0; i < report.Participants.Length; i++)
                Line(report.Participants[i], 139 - i * 58);
            InterfaceLayout.Button(page, "Сыграть снова", 170, -312, 320, 68, () => SceneFlow.StartMatch(true));
            InterfaceLayout.Button(page, "В главное меню", -170, -312, 320, 68, SceneFlow.Menu);
        }

        private void Profile(bool achievements)
        {
            Card(achievements ? "Достижения" : "Профиль", "Гость · сохранено на этом устройстве");
            int y = 110;
            foreach (var role in new[] { Role.Troll, Role.Elf })
            {
                string key = "VS06.profile." + role;
                int played = PlayerPrefs.GetInt(key + ".matches");
                int won = PlayerPrefs.GetInt(key + ".wins");
                string title = role == Role.Troll ? "Тролль" : "Эльф";
                Line(achievements ? $"{title}   ·   Первая победа  {(won > 0 ? "✓" : "0 / 1")}"
                    : $"{title}   ·   Матчи  {played}   ·   Победы  {won}", y);
                y -= 86;
            }
            Button("Назад", -210, () => Show("MainMenu"));
        }

        private void Card(string title, string sub)
        {
            MakePanel(810, 760);
            Title(title, 283);
            Line(sub, 205, 680);
        }

        private void MakePanel(int width, int height) =>
            InterfaceLayout.Image(InterfaceLayout.Place(page, "Panel", 0, 0, width, height), InterfaceLayout.Panel);

        private void Title(string text, int y) =>
            InterfaceLayout.Text(page, text, 54, 0, y, 1000, 82, TextAnchor.MiddleCenter);

        private void Line(string text, int y, int width = 1030) =>
            InterfaceLayout.Text(page, text, 26, 0, y, width, 54, TextAnchor.MiddleCenter);

        private void Button(string title, int y, System.Action action) =>
            InterfaceLayout.Button(page, title, 0, y, 440, 62, action);
    }
}
