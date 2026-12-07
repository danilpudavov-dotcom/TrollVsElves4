using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public static class NorthRuinStyleSampleImport
    {
        private const string Folder = "Assets/_Game/Art/Environment/NorthRuinStyleSample";

        [MenuItem("Tools/Troll vs Elves/Import VS04 North Ruin Style Sample")]
        public static void Import()
        {
            string path = Folder + "/BrokenElvenArch.fbx";
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing model at {path}.");
            importer.bakeAxisConversion = true;
            importer.addCollider = false;
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Arch_BaseColor.png");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (texture == null || shader == null)
                throw new InvalidOperationException("The arch requires its base color and the URP Lit shader.");
            var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
            var levels = new[] { "Arch_LOD0", "Arch_LOD1", "Arch_LOD2" }
                .Select(name => meshes.Single(mesh => mesh.name == name)).ToArray();
            Bounds bounds = levels[0].bounds;
            if (Mathf.Abs(bounds.min.y) > .02f || bounds.size.y < 3f || bounds.size.y > 5.2f ||
                bounds.size.z > 2.5f || bounds.size.x < 3f || bounds.size.x > 5.8f)
                throw new InvalidOperationException($"Unexpected arch pivot or orientation: {bounds}.");

            string materialPath = Folder + "/Arch_Stone.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", .17f);
            EditorUtility.SetDirty(material);

            var visual = new GameObject("BrokenElvenArch");
            try
            {
                var heights = new[] { .12f, .05f, 0f };
                var lods = new LOD[levels.Length];
                for (int i = 0; i < levels.Length; ++i)
                {
                    var part = new GameObject($"Visual_LOD{i}");
                    part.transform.SetParent(visual.transform, false);
                    part.AddComponent<MeshFilter>().sharedMesh = levels[i];
                    var renderer = part.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    lods[i] = new LOD(heights[i], new Renderer[] { renderer });
                }
                var group = visual.AddComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
                var prefab = PrefabUtility.SaveAsPrefabAsset(visual, Folder + "/BrokenElvenArch.prefab");
                var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
                kit.northRuinStyleSample = prefab;
                EditorUtility.SetDirty(kit);
                AssetDatabase.SaveAssets();
                Debug.Log($"VS04 arch: {bounds}. " + string.Join(", ", levels.Select(
                    level => $" {level.name} {level.GetIndexCount(0) / 3} triangles")));
            }
            finally { UnityEngine.Object.DestroyImmediate(visual); }
        }
    }
}
