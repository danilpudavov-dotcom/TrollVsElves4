using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    public static class VS04ShopAndPlantsImport
    {
        private const string Folder = "Assets/_Game/Art/Environment/VS04ShopAndPlants";

        [MenuItem("Tools/Troll vs Elves/Import VS04 Shop and Plants")]
        public static void Import()
        {
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (kit == null || shader == null)
                throw new InvalidOperationException("The existing environment kit and URP Lit shader are required.");

            var hut = LoadBuilding("TrollHut", "troll_hut", shader);
            var shop = LoadBuilding("CommonMarket", "shared_market", shader);
            var map = new Arena(true);
            var hutSize = hut.levels[0].bounds.size;
            var shopSize = shop.levels[0].bounds.size;
            if (hutSize.x > map.CampHut.width || hutSize.z > map.CampHut.height || hutSize.y > 4.2f ||
                shopSize.x < 10.8f || shopSize.x > 11.7f || shopSize.z > 4.3f || shopSize.y > 4.25f)
                throw new InvalidOperationException($"Unexpected settlement bounds. Hut {hutSize}, shop {shopSize}.");

            var models = new List<MapEnvironmentKit.Model> { hut, shop };
            const string plants = Folder + "/Plants";
            var leaves = Surface(plants + "/WoodlandPlants.mat", shader, Texture(plants + "/PlantsPalette.png"), .12f);
            leaves.SetFloat("_Cull", (float)CullMode.Off);
            leaves.doubleSidedGI = true;
            EditorUtility.SetDirty(leaves);
            var plantMeshes = ImportMeshes(plants + "/WoodlandPlants.fbx", leaves);
            foreach (var (name, id) in new[]
            {
                ("MeadowTuft", "flora_meadow_tuft"), ("BroadSedge", "flora_broad_sedge"),
                ("WoodlandFern", "flora_woodland_fern"), ("GreenRosette", "flora_rosette"),
                ("IvoryBlossoms", "flora_ivory_blossoms"), ("GoldenBlossoms", "flora_golden_blossoms"),
            })
                models.Add(SelectModel(plantMeshes, name, id));

            var ids = models.Select(model => model.id).ToHashSet();
            kit.referenceModels = kit.referenceModels.Where(model => !ids.Contains(model.id)).Concat(models).ToArray();
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
        }

        private static MapEnvironmentKit.Model LoadBuilding(string name, string id, Shader shader)
        {
            string directory = $"{Folder}/{name}";
            var skin = Surface($"{directory}/{name}_Surface.mat", shader, Texture($"{directory}/{name}_BaseColor.png"), .19f);
            if (name != "TrollHut")
                return SelectModel(ImportMeshes($"{directory}/{name}.fbx", skin), name, id);

            var interior = Surface($"{directory}/DoorInterior.mat", shader, null, .04f);
            interior.SetColor("_BaseColor", new Color(.128f, .083f, .044f));
            EditorUtility.SetDirty(interior);
            return SelectModel(ImportMeshes($"{directory}/{name}.fbx", skin, interior), name, id);
        }

        internal static MeshFilter[] ImportMeshes(string path, params Material[] materials)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing model at {path}.");
            importer.bakeAxisConversion = true;
            importer.addCollider = false;
            importer.importCameras = importer.importLights = importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var material in materials)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),
                    material.name == "WoodlandPlants" ? "VS04 Plants" : material.name), material);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>(true);
        }

        internal static MapEnvironmentKit.Model SelectModel(MeshFilter[] imported, string name, string id)
        {
            var filters = new[] { 0, 1, 2 }.Select(i => imported.Single(filter =>
                filter.sharedMesh.name == $"{name}_LOD{i}")).ToArray();
            var levels = filters.Select(filter => filter.sharedMesh).ToArray();
            var materials = Enumerable.Range(0, levels[0].subMeshCount)
                .Select(index => filters[0].GetComponent<MeshRenderer>().sharedMaterials[index]).ToArray();
            if (levels.Any(mesh => Mathf.Abs(mesh.bounds.min.y) > .04f || mesh.subMeshCount != materials.Length) ||
                filters.Any(filter => !filter.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(materials)))
                throw new InvalidOperationException($"Invalid pivot or inconsistent materials in {name}.");
            Debug.Log($"VS04 {name}: {levels[0].bounds.size}, " +
                string.Join("/", levels.Select(mesh => mesh.GetIndexCount(0) / 3)) + " primary-submesh triangles");
            return new MapEnvironmentKit.Model { id = id, levels = levels, materials = materials };
        }

        internal static Texture2D Texture(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing texture at {path}.");
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal static Material Surface(string path, Shader shader, Texture2D texture, float smoothness)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", smoothness);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
