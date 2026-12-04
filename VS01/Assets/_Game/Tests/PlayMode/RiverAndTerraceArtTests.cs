using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Vs01
{
    public sealed class RiverAndTerraceArtTests
    {
        [UnityTest]
        public IEnumerator TerraceClearsTheVisibleFootprintAndRestoresItAfterDemolition()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var match = (MatchSimulation)typeof(MatchController)
                .GetField("match", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
            var plot = match.Map.Plots[3];
            typeof(HeroState).GetProperty(nameof(HeroState.Position)).SetValue(match.Elf, plot.Gate + plot.ExitDirection * 3);
            Assert.That(match.Claim(match.Elf.Id, plot.Id), Is.EqualTo(ClaimStatus.Allowed));
            var meadow = GameObject.Find("B04 · Occupancy-masked meadow").GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            meadow.GetPropertyBlock(block);
            var mask = (Texture2D)block.GetTexture("_OccupiedMask");
            Assert.That(mask, Is.Not.Null);

            var cell = new Vector2Int(-49, -17);
            var footprint = match.Area(BuildingKind.Archer, cell);
            Vector2 neighbour = footprint.center + Vector2.down * 4;
            Assert.That(Covered(mask, match.Map.Bounds, footprint.center), Is.False);
            Assert.That(match.Build(Role.Elf, BuildingKind.Archer, cell), Is.EqualTo(Placement.Allowed));
            var tower = match.Buildings.Single(building => building.Kind == BuildingKind.Archer);
            Assert.That(tower.Complete(match.Elapsed), Is.False);
            yield return null;
            yield return null;
            for (float x = footprint.xMin + 1; x < footprint.xMax; x += 2)
            for (float z = footprint.yMin + 1; z < footprint.yMax; z += 2)
                Assert.That(Covered(mask, match.Map.Bounds, new Vector2(x, z)), Is.True);
            Assert.That(Covered(mask, match.Map.Bounds, neighbour), Is.False);

            Assert.That(match.SwitchRole(Role.Elf), Is.True);
            yield return null;
            yield return null;
            Assert.That(Covered(mask, match.Map.Bounds, footprint.center), Is.False);
            Assert.That(match.SwitchRole(Role.Troll), Is.True);
            yield return null;
            yield return null;
            Assert.That(Covered(mask, match.Map.Bounds, footprint.center), Is.True);

            typeof(MatchSimulation).GetMethod("DealTrollDamage", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(match, new object[] { tower.Id, 9999f, false });
            Assert.That(match.FindBuilding(tower.Id), Is.Null);
            yield return null;
            yield return null;
            Assert.That(Covered(mask, match.Map.Bounds, footprint.center), Is.False);
        }

        [UnityTest]
        public IEnumerator RiverUsesTheNewCrossingAndAnimatesInGameMap()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            Transform oldRiver = controller.transform.Find("VS04 · Environment/02 · River and crossings");
            Assert.That(oldRiver.GetComponentsInChildren<Transform>().Any(t => RiverAndTerraceArt.UsesReplacement(t.name)), Is.False);
            Assert.That(GameObject.Find("Three handmade wooden crossings").transform.childCount, Is.EqualTo(3));
            Shader shader = oldRiver.Find("River ribbon").GetComponent<Renderer>().sharedMaterial.shader;
            Assert.That(shader.name, Is.EqualTo("TrollVsElves/VS04 River Flow"));
            Assert.That(shader.isSupported, Is.True);

            var cameraObject = new GameObject("River motion test camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 9;
            camera.transform.rotation = Quaternion.Euler(76, 4, 0);
            camera.transform.position = new Vector3(15, 0, 25) - camera.transform.forward * 45;
            try
            {
                Color32[] first = Observe(camera);
                yield return new WaitForSecondsRealtime(.85f);
                Color32[] later = Observe(camera);
                int changing = first.Zip(later, (a, b) => Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)).Count(delta => delta > 4);
                Assert.That(changing, Is.GreaterThan(250));
            }
            finally { Object.Destroy(cameraObject); }
        }

        private static bool Covered(Texture2D mask, Rect map, Vector2 point)
        {
            int x = Mathf.FloorToInt((point.x - map.xMin) / map.width * mask.width);
            int z = Mathf.FloorToInt((point.y - map.yMin) / map.height * mask.height);
            return mask.GetPixel(x, z).r > .5f;
        }

        private static Color32[] Observe(Camera camera)
        {
            const int size = 240;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(size, size, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                return pixels.GetPixels32();
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
