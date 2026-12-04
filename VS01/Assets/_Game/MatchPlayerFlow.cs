using UnityEngine;
using UnityEngine.SceneManagement;

namespace Vs01
{
    public sealed partial class MatchController
    {
        [SerializeField] private int tutorial;
        private bool launched, paused;
        private TutorialMission mission;
        internal TutorialMission Mission => mission;
        internal bool PlayerFlow => launched || tutorial != 0;

        internal void Pause(bool value)
        {
            if (value)
            {
                match.Move(match.ActiveRole, Vector2.zero);
                match.Repair(match.ActiveRole, MatchSimulation.NoTarget);
                ClearControls();
                CancelBuild();
            }
            paused = value;
        }

        internal void RestartTutorial() => SceneFlow.Load(SceneManager.GetActiveScene().name);

        private Vector2 WorldDirection(Vector2 input)
        {
            var right = view.Camera.transform.right;
            var forward = Vector3.Cross(right, Vector3.up);
            var direction = right * input.x + forward * input.y;
            return new Vector2(direction.x, direction.z);
        }

        internal void TouchDash()
        {
            var input = joystick != Vector2.zero ? joystick : elfMove.ReadValue<Vector2>();
            if (input == Vector2.zero) input = move.ReadValue<Vector2>();
            if (input == Vector2.zero) input = Vector2.up;
            if (!match.Dash(Role.Elf, WorldDirection(input))) notice = "Рывок пока недоступен";
        }
    }
}
