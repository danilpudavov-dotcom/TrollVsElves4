using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Vs01
{
    public sealed class ElfBuilderTests
    {
        private static readonly string[] Motions = {
            "Idle", "Walk", "Run", "Build", "Repair", "Dash", "Hit", "Death", "Respawn", "Victory", "Defeat"
        };

        [UnityTest]
        public IEnumerator GameMapPlaysIdleRunAndDashThroughMatchControls()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var match = (MatchSimulation)typeof(MatchController)
                .GetField("match", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
            Assert.That(match.ActiveRole, Is.EqualTo(Role.Elf));
            var elf = controller.transform.Find("Elf");
            var animator = elf.GetComponentInChildren<Animator>();
            var foot = animator.GetComponentsInChildren<Transform>().Single(bone => bone.name == "Left_Foot");
            var camera = Camera.main;
            camera.enabled = false;
            yield return new WaitForSecondsRealtime(.18f);
            var idle = animator.GetCurrentAnimatorStateInfo(0);
            Assert.That(idle.IsName("Idle"), Is.True);
            yield return new WaitForSecondsRealtime(.18f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.GreaterThan(idle.normalizedTime));

            var joystick = (RectTransform)GameObject.Find("Joystick").transform;
            Canvas.ForceUpdateCanvases();
            var input = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, joystick.TransformPoint(joystick.rect.center + Vector2.down * 50))
            };
            var origin = elf.position;
            Assert.That(ExecuteEvents.Execute(joystick.gameObject, input, ExecuteEvents.pointerDownHandler), Is.True);
            yield return new WaitForSecondsRealtime(.28f);
            int intermediateFrames = 0;
            bool interrupted = false;
            double previousTick = match.Elapsed;
            Vector3 firstFoot = elf.InverseTransformPoint(foot.position);
            float footTravel = 0;
            float deadline = Time.realtimeSinceStartup + .67f;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (match.Elapsed == previousTick) intermediateFrames++;
                previousTick = match.Elapsed;
                interrupted |= animator.IsInTransition(0) || !animator.GetCurrentAnimatorStateInfo(0).IsName("Run");
                footTravel = Mathf.Max(footTravel, Vector3.Distance(firstFoot, elf.InverseTransformPoint(foot.position)));
            }
            Assert.That(Vector3.Distance(elf.position, origin), Is.GreaterThan(2f));
            Assert.That(intermediateFrames, Is.Positive, "Exercise render frames between the 20 Hz simulation ticks.");
            Assert.That(interrupted, Is.False, "Held movement must keep the same running clip between ticks.");
            Assert.That(footTravel, Is.GreaterThan(.16f));

            typeof(MatchController).GetMethod("TouchDash", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(controller, null);
            yield return new WaitForSecondsRealtime(.13f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Dash"), Is.True);
            ExecuteEvents.Execute(joystick.gameObject, input, ExecuteEvents.pointerUpHandler);
            yield return new WaitForSecondsRealtime(.40f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True);
            camera.enabled = true;
        }

        [UnityTest]
        public IEnumerator LiveElfUsesSeparateHammerAndPreservesAuthoredWorkingPoses()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var appearance = controller.GetComponentsInChildren<ElfAppearance>(true).First();
            var animator = appearance.GetComponentInChildren<Animator>(true);
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.runtimeAnimatorController.animationClips.Select(clip => clip.name),
                Is.EquivalentTo(Motions));
            Assert.That(appearance.GetComponent<LODGroup>().GetLODs().Length, Is.EqualTo(3));
            Assert.That(appearance.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(appearance.transform.parent.Find("Collision").GetComponent<CapsuleCollider>(), Is.Not.Null);
            var hammer = appearance.GetComponentsInChildren<Transform>(true).Single(item => item.name == "Hammer");
            Assert.That(hammer.parent.name, Is.EqualTo("HammerGrip"));
            Assert.That(hammer.GetComponentInChildren<MeshFilter>(true).sharedMesh, Is.Not.Null);
            Assert.That(hammer.gameObject.activeSelf, Is.False);

            var match = (MatchSimulation)typeof(MatchController)
                .GetField("match", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
            var present = typeof(ElfAppearance).GetMethod("Present", BindingFlags.Instance | BindingFlags.NonPublic);
            var elf = match.Elves.First().Hero;
            var viewRoot = appearance.transform.parent.gameObject;
            var position = typeof(HeroState).GetProperty(nameof(HeroState.Position));
            var bones = animator.GetComponentsInChildren<Transform>();
            var foot = bones.Single(bone => bone.name == "Left_Foot");
            var run = SampleBone(animator, foot, "Run");
            Assert.That(run.Max(position => Vector3.Distance(run[0], position)), Is.GreaterThan(.05f));
            var rightHand = bones.Single(bone => bone.name == "Right_Hand");
            animator.Play("Idle", 0, .1f);
            animator.Update(0);
            Vector3 relaxed = animator.transform.InverseTransformPoint(rightHand.position);
            var build = SampleBone(animator, rightHand, "Build");
            var repair = SampleBone(animator, rightHand, "Repair");
            Assert.That(build.Max(position => position.y) - relaxed.y, Is.GreaterThan(.22f),
                "The work clip must lift the hand clear of the idle pose.");
            Assert.That(build.Zip(repair, Vector3.Distance).Max(), Is.GreaterThan(.12f),
                "The construction and repair clips should show distinct motions.");

            present.Invoke(appearance, new object[] { viewRoot, elf, match.Elapsed + 1, Outcome.Playing, true, elf.Position + Vector2.down, false });
            animator.Update(.2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Build"), Is.True);
            Assert.That(hammer.gameObject.activeSelf, Is.True);
            var hammerRenderer = hammer.GetComponentInChildren<MeshRenderer>();
            var propSize = Vector3.Scale(hammerRenderer.GetComponent<MeshFilter>().sharedMesh.bounds.size,
                hammerRenderer.transform.lossyScale);
            Assert.That(propSize.magnitude, Is.InRange(.45f, .68f), $"Unrotated hammer size {propSize}");
            Assert.That(hammerRenderer.sharedMaterial.mainTexture, Is.Not.Null);
            Assert.That(appearance.GetComponentsInChildren<SkinnedMeshRenderer>().All(renderer => renderer.sharedMaterial.mainTexture != null));
            present.Invoke(appearance, new object[] { viewRoot, elf, match.Elapsed + 1.1, Outcome.Playing, true, elf.Position + Vector2.down, true });
            animator.Update(.2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Repair"), Is.True);
            Assert.That(hammer.gameObject.activeSelf, Is.True);
            position.SetValue(elf, elf.Position + Vector2.right * .5f);
            present.Invoke(appearance, new object[] { viewRoot, elf, match.Elapsed + 1.2, Outcome.Playing, true, null, false });
            animator.Update(.2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True);
            Assert.That(hammer.gameObject.activeSelf, Is.False);

            string directory = Environment.GetEnvironmentVariable("ART02_ELF_CAPTURE");
            if (string.IsNullOrEmpty(directory) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            Directory.CreateDirectory(directory);
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            var focus = appearance.transform.position + Vector3.up;
            var lods = appearance.GetComponent<LODGroup>();
            var otherElves = controller.GetComponentsInChildren<ElfAppearance>(true)
                .Where(other => other != appearance && other.transform.parent.gameObject.activeSelf)
                .Select(other => other.transform.parent.gameObject).ToArray();
            try
            {
                controller.enabled = false;
                foreach (var other in otherElves) other.SetActive(false);
                lods.ForceLOD(0);
                animator.speed = 0;
                appearance.transform.rotation = Quaternion.Euler(0, 205, 0);
                foreach (var shot in new[] {
                    ("Idle", .15f), ("Walk", .22f), ("Run", .21f), ("Dash", .29f),
                    ("Build", .34f), ("Build", .59f), ("Repair", .59f),
                    ("Hit", .48f), ("Death", .85f), ("Respawn", .55f), ("Victory", .55f), ("Defeat", .66f)
                })
                {
                    animator.Play(shot.Item1, 0, shot.Item2);
                    animator.Update(0);
                    hammer.gameObject.SetActive(shot.Item1 is "Build" or "Repair");
                    yield return null;
                    NorthRuinStyleSampleTests.Capture(camera, directory, $"{shot.Item1}_{Mathf.RoundToInt(shot.Item2 * 100)}", focus, 1.9f);
                }
            }
            finally
            {
                animator.speed = 1;
                foreach (var other in otherElves) other.SetActive(true);
                lods.ForceLOD(-1);
                controller.enabled = true;
            }
        }

        private static Vector3[] SampleBone(Animator animator, Transform bone, string state)
        {
            var positions = new Vector3[12];
            for (int i = 0; i < positions.Length; i++)
            {
                animator.Play(state, 0, (float)i / positions.Length);
                animator.Update(0);
                positions[i] = animator.transform.InverseTransformPoint(bone.position);
            }
            return positions;
        }
    }
}
