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
    public static class MapArtReviewBuilder
    {
        private const string Art = "Assets/_Game/Art/Environment";
        private const string KitPath = "Assets/_Game/Resources/MapEnvironmentKit.asset";
        private const string ReviewScene = "Assets/_Game/Scenes/MapArtReview.unity";
        private const string ReviewMeshes = Art + "/MapArtReviewGeometry.asset";

        [MenuItem("Tools/Troll vs Elves/Build Map Art Review")]
        public static void Build()
        {
            var map = new Arena(true);
            var kit = ImportKit(map);
            var previousScene = SceneManager.GetActiveScene();
            bool single = Application.isBatchMode || string.IsNullOrEmpty(previousScene.path);
            if (single && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, single ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var generated = new List<Mesh>();
            try
            {
                var environment = MapEnvironment.Build(map, null, kit, generated.Add);
                ValidateReview(map, environment, kit, generated.Count);
                PersistMeshes(environment.Root, generated);

                var guide = new GameObject("Review cameras").transform;
                var overview = CameraAt("01 · Valley overview", guide, new Vector3(0, 0, 0), 182, 63, 23);
                var market = CameraAt("02 · Market facade and middle crossing", guide, new Vector3(0, 0, -3f), 15f, 35.26439f, 166);
                var gate = map.Plots[3].Gate;
                var entrance = CameraAt("03 · Playable terrace and ramp", guide, new Vector3(gate.x - 7, 0, gate.y + 2), 25, 41, -67);
                var woods = map.Woods[3].center;
                var forest = CameraAt("04 · River, woodland and ruin", guide, new Vector3(woods.x - 9, 0, woods.y), 27, 38, 42);
                var camp = CameraAt("05 · Troll camp", guide, new Vector3(-8.5f, 0, 3), 9, 36, 20);
                var glade = CameraAt("06 · Forest belts and meadow", guide, new Vector3(87, 0, 2), 34, 41, -38);
                Vector2 ruin = environment.RuinClearings[map.RuinSites.Count];
                var ruins = CameraAt("07 · Elven ruins", guide, new Vector3(ruin.x, .7f, ruin.y), 9, 48, 23);
                market.enabled = entrance.enabled = forest.enabled = camp.enabled = glade.enabled = ruins.enabled = false;
                overview.gameObject.tag = "MainCamera";
                AddLighting();

                if (!EditorSceneManager.SaveScene(scene, ReviewScene))
                    throw new InvalidOperationException("The generated map review scene could not be saved.");
                AssetDatabase.SaveAssets();
                if (Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    string shots = Path.GetFullPath("../ArtSource/Blender/Environment/UnityReview");
                    Directory.CreateDirectory(shots);
                    Capture(overview, shots, "01_Valley");
                    Capture(market, shots, "02_Camp_and_Market");
                    Capture(entrance, shots, "03_Base_Entrance");
                    Capture(forest, shots, "04_River_and_Woodland");
                    Capture(camp, shots, "05_Troll_Camp");
                    Capture(glade, shots, "06_Forest_and_Meadow");
                    Capture(ruins, shots, "07_Elven_Ruins");
                }
                Debug.Log($"MAP ART VERIFIED: {map.Plots.Count} plots, {map.Bridges.Count} crossings, " +
                    $"{kit.models.Length} asset types, {environment.ModelInstances} model instances, " +
                    $"{environment.TreeInstances} trees ({environment.TerraceTrees} at terraces), " +
                    $"{environment.MeadowPatches} meadow patches, {environment.PlacedRockTypes} new rock variants, " +
                    $"{environment.RuinClearings.Count} ruin sites.");
            }
            finally
            {
                if (!single)
                {
                    SceneManager.SetActiveScene(previousScene);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        [MenuItem("Tools/Troll vs Elves/Open Map Art Review")]
        public static void Open()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ReviewScene) == null)
                Build();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            EditorSceneManager.OpenScene(ReviewScene);
            var view = SceneView.lastActiveSceneView;
            if (view != null)
                view.LookAt(Vector3.zero, Quaternion.Euler(63, 23, 0), 163, true);
        }

        private static MapEnvironmentKit ImportKit(Arena map)
        {
            const string modelFile = Art + "/EnvironmentKit.fbx";
            const string paletteFile = Art + "/EnvironmentPalette.png";
            AssetDatabase.ImportAsset(modelFile, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(paletteFile, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelFile);
            if (importer == null)
                throw new InvalidOperationException($"Missing model kit at {modelFile}.");
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;
            importer.isReadable = false;
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.SaveAndReimport();
            var paletteImporter = (TextureImporter)AssetImporter.GetAtPath(paletteFile);
            paletteImporter.sRGBTexture = true;
            paletteImporter.mipmapEnabled = false;
            paletteImporter.textureCompression = TextureImporterCompression.Uncompressed;
            paletteImporter.filterMode = FilterMode.Bilinear;
            paletteImporter.wrapMode = TextureWrapMode.Clamp;
            paletteImporter.SaveAndReimport();

            var atlas = Material("EnvironmentPalette", "Universal Render Pipeline/Lit");
            atlas.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(paletteFile));
            atlas.SetColor("_BaseColor", Color.white);
            atlas.SetFloat("_Smoothness", .23f);
            atlas.enableInstancing = true;
            EditorUtility.SetDirty(atlas);
            var terrain = Material("ValleyTerrain", "TrollVsElves/Map Surface");
            terrain.SetFloat("_Water", 0);
            EditorUtility.SetDirty(terrain);
            var river = Material("ValleyWater", "TrollVsElves/Map Surface");
            river.SetFloat("_Water", 1);
            EditorUtility.SetDirty(river);
            const string maskFile = Art + "/LandscapeMask.png";
            MapLandscapeMask.Write(map, maskFile);
            AssetDatabase.ImportAsset(maskFile, ImportAssetOptions.ForceSynchronousImport);
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(maskFile);
            maskImporter.sRGBTexture = false;
            maskImporter.alphaIsTransparency = false;
            maskImporter.textureCompression = TextureImporterCompression.Uncompressed;
            maskImporter.filterMode = FilterMode.Bilinear;
            maskImporter.wrapMode = TextureWrapMode.Clamp;
            maskImporter.SaveAndReimport();
            var ground = Material("ValleyFloor", "TrollVsElves/Map Surface");
            var extent = MapEnvironment.GroundBounds(map);
            ground.SetFloat("_UseMask", 1);
            ground.SetVector("_GroundBounds", new Vector4(extent.xMin, extent.yMin, 1 / extent.width, 1 / extent.height));
            ground.SetTexture("_LandMask", AssetDatabase.LoadAssetAtPath<Texture2D>(maskFile));
            EditorUtility.SetDirty(ground);

            var meshes = AssetDatabase.LoadAllAssetsAtPath(modelFile).OfType<Mesh>()
                .Where(m => m.name.LastIndexOf("_LOD", StringComparison.Ordinal) >= 0);
            var models = meshes.GroupBy(mesh => mesh.name.Substring(0, mesh.name.LastIndexOf("_LOD", StringComparison.Ordinal)))
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(g => new MapEnvironmentKit.Model
                {
                    id = g.Key,
                    levels = g.OrderBy(item => item.name, StringComparer.Ordinal).ToArray()
                }).ToArray();
            if (models.Length < 45)
                throw new InvalidOperationException($"Expected the full environment kit, received {models.Length} models.");
            Vector3 bridge = models.Single(m => m.id == "bridge_arch").levels[0].bounds.size;
            Vector3 oak = models.Single(m => m.id == "oak_adult").levels[0].bounds.size;
            if (bridge.x < 13 || bridge.x > 15 || bridge.z < 9 || bridge.z > 11 || oak.y < 7 || oak.y > 10)
                throw new InvalidOperationException($"FBX axis or unit mismatch. Bridge bounds {bridge}, oak bounds {oak}.");
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<MapEnvironmentKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }
            kit.models = models;
            kit.atlas = atlas;
            kit.ground = ground;
            kit.terrain = terrain;
            kit.water = river;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            return kit;
        }

        private static Material Material(string name, string shaderName)
        {
            string path = $"{Art}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException($"Could not find shader {shaderName}.");
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal static void PersistMeshes(Transform root, List<Mesh> generated)
        {
            var previous = AssetDatabase.LoadAllAssetsAtPath(ReviewMeshes).OfType<Mesh>().ToDictionary(m => m.name);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!generated.Contains(mesh)) continue;
                if (previous.TryGetValue(mesh.name, out var reused))
                {
                    EditorUtility.CopySerialized(mesh, reused);
                    EditorUtility.SetDirty(reused);
                    filter.sharedMesh = reused;
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
                else if (AssetDatabase.LoadMainAssetAtPath(ReviewMeshes) == null)
                {
                    AssetDatabase.CreateAsset(mesh, ReviewMeshes);
                }
                else
                {
                    AssetDatabase.AddObjectToAsset(mesh, ReviewMeshes);
                }
            }
        }

        private static Camera CameraAt(string name, Transform parent, Vector3 focus, float size, float pitch, float yaw)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var angle = Quaternion.Euler(pitch, yaw, 0);
            obj.transform.SetPositionAndRotation(focus - angle * Vector3.forward * (size * 2.95f + 36), angle);
            var camera = obj.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = size;
            camera.nearClipPlane = .3f;
            camera.farClipPlane = 1100;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.22f, .29f, .30f);
            return camera;
        }

        private static void AddLighting()
        {
            var obj = new GameObject("Sun · warm daylight");
            obj.transform.rotation = Quaternion.Euler(48, -32, 0);
            var sun = obj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, .93f, .83f);
            sun.intensity = 1.57f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.49f, .55f, .62f);
        }

        private static void ValidateReview(Arena map, MapEnvironment environment, MapEnvironmentKit kit, int generatedMeshes)
        {
            if (map.Plots.Count != 10 || map.Bridges.Count != 3 || environment.TreeInstances < 730 ||
                environment.MeadowPatches < 950 || generatedMeshes != 14 || environment.PlacedRockTypes != 10 ||
                environment.TerraceTrees < 15 || environment.RuinClearings.Count < 8 ||
                environment.NewRuinsPlaced != environment.RuinClearings.Count - map.RuinSites.Count)
                throw new InvalidOperationException($"Incomplete review layout. Trees {environment.TreeInstances}, " +
                    $"terrace trees {environment.TerraceTrees}, meadow {environment.MeadowPatches}, meshes {generatedMeshes}, " +
                    $"rock types {environment.PlacedRockTypes}, new ruins {environment.NewRuinsPlaced}.");
            if (environment.Root.GetComponentsInChildren<Collider>().Length != 0)
                throw new InvalidOperationException("Art must not own navigation colliders.");
            if (kit.atlas.shader == null || kit.terrain.shader == null || kit.water.shader == null)
                throw new InvalidOperationException("A URP material could not be resolved.");
        }

        private static void Capture(Camera camera, string folder, string name)
        {
            const int width = 1440, height = 980;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
