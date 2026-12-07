using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Vs01
{
    public static class VS04StonePackImport
    {
        private const string Folder = "Assets/_Game/Art/Environment/VS04StonePack";

        [MenuItem("Tools/Troll vs Elves/Import VS04 Stone Pack")]
        public static void Import()
        {
            var kit = AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>("Assets/_Game/Resources/MapEnvironmentKit.asset");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (kit == null || shader == null)
                throw new InvalidOperationException("The existing environment kit and URP Lit shader are required.");
            var families = new[]
            {
                new[] { ("ForestBoulder", "rock_rounded_moss"), ("ForestRidge", "rock_warm_sandstone"),
                    ("ForestFragments", "stone_woodland_fragments") },
                new[] { ("Wedge", "rock_split_granite"), ("WedgeSheared", "rock_blunt_slab"),
                    ("WedgeChips", "stone_path_chips") },
                new[] { ("RiverSlab", "rock_low_scree"), ("RiverSteps", "rock_layered_shelf"),
                    ("RiverShingle", "stone_waterline_shingle") },
                new[] { ("SlateCrag", "rock_twin_spires"), ("SlateTipped", "rock_violet_shale"),
                    ("SlateBroken", "rock_broken_crown") },
            };
            var models = new List<MapEnvironmentKit.Model>();
            foreach (var family in families)
            {
                string name = family[0].Item1;
                string path = $"{Folder}/{name}/{name}";
                var texture = VS04ShopAndPlantsImport.Texture(path + "_BaseColor.png");
                var material = VS04ShopAndPlantsImport.Surface(path + "_Stone.mat", shader, texture, .13f);
                var meshes = VS04ShopAndPlantsImport.ImportMeshes(path + ".fbx", material);
                foreach (var (asset, id) in family)
                {
                    var model = VS04ShopAndPlantsImport.SelectModel(meshes, asset, id);
                    if (model.materials.Length != 1 || model.materials[0] != material)
                        throw new InvalidOperationException($"{asset} must use its shared rock family material.");
                    var original = kit.models.FirstOrDefault(entry => entry.id == id);
                    if (original != null)
                    {
                        Vector3 size = original.levels[0].bounds.size;
                        Vector3 actual = model.levels[0].bounds.size;
                        if (actual.x > size.x + .05f || actual.y > size.y + .05f || actual.z > size.z + .05f)
                            throw new InvalidOperationException($"{asset} exceeds the existing {id} envelope.");
                    }
                    models.Add(model);
                }
            }
            var ids = models.Select(model => model.id).ToHashSet();
            kit.referenceModels = kit.referenceModels.Where(model => !ids.Contains(model.id)).Concat(models).ToArray();
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
        }
    }
}
