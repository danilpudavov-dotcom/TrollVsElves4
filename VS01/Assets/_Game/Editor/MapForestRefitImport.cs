using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public static class MapForestRefitImport
    {
        private const string Art = "Assets/_Game/Art/Environment";
        private const string Forest = Art + "/ForestRefit";

        [MenuItem("Tools/Troll vs Elves/Import Valley Forest")]
        public static void Import()
        {
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
            string[] newPropIds = { "elf_start_stone", "camp_fence", "camp_pot" };
            var props = AssetDatabase.LoadAllAssetsAtPath(Art + "/EnvironmentKit.fbx").OfType<Mesh>()
                .Where(m => newPropIds.Contains(m.name.Replace("_LOD0", "")))
                .Select(m => new MapEnvironmentKit.Model { id = m.name.Replace("_LOD0", ""), levels = new[] { m } }).ToArray();
            if (props.Length != newPropIds.Length) throw new InvalidDataException("Missing settlement props.");
            kit.models = kit.models.Where(m => !newPropIds.Contains(m.id)).Concat(props).ToArray();
            Apply(kit);
            RefreshPlacedTrees(kit);
            AssetDatabase.SaveAssets();
        }

        private static void RefreshPlacedTrees(MapEnvironmentKit kit)
        {
            var models = kit.models.ToDictionary(m => m.id);
            foreach (var model in kit.referenceModels)
                if (models.ContainsKey(model.id))
                    models[model.id] = model;
            var amber = new MapEnvironmentKit.Model
            {
                levels = models["oak_young"].levels,
                materials = models["oak_young"].materials.Select(m => m.name == "M_Oak_Foliage" ? AmberMaterial(m) : m).ToArray()
            };
            var substitutions = new Dictionary<string, MapEnvironmentKit.Model>
            {
                ["canopy_ancient_oak"] = models["oak_spread"],
                ["canopy_autumn_birch"] = amber,
                ["canopy_ridgeline_fir"] = models["pine_adult"],
                ["terrace_alder"] = models["oak_young"],
                ["terrace_yew"] = models["pine_young"]
            };
            RefreshPlacedTrees(substitutions, fitUniformly: kit.referenceModels.Any(model => model.id == "oak_spread"));
        }

        internal static void RefreshPlacedTrees(IReadOnlyDictionary<string, MapEnvironmentKit.Model> substitutions,
            bool fitUniformly)
        {
            foreach (string file in new[] { "DetailLayer/VS04DetailLayer.prefab", "RiverLayer/VS04RiverAndTerrace.prefab" })
            {
                string path = Art + "/" + file;
                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    int count = 0;
                    foreach (var group in contents.GetComponentsInChildren<LODGroup>(true))
                    {
                        if (!substitutions.TryGetValue(group.name, out var model)) continue;
                        var lods = group.GetLODs();
                        var firstRenderer = lods[0].renderers[0];
                        var old = firstRenderer.GetComponent<MeshFilter>().sharedMesh;
                        Vector3 currentScale = WorldAxisScale(firstRenderer.transform);
                        bool sameMesh = old == model.levels[0];
                        if (sameMesh && (!fitUniformly || (Mathf.Max(currentScale.x, currentScale.y, currentScale.z) -
                            Mathf.Min(currentScale.x, currentScale.y, currentScale.z)) < .001f)) continue;
                        Vector3 size = old.bounds.size;
                        Vector3 next = model.levels[0].bounds.size;
                        var fit = new Vector3(size.x / next.x, size.y / next.y, size.z / next.z);
                        var worldFit = Vector3.Scale(currentScale, fit);
                        float scale = Mathf.Min(worldFit.x, worldFit.y, worldFit.z);
                        for (int i = 0; i < lods.Length; ++i)
                        {
                            var renderer = lods[i].renderers.Single();
                            if (fitUniformly)
                            {
                                Vector3 before = WorldAxisScale(renderer.transform);
                                fit = new Vector3(scale / before.x, scale / before.y, scale / before.z);
                            }
                            renderer.GetComponent<MeshFilter>().sharedMesh = model.levels[i];
                            renderer.sharedMaterials = model.materials;
                            renderer.transform.localScale = Vector3.Scale(renderer.transform.localScale, fit);
                        }
                        group.RecalculateBounds();
                        count++;
                    }
                    if (count > 0) PrefabUtility.SaveAsPrefabAsset(contents, path);
                    Debug.Log($"{file}: {count} trees refreshed.");
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
        }

        private static Vector3 WorldAxisScale(Transform transform)
        {
            Matrix4x4 matrix = transform.localToWorldMatrix;
            return new Vector3(matrix.MultiplyVector(Vector3.right).magnitude,
                matrix.MultiplyVector(Vector3.up).magnitude, matrix.MultiplyVector(Vector3.forward).magnitude);
        }

        private static Material AmberMaterial(Material original)
        {
            const string path = Forest + "/M_Valley_AmberCanopy.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(original);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", new Color(1f, .79f, .35f));
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static void Apply(MapEnvironmentKit kit)
        {
            string path = Forest + "/ValleyForest.fbx";
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidDataException("ValleyForest.fbx must be exported from Blender.");
            var bark = Find<Material>(Art + "/Oak/Materials/M_Oak_Bark.mat");
            var leaves = Find<Material>(Art + "/Oak/Materials/M_Oak_Foliage.mat");
            var palette = new[] { bark, leaves, FirMaterial() };
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.bakeAxisConversion = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var material in palette)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
            importer.SaveAndReimport();

            var filters = Find<GameObject>(path).GetComponentsInChildren<MeshFilter>(true);
            var variants = new Dictionary<string, MapEnvironmentKit.Model>(StringComparer.Ordinal);
            foreach (var group in filters.GroupBy(f => f.name.Substring(0, f.name.LastIndexOf("_LOD", StringComparison.Ordinal))))
            {
                var levels = group.OrderBy(f => f.name, StringComparer.Ordinal).ToArray();
                var materials = levels[0].GetComponent<MeshRenderer>().sharedMaterials;
                if (levels.Length != 3 || !materials.All(palette.Contains) || levels.Any(f =>
                    !f.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(materials) ||
                    f.sharedMesh.subMeshCount != materials.Length || Mathf.Abs(f.sharedMesh.bounds.min.y) > .05f ||
                    f.sharedMesh.bounds.size.y < 4.8f || f.sharedMesh.bounds.size.y > 9.2f))
                    throw new InvalidDataException("Invalid scale, LODs, or material ordering for " + group.Key);
                variants.Add(group.Key, new MapEnvironmentKit.Model
                {
                    id = group.Key,
                    levels = levels.Select(f => f.sharedMesh).ToArray(),
                    materials = materials
                });
            }
            if (variants.Count != 5 || variants.Keys.Any(key => !kit.models.Any(m => m.id == key)))
                throw new InvalidDataException("Unexpected forest catalog.");
            kit.models = kit.models.Select(m => variants.TryGetValue(m.id, out var updated) ? updated : m).ToArray();
            EditorUtility.SetDirty(kit);
            Debug.Log($"Valley forest imported: {variants.Count} trees and {filters.Length} LOD meshes.");
        }

        private static Material FirMaterial()
        {
            var baseColor = Find<Texture2D>(Forest + "/Textures/Fir_BaseColor.png");
            string normalPath = Forest + "/Textures/Fir_Normal.png";
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            if (normalImporter.textureType != TextureImporterType.NormalMap)
            {
                normalImporter.textureType = TextureImporterType.NormalMap;
                normalImporter.sRGBTexture = false;
                normalImporter.SaveAndReimport();
            }
            const string path = Forest + "/M_Valley_Fir.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", baseColor);
            mat.SetTexture("_BumpMap", Find<Texture2D>(normalPath));
            mat.SetFloat("_BumpScale", .65f);
            mat.SetFloat("_Smoothness", .17f);
            mat.EnableKeyword("_NORMALMAP");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static T Find<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidDataException("Missing " + path);
    }
}
