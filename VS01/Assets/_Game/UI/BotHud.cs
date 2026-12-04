using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private RectTransform aiPanel, aiToggle, aiDiagnostics;
        private Button difficultyButton;
        private Text debugText;
        private bool aiOpen, debugOpen;
        private BotDifficulty difficulty = BotDifficulty.Normal;
        private double nextDiagnostics;
        private readonly Dictionary<int, string> lastFailure = new Dictionary<int, string>();
        private readonly Dictionary<int, BotState> lastBotState = new Dictionary<int, BotState>();

        private void CreateBotHud(MatchController controller)
        {
            var top = new Vector2(.5f, 1);
            var left = new Vector2(0, 1);
            aiToggle = ButtonAt(canvas, "Режим ИИ", top, new Vector2(138, -16),
                new Vector2(133, 34), top, () => aiOpen = !aiOpen);
            aiPanel = Dock(Block("AI modes", canvas, Panel, true), top, new Vector2(150, -57),
                new Vector2(224, 220), top);
            difficultyButton = ButtonAt(aiPanel, "Сложность ИИ", left, new Vector2(8, -8),
                new Vector2(208, 30), left, () => difficulty = (BotDifficulty)(((int)difficulty + 1) % 3)).GetComponent<Button>();
            var labels = new[] { "Ручной режим", "Играть за тролля", "Играть за эльфа", "Автоматический матч" };
            for (int i = 0; i < labels.Length; i++)
            {
                var mode = (LocalMode)i;
                ButtonAt(aiPanel, labels[i], left, new Vector2(8, -44 - i * 33),
                    new Vector2(208, 29), left, () =>
                    {
                        controller.ChooseBotMode(mode, difficulty);
                        aiOpen = false;
                    });
            }
            ButtonAt(aiPanel, "Диагностика ИИ", left, new Vector2(8, -177),
                new Vector2(208, 32), left, () =>
                {
                    debugOpen = !debugOpen;
                    lastBotState.Clear();
                    lastFailure.Clear();
                    nextDiagnostics = 0;
                });
            aiDiagnostics = Dock(Block("AI diagnostics", canvas, Panel), left, new Vector2(18, -150),
                new Vector2(386, 266), left);
            debugText = TextAt(aiDiagnostics, "", 13, TextAnchor.UpperLeft, 9, -8, 368, 250);
        }

        private void DrawBots(MatchSimulation match)
        {
            bool world = match.Map.FullMap;
            aiToggle.gameObject.SetActive(world && match.Result == Outcome.Playing);
            aiPanel.gameObject.SetActive(world && aiOpen && match.Result == Outcome.Playing);
            ButtonLabel(difficultyButton, $"Сложность · {difficulty}", true);
            var director = match.Bots;
            bool showDiagnostics = world && debugOpen && director != null &&
                (director.Mode == LocalMode.Automatic || director.Mode == LocalMode.Manual);
            aiDiagnostics.gameObject.SetActive(showDiagnostics);
            if (!showDiagnostics || Time.unscaledTimeAsDouble < nextDiagnostics) return;
            nextDiagnostics = Time.unscaledTimeAsDouble + .25;
            var text = new System.Text.StringBuilder(420);
            text.AppendLine($"{director.Difficulty} · Seed {director.Seed}");
            foreach (var status in director.Status)
            {
                string player = status.Player == MatchSimulation.TrollId ? "Т" : $"Э{match.FindElf(status.Player).Number}";
                text.AppendLine($"{player} · {status.State} · {status.Target} · {status.Action}");
                text.AppendLine($"   {status.Reason} · {status.Route} {status.Failure}");
                if (!lastBotState.TryGetValue(status.Player, out var previous) || previous != status.State)
                {
                    lastBotState[status.Player] = status.State;
                    Debug.Log($"VS05 {player} {status.State}: {status.Reason}");
                }
                if (!string.IsNullOrEmpty(status.Failure) &&
                    (!lastFailure.TryGetValue(status.Player, out var failure) || failure != status.Failure))
                {
                    lastFailure[status.Player] = status.Failure;
                    Debug.Log($"VS05 {player}: {status.Failure}");
                }
            }
            debugText.text = text.ToString();
        }
    }
}
