// Runs in a Unity staging copy. Swaps the landmark meshes without changing the map logic.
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
    public static class VS04TrollCampBake
    {
        private const string Fbx = "Assets/_Game/Art/Environment/TrollCamp/VS04_Troll_Camp.fbx";
        private const string Kit = "Assets/_Game/Resources/MapEnvironmentKit.asset";
        private const string Review = "Assets/_Game/Scenes/MapArtReview.unity";
        private const string LandscapeMask = "Assets/_Game/Art/Environment/LandscapeMask.png";
        private const string DetailPrefab = "Assets/_Game/Art/Environment/DetailLayer/VS04DetailLayer.prefab";

        public static void Build()
        {
            var scene=EditorSceneManager.OpenScene(Review,OpenSceneMode.Single);
            var imported=Import();
            var meshes=AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Mesh>().ToDictionary(mesh=>mesh.name);
            if(meshes.Count!=6) throw new InvalidOperationException($"Expected six landmark meshes, got {meshes.Count}.");
            var kit=AssetDatabase.LoadAssetAtPath<MapEnvironmentKit>(Kit);
            var environment=scene.GetRootGameObjects().Single(go=>go.name=="VS04 · Environment");
            var landmarks=environment.transform.Find("06 · Settlement and start clearing");
            var map=new Arena(true);
            Link(kit,landmarks.Find("troll_hut"),meshes,new Vector3(map.CampHut.width,6.1f,map.CampHut.height));
            Link(kit,landmarks.Find("shared_market"),meshes,new Vector3(18.0f,4.15f,4.30f));

            environment=RebuildEnvironment(environment,map,kit);
            landmarks=environment.transform.Find("06 · Settlement and start clearing");
            var hut=landmarks.Find("troll_hut");
            var market=landmarks.Find("shared_market");
            CheckMarkers(imported,hut,market,map);
            CullDetailNearCamp(map,market);
            RepaintCamp(map);
            CheckBridgePassage(scene,map);

            var guide=scene.GetRootGameObjects().Single(go=>go.name=="Review cameras").transform;
            Rect crossing=map.Bridges[1];
            var camp=Position(map.TrollSpawn);
            AddCamera(guide,"02 · Market facade and middle crossing",camp+new Vector3(3.2f,0,-8),19,35.26439f,163);
            AddCamera(guide,"05 · Troll camp",camp+new Vector3(-2,0,1.3f),11,36,22);
            Camera[] cameras =
            {
                AddCamera(guide,"15_Troll_Hut",hut.position+new Vector3(.05f,1.40f,-.48f),5.7f,25,30),
                AddCamera(guide,"16_Common_Market",market.position+new Vector3(0,1.46f,.95f),7.3f,19,176),
                AddCamera(guide,"17_Troll_Camp_Game_View",camp+new Vector3(2.4f,0,-3.3f),17,35.26439f,45),
                AddCamera(guide,"18_Market_and_River",market.position+new Vector3(6.7f,0,-.5f),17.5f,35.26439f,156),
                AddCamera(guide,"19_Central_Bridge_Clear_Approach",new Vector3(crossing.xMin-3.5f,0,crossing.center.y+1.6f),16f,45,33)
            };
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene)) throw new IOException(Review);

            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
            {
                string path=Path.GetFullPath("../ArtSource/Blender/Environment/UnityReview");
                Directory.CreateDirectory(path);
                foreach(Camera camera in cameras) Capture(path,camera);
            }
            Debug.Log("VS04 CAMP ART VERIFIED: two landmarks, six mesh LODs, all three counters align with existing merchants.");
        }

        private static Vector3 Position(Vector2 point) => new Vector3(point.x,0,point.y);

        internal static GameObject RebuildEnvironment(GameObject previous,Arena map,MapEnvironmentKit kit)
        {
            const string riverPath="02 · River and crossings";
            var current=previous.transform.Find(riverPath+"/River ribbon").GetComponent<Renderer>().sharedMaterial;
            UnityEngine.Object.DestroyImmediate(previous);
            var generated=new List<Mesh>();
            var environment=MapEnvironment.Build(map,null,kit,generated.Add);
            MapArtReviewBuilder.PersistMeshes(environment.Root,generated);
            var river=environment.Root.Find(riverPath);
            foreach(Transform piece in river)
                if(RiverAndTerraceArt.UsesReplacement(piece.name)) piece.gameObject.SetActive(false);
            river.Find("River ribbon").GetComponent<Renderer>().sharedMaterial=current;
            return environment.Root.gameObject;
        }

        private static Rect Project(Bounds bounds) => Rect.MinMaxRect(bounds.min.x,bounds.min.z,bounds.max.x,bounds.max.z);

        private static void CullDetailNearCamp(Arena map,Transform market)
        {
            var root=PrefabUtility.LoadPrefabContents(DetailPrefab);
            try
            {
                var woods=root.transform.Find("New canopy pockets and rock clusters");
                Rect marketArea=Project(market.Find("LOD0").GetComponent<Renderer>().bounds);
                var yard=new Rect(map.TrollSpawn-Vector2.one*3.1f,Vector2.one*6.2f);
                int culled=0;
                foreach(Transform model in woods)
                {
                    var renderer=model.Find("LOD0").GetComponent<Renderer>();
                    Rect area=Project(renderer.bounds);
                    if(!model.gameObject.activeSelf || !(area.Overlaps(map.CentralBridgePassage) ||
                        area.Overlaps(map.CampHut) || area.Overlaps(marketArea) || area.Overlaps(yard))) continue;
                    model.gameObject.SetActive(false);
                    culled++;
                }
                if(culled>0 && PrefabUtility.SaveAsPrefabAsset(root,DetailPrefab)==null) throw new IOException(DetailPrefab);
                var meadow=root.transform.Find("Meadow and forest floor meshes");
                int triangles=ClearGrassAlongBridge(meadow,map.CentralBridgePassage);
                Debug.Log($"VS04 CAMP: cleared {culled} overlapping detail instances and {triangles} grass triangles.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static bool CrossesGround(Rect area,Vector3 a,Vector3 b,Vector3 c) =>
            area.Overlaps(Rect.MinMaxRect(Mathf.Min(a.x,b.x,c.x),Mathf.Min(a.z,b.z,c.z),
                Mathf.Max(a.x,b.x,c.x),Mathf.Max(a.z,b.z,c.z)));

        private static int ClearGrassAlongBridge(Transform meadow,Rect passage)
        {
            int removed=0;
            var padded=Rect.MinMaxRect(passage.xMin-.08f,passage.yMin-.08f,passage.xMax+.08f,passage.yMax+.08f);
            foreach(var filter in meadow.GetComponentsInChildren<MeshFilter>())
            {
                if(!Project(filter.GetComponent<Renderer>().bounds).Overlaps(padded)) continue;
                var mesh=filter.sharedMesh;
                var positions=mesh.vertices;
                var normals=mesh.normals;
                var uv=mesh.uv;
                int[] indices=mesh.triangles;
                var vertex=new List<Vector3>();
                var normal=new List<Vector3>();
                var texcoord=new List<Vector2>();
                var triangles=new List<int>();
                var slots=new Dictionary<int,int>();
                for(int i=0;i<indices.Length;i+=3)
                {
                    int a=indices[i],b=indices[i+1],c=indices[i+2];
                    if(CrossesGround(padded,filter.transform.TransformPoint(positions[a]),
                        filter.transform.TransformPoint(positions[b]),filter.transform.TransformPoint(positions[c]))) continue;
                    for(int offset=0;offset<3;offset++)
                    {
                        int index=indices[i+offset];
                        if(!slots.TryGetValue(index,out int dest))
                        {
                            slots.Add(index,dest=vertex.Count);
                            vertex.Add(positions[index]);
                            normal.Add(normals[index]);
                            texcoord.Add(uv[index]);
                        }
                        triangles.Add(dest);
                    }
                }
                if(triangles.Count==indices.Length) continue;
                removed+=(indices.Length-triangles.Count)/3;
                mesh.Clear();
                mesh.SetVertices(vertex);
                mesh.SetNormals(normal);
                mesh.SetUVs(0,texcoord);
                mesh.SetTriangles(triangles,0);
                mesh.RecalculateBounds();
                MeshUtility.SetMeshCompression(mesh,ModelImporterMeshCompression.Medium);
                EditorUtility.SetDirty(mesh);
            }
            return removed;
        }

        private static void RepaintCamp(Arena map)
        {
            // Replace the road and packed-soil channels around the old and new camp. Keep the existing undergrowth.
            Rect crop=Rect.MinMaxRect(-31,-17,map.CentralBridgePassage.xMax+2.5f,31);
            Rect world=MapEnvironment.GroundBounds(map);
            string generated="Temp/VS04-CampRoadMask.png";
            MapLandscapeMask.Write(map,generated);
            var prior=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var updated=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if(!prior.LoadImage(File.ReadAllBytes(LandscapeMask)) || !updated.LoadImage(File.ReadAllBytes(generated)) ||
                    prior.width!=updated.width || prior.height!=updated.height)
                    throw new InvalidOperationException("Mismatched VS04 terrain masks.");
                Color32[] old=prior.GetPixels32(), next=updated.GetPixels32();
                for(int y=0;y<prior.height;y++)
                for(int x=0;x<prior.width;x++)
                {
                    Vector2 point=new Vector2(world.xMin+(x+.5f)*world.width/prior.width,
                        world.yMin+(y+.5f)*world.height/prior.height);
                    if(!crop.Contains(point)) continue;
                    float edge=Mathf.Min(Mathf.Min(point.x-crop.xMin,crop.xMax-point.x),
                        Mathf.Min(point.y-crop.yMin,crop.yMax-point.y));
                    float weight=Mathf.SmoothStep(0,1,edge/4.0f);
                    int slot=y*prior.width+x;
                    Color32 current=old[slot];
                    current.r=(byte)Mathf.RoundToInt(Mathf.Lerp(current.r,next[slot].r,weight));
                    current.b=(byte)Mathf.RoundToInt(Mathf.Lerp(current.b,next[slot].b,weight));
                    old[slot]=current;
                }
                prior.SetPixels32(old);
                prior.Apply();
                File.WriteAllBytes(LandscapeMask,prior.EncodeToPNG());
                AssetDatabase.ImportAsset(LandscapeMask,ImportAssetOptions.ForceSynchronousImport);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(prior);
                UnityEngine.Object.DestroyImmediate(updated);
            }
        }

        private static void CheckBridgePassage(Scene scene,Arena map)
        {
            Rect corridor=map.CentralBridgePassage;
            foreach(GameObject root in scene.GetRootGameObjects().Where(go=>go.name.StartsWith("VS04 ·")))
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if(renderer.bounds.size.y<=.42f || !Project(renderer.bounds).Overlaps(corridor)) continue;
                Transform node=renderer.transform;
                string piece=node.parent!=null && node.name.StartsWith("LOD")?node.parent.name:node.name;
                if(piece.StartsWith("bridge_")) continue;
                var mesh=node.GetComponent<MeshFilter>().sharedMesh;
                if(mesh.isReadable)
                {
                    var vertices=mesh.vertices;
                    var indices=mesh.triangles;
                    bool overlap=false;
                    for(int i=0;i<indices.Length && !overlap;i+=3)
                        overlap=CrossesGround(corridor,node.TransformPoint(vertices[indices[i]]),
                            node.TransformPoint(vertices[indices[i+1]]),node.TransformPoint(vertices[indices[i+2]]));
                    if(!overlap) continue;
                }
                throw new InvalidOperationException($"{piece} overlaps the centre crossing approach: {renderer.bounds}.");
            }
            Debug.Log($"VS04 CAMP: clear passage {corridor.width:F1} m long, {corridor.height:F1} m wide.");
        }

        private static GameObject Import()
        {
            AssetDatabase.ImportAsset(Fbx,ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(Fbx);
            if(importer==null) throw new IOException(Fbx);
            importer.globalScale=1;
            importer.useFileScale=true;
            importer.bakeAxisConversion=true;
            importer.importCameras=importer.importLights=importer.importAnimation=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.None;
            importer.isReadable=false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
        }

        private static void CheckMarkers(GameObject asset,Transform hut,Transform market,Arena map)
        {
            Vector3 Marker(string name)
            {
                var marker=asset.GetComponentsInChildren<Transform>().Single(node=>node.name==name);
                return asset.transform.InverseTransformPoint(marker.position);
            }
            var door=hut.TransformPoint(Marker("Hut_Front"));
            if(door.z>=hut.position.z-1) throw new InvalidOperationException($"Hut doorway points away from camp: {door}.");
            foreach(var (name,kind) in new[]{ ("Market_Smith",Merchant.Smith),("Market_Shaman",Merchant.Shaman),
                         ("Market_Relics",Merchant.Artifacts) })
            {
                map.TryMerchant(kind,out Vector2 npc);
                Vector3 counter=market.TransformPoint(Marker(name));
                Debug.Log($"VS04 CAMP {kind}: counter {counter}, merchant {npc}.");
                if(Mathf.Abs(counter.x-npc.x)>.50f || counter.z>=npc.y-.55f || counter.z<=npc.y-3.60f ||
                    !map.PermanentSpace(npc,.62f))
                    throw new InvalidOperationException($"The {kind} counter does not align with {npc}: {counter}.");
            }
        }

        private static void Link(MapEnvironmentKit kit,Transform landmark,IReadOnlyDictionary<string,Mesh> meshes,Vector3 limit)
        {
            if(landmark.GetComponentsInChildren<Collider>().Length!=0)
                throw new InvalidOperationException($"Decorative colliders on {landmark.name}.");
            var link=kit.models.Single(model=>model.id==landmark.name);
            var levels=new Mesh[3];
            var counts=new long[3];
            for(int i=0;i<levels.Length;i++)
            {
                var mesh=meshes[$"camp_{landmark.name}_LOD{i}"];
                if(mesh.bounds.size.x>limit.x || mesh.bounds.size.y>limit.y || mesh.bounds.size.z>limit.z ||
                    Mathf.Abs(mesh.bounds.min.y)>.16f)
                    throw new InvalidOperationException($"{mesh.name} does not fit its scale/ground envelope, {mesh.bounds}.");
                levels[i]=mesh;
                counts[i]=mesh.GetIndexCount(0)/3;
                landmark.Find($"LOD{i}").GetComponent<MeshFilter>().sharedMesh=mesh;
            }
            if(counts[0]<4000 || counts[0]>8000 || counts[0]<=counts[1] || counts[1]<=counts[2])
                throw new InvalidOperationException($"{landmark.name} triangle budget: {string.Join(", ",counts)}.");
            link.levels=levels;
            landmark.GetComponent<LODGroup>().RecalculateBounds();
            Debug.Log($"VS04 CAMP {landmark.name}: LOD triangles {string.Join(" / ",counts)}, size {levels[0].bounds.size}.");
        }

        private static Camera AddCamera(Transform guide,string name,Vector3 look,float size,float pitch,float yaw)
        {
            Transform previous=guide.Find(name);
            if(previous!=null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            var node=new GameObject(name);
            node.transform.SetParent(guide,false);
            var camera=node.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.orthographicSize=size;
            camera.farClipPlane=900;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.22f,.29f,.30f);
            camera.transform.rotation=Quaternion.Euler(pitch,yaw,0);
            camera.transform.position=look-camera.transform.forward*(size*2.95f+36);
            return camera;
        }

        private static void Capture(string folder,Camera camera)
        {
            const int width=1440,height=980;
            var previous=RenderTexture.active;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest {destination=target});
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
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
