using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;

namespace Vs01
{
    public sealed partial class MatchController : MonoBehaviour
    {
        [SerializeField] private MatchBalance balance;
        [SerializeField] private bool fullMap = true;
        [SerializeField] private Material opaqueMaterial;
        [SerializeField] private Material transparentMaterial;
        private MatchSimulation match;
        private MatchView view;
        private MatchHud hud;
        private EventSystem eventSystem;
        private InputAction move, elfMove, dash, repair, switchRole, cancel, confirm;
        private Vector2 joystick;
        private bool motionBlocked, repairBlocked, repairWasHeld, placementLocked;
        private BuildingKind? buildingKind;
        private Vector2Int? buildCell;
        private int selected;
        private bool cameraDrag;
        private long transferSequence;
        private bool choosingWorkerTarget;
        private Merchant? currentMerchant;
        private InputAction[] trollActions;
        private string notice;

        private void Awake()
        {
            match = new MatchSimulation(balance, new Arena(fullMap));
            launched = fullMap && SceneFlow.ApplyLaunch(match);
            if (tutorial != 0) mission = new TutorialMission(match, tutorial == 1 ? Role.Troll : Role.Elf);
            if (PlayerFlow)
            {
                gameObject.AddComponent<InterfaceAudio>();
                UiPreferences.Apply();
            }
            view = new MatchView(transform, balance, match.Map, opaqueMaterial, transparentMaterial);
            view.Sync(match, selected);

            var events = new GameObject("Input System UI");
            events.transform.SetParent(transform);
            eventSystem = events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();
            hud = new MatchHud(this, balance, transform);

            move = new InputAction("Move", InputActionType.Value);
            elfMove = new InputAction("Elf WASD", InputActionType.Value);
            elfMove.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            dash = new InputAction("Elf dash", binding: "<Keyboard>/leftShift");
            repair = new InputAction("Repair", binding: "<Keyboard>/r");
            switchRole = new InputAction("Switch role", binding: "<Keyboard>/tab");
            cancel = new InputAction("Cancel placement", binding: "<Keyboard>/escape");
            confirm = new InputAction("Confirm placement", binding: "<Keyboard>/enter");
            trollActions = new[]
            {
                new InputAction("Crush", binding: "<Keyboard>/q"),
                new InputAction("Quake", binding: "<Keyboard>/w"),
                new InputAction("Fury", binding: "<Keyboard>/e")
            };
        }

        private void OnEnable() => SetActions(true);

        private void OnDisable() => SetActions(false);

        private void SetActions(bool enabled)
        {
            if (move == null) return;
            foreach (var action in new[] { move, elfMove, dash, repair, switchRole, cancel, confirm })
                if (enabled) action.Enable();
                else action.Disable();
            foreach (var action in trollActions)
                if (enabled) action.Enable();
                else action.Disable();
        }

        private void OnDestroy()
        {
            move?.Dispose();
            elfMove?.Dispose();
            dash?.Dispose();
            repair?.Dispose();
            switchRole?.Dispose();
            cancel?.Dispose();
            confirm?.Dispose();
            if (trollActions != null)
                foreach (var action in trollActions) action.Dispose();
            view?.Dispose();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || match == null || hud == null) return;
            match.Move(match.ActiveRole, Vector2.zero);
            match.Repair(match.ActiveRole, MatchSimulation.NoTarget);
            ClearControls();
        }

