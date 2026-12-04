using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Vs01
{
    public static class OakFamilyImport
    {
        private const string Root = "Assets/_Game/Art/Environment/Oak";
        private static readonly string[] Names = { "Oak_01_Default", "Oak_02_Young", "Oak_03_Ancient", "Oak_04_Curved" };
        private static readonly float[] Heights = { 12, 8, 15, 11 };

        public static void Import()
        {
            AssetDatabase.Refresh();
            foreach (string folder in new[]{"Materials","Prefabs"})
                if (!AssetDatabase.IsValidFolder($"{Root}/{folder}")) AssetDatabase.CreateFolder(Root,folder);
            var color = Texture("Oak_BaseColor", false, false);
            var normal = Texture("Oak_Normal", true, true);
            var masks = Texture("Oak_MetalSmooth", true, false);
            var materials = new[] { "M_Oak_Bark", "M_Oak_Foliage" }.Select(name =>
            {
                string path = $"{Root}/Materials/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                    AssetDatabase.CreateAsset(mat,path);
                }
                mat.SetTexture("_BaseMap",color);
                mat.SetTexture("_BumpMap",normal);
                mat.SetFloat("_BumpScale",.7f);
                mat.SetTexture("_MetallicGlossMap",masks);
                mat.SetTexture("_OcclusionMap",masks);
                mat.SetFloat("_Smoothness",1f);
                mat.EnableKeyword("_NORMALMAP");
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.EnableKeyword("_OCCLUSIONMAP");
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                return mat;
            }).ToArray();
            var prefabs = new GameObject[4];
            for (int i=0;i<Names.Length;i++)
            {
                string name = Names[i];
                string file = $"{Root}/Models/{name}.fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(file);
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                foreach (var material in materials)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),material.name),material);
                importer.SaveAndReimport();
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                var root = new GameObject("ENV_"+name);
                try
                {
                    var group = root.AddComponent<LODGroup>();
                    var levels = new LOD[3];
                    for (int j=0;j<3;j++)
                    {
                        var f = model.GetComponentsInChildren<MeshFilter>(true).Single(x=>x.name.EndsWith("_LOD"+j));
                        var obj = new GameObject("LOD"+j);
                        obj.transform.SetParent(root.transform,false);
                        var m=f.transform.localToWorldMatrix;
                        obj.transform.localPosition = m.GetColumn(3);
                        obj.transform.localRotation = m.rotation;
                        obj.transform.localScale = m.lossyScale;
                        obj.AddComponent<MeshFilter>().sharedMesh=f.sharedMesh;
                        var r=obj.AddComponent<MeshRenderer>();
                        r.sharedMaterials=f.GetComponent<MeshRenderer>().sharedMaterials;
                        if (r.sharedMaterials.Length!=2 || !r.sharedMaterials.All(materials.Contains))
                            throw new InvalidDataException("Unresolved FBX material assignments "+name);
                        if (Mathf.Abs(r.bounds.size.y-Heights[i])>.09f || Mathf.Abs(r.bounds.min.y)>.09f)
                            throw new InvalidDataException("Import scale or pivot "+name+" "+r.bounds);
                        r.shadowCastingMode=ShadowCastingMode.On;
                        r.receiveShadows=true;
                        levels[j]=new LOD(j==0?.33f:j==1?.20f:.001f,new Renderer[]{r});
                        Debug.Log($"ART-ENV-01 {name} LOD{j}: {f.sharedMesh.triangles.Length/3} tris; {r.bounds}");
                    }
                    group.SetLODs(levels);
                    group.RecalculateBounds();
                    // Use the same on-screen transition distances for all four silhouettes.
                    var sized = group.GetLODs();
                    for(int j=0;j<2;j++) sized[j].screenRelativeTransitionHeight *= group.size/12f;
                    group.SetLODs(sized);
                    prefabs[i]=PrefabUtility.SaveAsPrefabAsset(root,$"{Root}/Prefabs/{root.name}.prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }
            var scene=EditorSceneManager.OpenScene("Assets/_Game/Scenes/GameMap.unity");
            var match=Object.FindAnyObjectByType<MatchController>();
            var patch=match.GetComponent<OakGroveStudy>() ?? match.gameObject.AddComponent<OakGroveStudy>();
            var so=new SerializedObject(patch);
            var variants=so.FindProperty("variants");
            variants.arraySize=prefabs.Length;
            for(int i=0;i<prefabs.Length;i++) variants.GetArrayElementAtIndex(i).objectReferenceValue=prefabs[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("ART-ENV-01 import complete");
        }

        private static Texture2D Texture(string name,bool linear,bool normal)
        {
            string path=$"{Root}/Textures/{name}.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!linear;
            importer.alphaIsTransparency=false;
            importer.mipmapEnabled=true;
            importer.maxTextureSize=2048;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
