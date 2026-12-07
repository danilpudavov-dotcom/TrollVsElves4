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
    public sealed class VS04ReferencePackTests
    {
        [UnityTest]
        public IEnumerator ReferencePackUsesOriginalMapPlacement()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var environment = controller.transform.Find("VS04 · Environment");
            var kit = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
            string[] ids = { "ruin_pillar", "rock_rounded_moss", "ruin_wall", "bush", "ruin_arch" };
            var pack = kit.referenceModels.Where(model => ids.Contains(model.id)).ToArray();
            Assert.That(pack.Select(model => model.id), Is.EquivalentTo(ids));
            Assert.That(environment.GetComponentsInChildren<Collider>(true), Is.Empty);
            var existing = kit.models.ToDictionary(model => model.id);
            var replacements = pack.ToDictionary(model => model.id);
            var instances = environment.GetComponentsInChildren<LODGroup>()
                .Where(group => replacements.ContainsKey(group.name)).ToArray();

            foreach (string id in ids)
            {
                var placed = instances.Where(group => group.name == id).ToArray();
                Assert.That(placed, Is.Not.Empty, id);
                var model = replacements[id];
                Assert.That(model.materials.Single().mainTexture, Is.Not.Null, id);
                foreach (var group in placed)
                {
                    var levels = group.GetLODs();
                    Assert.That(levels.Length, Is.EqualTo(3), id);
                    for (int i = 0; i < levels.Length; ++i)
                    {
                        var renderer = levels[i].renderers.Single();
                        Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(model.levels[i]), id);
                        Assert.That(renderer.sharedMaterial, Is.SameAs(model.materials[0]), id);
                    }
                }
                Debug.Log($"VS04 reference pack · {id}: {placed.Length} visible instances");
            }

            string output = Environment.GetEnvironmentVariable("VS04_PACK_CAPTURE");
            if (string.IsNullOrWhiteSpace(output) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(output);
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            CaptureViews(camera, output, "After");
            try
            {
                foreach (var instance in instances)
                    ApplyVisual(instance, existing[instance.name], kit.atlas);
                CaptureViews(camera, output, "Before");
            }
            finally
            {
                foreach (var instance in instances)
                    ApplyVisual(instance, replacements[instance.name], kit.atlas);
            }
        }

        private static void CaptureViews(Camera camera, string output, string suffix)
        {
            NorthRuinStyleSampleTests.Capture(camera, output, "01_Valley_" + suffix, Vector3.zero, 126f);
            NorthRuinStyleSampleTests.Capture(camera, output, "02_Elven_Ruins_" + suffix, new Vector3(-54, 1, 16), 12f);
            NorthRuinStyleSampleTests.Capture(camera, output, "03_South_Pass_" + suffix, new Vector3(27, 1, -72), 25f);
        }

        private static void ApplyVisual(LODGroup group, MapEnvironmentKit.Model model, Material atlas)
        {
            var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; ++i)
            {
                var renderer = levels[i].renderers.Single();
                renderer.GetComponent<MeshFilter>().sharedMesh = model.levels[i];
                if (model.materials != null && model.materials.Length > 0)
                    renderer.sharedMaterials = model.materials;
                else
                    renderer.sharedMaterial = atlas;
            }
            group.RecalculateBounds();
        }
    }
}