        private void Update()
        {
            if (PlayerFlow && (paused || SceneFlow.Loading))
            {
                if (paused && cancel.WasPressedThisFrame()) hud.ShowSettings(false);
                return;
            }
            if (hud.Typing)
            {
                match.Move(match.ActiveRole, Vector2.zero);
                match.Repair(match.ActiveRole, MatchSimulation.NoTarget);
                match.Advance(Time.unscaledDeltaTime);
                if (launched && match.Result != Outcome.Playing) SceneFlow.Finish(match, balance);
                return;
            }
            if (switchRole.WasPressedThisFrame()) Switch();
            if (cancel.WasPressedThisFrame())
            {
                CancelBuild();
                choosingWorkerTarget = false;
                currentMerchant = null;
                notice = "";
            }
            if (confirm.WasPressedThisFrame()) ConfirmBuild();
            if (match.HumanCanControl && match.ActiveRole == Role.Troll)
                for (int i = 0; i < trollActions.Length; i++)
                    if (trollActions[i].WasPressedThisFrame())
                        CastAbility((TrollAbility)i);

            if (fullMap && Mouse.current != null)
            {
                if (CanPanCamera && Mouse.current.middleButton.isPressed) view.Pan(Mouse.current.delta.ReadValue() * UiPreferences.Camera);
                float scroll = Mouse.current.scroll.ReadValue().y;
                if (scroll != 0 && hud.IsWorldPointer(eventSystem, Mouse.current.position.ReadValue()))
                    view.Zoom(scroll > 0 ? .9f : 1.1f);
            }

            var keyboard = move.ReadValue<Vector2>();
            if (keyboard == Vector2.zero && match.ActiveRole == Role.Elf) keyboard = elfMove.ReadValue<Vector2>();
            if (keyboard == Vector2.zero) motionBlocked = false;
            var input = joystick != Vector2.zero ? joystick : motionBlocked ? Vector2.zero : keyboard;
            var worldMove = WorldDirection(input);
            match.Move(match.ActiveRole, Vector2.ClampMagnitude(worldMove, 1));
            if (dash.WasPressedThisFrame()) match.Dash(Role.Elf, worldMove);

            if (!repair.IsPressed()) repairBlocked = false;
            bool held = hud.RepairHeld || (!repairBlocked && repair.IsPressed());
            if (!repairWasHeld && held && match.ActiveRole == Role.Elf)
            {
                if (selected == MatchSimulation.NoTarget) notice = "Выберите здание для ремонта";
                else if (!match.Repair(Role.Elf, selected))
                    notice = "Ремонт недоступен. Проверьте дальность, готовность и атаку на главное здание";
                else notice = "";
            }
            if (repairWasHeld && !held) match.Repair(Role.Elf, MatchSimulation.NoTarget);
            repairWasHeld = held;

            bool wasAlive = match.ActiveHero.Alive;
            if (mission?.Complete != true) match.Advance(Time.unscaledDeltaTime);
            mission?.Update();
            if (launched && match.Result != Outcome.Playing) SceneFlow.Finish(match, balance);
            if (!CanPanCamera) view.Follow();
            if ((wasAlive && !match.ActiveHero.Alive) || (match.Result != Outcome.Playing && buildingKind.HasValue))
            {
                ClearControls();
                CancelBuild();
            }
        }

        private void LateUpdate()
        {
            if (selected != MatchSimulation.NoTarget)
            {
                var building = match.FindBuilding(selected);
                var worker = match.FindWorker(selected);
                var hero = match.FindElf(selected)?.Hero;
                if (!(building != null && (!building.Ruin || match.ActiveRole == Role.Troll) && match.IsBuildingVisible(match.ActiveRole, building)) &&
                    !(worker != null && match.IsWorkerVisible(match.ActiveRole, worker)) &&
                    !(hero != null && match.IsHeroVisible(match.ActiveRole, hero)))
                    selected = MatchSimulation.NoTarget;
            }
            InterfaceAudio.Observe(match);
            view.Sync(match, selected);
            if (buildingKind.HasValue && !placementLocked && Mouse.current != null &&
                Mouse.current.delta.ReadValue() != Vector2.zero)
            {
                Vector2 pointer = Mouse.current.position.ReadValue();
                if (hud.IsWorldPointer(eventSystem, pointer)) MovePreview(pointer);
            }
            Placement? verdict = null;
            if (buildingKind.HasValue && buildCell.HasValue)
            {
                var kind = buildingKind.Value;
                verdict = match.CheckPlacement(match.ActiveRole, kind, buildCell.Value);
                view.Preview(match.Area(kind, buildCell.Value), balance.Building(kind).height, verdict.Value);
            }
            else view.HidePreview();

            if (currentMerchant.HasValue && match.CheckMerchant(Role.Troll, currentMerchant.Value) != TrollOrder.Allowed)
                currentMerchant = null;
            hud.Draw(match, view.Camera, buildingKind, verdict, selected, notice, choosingWorkerTarget, currentMerchant, view.CameraFollows);
        }

