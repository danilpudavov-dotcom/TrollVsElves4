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
    public sealed class NorthRuinStyleSampleTests
    {
        [UnityTest]
        public IEnumerator NorthBridgeSamplePreservesPassagesAndRendersInGameMap()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var map = new Arena(true);
            foreach (Rect bridge in map.Bridges)
            {
                for (float x = bridge.xMin; x <= bridge.xMax; x += .5f)
                    Assert.That(map.PermanentSpace(new Vector2(x, bridge.center.y), .7f), Is.True,
                        $"Crossing at ({x}, {bridge.center.y})");
            }

            var controller = Object.FindAnyObjectByType<MatchController>();
            var visual = GameObject.Find("North crossing · Broken elven arch");
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.GetComponentsInChildren<Collider>(true), Is.Empty);
            var lods = visual.GetComponent<LODGroup>().GetLODs();
            Assert.That(lods.Length, Is.EqualTo(3));
            Bounds bounds = lods[0].renderers.Single().bounds;
            var footprint = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
            Assert.That(map.Plots.Any(plot => plot.Bounds.Overlaps(footprint) || plot.Ramp.Overlaps(footprint)),
                Is.False);
            Assert.That(map.Bridges.Any(bridge => bridge.Overlaps(footprint)), Is.False);
            Assert.That(lods.Select(lod => lod.renderers.Single().sharedMaterial.shader.name).Distinct(),
                Is.EqualTo(new[] { "Universal Render Pipeline/Lit" }));
            var original = visual.transform.parent.GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => !renderer.transform.IsChildOf(visual.transform)).ToArray();
            Assert.That(original, Is.Not.Empty);
            Assert.That(original.All(renderer => !renderer.enabled), Is.True);

            string output = Environment.GetEnvironmentVariable("VS04_STYLE_CAPTURE");
            if (string.IsNullOrWhiteSpace(output) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(output);
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            Vector3 center = new Vector3(32, 1, 64);
            Capture(camera, output, "02_After", center, 18f);
            Capture(camera, output, "03_Arch_in_game", visual.transform.position + Vector3.up * 2, 12f);
            visual.SetActive(false);
            foreach (var renderer in original) renderer.enabled = true;
            try { Capture(camera, output, "01_Before", center, 18f); }
            finally
            {
                foreach (var renderer in original) renderer.enabled = false;
                visual.SetActive(true);
            }
        }

        internal static void Capture(Camera camera, string folder, string shot, Vector3 focus, float size)
        {
            const int width = 1680, height = 1000;
            var position = camera.transform.position;
            var zoom = camera.orthographicSize;
            var active = RenderTexture.active;
            var previous = camera.targetTexture;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.transform.position = focus - camera.transform.forward * (size > 72 ? 270 : 80);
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
