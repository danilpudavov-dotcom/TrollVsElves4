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
    public sealed class VS04TurfCapture
    {
        [UnityTest]
        public IEnumerator CaptureGameMapFromTheSameThreeCameras()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            Assert.That(camera.orthographic, Is.True);
            var environment = controller.transform.Find("VS04 · Environment");
            var turf = environment.Find("08 · Road and forest verge");
            Assert.That(turf, Is.Not.Null);
            var chunks = turf.GetComponentsInChildren<MeshRenderer>();
            Assert.That(chunks.Length, Is.InRange(12, 144));
            Assert.That(turf.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(chunks[0].sharedMaterial.GetTexture("_TurfDetail"), Is.Not.Null);
            Assert.That(chunks[0].sharedMaterial.shader.isSupported, Is.True);
            Assert.That(RenderSettings.sun, Is.EqualTo(controller.transform.Find("Sun").GetComponent<Light>()));
            var triangles = turf.GetComponentsInChildren<MeshFilter>().Sum(filter => (long)filter.sharedMesh.GetIndexCount(0) / 3);
            Assert.That(triangles, Is.LessThan(130000));
            Debug.Log($"VS04 turf: {chunks.Length} visual chunks and {triangles} triangles.");
            string directory = Environment.GetEnvironmentVariable("VS04_TURF_CAPTURE");
            if (string.IsNullOrEmpty(directory) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(directory);
            NorthRuinStyleSampleTests.Capture(camera, directory, "01_Ruins", new Vector3(-54, 1, 16), 13);
            NorthRuinStyleSampleTests.Capture(camera, directory, "02_North_Crossing", new Vector3(32, 1, 64), 18);
            NorthRuinStyleSampleTests.Capture(camera, directory, "03_Camp", new Vector3(-13, 1, 11), 16);
        }
    }
}