        internal void Switch()
        {
            if (PlayerFlow)
            {
                if (match.CycleSpectator()) view.Follow();
                return;
            }
            if (match.Bots?.Mode == LocalMode.HumanElf || match.Bots?.Mode == LocalMode.HumanTroll) return;
            if (!match.SelectNextPlayer(match.ActivePlayerId)) return;
            view.Follow();
            ClearControls();
            CancelBuild();
            notice = "";
        }

        internal void Restart()
        {
            if (match.Result == Outcome.Playing) return;
            match.Restart(match.ActiveRole);
            ClearControls();
            CancelBuild();
            notice = "";
        }

        private void ClearControls()
        {
            joystick = Vector2.zero;
            repairWasHeld = false;
            motionBlocked = true;
            repairBlocked = true;
            selected = MatchSimulation.NoTarget;
            choosingWorkerTarget = false;
            currentMerchant = null;
            cameraDrag = false;
            hud.ClearPointers();
        }

        internal void ChooseBotMode(LocalMode mode, BotDifficulty difficulty)
        {
            if (PlayerFlow || !match.ConfigureBots(mode, difficulty, 1705)) return;
            ClearControls();
            CancelBuild();
            view.Follow();
            notice = "";
        }

        internal void SetJoystick(Vector2 direction) => joystick = direction;

        internal void StartBuild(BuildingKind kind)
        {
            if (!match.HumanCanControl || match.ActiveRole != Role.Elf || !match.Elf.Alive || match.Result != Outcome.Playing) return;
            match.Repair(Role.Elf, MatchSimulation.NoTarget);
            selected = MatchSimulation.NoTarget;
            choosingWorkerTarget = false;
            buildingKind = kind;
            buildCell = kind == BuildingKind.Wall ? match.WallCell : null;
            placementLocked = false;
            notice = "";
        }

        internal void CancelBuild()
        {
            if (buildingKind.HasValue) notice = "";
            buildingKind = null;
            buildCell = null;
            placementLocked = false;
        }

        internal void ConfirmBuild()
        {
            if (!buildingKind.HasValue || !buildCell.HasValue) return;
            var kind = buildingKind.Value;
            var verdict = match.Build(match.ActiveRole, kind, buildCell.Value);
            if (verdict == Placement.Allowed)
            {
                CancelBuild();
                notice = $"Стройка начата · {MatchHud.Name(kind)}";
                InterfaceAudio.PlayCue(GameCue.Confirm);
            }
            else notice = MatchHud.Reason(verdict);
        }

        internal void MovePreview(Vector2 screen)
        {
            if (!buildingKind.HasValue || buildingKind.Value == BuildingKind.Wall ||
                !view.GroundPoint(screen, out var point)) return;
            var footprint = balance.Building(buildingKind.Value).footprint;
            buildCell = Vector2Int.RoundToInt(point / balance.CellSize - (Vector2)footprint / 2);
            notice = "";
        }

        internal void BeginWorldPointer(Vector2 screen)
        {
            cameraDrag = false;
            MovePreview(screen);
        }

        internal void DragWorldPointer(Vector2 screen, Vector2 delta)
        {
            if (buildingKind.HasValue) MovePreview(screen);
            else if (CanPanCamera && !view.CameraFollows && fullMap && delta.sqrMagnitude > 0)
            {
                cameraDrag = true;
                view.Pan(delta * UiPreferences.Camera);
            }
        }

        private bool CanPanCamera => match.ActiveRole != Role.Elf || !match.ActiveElf.Eliminated;
        internal void ToggleCamera() { if (CanPanCamera) view.ToggleFollow(); }
        internal void ZoomCamera(float factor) => view.Zoom(factor);

        internal void ClaimNearby()
        {
            if (match.ActiveRole != Role.Elf) return;
            var plot = match.NearbyPlot(match.Elf.Position);
            if (plot == null) return;
            var status = match.Claim(match.ActivePlayerId, plot.Id);
            notice = MatchHud.ClaimReason(status);
            if (status == ClaimStatus.Allowed) InterfaceAudio.PlayCue(GameCue.Confirm);
        }

        internal void SendGold(int playerId, int amount)
        {
            if (match.ActiveRole != Role.Elf || match.ActiveElf.Eliminated) return;
            var status = match.TransferGold(match.ActivePlayerId, playerId, amount, ++transferSequence);
            notice = MatchHud.TransferReason(status);
        }

