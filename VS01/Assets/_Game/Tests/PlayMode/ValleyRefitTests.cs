using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Vs01
{
    public sealed class ValleyRefitTests
    {
        [UnityTest]
        public IEnumerator LiveGameMapUsesRefitAcrossTheValley()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var map = new Arena(true);
            var controller = Object.FindAnyObjectByType<MatchController>();
            var forest = controller.transform.Find("VS04 · Environment");
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            var kit = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
            Assert.That(map.Plots.Count, Is.EqualTo(10));
            Assert.That(map.Bridges.Count, Is.EqualTo(3));
            Assert.That(forest.GetComponentsInChildren<Collider>().Length, Is.Zero);
            Assert.That(forest.Find("06 · Settlement and start clearing/elf_start_stone"), Is.Not.Null);
            Assert.That(GameObject.Find("Three handmade wooden crossings").transform.childCount, Is.EqualTo(3));
            var overrides = kit.referenceModels.ToDictionary(model => model.id);
            var variants = kit.models.Where(model => model.id.StartsWith("oak_") || model.id.StartsWith("pine_"))
                .Select(model => overrides.TryGetValue(model.id, out var updated) ? updated : model).ToArray();
            Assert.That(variants.Length, Is.EqualTo(5));
            foreach (var model in variants)
            {
                Assert.That(model.levels.Length, Is.EqualTo(3));
                Assert.That(model.levels.All(m => m.GetIndexCount(0) > 0));
                Assert.That(model.materials.All(m => m.shader.isSupported && m.mainTexture != null));
                var placed = forest.GetComponentsInChildren<LODGroup>().FirstOrDefault(group => group.name == model.id);
                Assert.That(placed, Is.Not.Null, model.id);
                Assert.That(placed.GetLODs()[0].renderers[0].GetComponent<MeshFilter>().sharedMesh, Is.SameAs(model.levels[0]));
            }
            int instances = forest.GetComponentsInChildren<LODGroup>().Count(group =>
                group.name.StartsWith("oak_") || group.name.StartsWith("pine_"));
            Assert.That(instances, Is.GreaterThan(690));
            var dressed = controller.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<LODGroup>())
                .Where(group => group.name is "canopy_ancient_oak" or "canopy_autumn_birch" or
                    "canopy_ridgeline_fir" or "terrace_alder" or "terrace_yew").ToArray();
            Assert.That(dressed.Length, Is.GreaterThan(90));
            Assert.That(dressed.All(group => variants.Any(model => group.GetLODs()[0].renderers[0]
                .GetComponent<MeshFilter>().sharedMesh == model.levels[0])));
            Assert.That(forest.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                .Distinct().All(m => m != null && m.shader.isSupported));
            Debug.Log($"Valley refit: {instances} generated and {dressed.Length} hand-placed trees, " +
                $"{map.Plots.Count} plots and {map.Bridges.Count} crossings.");

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../../ArtSource/Blender/Environment/ForestRefit/Unity"));
            Directory.CreateDirectory(folder);
            Capture(camera, folder, "01_Valley", new Vector2(0, 0), 126);
            Capture(camera, folder, "02_Forest", new Vector2(87, 2), 22);
            Capture(camera, folder, "03_Camp_and_river", map.TrollSpawn, 22);
            Capture(camera, folder, "04_Terrace_and_ramp", map.Plots[3].Gate, 17);
            Capture(camera, folder, "05_Ruins", map.RuinSites[0], 14);
            Capture(camera, folder, "06_Elf_camp", map.ElfSafeZone.center, 16);
        }

        private static void Capture(Camera camera, string folder, string shot, Vector2 center, float size)
        {
            const int width = 1440, height = 900;
            Vector3 position = camera.transform.position;
            float zoom = camera.orthographicSize;
            var active = RenderTexture.active;
            var previous = camera.targetTexture;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.transform.position = new Vector3(center.x, size > 100 ? 0f : 2f, center.y) -
                    camera.transform.forward * (size > 100 ? 270f : 80f);
                camera.orthographicSize = size;
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, shot + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.transform.position = position;
                camera.orthographicSize = zoom;
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
