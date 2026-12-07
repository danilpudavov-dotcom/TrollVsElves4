// Stage-only Unity authoring tool for the VS04 river and terrace art layer.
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
    public sealed class VS04RiverBake
    {
        private const string Art = "Assets/_Game/Art/Environment";
        private const string Folder = Art + "/RiverLayer";
        private const string SceneFolder = "Assets/_Game/Scenes/";
        private const string Name = "VS04 · River crossings and buildable meadows";
        private const string PrefabPath = Folder + "/VS04RiverAndTerrace.prefab";
        private const string MeshPath = Folder + "/VS04RiverAndMeadowMeshes.asset";
        private readonly Arena map = new Arena(true);
        private readonly System.Random random = new System.Random(361921);
        private readonly Dictionary<string,Mesh> models;
        private readonly List<Renderer> meadows = new List<Renderer>();
        private readonly Material atlas, terrain, water, grass;
        private readonly Transform root;
        private readonly Scene review;
        private Mesh meshLibrary;
        private Transform terraceDecor;
        private int boulderGroups, lilyGroups, reeds, edgeProps, grassCells;

        private static readonly string[] BankTypes = { "shore_moss_stack", "shore_shingle_fan", "shore_flat_ledges", "shore_leaning_boulders" };

        public static void Build() => new VS04RiverBake().Bake();

        private VS04RiverBake()
        {
            review = EditorSceneManager.OpenScene(SceneFolder+"MapArtReview.unity",OpenSceneMode.Single);
            RemoveOldLayer(review);
            root = new GameObject(Name).transform;
            atlas = AssetDatabase.LoadAssetAtPath<Material>(Art+"/EnvironmentPalette.mat");
            terrain = AssetDatabase.LoadAssetAtPath<Material>(Art+"/ValleyTerrain.mat");
            water = LoadMaterial("VS04RiverFlow", "TrollVsElves/VS04 River Flow");
            grass = LoadMaterial("VS04TerraceGrass", "TrollVsElves/VS04 Terrace Grass");
            models = ImportModels();
        }

        private void Bake()
        {
            if (AssetDatabase.LoadMainAssetAtPath(MeshPath)!=null) AssetDatabase.DeleteAsset(MeshPath);
            BuildRiver();
            BuildTerraces();
            if (boulderGroups<30 || lilyGroups<10 || reeds<35 || edgeProps<35 || grassCells<2400 || meadows.Count!=10 ||
                root.GetComponentsInChildren<Collider>().Length!=0)
                throw new InvalidOperationException($"Incomplete art: {boulderGroups} shore rocks, {lilyGroups} lilies, {reeds} reeds, " +
                    $"{edgeProps} terrace props, {grassCells} cells.");

            var component = root.gameObject.AddComponent<RiverAndTerraceArt>();
            var config = new SerializedObject(component);
            var renderers = config.FindProperty("meadowRenderers");
            renderers.arraySize = meadows.Count;
            for (int i=0;i<meadows.Count;i++) renderers.GetArrayElementAtIndex(i).objectReferenceValue = meadows[i];
            config.FindProperty("riverMaterial").objectReferenceValue=water;
            config.FindProperty("terraceDecor").objectReferenceValue=terraceDecor;
            config.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject,PrefabPath,InteractionMode.AutomatedAction);
            if (prefab==null) throw new IOException(PrefabPath);

            var environment = review.GetRootGameObjects().Single(go=>go.name=="VS04 · Environment");
            var river = environment.transform.Find("02 · River and crossings");
            foreach (Transform piece in river)
                if (RiverAndTerraceArt.UsesReplacement(piece.name)) piece.gameObject.SetActive(false);
            river.Find("River ribbon").GetComponent<MeshRenderer>().sharedMaterial=water;

            var guide=review.GetRootGameObjects().Single(go=>go.name=="Review cameras").transform;
            var terrace=map.Plots[8];
            var bridge=map.Bridges[2];
            var cameras=new[]
            {
                View(guide,"12_Bridge_Detail",bridge.center+V(-.4f,1.1f),12,33,26),
                View(guide,"13_Shore_and_Lilies",V(BankSpan(25).x+3.1f,25),11,51,28),
                View(guide,"14_Terrace_Meadow",terrace.Gate-terrace.ExitDirection*9,21,35.26439f,45)
            };
            if (!EditorSceneManager.SaveScene(review)) throw new IOException(review.path);
            if (SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
            {
                string path=Path.GetFullPath("../ArtSource/Blender/Environment/UnityReview");
                Directory.CreateDirectory(path);
                foreach (Camera camera in cameras) Capture(path,camera);
            }

            Scene game=EditorSceneManager.OpenScene(SceneFolder+"GameMap.unity",OpenSceneMode.Single);
            RemoveOldLayer(game);
            var layer=(GameObject)PrefabUtility.InstantiatePrefab(prefab,game);
            layer.name=Name;
            if (!EditorSceneManager.SaveScene(game)) throw new IOException(game.path);
            AssetDatabase.SaveAssets();
            Debug.Log($"VS04 RIVER ART VERIFIED: {map.Bridges.Count} crossings, {boulderGroups} rock groups, {reeds} cattail groups, " +
                $"{lilyGroups} lily groups, {edgeProps} extra terrace models, {grassCells} tinted meadow cells, no colliders.");
        }

        private static void RemoveOldLayer(Scene scene)
        {
            var old=scene.GetRootGameObjects().FirstOrDefault(go=>go.name==Name);
            if (old!=null) UnityEngine.Object.DestroyImmediate(old);
        }

        private static Material LoadMaterial(string asset,string shaderName)
        {
            string path=Folder+"/"+asset+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material!=null) return material;
            var shader=Shader.Find(shaderName);
            if (shader==null || !shader.isSupported) throw new InvalidOperationException(shaderName);
            material=new Material(shader);
            AssetDatabase.CreateAsset(material,path);
            return material;
        }

        private static Dictionary<string,Mesh> ImportModels()
        {
            const string fbx=Folder+"/VS04_River_Art.fbx";
            var importer=(ModelImporter)AssetImporter.GetAtPath(fbx);
            if (importer==null) throw new IOException(fbx);
            importer.bakeAxisConversion=true;
            importer.useFileScale=true;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.None;
            importer.importAnimation=importer.importCameras=importer.importLights=false;
            importer.SaveAndReimport();
            var meshes=AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().ToDictionary(m=>m.name);
            if (meshes.Count!=33) throw new InvalidOperationException($"{meshes.Count} river FBX meshes, expected 33.");
            return meshes;
        }

        private static Vector2 V(float x,float z) => new Vector2(x,z);
        private static Vector3 Position(Vector2 p,float y) => new Vector3(p.x,y,p.y);
        private float Rand(float min,float max) => Mathf.Lerp(min,max,(float)random.NextDouble());

        private Vector2 BankSpan(float z)
        {
            float index=Mathf.Clamp((z-map.Water[0].center.y)/map.Water[0].height,0,map.Water.Count-1);
            int previous=Mathf.FloorToInt(index), next=Mathf.Min(previous+1,map.Water.Count-1);
            float t=Mathf.SmoothStep(0,1,index-previous);
            return V(Mathf.Lerp(map.Water[previous].xMin,map.Water[next].xMin,t),
                Mathf.Lerp(map.Water[previous].xMax,map.Water[next].xMax,t));
        }

        private bool ByCrossing(float z,float margin) => map.Bridges.Any(r=>z>r.yMin-margin && z<r.yMax+margin);

        private void BuildRiver()
        {
            var crossings=Node("Three handmade wooden crossings",root);
            for (int i=0;i<map.Bridges.Count;i++)
            {
                Rect crossing=map.Bridges[i];
                string bridge=i==1 ? "bridge_elven_flat" : "bridge_elven_arch";
                if (models[bridge+"_LOD0"].bounds.size.z*crossing.height/10>crossing.height+.08f)
                    throw new InvalidOperationException("Bridge mesh exceeds crossing bounds.");
                Place(bridge,crossing.center,.085f,0,new Vector3(crossing.width/14,.56f,crossing.height/10),crossings);
            }

            var banks=Node("Open banks · shoals, ledges, boulders and rushes",root);
            foreach (int side in new[]{-1,1})
            {
                Shoreline(side,banks);
                for (float z=map.Bounds.yMin+Rand(1,4);z<map.Bounds.yMax-1;z+=Rand(4.0f,9.3f))
                {
                    if (ByCrossing(z,1.90f)) continue;
                    Vector2 span=BankSpan(z);
                    float edge=side<0 ? span.x : span.y;
                    float angle=Rand(-30,30)+90;
                    float offset=Rand(-.42f,1.11f);
                    int type=(boulderGroups+(side>0?1:0)+random.Next(3))%BankTypes.Length;
                    if (Rand(0,1)>.15f)
                    {
                        Place(BankTypes[type],V(edge+side*offset,z),-.044f,angle,Rand(.61f,1.19f),banks);
                        boulderGroups++;
                    }
                    int group=Rand(0,1)>.68f?2:1;
                    for(int i=0;i<group;i++)
                    {
                        float a=z+Rand(.64f,1.48f)+i*.78f;
                        if (ByCrossing(a,1.35f)) continue;
                        Vector2 next=BankSpan(a);
                        Place("shore_cattails",V((side<0?next.x:next.y)+side*Rand(-.19f,.46f),a),.02f,Rand(0,360),
                            Rand(.66f,1.09f),banks);
                        reeds++;
                    }
                }
            }

            var pools=Node("Water lily pockets in the shallows",root);
            float[] zSeeds={-110,-94,-83,-57,-40,-27,-14,5,13,24,36,45,65,78,94,105,114};
            for(int i=0;i<zSeeds.Length;i++)
            for(int j=0;j<(i%3==0?3:2);j++)
            {
                float z=zSeeds[i]+j*Rand(.89f,1.57f);
                if(ByCrossing(z,1.5f)) continue;
                Vector2 span=BankSpan(z);
                float inward=Rand(.16f,.31f);
                float x=Mathf.Lerp(span.x,span.y,i%2==0?inward:1-inward);
                Place(j==0 || i%5==1?"river_lily_bloom":"river_lily_leaves",V(x,z),.067f,Rand(0,360),
                    Rand(.56f,1.10f),pools,false);
                lilyGroups++;
            }
        }

        private void Shoreline(int side,Transform parent)
        {
            const int lanes=4;
            var positions=new List<Vector3>();
            var tones=new List<Color32>();
            var indices=new List<int>();
            for(float z=map.Bounds.yMin-7;z<=map.Bounds.yMax+7;z+=.75f)
            {
                Vector2 span=BankSpan(z);
                float edge=side<0 ? span.x : span.y;
                for(int k=0;k<lanes;k++)
                {
                    ShorelineVertex(edge, z, side, k, out Vector3 position, out Color32 tone);
                    positions.Add(position);
                    tones.Add(tone);
                }
                if(positions.Count<=lanes || ByCrossing(z,.55f) || ByCrossing(z-.75f,.55f)) continue;
                int start=positions.Count-2*lanes;
                for(int k=0;k<lanes-1;k++)
                {
                    int a=start+k,b=a+1,c=a+lanes,d=c+1;
                    indices.AddRange(side<0?new[]{a,b,c,b,d,c}:new[]{a,c,b,b,c,d});
                }
            }
            string name=side<0?"West wet bank":"East wet bank";
            var mesh=new Mesh {name=name};
            mesh.SetVertices(positions);
            mesh.SetColors(tones);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            Store(mesh);
            Draw(Node(name,parent),mesh,terrain,false);
        }

        private static void ShorelineVertex(float edge, float z, int side, int lane, out Vector3 position, out Color32 tone)
        {
            float shelf = Mathf.PerlinNoise(z * .19f + 28, side + 20);
            float flecks = Mathf.PerlinNoise(z * 1.17f + 15, side + 45);
            float width = .30f + .78f * shelf * shelf + .20f * flecks;
            float[] offsets = { -.14f, width * .26f, width * .67f, width };
            Color32[] colors = {
                new Color32(77, 95, 62, 255), new Color32(114, 110, 67, 255),
                new Color32(123, 140, 50, 255), new Color32(141, 161, 47, 255)
            };
            position = new Vector3(edge + side * offsets[lane], .075f - lane * .020f, z);
            tone = Color32.Lerp(colors[lane], new Color32(103, 134, 54, 255), flecks * .32f);
        }

        private void BuildTerraces()
        {
            var grassRoot=Node("Cell-aware grass · all ten terraces",root);
            terraceDecor=Node("More terraced rocks and yews",root);
            var balance=AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");
            var prior=review.GetRootGameObjects().Single(go=>go.name=="VS04 · Footpaths, woodland floor and terrace edges");
            ReplaceUpperGrass(prior.transform.Find("Meadow and forest floor meshes"));
            var top=prior.transform.Find("Top-edge gardens · ten elven terraces");
            foreach(var plot in map.Plots)
            {
                Rect wall=map.Footprint(plot.WallCell,plot.WallRotated?new Vector2Int(1,3):new Vector2Int(3,1),balance.CellSize);
                Rect hall=map.Footprint(plot.HallCell,balance.Building(BuildingKind.Hall).footprint,balance.CellSize);
                var reserved=new List<Rect>(VS04DetailBake.FindDefense(map,plot,wall,hall,balance)){wall,hall,plot.Ramp};
                var existing = top.Find($"B{plot.Id:D2} · upper edge");
                foreach(Transform obj in existing)
                {
                    Transform lod=obj.Find("LOD0");
                    if(lod!=null) reserved.Add(Project(lod.GetComponent<MeshRenderer>().bounds));
                }
                TerraceExtras(plot,reserved,terraceDecor);
                MakeGrass(plot,hall,balance.CellSize,grassRoot);
            }
        }

        private static void ReplaceUpperGrass(Transform prior)
        {
            foreach (var filter in prior.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh=filter.sharedMesh;
                if(mesh.bounds.max.y<Arena.PlateauHeight) continue;
                Vector3[] source=mesh.vertices;
                Vector3[] originalNormals=mesh.normals;
                Vector2[] originalUV=mesh.uv;
                int[] originalIndices=mesh.triangles;
                var vertex=new List<Vector3>();
                var normals=new List<Vector3>();
                var uv=new List<Vector2>();
                var triangles=new List<int>();
                var index=new Dictionary<int,int>();
                foreach(int i in originalIndices)
                {
                    if(source[i].y>=Arena.PlateauHeight-1f) continue;
                    if(!index.TryGetValue(i,out int slot))
                    {
                        index.Add(i,slot=vertex.Count);
                        vertex.Add(source[i]);
                        normals.Add(originalNormals[i]);
                        uv.Add(originalUV[i]);
                    }
                    triangles.Add(slot);
                }
                if(triangles.Count%3!=0) throw new InvalidOperationException("Mixed terrace/valley triangle.");
                mesh.Clear();
                mesh.SetVertices(vertex);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(triangles,0);
                mesh.RecalculateBounds();
                MeshUtility.SetMeshCompression(mesh,ModelImporterMeshCompression.Medium);
                EditorUtility.SetDirty(mesh);
            }
        }

        private void TerraceExtras(BasePlot plot,List<Rect> reserved,Transform parent)
        {
            var group=Node($"B{plot.Id:D2} · outcrops and yews",parent);
            var bounds=plot.Bounds;
            Vector2[] corners={V(bounds.xMin,bounds.yMin),V(bounds.xMax,bounds.yMin),
                V(bounds.xMax,bounds.yMax),V(bounds.xMin,bounds.yMax)};
            int placed=0, trees=0;
            for(int pass=0;pass<2;pass++)
            for(int i=0;i<corners.Length;i++)
            {
                Vector2 start=corners[i],end=corners[(i+1)%corners.Length];
                Vector2 direction=(end-start).normalized,inward=V(-direction.y,direction.x);
                for(float s=Rand(2.1f,4.2f);s<(end-start).magnitude-1.6f;s+=Rand(2.32f,3.54f))
                {
                    if(placed>=10 || (pass==1 && trees>=3)) break;
                    Vector2 point=start+direction*s+inward*Rand(.48f,1.03f);
                    if(Vector2.Distance(point,plot.Gate)<8.6f || !plot.Contains(new Rect(point-Vector2.one*.10f,Vector2.one*.20f))) continue;
                    bool tree=trees<3 && (pass==1 || Rand(0,1)<.53f);
                    string asset=tree?"terrace_yew":"terrace_chalk_cluster";
                    float yaw=Rand(0,360),scale=tree?Rand(.67f,.99f):Rand(.51f,.79f);
                    Vector3 size=Vector3.one*scale;
                    Bounds mesh=models[asset+"_LOD0"].bounds;
                    Bounds transformed=TransformBounds(mesh,point,yaw,size);
                    Rect projected=Project(transformed);
                    if(reserved.Any(x=>x.Overlaps(projected))) continue;
                    Place(asset,point,Arena.PlateauHeight-.11f,yaw,size,group);
                    reserved.Add(projected);
                    if(tree) trees++;
                    placed++;
                }
            }
            if(placed<4 || trees<2) throw new InvalidOperationException($"Terrace {plot.Id} has {placed} new props, {trees} yews.");
            edgeProps+=placed;
        }

        private void MakeGrass(BasePlot plot,Rect hall,float cell,Transform parent)
        {
            var positions=new List<Vector3>();
            var tones=new List<Color32>();
            var samples=new List<Vector2>();
            var faces=new List<int>();
            var bounds=map.Bounds;
            float midpoint=cell*.5f;
            for(float x=plot.Bounds.xMin;x+cell<=plot.Bounds.xMax+.001f;x+=cell)
            for(float z=plot.Bounds.yMin;z+cell<=plot.Bounds.yMax+.001f;z+=cell)
            {
                if(!plot.Contains(new Rect(x,z,cell,cell))) continue;
                Vector2 center=V(x+midpoint,z+midpoint);
                Vector2 sample=V((center.x-bounds.xMin)/bounds.width,(center.y-bounds.yMin)/bounds.height);
                float path=Mathf.Sqrt(VS04DetailMask.SegmentDistance(center,plot.Gate,hall.center));
                float carpet=Mathf.PerlinNoise(center.x*.17f+61,center.y*.16f+90);
                int count=path<1.6f?2:carpet<.36f?4:carpet<.56f?7:10;
                Vector2 clumpA=V(Rand(-.43f,.43f),Rand(-.43f,.43f));
                Vector2 clumpB=V(Rand(-.43f,.43f),Rand(-.43f,.43f));
                for(int i=0;i<count;i++)
                {
                    Vector2 clump=i%2==0?clumpA:clumpB;
                    Vector2 p=center+(clump+V(Rand(-.23f,.23f),Rand(-.23f,.23f)))*midpoint;
                    float a=Rand(0,Mathf.PI*2);
                    Vector2 side=V(Mathf.Sin(a),Mathf.Cos(a));
                    Vector2 lean=V(-side.y,side.x)*Rand(.05f,.15f)*midpoint;
                    float width=Rand(.049f,.092f)*midpoint;
                    float height=Rand(.16f,.43f)*(path<1.6f?.47f:1)*midpoint;
                    float y=Arena.PlateauHeight+.016f;
                    int n=positions.Count;
                    positions.Add(Position(p-side*width,y));
                    positions.Add(Position(p+side*width,y));
                    positions.Add(Position(p+lean*.27f-side*width*.58f,y+height*.54f));
                    positions.Add(Position(p+lean*.27f+side*width*.58f,y+height*.54f));
                    positions.Add(Position(p+lean,y+height));
                    Color32 lower=Color32.Lerp(new Color32(93,126,56,255),new Color32(128,156,76,255),carpet);
                    Color32 upper=Color32.Lerp(new Color32(131,159,68,255),new Color32(174,184,99,255),Rand(.14f,.87f));
                    tones.Add(lower); tones.Add(lower); tones.Add(upper); tones.Add(upper); tones.Add(upper);
                    for(int k=0;k<5;k++) samples.Add(sample);
                    faces.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3,n+2,n+4,n+3});
                }
                grassCells++;
            }
            string name=$"B{plot.Id:D2} · Occupancy-masked meadow";
            var mesh=new Mesh {name=name};
            mesh.SetVertices(positions);
            mesh.SetColors(tones);
            mesh.SetUVs(1,samples);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
            MeshUtility.SetMeshCompression(mesh,ModelImporterMeshCompression.Medium);
            Store(mesh);
            meadows.Add(Draw(Node(name,parent),mesh,grass,false));
        }

        private static Rect Project(Bounds b) => Rect.MinMaxRect(b.min.x-.06f,b.min.z-.06f,b.max.x+.06f,b.max.z+.06f);

        private static Bounds TransformBounds(Bounds b,Vector2 point,float yaw,Vector3 scale)
        {
            Vector3 center=Quaternion.Euler(0,yaw,0)*Vector3.Scale(b.center,scale)+Position(point,0);
            var ext=Vector3.Scale(b.extents,scale);
            float cos=Mathf.Abs(Mathf.Cos(yaw*Mathf.Deg2Rad)),sin=Mathf.Abs(Mathf.Sin(yaw*Mathf.Deg2Rad));
            return new Bounds(center,new Vector3(cos*ext.x+sin*ext.z,ext.y,sin*ext.x+cos*ext.z)*2);
        }

        private static Transform Node(string name,Transform parent)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);
            return node;
        }

        private void Place(string id,Vector2 p,float height,float yaw,float size,Transform parent,bool shadows=true) =>
            Place(id,p,height,yaw,Vector3.one*size,parent,shadows);

        private void Place(string id,Vector2 p,float height,float yaw,Vector3 scale,Transform parent,bool shadows=true)
        {
            var group=Node(id,parent);
            group.localPosition=Position(p,height);
            group.localRotation=Quaternion.Euler(0,yaw,0);
            group.localScale=scale;
            var lods=new LOD[3];
            for(int i=0;i<3;i++)
            {
                var renderer=Draw(Node("LOD"+i,group),models[id+"_LOD"+i],atlas,shadows);
                lods[i]=new LOD(i==0?.14f:i==1?.053f:0f,new Renderer[]{renderer});
            }
            var groupLod=group.gameObject.AddComponent<LODGroup>();
            groupLod.SetLODs(lods);
            groupLod.RecalculateBounds();
        }

        private static MeshRenderer Draw(Transform go,Mesh mesh,Material mat,bool shadows)
        {
            go.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            return renderer;
        }

        private void Store(Mesh mesh)
        {
            if(meshLibrary!=null) {AssetDatabase.AddObjectToAsset(mesh,meshLibrary); return;}
            AssetDatabase.CreateAsset(mesh,MeshPath);
            meshLibrary=mesh;
        }

        private static Camera View(Transform guide,string name,Vector2 focus,float size,float pitch,float yaw)
        {
            Transform previous=guide.Find(name);
            if(previous!=null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var camera=Node(name,guide).gameObject.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.orthographicSize=size;
            camera.farClipPlane=900;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.22f,.29f,.30f);
            camera.transform.rotation=Quaternion.Euler(pitch,yaw,0);
            camera.transform.position=Position(focus,0)-camera.transform.forward*(size*2.95f+36);
            return camera;
        }

        private static void Capture(string folder,Camera camera)
        {
            const int w=1440,h=980;
            var previous=RenderTexture.active;
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest {destination=target});
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,camera.name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