        internal void SelectWorld(Vector2 screen)
        {
            if (cameraDrag)
            {
                cameraDrag = false;
                return;
            }
            if (!match.HumanCanControl || !match.ActiveHero.Alive || match.Result != Outcome.Playing) return;
            if (buildingKind.HasValue)
            {
                MovePreview(screen);
                placementLocked = true;
                return;
            }
            int target = view.Pick(screen);
            if (match.ActiveRole == Role.Troll && MatchView.TryPickedMerchant(target, out var merchant))
            {
                var verdict = match.CheckMerchant(Role.Troll, merchant);
                currentMerchant = verdict == TrollOrder.Allowed ? merchant : null;
                notice = verdict == TrollOrder.Allowed ? "" : MatchHud.TrollReason(verdict);
                return;
            }
            SelectTarget(target);
        }

        internal void SelectTarget(int target)
        {
            if (match.Result != Outcome.Playing || !match.ActiveHero.Alive || buildingKind.HasValue) return;
            if (match.ActiveRole == Role.Troll)
            {
                if (!match.SelectAttack(Role.Troll, target)) return;
            }
            else
            {
                match.Repair(Role.Elf, MatchSimulation.NoTarget);
                if (choosingWorkerTarget && target != MatchSimulation.NoTarget)
                {
                    var status = match.AssignWorker(Role.Elf, selected, target);
                    notice = status == DevelopmentStatus.Allowed ? "Помощник получил цель" : MatchHud.Reason(status);
                    choosingWorkerTarget = status != DevelopmentStatus.Allowed;
                    return;
                }
                choosingWorkerTarget = false;
                if (match.FindBuilding(target) == null && match.FindWorker(target) == null)
                    target = MatchSimulation.NoTarget;
            }
            selected = target;
            notice = "";
        }

        internal void CastAbility(TrollAbility ability)
        {
            var verdict = match.Cast(match.ActiveRole, ability, match.PreferredTarget);
            notice = verdict == TrollOrder.Allowed ? "" : MatchHud.TrollReason(verdict);
            if (verdict == TrollOrder.Allowed)
                InterfaceAudio.PlayCue(ability == TrollAbility.Crush ? GameCue.Crush :
                    ability == TrollAbility.Quake ? GameCue.Quake : GameCue.Fury);
        }

        internal void LearnAbility(TrollAbility ability)
        {
            var verdict = match.Learn(match.ActiveRole, ability);
            notice = verdict == TrollOrder.Allowed ? "" : MatchHud.TrollReason(verdict);
        }

        internal void BuyItem(string id)
        {
            if (!currentMerchant.HasValue) return;
            var status = match.Purchase(match.ActiveRole, currentMerchant.Value, id);
            notice = MatchHud.TrollReason(status);
            if (status == TrollOrder.Allowed) InterfaceAudio.PlayCue(GameCue.Confirm);
        }

        internal void SellItem(int slot)
        {
            if (currentMerchant.HasValue)
                notice = MatchHud.TrollReason(match.Sell(match.ActiveRole, currentMerchant.Value, slot));
        }

        internal void CloseShop() => currentMerchant = null;

        internal void UpgradeSelected() =>
            notice = MatchHud.Reason(match.Upgrade(match.ActiveRole, selected));

        internal void UpgradeBase()
        {
            int count = match.UpgradeAvailable(match.ActiveRole);
            notice = count > 0 ? $"Начаты улучшения · {count}" : "Нет доступных улучшений";
        }

        internal void Research(ResearchKind kind) =>
            notice = MatchHud.Reason(match.StartResearch(match.ActiveRole, selected, kind));

        internal void TrainWorker() =>
            notice = MatchHud.Reason(match.TrainWorker(match.ActiveRole, selected));

        internal void ChooseWorkerTarget()
        {
            choosingWorkerTarget = match.FindWorker(selected) != null;
            if (choosingWorkerTarget) notice = "";
        }

        internal void ClearWorkerTarget()
        {
            choosingWorkerTarget = false;
            notice = MatchHud.Reason(match.AssignWorker(match.ActiveRole, selected, MatchSimulation.NoTarget));
        }
    }
}
