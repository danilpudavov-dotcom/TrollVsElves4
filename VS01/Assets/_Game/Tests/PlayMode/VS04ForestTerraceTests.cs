using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Vs01
{
    public sealed class VS04ForestTerraceTests
    {
        [UnityTest]
        public IEnumerator LiveGameUsesNewForestAndPreservesTerraceFootprints()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var environment = controller.transform.Find("VS04 · Environment");
            var map = new Arena(true);
            Assert.That(map.Plots.Count, Is.EqualTo(10));
            Assert.That(map.Bridges.Count, Is.EqualTo(3));
            var output = Environment.GetEnvironmentVariable("VS04_FOREST_CAPTURE");
            if (Environment.GetEnvironmentVariable("VS04_FOREST_STAGE") != "Before")
            {
                Assert.That(controller.GetComponent<OakGroveStudy>().enabled, Is.False);
                var kit = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
                var models = kit.referenceModels.Where(entry => entry.id.StartsWith("oak_") || entry.id.StartsWith("pine_")).ToArray();
                Assert.That(models.Length, Is.EqualTo(5));
                Assert.That(models.All(model => model.levels.Length == 3 && model.materials[0].mainTexture != null));
                var generated = environment.GetComponentsInChildren<LODGroup>()
                    .Where(group => models.Any(model => model.id == group.name)).ToArray();
                Assert.That(generated.Length, Is.GreaterThan(690));
                foreach (var group in generated)
                    Assert.That(MeshOf(group), Is.SameAs(models.Single(model => model.id == group.name).levels[0]));
                var dressed = controller.gameObject.scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<LODGroup>())
                    .Where(group => group.name is "canopy_ancient_oak" or "canopy_autumn_birch" or "canopy_ridgeline_fir" or
                        "terrace_alder" or "terrace_yew").ToArray();
                Assert.That(dressed.Length, Is.GreaterThan(90));
                Assert.That(dressed.All(group => models.Any(model => model.levels[0] == MeshOf(group))));
                foreach (var group in dressed)
                foreach (var lod in group.GetLODs())
                {
                    Matrix4x4 matrix = lod.renderers.Single().localToWorldMatrix;
                    float x = matrix.MultiplyVector(Vector3.right).magnitude;
                    float y = matrix.MultiplyVector(Vector3.up).magnitude;
                    float z = matrix.MultiplyVector(Vector3.forward).magnitude;
                    Assert.That(x, Is.EqualTo(y).Within(.002f), group.name);
                    Assert.That(x, Is.EqualTo(z).Within(.002f), group.name);
                }
                var masonry = environment.Find("03 · Ten elven terraces/Elven terrace masonry");
                Assert.That(masonry.GetComponentsInChildren<Collider>(), Is.Empty);
                var stone = masonry.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(stone.bounds.max.y, Is.LessThanOrEqualTo(Arena.PlateauHeight));
                var vertices = stone.vertices;
                foreach (var plot in map.Plots)
                {
                    Assert.That(plot.Ramp.width > 0 && plot.Ramp.height > 0);
                    Assert.That(map.SurfaceHeight(plot.Gate + plot.ExitDirection * 4), Is.EqualTo(1.5f).Within(.00001f));
                    Assert.That(vertices.Any(vertex => plot.Ramp.Contains(new Vector2(vertex.x, vertex.z))), Is.False,
                        $"Stone entered the ramp of plot {plot.Id}");
                }
                Debug.Log($"VS04 forest and terraces: {generated.Length} runtime trees, {dressed.Length} hand-placed trees, {stone.GetIndexCount(0) / 3} masonry triangles.");
            }
            if (string.IsNullOrEmpty(output) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(output);
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            NorthRuinStyleSampleTests.Capture(camera, output, "01_Forest", new Vector3(87, 2, 2), 20);
            NorthRuinStyleSampleTests.Capture(camera, output, "04_Woodland_Close", new Vector3(87, 2, 2), 12);
            var baseSix = map.Plots[5];
            var center = baseSix.Bounds.center - Vector2.up * 5;
            NorthRuinStyleSampleTests.Capture(camera, output, "02_Elven_Terrace", new Vector3(center.x, 2, center.y), 22);
            NorthRuinStyleSampleTests.Capture(camera, output, "03_Crossing_and_Terrace", new Vector3(32, 1, 64), 18);
        }

        private static Mesh MeshOf(LODGroup group) =>
            group.GetLODs()[0].renderers.Single().GetComponent<MeshFilter>().sharedMesh;
    }
}
