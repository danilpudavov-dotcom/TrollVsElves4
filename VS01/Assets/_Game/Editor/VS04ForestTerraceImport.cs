using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Vs01
{
    public static class VS04ForestTerraceImport
    {
        private const string Folder = "Assets/_Game/Art/Environment/VS04ForestTerrace";
        private const string GameMap = "Assets/_Game/Scenes/GameMap.unity";

        [MenuItem("Tools/Troll vs Elves/Import VS04 Forest and Terraces")]
        public static void Import()
        {
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (kit == null || shader == null)
                throw new InvalidOperationException("The existing environment kit and URP Lit shader are required.");
            var families = new[]
            {
                new[] { ("AncientOak", "oak_spread"), ("GroveOak", "oak_adult") },
                new[] { ("YoungFir", "pine_young") },
                new[] { ("OliveTree", "oak_young") },
                new[] { ("LayeredFir", "pine_adult") },
            };
            var models = new Dictionary<string, MapEnvironmentKit.Model>(StringComparer.Ordinal);
            foreach (var family in families)
            {
                string name = family[0].Item1;
                string path = $"{Folder}/{name}/{name}";
                var texture = VS04ShopAndPlantsImport.Texture(path + "_BaseColor.png");
                var material = VS04ShopAndPlantsImport.Surface(path + "_Tree.mat", shader, texture, .13f);
                var meshes = VS04ShopAndPlantsImport.ImportMeshes(path + ".fbx", material);
                foreach (var (asset, id) in family)
                {
                    var model = VS04ShopAndPlantsImport.SelectModel(meshes, asset, id);
                    Vector3 size = model.levels[0].bounds.size;
                    Vector3 old = kit.models.Single(entry => entry.id == id).levels[0].bounds.size;
                    if (model.materials.Length != 1 || model.materials[0] != material ||
                        size.x > old.x + .05f || size.y > old.y + .05f || size.z > old.z + .05f)
                        throw new InvalidOperationException($"{asset} does not match the existing {id} envelope or material.");
                    models.Add(id, model);
                }
            }
            kit.referenceModels = kit.referenceModels.Where(entry => !models.ContainsKey(entry.id))
                .Concat(models.Values).ToArray();
            EditorUtility.SetDirty(kit);

            var prefabTrees = new Dictionary<string, MapEnvironmentKit.Model>
            {
                ["canopy_ancient_oak"] = models["oak_spread"],
                ["canopy_autumn_birch"] = models["oak_young"],
                ["canopy_ridgeline_fir"] = models["pine_adult"],
                ["terrace_alder"] = models["oak_young"],
                ["terrace_yew"] = models["pine_young"]
            };
            MapForestRefitImport.RefreshPlacedTrees(prefabTrees, fitUniformly: true);
            DisableOakStudy();
            AssetDatabase.SaveAssets();
        }

        private static void DisableOakStudy()
        {
            Scene scene = SceneManager.GetSceneByPath(GameMap);
            bool wasOpen = scene.isLoaded;
            if (!wasOpen)
                scene = EditorSceneManager.OpenScene(GameMap, OpenSceneMode.Additive);
            bool alreadyDirty = scene.isDirty;
            try
            {
                var studies = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<OakGroveStudy>(true));
                foreach (var study in studies)
                {
                    if (!study.enabled) continue;
                    study.enabled = false;
                    EditorUtility.SetDirty(study);
                    EditorSceneManager.MarkSceneDirty(scene);
                }
                if (!alreadyDirty && scene.isDirty && !EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("The replacement forest could not be saved in GameMap.");
            }
            finally
            {
                if (!wasOpen)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
