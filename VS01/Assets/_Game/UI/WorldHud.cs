using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed partial class MatchHud
    {
        private RectTransform worldPanel, minimap, transfers;
        private Button claimButton, followButton, transferToggle;
        private Text claimLabel, transferStatus, remainingLabel;
        private readonly Dictionary<int, Image> miniMarkers = new Dictionary<int, Image>();
        private bool teamOpen;
        private Button[] transferButtons;
        private int[] transferPlayers;
        private bool mapPainted;
        private const float MiniWidth = 160, MiniHeight = 128;

        private void CreateWorldHud(MatchController controller)
        {
            var topRight = new Vector2(1, 1);
            var topLeft = new Vector2(0, 1);
            worldPanel = Dock(Block("Map and camera", canvas, Panel, true), topRight, new Vector2(-18, -73),
                new Vector2(176, 202), topRight);
            minimap = Dock(Block("Minimap", worldPanel, new Color(.25f, .35f, .28f)), topLeft,
                new Vector2(8, -8), new Vector2(MiniWidth, MiniHeight), topLeft);
            remainingLabel = TextAt(worldPanel, "", 13, TextAnchor.MiddleCenter, 8, -139, 160, 23);
            followButton = ButtonAt(worldPanel, "Камера", topLeft, new Vector2(8, -167),
                new Vector2(97, 28), topLeft, controller.ToggleCamera).GetComponent<Button>();
            ButtonAt(worldPanel, "−", topLeft, new Vector2(109, -167),
                new Vector2(28, 28), topLeft, () => controller.ZoomCamera(1.2f));
            ButtonAt(worldPanel, "+", topLeft, new Vector2(140, -167),
                new Vector2(28, 28), topLeft, () => controller.ZoomCamera(.83f));

            var claim = ButtonAt(canvas, "Занять базу", new Vector2(.5f, 1), new Vector2(0, -192),
                new Vector2(235, 40), new Vector2(.5f, 1), controller.ClaimNearby);
            claimButton = claim.GetComponent<Button>();
            claimLabel = claim.GetComponentInChildren<Text>();

            var lowerLeft = new Vector2(0, 0);
            transferToggle = ButtonAt(canvas, "Передача золота", lowerLeft, new Vector2(24, 178),
                new Vector2(185, 33), lowerLeft, () => teamOpen = !teamOpen).GetComponent<Button>();
            transfers = Dock(Block("Elf party transfers", canvas, Panel, true), lowerLeft, new Vector2(24, 218),
                new Vector2(216, 186), lowerLeft);
            transferStatus = TextAt(transfers, "", 13, TextAnchor.MiddleLeft, 8, -5, 200, 26, Accent);
            transferButtons = new Button[8];
            transferPlayers = new int[4];
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 2; j++)
            {
                int row = i, amount = (j + 1) * 25;
                transferButtons[i * 2 + j] = ButtonAt(transfers, $"Передать {amount}", topLeft,
                    new Vector2(8 + j * 102, -35 - i * 36), new Vector2(98, 31), topLeft,
                    () => controller.SendGold(transferPlayers[row], amount)).GetComponent<Button>();
            }
        }

        private void DrawWorld(MatchSimulation match, bool follow, bool playing, bool placing)
        {
            bool world = match.Map.FullMap;
            bool elf = match.ActiveRole == Role.Elf;
            worldPanel.gameObject.SetActive(world);
            bool controls = world && elf && playing && match.Elf.Alive && match.HumanCanControl && !placing;
            transferToggle.gameObject.SetActive(controls);
            transfers.gameObject.SetActive(controls && teamOpen);
            claimButton.gameObject.SetActive(false);
            if (!world) return;
            if (!elf) teamOpen = false;

            worldPanel.anchoredPosition = new Vector2(-18, elf ? -73 : -180);
            int standing = 0;
            foreach (var member in match.Elves)
                if (member.Hall != null && !member.Eliminated && (elf || match.IsBuildingVisible(Role.Troll, member.Hall))) standing++;
            remainingLabel.text = playerController?.PlayerFlow == true
                ? $"{(elf ? "Базы целы" : "Базы в поле зрения")} · {standing}"
                : $"Эльфов в матче · {match.RemainingElves} / 5";
            ButtonLabel(followButton, follow ? "Следование" : "Свободно", true);
            DrawMinimap(match);
            if (!controls) return;
            if (match.ActiveElf.BaseId == 0)
            {
                var plot = match.NearbyPlot(match.Elf.Position);
                if (plot != null)
                {
                    var verdict = match.CheckClaim(match.ActivePlayerId, plot.Id);
                    claimButton.gameObject.SetActive(true);
                    claimButton.interactable = verdict == ClaimStatus.Allowed;
                    claimLabel.text = verdict == ClaimStatus.Allowed
                        ? $"Занять базу {plot.Id:D2}" : ClaimReason(verdict);
                }
            }

            if (!teamOpen) return;
            double wait = match.ActiveElf.NextTransfer - match.Elapsed;
            transferStatus.text = wait > 0 ? $"Передача через {System.Math.Ceiling(wait)} с" : "Передать золото союзнику";
            int row = 0;
            foreach (var member in match.Elves)
            {
                if (member.Id == match.ActivePlayerId) continue;
                transferPlayers[row] = member.Id;
                for (int j = 0; j < 2; j++)
                {
                    int amount = (j + 1) * 25;
                    ButtonLabel(transferButtons[row * 2 + j], $"Э{member.Number} · {amount}",
                        !member.Eliminated && wait <= 0 && match.Elf.Gold >= amount);
                }
                row++;
            }
        }

        private void DrawMinimap(MatchSimulation match)
        {
            var map = match.Map;
            if (!mapPainted)
            {
                foreach (var water in map.Water) MiniTerrain(map, water, new Color(.24f, .54f, .65f));
                foreach (var bridge in map.Bridges) MiniTerrain(map, bridge, new Color(.74f, .62f, .42f));
                foreach (var woods in map.Woods) MiniTerrain(map, woods, new Color(.17f, .30f, .21f));
                foreach (var rock in map.Rocks) MiniTerrain(map, rock, new Color(.39f, .40f, .39f));
                mapPainted = true;
            }

            foreach (var plot in map.Plots)
            {
                bool known = match.IsOccupancyVisible(match.ActiveRole, plot);
                var owner = known ? match.BaseOwner(plot.Id) : null;
                Color color = !known ? new Color(.72f, .73f, .66f) : owner == null ? new Color(.96f, .78f, .43f) :
                    owner.Eliminated ? new Color(.41f, .40f, .36f) : match.ActiveRole == Role.Elf ? Accent : new Color(.94f, .58f, .35f);
                MiniMarker(map, plot.Id, plot.Bounds.center, new Vector2(9, 8), color, true);
            }

            foreach (var member in match.Elves)
                MiniMarker(map, member.Id, member.Hero.Position, new Vector2(5, 5), Accent,
                    match.IsHeroVisible(match.ActiveRole, member.Hero));

            MiniMarker(map, MatchSimulation.TrollId, match.Troll.Position, new Vector2(6, 6),
                new Color(.97f, .29f, .24f), match.IsHeroVisible(match.ActiveRole, match.Troll));
        }

        private Vector2 MiniPosition(Arena map, Vector2 point) =>
            new Vector2(MiniWidth * (point.x - map.Bounds.xMin) / map.Bounds.width,
                MiniHeight * (point.y - map.Bounds.yMin) / map.Bounds.height);

        private void MiniTerrain(Arena map, Rect rect, Color color)
        {
            Dock(Block("Geography", minimap, color), Vector2.zero, MiniPosition(map, rect.center),
                new Vector2(rect.width * MiniWidth / map.Bounds.width, rect.height * MiniHeight / map.Bounds.height),
                new Vector2(.5f, .5f));
        }

        private void MiniMarker(Arena map, int id, Vector2 point, Vector2 size, Color color, bool visible)
        {
            if (!miniMarkers.TryGetValue(id, out var item))
            {
                item = Dock(Block($"Map marker {id}", minimap, color), Vector2.zero, Vector2.zero,
                    size, new Vector2(.5f, .5f)).GetComponent<Image>();
                miniMarkers.Add(id, item);
            }
            item.gameObject.SetActive(visible);
            if (!visible) return;
            item.color = color;
            item.rectTransform.anchoredPosition = MiniPosition(map, point);
        }

        internal static string ClaimReason(ClaimStatus status) => status switch
        {
            ClaimStatus.Allowed => "База занята",
            ClaimStatus.Taken => "Участок уже занят",
            ClaimStatus.AlreadyHasBase => "У вас уже есть база",
            ClaimStatus.TooFar => "Подойдите к входу",
            _ => "Участок пока недоступен"
        };

        internal static string TransferReason(TransferStatus status) => status switch
        {
            TransferStatus.Allowed => "Золото передано",
            TransferStatus.Cooldown => "Передача ещё перезаряжается",
            TransferStatus.InsufficientFunds => "Недостаточно золота",
            _ => "Передача недоступна"
        };
    }
}
