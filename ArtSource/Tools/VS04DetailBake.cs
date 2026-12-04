// Unity editor art authoring tool. Run only in the staging project.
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
    public sealed class VS04DetailBake
    {
        private const string Art = "Assets/_Game/Art/Environment";
        private const string Detail = Art + "/DetailLayer";
        private const string MaskPath = Art + "/LandscapeMask.png";
        private const string ReviewPath = "Assets/_Game/Scenes/MapArtReview.unity";
        private const string GamePath = "Assets/_Game/Scenes/GameMap.unity";
        private const string LayerName = "VS04 · Footpaths, woodland floor and terrace edges";
        private readonly Arena map = new Arena(true);
        private readonly System.Random random = new System.Random(27167);
        private readonly Dictionary<string, Mesh> meshes;
        private readonly Material atlas, brush;
        private readonly Transform root;
        private readonly VS04DetailMask paint;
        private readonly Dictionary<Vector2Int, List<CombineInstance>> grass = new Dictionary<Vector2Int, List<CombineInstance>>();
        private readonly List<Vector2> trees;
        private Mesh meshLibrary;
        private int treeCount, stoneCount, groundCount, terraceCount;

        private static readonly string[] Canopy = { "canopy_ancient_oak", "canopy_autumn_birch", "canopy_ridgeline_fir" };
        private static readonly string[] Ground = { "ground_tuft_dense", "ground_tuft_dense", "ground_fern_arc", "ground_clover_mat" };
        private static readonly BuildingKind[] TowerTypes = { BuildingKind.Archer, BuildingKind.Ice, BuildingKind.Magic };

        public static void Build() => new VS04DetailBake().Bake();

        private VS04DetailBake()
        {
            var scene = EditorSceneManager.OpenScene(ReviewPath, OpenSceneMode.Single);
            var previous = scene.GetRootGameObjects().FirstOrDefault(obj => obj.name == LayerName);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous);
            var foundation = scene.GetRootGameObjects().Single(obj => obj.name == "VS04 · Environment");
            var baseObjects = foundation.GetComponentsInChildren<Transform>();
            trees = baseObjects.Where(t => t.name.StartsWith("oak_") || t.name.StartsWith("pine_"))
                .Select(t => Point(t.position)).ToList();
            var anchors = baseObjects.Where(t => t.name is "ruin_arch" or "ruin_gate" or "ruin_sanctuary" or "ruin_fallen_arc" or "ruin_moon_altar")
                .Select(t => Point(t.position)).Concat(new[]
                {
                    V(-130,0), V(-80,-5), V(-76,44), V(-41,64), V(-34,-24), V(-92,-48),
                    V(-120,-59), V(-31,-61), V(-16,-49), V(-20,19), V(-56,35), V(52,26),
                    V(41,57), V(70,49), V(78,61), V(107,7), V(125,-5), V(126,-29),
                    V(68,-62), V(48,-56), V(32,-46), V(110,-65), V(83,-95), V(138,15),
                    V(-7,-100), V(-8,83), V(36,-14), V(102,-20), V(-101,54)
                });
            string originalMask = Path.GetFullPath("../VS04_Mask_Baseline.png");
            paint = new VS04DetailMask(map, anchors, originalMask);
            root = new GameObject(LayerName).transform;
            atlas = AssetDatabase.LoadAssetAtPath<Material>(Art + "/EnvironmentPalette.mat");
            brush = MakeBrush();
            meshes = ImportModels();
        }

        private static Vector2 V(float x,float z) => new Vector2(x,z);
        private static Vector2 Point(Vector3 p) => V(p.x,p.z);
        private static Vector3 Position(Vector2 p,float y) => new Vector3(p.x,y,p.y);
        private float Rand(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
        private string Pick(string[] names) => names[random.Next(names.Length)];

        private void Bake()
        {
            string bakedMeshes = Detail + "/VS04DetailMeshes.asset";
            if (AssetDatabase.LoadMainAssetAtPath(bakedMeshes) != null) AssetDatabase.DeleteAsset(bakedMeshes);
            PaintWoodland();
            MakeTerraces();
            BakeGrass();
            paint.Write(MaskPath);
            AssetDatabase.ImportAsset(MaskPath,ImportAssetOptions.ForceSynchronousImport);

            if (paint.Trails.Count < 15 || treeCount < 60 || groundCount < 900 || terraceCount < 100 ||
                root.GetComponentsInChildren<Collider>().Length != 0)
                throw new InvalidOperationException($"Incomplete detail layer: paths {paint.Trails.Count}, trees {treeCount}, " +
                    $"ground {groundCount}, terrace {terraceCount}.");

            string prefabPath = Detail + "/VS04DetailLayer.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject,prefabPath,InteractionMode.AutomatedAction);
            if (prefab == null) throw new IOException(prefabPath);
            var review = root.gameObject.scene;
            var cameras = ReviewCameras(review);
            if (!EditorSceneManager.SaveScene(review)) throw new IOException(ReviewPath);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                string folder=Path.GetFullPath("../ArtSource/Blender/Environment/UnityReview");
                Directory.CreateDirectory(folder);
                foreach (Camera camera in cameras) Capture(folder,camera);
            }

            var game = EditorSceneManager.OpenScene(GamePath,OpenSceneMode.Single);
            var previous = game.GetRootGameObjects().FirstOrDefault(obj => obj.name == LayerName);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous);
            var layer = (GameObject)PrefabUtility.InstantiatePrefab(prefab,game);
            layer.name = LayerName;
            if (!EditorSceneManager.SaveScene(game)) throw new IOException(GamePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"VS04 DETAIL VERIFIED: {paint.Trails.Count} footpaths, {treeCount} woodland trees, {stoneCount} stones, " +
                $"{groundCount} ground cover patches, {terraceCount} top-edge props, 20 verified defense positions, {grass.Count} grass batches.");
        }

        private Dictionary<string,Mesh> ImportModels()
        {
            string path = Detail + "/VS04_Woodland_Details.fbx";
            var model = (ModelImporter)AssetImporter.GetAtPath(path);
            if (model == null) throw new IOException(path);
            model.bakeAxisConversion = true;
            model.useFileScale = true;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.animationType = ModelImporterAnimationType.None;
            model.importAnimation = model.importCameras = model.importLights = false;
            model.isReadable = true;
            model.SaveAndReimport();
            var result = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToDictionary(m => m.name);
            if (result.Count != 30) throw new InvalidOperationException($"Expected 30 FBX meshes, got {result.Count}.");
            return result;
        }

        private float RoadDistance(Vector2 p)
        {
            float distance = float.PositiveInfinity;
            foreach (var (a,b) in map.Roads) distance = Mathf.Min(distance,VS04DetailMask.SegmentDistance(p,a,b));
            return Mathf.Sqrt(distance);
        }

        private bool OpenGround(Vector2 p,float clearance)
        {
            return map.SurfaceHeight(p) < .02f && map.PermanentSpace(p,clearance) &&
                Arena.Distance(p,map.ElfSafeZone) > 1.8f && Vector2.Distance(p,map.TrollSpawn) > 14 &&
                !map.Plots.Any(b => Arena.Distance(p,b.Bounds) < clearance + 1.3f || Arena.Distance(p,b.Ramp) < clearance) &&
                !map.Bridges.Any(b => Arena.Distance(p,b) < clearance);
        }

        private void PaintWoodland()
        {
            var clumps = Node("New canopy pockets and rock clusters",root);
            Rect bounds = map.Bounds;
            for (float x=bounds.xMin+6;x<bounds.xMax-5;x+=6.4f)
            for (float z=bounds.yMin+6;z<bounds.yMax-5;z+=6.4f)
            {
                Vector2 p = V(x+Rand(-2.2f,2.2f),z+Rand(-2.2f,2.2f));
                float grove = Mathf.PerlinNoise(p.x*.033f+54,p.y*.029f+71);
                if (grove < .32f || !OpenGround(p,2.9f) || RoadDistance(p) < 4.7f || paint.TrailDistance(p) < 3.25f) continue;
                float nearest = Mathf.Sqrt(trees.Min(t => (t - p).sqrMagnitude));
                if (nearest is < 4.2f or > 39 || Rand(0,1) > (grove - .18f)*1.65f) continue;
                string species = grove > .65f ? "canopy_ridgeline_fir" : Pick(Canopy);
                float yaw=Rand(0,360),size=Rand(.55f,.93f);
                Rect profile=Projection(species,p,yaw,size);
                if (map.Plots.Any(b=>b.Bounds.Overlaps(profile) || b.Ramp.Overlaps(profile))) continue;
                AddModel(species,p,-.035f,yaw,size,clumps);
                paint.GrassFloor(p,Rand(3.35f,6.6f),Rand(2.7f,5.2f),Rand(.25f,.53f));
                trees.Add(p);
                treeCount++;
                if (Rand(0,1) < .36f)
                {
                    Vector2 rock = p + V(Rand(-2.6f,2.6f),Rand(-2.6f,2.6f));
                    if (OpenGround(rock,1.3f) && RoadDistance(rock)>3 && paint.TrailDistance(rock)>1.65f)
                    {
                        AddModel(Rand(0,1)<.53f ? "slope_lichen_boulder" : "slope_split_shale",rock,-.12f,
                            Rand(0,360),Rand(.77f,1.45f),clumps);
                        stoneCount++;
                    }
                }
            }
            for (float x=bounds.xMin+3;x<bounds.xMax-2;x+=3.25f)
            for (float z=bounds.yMin+3;z<bounds.yMax-2;z+=3.25f)
            {
                Vector2 p = V(x+Rand(-1.3f,1.3f),z+Rand(-1.3f,1.3f));
                float ground = Mathf.PerlinNoise(p.x * .121f+52,p.y * .117f+83);
                if (ground < .29f || Rand(0,1)> ground*.83f || !OpenGround(p,.72f) || RoadDistance(p)<1.9f ||
                    paint.TrailDistance(p)<.77f) continue;
                AddGrass(Pick(Ground),p,.015f,Rand(0,360),Rand(.85f,1.77f),ground>.68f?0:1);
                if (ground>.59f && Rand(0,1)<.46f)
                    paint.GrassFloor(p,Rand(1.5f,3.8f),Rand(1.2f,3.0f),Rand(.12f,.29f));
            }
        }

        private void MakeTerraces()
        {
            var balance = AssetDatabase.LoadAssetAtPath<MatchBalance>("Assets/_Game/Data/VS01Balance.asset");
            var edges = Node("Top-edge gardens · ten elven terraces",root);
            foreach (BasePlot plot in map.Plots)
            {
                var plateau = Node($"B{plot.Id:D2} · upper edge",edges);
                Rect b = plot.Bounds;
                Vector2[] corners = { V(b.xMin,b.yMin), V(b.xMax,b.yMin), V(b.xMax,b.yMax), V(b.xMin,b.yMax) };
                Rect wall = map.Footprint(plot.WallCell,plot.WallRotated ? new Vector2Int(1,3) : new Vector2Int(3,1),balance.CellSize);
                Rect hall = map.Footprint(plot.HallCell,balance.Building(BuildingKind.Hall).footprint,balance.CellSize);
                Rect[] defense = FindDefense(map,plot,wall,hall,balance);
                Vector2 side = V(-plot.ExitDirection.y,plot.ExitDirection.x);
                var decor = new List<Rect>();
                int props = 0;
                for (int i=0;i<corners.Length;i++)
                {
                    Vector2 start=corners[i], finish=corners[(i+1)%corners.Length];
                    Vector2 direction=(finish-start).normalized;
                    Vector2 inward=V(-direction.y,direction.x);
                    float length=Vector2.Distance(start,finish);
                    for (float along=Rand(2.2f,4.0f);along<length-1.6f;along+=Rand(4.0f,6.0f))
                    {
                        Vector2 p=start+direction*along+inward*Rand(.52f,1.05f);
                        if (!plot.Contains(new Rect(p-Vector2.one*.10f,Vector2.one*.20f)) ||
                            Vector2.Distance(p,plot.Gate)<8.7f) continue;
                        float roll=Rand(0,1), yaw=Rand(0,360);
                        string name=roll<.25f ? "terrace_alder" : roll<.37f ? "terrace_elf_marker" :
                            roll<.72f ? "slope_lichen_boulder" : "slope_split_shale";
                        float size = name=="terrace_alder" ? Rand(.73f,1.19f) : Rand(.47f,.95f);
                        Rect projection=Projection(name,p,yaw,size);
                        if (projection.Overlaps(hall) || projection.Overlaps(wall) || projection.Overlaps(plot.Ramp) ||
                            defense.Any(slot=>slot.Overlaps(projection)) || decor.Any(spot=>spot.Overlaps(projection))) continue;
                        AddModel(name,p,Arena.PlateauHeight-.13f,yaw,size,plateau);
                        decor.Add(projection);
                        props++;
                        for (int j=0;j<3;j++)
                        {
                            Vector2 leaf=p+direction*(j-1)*Rand(.8f,1.38f)+inward*Rand(.15f,.72f);
                            string plants=j==1?"ground_fern_arc": "ground_clover_mat";
                            float scale=Rand(.65f,1.06f), rotation=Rand(0,360);
                            Rect patch=Projection(plants,leaf,rotation,scale);
                            if (plot.Contains(new Rect(leaf-Vector2.one*.06f,Vector2.one*.12f)) &&
                                !patch.Overlaps(hall) && !patch.Overlaps(wall) && !patch.Overlaps(plot.Ramp) &&
                                !defense.Any(slot=>slot.Overlaps(patch)))
                                AddGrass(plants,leaf,Arena.PlateauHeight+.013f,rotation,scale,0);
                        }
                    }
                }
                if (props<10) throw new InvalidOperationException($"Base {plot.Id} has only {props} edge props.");
                terraceCount+=props;
                Vector2 entrance=plot.Gate-plot.ExitDirection*.31f;
                Vector2 inside=plot.Gate-plot.ExitDirection*8.0f;
                Vector2 end=hall.center+plot.ExitDirection*4.4f;
                AddBrushStrip(new[] { entrance,inside+side*.34f,end },1.66f,plateau,"Worn trail from gate");
                float branch = plot.Id%2==0?1:-1;
                AddBrushStrip(new[] { inside, inside+side*branch*3.1f-plot.ExitDirection*.55f,
                    inside+side*branch*8.4f-plot.ExitDirection*2.35f },.81f,plateau,"Soft side trace");
                Debug.Log($"B{plot.Id:D2} edge props {props}, archery spots {defense[0].center} and {defense[1].center}.");
            }
        }

        internal static Rect[] FindDefense(Arena map,BasePlot plot,Rect wall,Rect hall,MatchBalance balance)
        {
            Vector2 perpendicular=V(-plot.ExitDirection.y,plot.ExitDirection.x);
            var defense=new List<Rect>(2);
            foreach (float side in new[] {-1f,1f})
            {
                Rect? choice=null;
                for (int inward=2;inward<=6 && choice==null;inward+=2)
                for (int lateral=3;lateral<=6 && choice==null;lateral++)
                {
                    Vector2 ideal=plot.Gate-plot.ExitDirection*inward+perpendicular*(side*lateral);
                    Vector2Int cell=Vector2Int.RoundToInt((ideal-Vector2.one*balance.CellSize)/balance.CellSize);
                    var areas=TowerTypes.Select(type=>map.Footprint(cell,balance.Building(type).footprint,balance.CellSize)).ToArray();
                    Vector2 troll=wall.center+plot.ExitDirection*(1+balance.Hero(Role.Troll).radius);
                    if (!TowerTypes.Select((type,i)=>
                        plot.Contains(areas[i]) && !areas[i].Overlaps(hall) && !areas[i].Overlaps(wall) &&
                        !map.Obstacles.Any(obstacle=>obstacle.Overlaps(areas[i])) &&
                        !defense.Any(other=>other.Overlaps(areas[i])) &&
                        Vector2.Distance(troll,areas[i].center)-balance.Hero(Role.Troll).radius <= balance.Building(type).range)
                        .All(valid=>valid)) continue;
                    Rect reserved=Rect.MinMaxRect(areas.Min(a=>a.xMin),areas.Min(a=>a.yMin),areas.Max(a=>a.xMax),areas.Max(a=>a.yMax));
                    choice=reserved;
                }
                if (!choice.HasValue) throw new InvalidOperationException($"No defense space by base {plot.Id}, flank {side}.");
                defense.Add(choice.Value);
            }
            return defense.ToArray();
        }

        private Rect Projection(string name,Vector2 p,float yaw,float size)
        {
            Bounds bounds=meshes[name+"_LOD0"].bounds;
            Vector3 center=Quaternion.Euler(0,yaw,0)*(bounds.center*size);
            float c=Mathf.Abs(Mathf.Cos(yaw*Mathf.Deg2Rad)), s=Mathf.Abs(Mathf.Sin(yaw*Mathf.Deg2Rad));
            Vector2 half=V(c*bounds.extents.x+s*bounds.extents.z,s*bounds.extents.x+c*bounds.extents.z)*size + Vector2.one*.08f;
            return new Rect(p+Point(center)-half,half*2);
        }

        private static Transform Node(string name,Transform parent)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);
            return node;
        }

        private void AddModel(string name,Vector2 p,float height,float yaw,float size,Transform parent)
        {
            var node=Node(name,parent);
            node.localPosition=Position(p,height);
            node.localRotation=Quaternion.Euler(0,yaw,0);
            node.localScale=Vector3.one*size;
            var lods=new LOD[3];
            for (int i=0;i<3;i++)
            {
                var lod=Node("LOD"+i,node);
                var renderer=Draw(lod,meshes[name+"_LOD"+i],atlas,true);
                lods[i]=new LOD(i==0?.155f:i==1?.058f:0f,new Renderer[]{renderer});
            }
            var group=node.gameObject.AddComponent<LODGroup>();
            group.SetLODs(lods);
            group.RecalculateBounds();
        }

        private void AddGrass(string name,Vector2 p,float height,float yaw,float size,int lod)
        {
            var key=new Vector2Int(Mathf.FloorToInt(p.x/22),Mathf.FloorToInt(p.y/22));
            if (!grass.TryGetValue(key,out var batch)) grass[key]=batch=new List<CombineInstance>();
            batch.Add(new CombineInstance { mesh=meshes[name+"_LOD"+lod],
                transform=Matrix4x4.TRS(Position(p,height),Quaternion.Euler(0,yaw,0),Vector3.one*size) });
            groundCount++;
        }

        private void BakeGrass()
        {
            Transform floor=Node("Meadow and forest floor meshes",root);
            foreach (var (cell,batch) in grass.OrderBy(e=>e.Key.x).ThenBy(e=>e.Key.y))
            {
                string name=$"Undergrowth {cell.x:+00;-00;00} {cell.y:+00;-00;00}";
                var format=batch.Sum(instance=>instance.mesh.vertexCount) > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
                var mesh=new Mesh { name=name,indexFormat=format };
                mesh.CombineMeshes(batch.ToArray(),true,true);
                mesh.tangents=Array.Empty<Vector4>();
                MeshUtility.SetMeshCompression(mesh,ModelImporterMeshCompression.Medium);
                Store(mesh);
                Draw(Node(name,floor),mesh,atlas,false);
            }
        }

        private void Store(Mesh mesh)
        {
            if (meshLibrary==null)
            {
                AssetDatabase.CreateAsset(mesh,Detail+"/VS04DetailMeshes.asset");
                meshLibrary=mesh;
            }
            else AssetDatabase.AddObjectToAsset(mesh,meshLibrary);
        }

        private static MeshRenderer Draw(Transform node,Mesh mesh,Material material,bool shadow)
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            return renderer;
        }

        private static Material MakeBrush()
        {
            const string png=Detail+"/TerracePathBrush.png";
            const string matPath=Detail+"/TerracePathBrush.mat";
            const int w=128,h=256;
            var image=new Texture2D(w,h,TextureFormat.RGBA32,false);
            var data=new Color[w*h];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                float u=(x+.5f)/w, v=(y+.5f)/h;
                float noise=Mathf.PerlinNoise(u*7.9f+53,v*22+20);
                float grit=Mathf.PerlinNoise(u*36+14,v*74+87);
                float strength=1-Mathf.SmoothStep(0,1,(Mathf.Abs(u-.5f)*2-.21f+(noise-.5f)*.41f)/.69f);
                float ends=Mathf.SmoothStep(0,1,v/.068f)*Mathf.SmoothStep(0,1,(1-v)/.18f);
                Color ink=Color.Lerp(new Color(.65f,.49f,.31f),new Color(.83f,.70f,.47f),grit);
                ink.a=strength*ends*(.38f+noise*.34f);
                data[y*w+x]=ink;
            }
            image.SetPixels(data);
            image.Apply();
            File.WriteAllBytes(png,image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(png,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(png);
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.alphaIsTransparency=true;
            importer.SaveAndReimport();
            var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (material==null)
            {
                material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material,matPath);
            }
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(png));
            material.SetFloat("_Surface",1);
            material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite",0);
            material.SetOverrideTag("RenderType","Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue=(int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private void AddBrushStrip(Vector2[] controls,float width,Transform parent,string name)
        {
            var vertices=new List<Vector3>();
            var uv=new List<Vector2>();
            var triangles=new List<int>();
            for (int i=0;i<=24;i++)
            {
                float t=i/24f;
                Vector2 p=Vector2.Lerp(Vector2.Lerp(controls[0],controls[1],t),Vector2.Lerp(controls[1],controls[2],t),t);
                Vector2 direction=Vector2.Lerp(controls[1]-controls[0],controls[2]-controls[1],t).normalized;
                Vector2 side=V(-direction.y,direction.x)*width*Mathf.Lerp(.99f,.63f,t);
                Vector2 a=p-side,b=p+side;
                vertices.Add(Position(a,Arena.PlateauHeight+.036f));
                vertices.Add(Position(b,Arena.PlateauHeight+.036f));
                uv.Add(V(0,t)); uv.Add(V(1,t));
                if(i==0) continue;
                int n=i*2;
                triangles.AddRange(new[]{n-2,n-1,n,n-1,n+1,n});
            }
            var mesh=new Mesh { name=$"{parent.name} {name}" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            Store(mesh);
            Draw(Node(name,parent),mesh,brush,false).receiveShadows=false;
        }

        private Camera[] ReviewCameras(Scene review)
        {
            var guide=review.GetRootGameObjects().Single(obj=>obj.name=="Review cameras").transform;
            BasePlot plot=map.Plots[8];
            return new[]
            {
                ReviewCamera(guide,"08_Elven_Terrace_Edge",plot.Gate-plot.ExitDirection*10,21,35.26439f,45),
                ReviewCamera(guide,"09_Woodland_Footpaths",V(87,2),28,39,41),
                ReviewCamera(guide,"10_Valley_Detail",V(0,0),178,65,21)
            };
        }

        private static Camera ReviewCamera(Transform guide,string name,Vector2 focus,float size,float pitch,float yaw)
        {
            var previous=guide.Find(name);
            if (previous!=null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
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
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=target });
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
