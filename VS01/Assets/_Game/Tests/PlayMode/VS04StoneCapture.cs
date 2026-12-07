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
    public sealed class VS04StoneCapture
    {
        [UnityTest]
        public IEnumerator StonesUseVisualMeshesAndKeepCrossingsOpen()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var environment = controller.transform.Find("VS04 · Environment");
            var map = new Arena(true);
            foreach (Rect bridge in map.Bridges)
                for (float x = bridge.xMin; x <= bridge.xMax; x += .5f)
                    Assert.That(map.PermanentSpace(new Vector2(x, bridge.center.y), .7f), Is.True);

            var rocks = environment.Find("10 · Stone details");
            if (Environment.GetEnvironmentVariable("VS04_STONE_STAGE") != "Before")
            {
                Assert.That(rocks, Is.Not.Null);
                Assert.That(environment.GetComponentsInChildren<Collider>(true), Is.Empty);
                string[] ids = {
                    "rock_rounded_moss", "rock_warm_sandstone", "stone_woodland_fragments",
                    "rock_split_granite", "rock_blunt_slab", "stone_path_chips",
                    "rock_low_scree", "rock_layered_shelf", "stone_waterline_shingle",
                    "rock_twin_spires", "rock_violet_shale", "rock_broken_crown"
                };
                var kit = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
                var groups = environment.GetComponentsInChildren<LODGroup>()
                    .Where(group => ids.Contains(group.name)).ToArray();
                foreach (string id in ids)
                {
                    var model = kit.referenceModels.Single(entry => entry.id == id);
                    var instances = groups.Where(group => group.name == id).ToArray();
                    Assert.That(instances, Is.Not.Empty, id);
                    Assert.That(model.materials.Single().mainTexture, Is.Not.Null, id);
                    Assert.That(model.levels.Length, Is.EqualTo(3), id);
                    foreach (var group in instances)
                    {
                        var levels = group.GetLODs();
                        Assert.That(levels[0].renderers.Single().GetComponent<MeshFilter>().sharedMesh, Is.SameAs(model.levels[0]));
                    }
                }
                foreach (var group in rocks.GetComponentsInChildren<LODGroup>())
                {
                    var bounds = group.GetLODs()[0].renderers.Single().bounds;
                    var footprint = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
                    Assert.That(map.Bridges.Any(bridge => bridge.Overlaps(footprint)), Is.False);
                    Assert.That(map.Plots.Any(plot => plot.Ramp.Overlaps(footprint) || plot.Bounds.Overlaps(footprint)), Is.False);
                }
                Debug.Log($"VS04 stone pack: {ids.Length} silhouettes, {groups.Length} instances.");
            }

            string directory = Environment.GetEnvironmentVariable("VS04_STONE_CAPTURE");
            if (string.IsNullOrWhiteSpace(directory) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(directory);
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            NorthRuinStyleSampleTests.Capture(camera, directory, "01_Forest_Rocks", new Vector3(-16.5f, 1, 33), 12f);
            NorthRuinStyleSampleTests.Capture(camera, directory, "02_River_Shore", new Vector3(20, 1, 48), 16f);
            NorthRuinStyleSampleTests.Capture(camera, directory, "03_Southern_Rocks", new Vector3(-105, 1, -60), 14f);
        }
    }
}
