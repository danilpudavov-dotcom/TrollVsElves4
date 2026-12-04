using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed class MatchReport
    {
        internal readonly string Duration, Reason;
        internal readonly bool Victory;
        internal readonly int LostBases, LivingBases, TrollDeaths;
        internal readonly string[] Participants;

        internal MatchReport(MatchSimulation match, Role role, MatchBalance balance)
        {
            Duration = System.TimeSpan.FromSeconds(match.Elapsed).ToString(@"mm\:ss");
            Reason = match.Result switch
            {
                Outcome.TrollDestroyedHall => "Команда эльфов потеряла все главные здания",
                Outcome.ElfDefeatedTroll => "Тролль потерял все жизни",
                Outcome.ElfSurvived => "Эльфы выстояли до конца матча",
                _ => "Время вышло. Тролль выполнил условие победы"
            };
            bool trollWon = match.Result == Outcome.TrollDestroyedHall || match.Result == Outcome.TrollAtTimeout;
            Victory = trollWon == (role == Role.Troll);
            LostBases = match.Elves.Count(elf => elf.Hall != null && elf.Eliminated);
            LivingBases = match.Elves.Count(elf => elf.Hall != null && !elf.Eliminated);
            TrollDeaths = balance.TrollLives - match.Lives;
            Participants = new[] { Row("Тролль", match.Troll, match.Troll.Alive ? "В строю" : "Пал") }
                .Concat(match.Elves.Select(elf => Row($"Эльф {elf.Number}", elf.Hero,
                    elf.Eliminated ? "Выбыл" : elf.Hall == null ? "Без базы" : "В игре"))).ToArray();
        }

        private static string Row(string name, HeroState hero, string status) =>
            $"{name}     +{hero.Earned:0.#} зол.     −{hero.Spent:0.#} зол.     {status}";
    }

    internal sealed class SceneFlow : MonoBehaviour
    {
        internal static Role RoleChoice { get; set; }
        internal static BotDifficulty Difficulty { get; set; } = BotDifficulty.Normal;
        internal static MatchReport Report { get; private set; }
        internal static bool Loading { get; private set; }
        private static bool pending;
        private static int seed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            SceneManager.sceneLoaded -= OpenShell;
            RoleChoice = Role.Elf;
            Difficulty = BotDifficulty.Normal;
            Report = null;
            Loading = pending = false;
            seed = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OpenShell;
            SceneManager.sceneLoaded += OpenShell;
            OpenShell(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private static void OpenShell(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "MainMenu" || scene.name == "Lobby" || scene.name == "Results")
                new GameObject(scene.name + " UI").AddComponent<MenuScreen>();
        }

        internal static void StartMatch(bool replay = false)
        {
            if (Loading) return;
            if (!replay) seed = Random.Range(1, int.MaxValue);
            Report = null;
            pending = true;
            Load("GameMap");
        }

        internal static bool ApplyLaunch(MatchSimulation match)
        {
            if (!pending) return false;
            pending = false;
            return match.ConfigureBots(RoleChoice == Role.Troll ? LocalMode.HumanTroll : LocalMode.HumanElf,
                Difficulty, seed);
        }

        internal static void Finish(MatchSimulation match, MatchBalance balance)
        {
            if (Loading || Report != null) return;
            Report = new MatchReport(match, RoleChoice, balance);
            var key = "VS06.profile." + RoleChoice;
            PlayerPrefs.SetInt(key + ".matches", PlayerPrefs.GetInt(key + ".matches") + 1);
            if (Report.Victory) PlayerPrefs.SetInt(key + ".wins", PlayerPrefs.GetInt(key + ".wins") + 1);
            PlayerPrefs.Save();
            Load("Results");
        }

        internal static void Menu()
        {
            if (Loading) return;
            Report = null;
            pending = false;
            Load("MainMenu");
        }

        internal static void Load(string scene)
        {
            if (Loading) return;
            Loading = true;
            var loader = new GameObject("Scene transition").AddComponent<SceneFlow>();
            DontDestroyOnLoad(loader.gameObject);
            loader.StartCoroutine(loader.Change(scene));
        }

        private IEnumerator Change(string scene)
        {
            var canvas = InterfaceLayout.Canvas(transform, 1000, out var root);
            InterfaceLayout.Image(canvas, new Color(.035f, .07f, .085f), true);
            InterfaceLayout.Text(root, "Загрузка", 34, 660, 76, 600, 58, TextAnchor.MiddleCenter);
            var label = InterfaceLayout.Text(root, "0%", 24, 660, 8, 600, 58, TextAnchor.MiddleCenter);
            yield return null;
            var operation = SceneManager.LoadSceneAsync(scene);
            if (operation != null)
                while (!operation.isDone)
                {
                    label.text = $"{Mathf.RoundToInt(operation.progress / .9f * 100)}%";
                    yield return null;
                }
            Loading = false;
            Destroy(gameObject);
        }
    }
}
