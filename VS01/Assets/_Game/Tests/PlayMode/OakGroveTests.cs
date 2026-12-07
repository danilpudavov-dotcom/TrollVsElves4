using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Vs01
{
    public sealed class OakGroveTests
    {
        [UnityTest]
        public IEnumerator GameMapReplacesTwentyTreesAndSwitchesAllThreeLODs()
        {
            yield return SceneManager.LoadSceneAsync("GameMap");
            yield return null;
            var controller=Object.FindAnyObjectByType<MatchController>();
            var patch=controller.GetComponent<OakGroveStudy>();
            Assert.That(patch,Is.Not.Null);
            var match=(MatchSimulation)typeof(MatchController).GetField("match",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(controller);
            var view=typeof(MatchController).GetField("view",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(controller);
            var camera=controller.transform.Find("Isometric Camera").GetComponent<Camera>();
            var forest=controller.transform.Find("VS04 · Environment");
            const string group="ART-ENV-01 · Oak grove";
            var center=new Vector2(87,2);
            var original = forest.Cast<Transform>().Where(t=>t.name.StartsWith("04"))
                .SelectMany(t=>t.Cast<Transform>()).Where(t=>t.name.StartsWith("oak_")||t.name.StartsWith("pine_")).ToArray();
            patch.enabled=false;
            yield return null;
            var oldActive=original.Where(t=>t.gameObject.activeInHierarchy).ToArray();
            string passage=Navigation(match.Map);
            var right=camera.transform.right;
            var forward=Vector3.Cross(right,Vector3.up);
            var initial=(Vector2)view.GetType().GetField("cameraCenter",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);
            var delta=new Vector3(initial.x-center.x,0,initial.y-center.y);
            var pixels=new Vector2(Vector3.Dot(right,delta),Vector3.Dot(forward,delta))*Screen.height/(2*camera.orthographicSize);
            view.GetType().GetMethod("Pan").Invoke(view,new object[]{pixels});
            yield return null;
            Vector3 target=new Vector3(center.x,4,center.y);
            var overview=new GameObject("Oak grove review camera").AddComponent<Camera>();
            overview.enabled=false;
            overview.CopyFrom(camera);
            overview.enabled=false;
            overview.orthographicSize=29;
            overview.transform.rotation=Quaternion.Euler(58,33,0);
            overview.transform.position=target-overview.transform.forward*85;
            Capture(overview,"Forest_Before");
            patch.enabled=true;
            yield return null;
            var display=forest.Find(group);
            Assert.That(display,Is.Not.Null);
            Assert.That(display.childCount,Is.EqualTo(20));
            Assert.That(oldActive.Count(t=>!t.gameObject.activeInHierarchy),Is.EqualTo(20));
            Assert.That(display.Cast<Transform>().GroupBy(t=>t.name).Select(g=>g.Count()),Is.EquivalentTo(new[]{5,5,5,5}));
            Assert.That(display.GetComponentsInChildren<Collider>().Length,Is.Zero);
            Assert.That(oldActive.Where(t=>!t.gameObject.activeSelf).All(t=>t.GetComponentsInChildren<Collider>(true).Length==0));
            Assert.That(Navigation(match.Map),Is.EqualTo(passage));
            var art=display.GetComponentsInChildren<MeshRenderer>();
            var materials=art.SelectMany(r=>r.sharedMaterials).Distinct().ToArray();
            Assert.That(materials.Length,Is.EqualTo(2));
            Assert.That(materials.All(m=>m.shader.isSupported&&m.shader.name=="Universal Render Pipeline/Lit"&&m.enableInstancing));
            foreach (var mat in materials)
                foreach (string prop in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap"})
                    Assert.That(mat.GetTexture(prop).width,Is.EqualTo(2048));
            Capture(overview,"Forest_After");
            Capture(camera,"GameCamera");
            var specimen=display.GetChild(0);
            var lod=specimen.GetComponent<LODGroup>();
            Assert.That(lod.lodCount,Is.EqualTo(3));
            const int layer=28;
            foreach (var r in specimen.GetComponentsInChildren<Renderer>()) r.gameObject.layer=layer;
            camera.cullingMask=1<<layer;
            var zoom=view.GetType().GetMethod("Zoom");
            float initialBias=QualitySettings.lodBias;
            try
            {
                foreach(float bias in new[]{2f,1f})
                {
                    QualitySettings.lodBias=bias;
                    yield return VerifyZoom(camera,lod,view,zoom);
                }
            }
            finally { QualitySettings.lodBias=initialBias; lod.ForceLOD(-1); }
            patch.enabled=false;
            yield return null;
            Assert.That(oldActive.All(t=>t.gameObject.activeInHierarchy));
            Object.Destroy(overview.gameObject);
        }

        private static IEnumerator VerifyZoom(Camera camera, LODGroup lod, object view, MethodInfo zoom)
        {
            int[] found=new int[3];
            float[] sizes={12,QualitySettings.lodBias>1.5f?34:17,72};
            for(int k=0;k<3;k++)
            {
                zoom.Invoke(view,new object[]{sizes[k]/camera.orthographicSize});
                lod.ForceLOD(-1);
                yield return null;
                var auto=Capture(camera,null);
                long[] errors=new long[3];
                for(int j=0;j<3;j++)
                {
                    lod.ForceLOD(j);
                    yield return null;
                    var manual=Capture(camera,null);
                    long sum=0;
                    for(int p=0;p<auto.Length;p++)
                        sum+=Math.Abs(auto[p].r-manual[p].r)+Math.Abs(auto[p].g-manual[p].g)+Math.Abs(auto[p].b-manual[p].b);
                    errors[j]=sum;
                }
                found[k]=Array.IndexOf(errors,errors.Min());
                Debug.Log($"ART-ENV-01 camera size {camera.orthographicSize}, bias {QualitySettings.lodBias}, LOD {found[k]}, differences {string.Join(",",errors)}");
                Assert.That(errors.Count(v=>v==errors.Min()),Is.EqualTo(1));
            }
            Assert.That(found,Is.EqualTo(new[]{0,1,2}));
        }

        // Check both the walkable grid and a continuous crossing of the patch.
        private static string Navigation(Arena map)
        {
            var pass=new HashSet<Vector2Int>();
            var mask=new System.Text.StringBuilder();
            for(int x=68;x<=106;x++)
                for(int z=-15;z<=19;z++)
                {
                    var p=new Vector2Int(x,z);
                    bool open=map.PermanentSpace(p,1.4f);
                    mask.Append(open?'1':'0');
                    if(open) pass.Add(p);
                }
            var queue=new Queue<Vector2Int>(pass.Where(p=>p.x==68));
            var visited=new HashSet<Vector2Int>(queue);
            while(queue.Count>0)
            {
                var p=queue.Dequeue();
                foreach(var d in new[]{Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down})
                    if(pass.Contains(p+d)&&map.PermanentSpace((Vector2)p+(Vector2)d*.5f,1.4f)&&visited.Add(p+d)) queue.Enqueue(p+d);
            }
            Assert.That(visited.Any(p=>p.x==106));
            return mask.ToString();
        }

        private static Color32[] Capture(Camera camera,string name)
        {
            int w=name==null?640:1440,h=name==null?360:810;
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var active=RenderTexture.active;
            var prev=camera.targetTexture;
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=target});
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply();
                if(name!=null)
                {
                    string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../ArtSource/Blender/Environment/Trees/Oak/Previews"));
                    File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());
                }
                return pixels.GetPixels32();
            }
            finally
            {
                camera.targetTexture=prev;
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
