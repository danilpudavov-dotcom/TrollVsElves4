using System;
using System.Collections;
using System.IO;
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
    public sealed class VS04ShopAndPlantsTests
    {
        [UnityTest]
        public IEnumerator OneShopHasThreeUsableSectionsAndSixBotanicalModels()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller = Object.FindAnyObjectByType<MatchController>();
            var match = (MatchSimulation)typeof(MatchController)
                .GetField("match", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
            var kit = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
            var environment = controller.transform.Find("VS04 · Environment");
            var landmarks = environment.Find("06 · Settlement and start clearing");
            var shop = landmarks.Find("shared_market");
            var hut = landmarks.Find("troll_hut");
            Assert.That(shop.GetComponent<LODGroup>().GetLODs().Length, Is.EqualTo(3));
            Assert.That(hut.GetComponent<LODGroup>().GetLODs().Length, Is.EqualTo(3));
            Assert.That(shop.position.x, Is.EqualTo(match.Map.ShopCenter.x));
            Assert.That(shop.position.z, Is.EqualTo(match.Map.ShopCenter.y));
            var camera = controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            var storefront = -shop.forward;
            Assert.That(Vector3.Dot(storefront, -camera.transform.forward), Is.GreaterThan(.3f));
            Assert.That(hut.position.x, Is.EqualTo(match.Map.CampHut.center.x));
            Assert.That(hut.position.z, Is.EqualTo(match.Map.CampHut.center.y));
            Assert.That(shop.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(hut.GetComponentsInChildren<Collider>(), Is.Empty);
            foreach (var visual in new[] { shop, hut })
            {
                var model = kit.referenceModels.Single(item => item.id == visual.name);
                var renderers = visual.GetComponent<LODGroup>().GetLODs();
                Assert.That(renderers[0].renderers.Single().GetComponent<MeshFilter>().sharedMesh, Is.SameAs(model.levels[0]));
                Assert.That(model.materials.Any(material => material.mainTexture != null), Is.True);
            }

            var commerce = controller.transform.Find("Торговый ряд");
            Assert.That(commerce.childCount, Is.EqualTo(3));
            Assert.That(commerce.GetComponentsInChildren<MeshRenderer>(), Is.Empty);
            Assert.That(commerce.GetComponentsInChildren<BoxCollider>().Length, Is.EqualTo(3));
            var heroPosition = typeof(HeroState).GetProperty(nameof(HeroState.Position));
            if (match.ActiveRole == Role.Elf)
                Assert.That(match.SwitchRole(Role.Elf), Is.True);
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++)
            {
                var section = (Merchant)i;
                var counter = commerce.GetChild(i);
                Assert.That(match.Map.TryMerchant(section, out var approach), Is.True);
                Assert.That(match.Map.PermanentSpace(approach, .65f), Is.True);
                Assert.That(counter.position.x, Is.EqualTo(approach.x).Within(.02f));
                var approachWorld = new Vector3(approach.x, 1.65f, approach.y);
                Assert.That(Vector3.Dot(approachWorld - shop.position, storefront), Is.GreaterThan(2f));
                Assert.That(Physics.Raycast(approachWorld + storefront, -storefront, out var hit, 3f, 1 << 8), Is.True);
                Assert.That(hit.collider.transform.parent, Is.SameAs(counter));
                heroPosition.SetValue(match.Troll, approach);
                Assert.That(match.CheckMerchant(Role.Troll, section), Is.EqualTo(TrollOrder.Allowed));
            }

            var plants = environment.Find("09 · Ground plants and wildflowers");
            Assert.That(plants.GetComponentsInChildren<Collider>(), Is.Empty);
            var instances = plants.GetComponentsInChildren<LODGroup>();
            Assert.That(instances.Length, Is.GreaterThan(120));
            Assert.That(instances.Select(instance => instance.name).Distinct().Count(), Is.EqualTo(6));
            Assert.That(instances.All(instance => instance.GetLODs().Length == 3), Is.True);
            Debug.Log($"VS04 shop and plants: three stalls and {instances.Length} plants.");

            string directory = Environment.GetEnvironmentVariable("VS04_SHOP_CAPTURE");
            if (string.IsNullOrWhiteSpace(directory) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            Directory.CreateDirectory(directory);
            NorthRuinStyleSampleTests.Capture(camera, directory, "01_Camp", new Vector3(-13, 1, 11), 16);
            NorthRuinStyleSampleTests.Capture(camera, directory, "02_Woodland", new Vector3(-54, 1, 16), 13);
            NorthRuinStyleSampleTests.Capture(camera, directory, "03_Shop_Facade", shop.position + Vector3.up * 1.55f, 7.5f);
        }
    }
}
