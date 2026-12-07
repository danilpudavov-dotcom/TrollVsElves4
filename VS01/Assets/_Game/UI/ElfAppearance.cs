using UnityEngine;

namespace Vs01
{
    [DisallowMultipleComponent]
    public sealed class ElfAppearance : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private GameObject hammer;
        [SerializeField] private Renderer[] outfits;
        [SerializeField] private Texture2D[] teamColors;

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private string current;
        private bool observed, wasAlive, wasVisible, workTool;
        private double previousTime, previousHp;
        private Vector2 previousPosition, moveDirection;
        private float speed, until, hideBodyAt;

        public void SetPlayerColor(int number)
        {
            if (teamColors == null || number < 1 || number > teamColors.Length || teamColors[number - 1] == null) return;
            var block = new MaterialPropertyBlock();
            block.SetTexture(BaseMap, teamColors[number - 1]);
            foreach (var outfit in outfits) outfit.SetPropertyBlock(block);
        }

        internal void Present(GameObject anchor, HeroState hero, double elapsed, Outcome result, bool visible,
            Vector2? target, bool repairing)
        {
            float now = Time.time;
            if (observed && wasAlive != hero.Alive)
                anchor.transform.Find("Collision").GetComponent<Collider>().enabled = hero.Alive;
            if (!hero.Alive)
            {
                if (observed && wasAlive && wasVisible)
                {
                    hideBodyAt = now + 1.5f;
                    Play("Death");
                    ShowHammer(false);
                }
                anchor.SetActive(now < hideBodyAt);
                wasAlive = wasVisible = false;
                observed = true;
                return;
            }

            anchor.SetActive(visible);
            SampleMovement(hero.Position, elapsed, visible);
            bool respawned = observed && !wasAlive;
            bool hit = observed && wasAlive && hero.Hp < previousHp;
            previousHp = hero.Hp;
            observed = wasAlive = true;
            wasVisible = visible;
            if (!visible)
            {
                current = null;
                return;
            }

            if (result != Outcome.Playing)
            {
                Play(result is Outcome.ElfSurvived or Outcome.ElfDefeatedTroll ? "Victory" : "Defeat");
                ShowHammer(false);
                return;
            }
            if (respawned)
            {
                Play("Respawn");
                until = now + 1.10f;
                return;
            }

            if (hero.IsDashing(elapsed))
            {
                until = 0;
                Play("Dash");
                Face(moveDirection);
                ShowHammer(false);
                return;
            }
            if (hit && now >= until)
            {
                Play("Hit");
                until = now + .23f;
                ShowHammer(false);
            }
            if (now < until) return;

            bool working = speed < .25f && target.HasValue;
            if (working) Face(target.Value - hero.Position);
            else if (speed >= .25f) Face(moveDirection);
            string motion = working ? (repairing ? "Repair" : "Build") :
                speed < .25f ? "Idle" : speed < 3.15f ? "Walk" : "Run";
            Play(motion);
            ShowHammer(working);
        }

        private void SampleMovement(Vector2 position, double elapsed, bool visible)
        {
            double step = elapsed - previousTime;
            if (!observed || !wasAlive || !wasVisible || !visible || step < 0)
            {
                speed = 0;
                moveDirection = Vector2.zero;
            }
            else if (step > 0)
            {
                moveDirection = position - previousPosition;
                speed = moveDirection.sqrMagnitude < 9 ? moveDirection.magnitude / (float)step : 0;
            }
            else
            {
                // Presentation can run several times before the next 20 Hz simulation tick.
                return;
            }

            previousPosition = position;
            previousTime = elapsed;
        }

        private void Face(Vector2 direction)
        {
            if (direction.sqrMagnitude < .0001f) return;
            var facing = Quaternion.LookRotation(new Vector3(direction.x, 0, direction.y));
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, facing, 900 * Time.deltaTime);
        }

        private void Play(string motion)
        {
            if (current == motion) return;
            current = motion;
            animator.CrossFadeInFixedTime(Animator.StringToHash("Base Layer." + motion), .075f, 0);
        }

        private void ShowHammer(bool visible)
        {
            if (workTool == visible) return;
            workTool = visible;
            hammer.SetActive(visible);
        }
    }
}
