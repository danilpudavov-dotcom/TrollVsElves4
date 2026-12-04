// Stage-only authoring tool for fire fixtures, flame materials and elven approaches.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Vs01
{
    public static class VS04FireRampBake
    {
        private const string Art = "Assets/_Game/Art/Environment";
        private const string Folder = Art + "/FireAndApproaches";
        private const string Fbx = Folder + "/VS04_Fire_Approaches.fbx";
        private const string Kit = "Assets/_Game/Resources/MapEnvironmentKit.asset";
        private const string Review = "Assets/_Game/Scenes/MapArtReview.unity";
        private const string Detail = Art + "/DetailLayer/VS04DetailLayer.prefab";
        private static readonly string[] Names = { "torch", "brazier", "campfire", "ramp_ledge", "ramp_moss", "ramp_tread" };

        public static void Build()
        {
            Scene scene = EditorSceneManager.OpenScene(Review, OpenSceneMode.Single);
            AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            if (importer == null) throw new IOException(Fbx);
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.SaveAndReimport();
            var imported = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Mesh>().ToDictionary(mesh => mesh.name);
            if (imported.Count != 18) throw new InvalidOperationException($"Expected 18 FBX meshes, got {imported.Count}.");

            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>(Kit);
            var models = kit.models.ToDictionary(model => model.id);
            foreach (string id in Names)
            {
                var levels = Enumerable.Range(0, 3).Select(i => imported[$"polish_{id}_LOD{i}"]).ToArray();
                if (levels[0].GetIndexCount(0) <= levels[1].GetIndexCount(0) || levels[1].GetIndexCount(0) <= levels[2].GetIndexCount(0))
                    throw new InvalidOperationException($"Missing reduced LODs for {id}.");
                models[id] = new MapEnvironmentKit.Model { id = id, levels = levels };
            }
            kit.models = models.Values.OrderBy(model => model.id, StringComparer.Ordinal).ToArray();
            ImportFlame(kit);
            EditorUtility.SetDirty(kit);
            RetireOldRampOverlays();

            var map = new Arena(true);
            GameObject previous = scene.GetRootGameObjects().Single(go => go.name == "VS04 · Environment");
            var environment = VS04TrollCampBake.RebuildEnvironment(previous, map, kit);
            var ramps = environment.transform.Find("03 · Ten elven terraces");
            var settlement = environment.transform.Find("06 · Settlement and start clearing");
            int rampsBuilt = ramps.Cast<Transform>().Count(node => node.name.StartsWith("Ramp "));
            int fixtures = settlement.GetComponentsInChildren<Transform>().Count(node => node.name == "Animated flame");
            if (rampsBuilt != 10 || fixtures != 5 || ramps.GetComponentsInChildren<Collider>().Length != 0)
                throw new InvalidOperationException($"Incomplete approach models or fire fixtures: {rampsBuilt} ramps, {fixtures} fires.");

            var guide = scene.GetRootGameObjects().Single(go => go.name == "Review cameras").transform;
            var fire = settlement.Find("campfire").position;
            var brazier = settlement.Cast<Transform>().Where(node => node.name == "brazier")
                .OrderByDescending(node => node.position.x).First().position;
            Camera[] cameras =
            {
                View(guide,"20_Campfire",fire + Vector3.up*.83f,3.55f,31,205),
                RampView(guide,"21_Elven_Approach",map.Plots[8],11.2f,37,29),
                RampView(guide,"22_Elven_Approach_West",map.Plots[3],12.9f,38,-27),
                View(guide,"23_Market_Brazier",brazier + Vector3.up*1.12f,2.95f,29,-96)
            };
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Review);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                string path = Path.GetFullPath("../ArtSource/Blender/Environment/UnityReview");
                Directory.CreateDirectory(path);
                foreach (Camera camera in cameras) Capture(path, camera);
            }
            Debug.Log($"VS04 FIRE AND APPROACHES VERIFIED: {rampsBuilt} ramp surfaces, {fixtures} animated fire fixtures, {imported.Count} FBX mesh LODs.");
        }


        private static void ImportFlame(MapEnvironmentKit kit)
        {
            const string materialPath = Folder + "/VS04CampFlame.mat";
            const string meshPath = Folder + "/VS04CampFlameCard.asset";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (mat == null)
            {
                var shader = Shader.Find("TrollVsElves/VS04 Camp Flame");
                if (shader == null || !shader.isSupported) throw new InvalidOperationException("Camp flame shader unavailable.");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, materialPath);
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "VS04 · camera-facing flame" };
                mesh.vertices = new[] { new Vector3(-.5f,0,0), new Vector3(.5f,0,0), new Vector3(-.5f,1,0), new Vector3(.5f,1,0) };
                mesh.uv = new[] { new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1) };
                mesh.triangles = new[] { 0,2,1, 1,2,3 };
                mesh.bounds = new Bounds(Vector3.up*.5f, new Vector3(1.3f,1.08f,1.3f));
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            kit.flame = mat;
            kit.flameCard = mesh;
        }

        private static void RetireOldRampOverlays()
        {
            var content = PrefabUtility.LoadPrefabContents(Detail);
            try
            {
                int removed = 0;
                foreach (Transform node in content.GetComponentsInChildren<Transform>(true))
                {
                    if (node.name != "Worn ramp connection" || !node.gameObject.activeSelf) continue;
                    node.gameObject.SetActive(false);
                    removed++;
                }
                if (removed > 0 && PrefabUtility.SaveAsPrefabAsset(content, Detail) == null) throw new IOException(Detail);
            }
            finally { PrefabUtility.UnloadPrefabContents(content); }
        }

        private static Camera RampView(Transform guide, string name, BasePlot plot, float size, float pitch, float tilt)
        {
            var focus = plot.Gate + plot.ExitDirection * 3.65f;
            float yaw = Mathf.Atan2(-plot.ExitDirection.x, -plot.ExitDirection.y) * Mathf.Rad2Deg + tilt;
            return View(guide, name, new Vector3(focus.x, 1.0f, focus.y), size, pitch, yaw);
        }

        private static Camera View(Transform guide, string name, Vector3 focus, float size, float pitch, float yaw)
        {
            Transform previous = guide.Find(name);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var obj = new GameObject(name);
            obj.transform.SetParent(guide, false);
            var camera = obj.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = size;
            camera.farClipPlane = 900;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.22f,.29f,.30f);
            camera.transform.rotation = Quaternion.Euler(pitch,yaw,0);
            camera.transform.position = focus - camera.transform.forward*(size*2.95f+36);
            return camera;
        }

        private static void Capture(string folder, Camera camera)
        {
            const int w = 1440, h = 980;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,camera.name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
