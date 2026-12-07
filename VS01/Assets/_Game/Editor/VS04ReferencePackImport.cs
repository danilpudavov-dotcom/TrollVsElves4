using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public static class VS04ReferencePackImport
    {
        private const string Folder = "Assets/_Game/Art/Environment/VS04ReferencePack";

        [MenuItem("Tools/Troll vs Elves/Import VS04 Reference Pack")]
        public static void Import()
        {
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
            if (kit == null)
                throw new InvalidOperationException("The existing map environment kit is required.");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("The URP Lit shader is required.");

            var replacements = new[]
            {
                Load("RuinPillar", "ruin_pillar", shader),
                Load("MossBoulder", "rock_rounded_moss", shader),
                Load("ElfRuinWall", "ruin_wall", shader),
                Load("Bush", "bush", shader),
                Load("RuinArch", "ruin_arch", shader),
            };
            foreach (var model in replacements)
            {
                var previous = kit.models.Single(original => original.id == model.id);
                var size = previous.levels[0].bounds.size;
                var bounds = model.levels[0].bounds;
                if (Mathf.Abs(bounds.min.y) > .02f || bounds.size.x > size.x + .05f ||
                    bounds.size.y > size.y + .05f || bounds.size.z > size.z + .05f)
                    throw new InvalidOperationException($"{model.id} cannot fit the existing visual envelope. {bounds} vs {size}.");
                Debug.Log($"VS04 {model.id}: {bounds.size}, " +
                    string.Join("/", model.levels.Select(mesh => mesh.GetIndexCount(0) / 3)) + " triangles");
            }
            var ids = replacements.Select(model => model.id).ToHashSet();
            kit.referenceModels = kit.referenceModels.Where(model => !ids.Contains(model.id)).Concat(replacements).ToArray();
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
        }

        private static MapEnvironmentKit.Model Load(string asset, string id, Shader shader)
        {
            string directory = $"{Folder}/{asset}";
            string path = $"{directory}/{asset}.fbx";
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing model at {path}.");
            importer.bakeAxisConversion = true;
            importer.addCollider = false;
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
            var levels = new[] { 0, 1, 2 }.Select(i => meshes.Single(mesh => mesh.name == $"{asset}_LOD{i}")).ToArray();
            string texturePath = $"{directory}/{asset}_BaseColor.png";
            if (AssetImporter.GetAtPath(texturePath) is not TextureImporter textureImporter)
                throw new InvalidOperationException($"Missing texture at {texturePath}.");
            textureImporter.sRGBTexture = true;
            textureImporter.mipmapEnabled = true;
            textureImporter.wrapMode = TextureWrapMode.Clamp;
            textureImporter.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            string materialPath = $"{directory}/{asset}_Surface.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", .17f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return new MapEnvironmentKit.Model { id = id, levels = levels, materials = new[] { material } };
        }
    }
}
