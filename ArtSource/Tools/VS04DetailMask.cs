// Editor-only art bake. Copy to the staging project's Editor folder to build the mask.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Vs01
{
    internal sealed class VS04DetailMask
    {
        private readonly Arena map;
        private readonly Rect extents;
        private readonly int width, height;
        private readonly Color32[] pixels;
        private readonly List<Vector2[]> traverse = new List<Vector2[]>();
        public IReadOnlyList<Vector2[]> Trails => traverse;

        public VS04DetailMask(Arena map, IEnumerable<Vector2> anchors, string maskPath)
        {
            this.map = map;
            extents = MapEnvironment.GroundBounds(map);
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!image.LoadImage(File.ReadAllBytes(maskPath))) throw new IOException(maskPath);
                width = image.width;
                height = image.height;
                pixels = image.GetPixels32();
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
            BuildTrails(anchors);
        }

        public static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            return (p - a - d * Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, .001f))).sqrMagnitude;
        }

        public float TrailDistance(Vector2 p)
        {
            float distance = float.PositiveInfinity;
            foreach (var trail in traverse)
                for (int i = 1; i < trail.Length; i++)
                    distance = Mathf.Min(distance, SegmentDistance(p, trail[i - 1], trail[i]));
            return Mathf.Sqrt(distance);
        }

        private void BuildTrails(IEnumerable<Vector2> anchors)
        {
            Vector2[] junctions = map.Roads.SelectMany(line => new[] { line.from, line.to }).Distinct().ToArray();
            foreach (Vector2 seed in anchors)
            {
                if (traverse.Any(trail => Vector2.Distance(trail[0], seed) < 11)) continue;
                foreach (Vector2 junction in junctions.Where(p => (p - seed).sqrMagnitude is > 27 and < 1050)
                     .OrderBy(p => (p - seed).sqrMagnitude).Take(24))
                {
                    Vector2 delta = junction - seed;
                    Vector2 side = new Vector2(-delta.y, delta.x).normalized;
                    Vector2[] path = null;
                    foreach (float bend in new[] { 2.8f, -2.8f, 4.7f, -4.7f, .8f })
                    {
                        var line = Enumerable.Range(0, 15).Select(i =>
                        {
                            float t = i / 14f;
                            return Vector2.Lerp(seed, junction, t) + side * Mathf.Sin(Mathf.PI * t) * bend;
                        }).ToArray();
                        if (line.Any(p => !map.PermanentSpace(p, 1.05f) || map.SurfaceHeight(p) > .06f ||
                            map.Bridges.Any(b => Arena.Distance(p, b) < 1.5f))) continue;
                        path = line;
                        break;
                    }
                    if (path == null) continue;
                    traverse.Add(path);
                    break;
                }
            }
        }

        public void GrassFloor(Vector2 center, float rx, float rz, float density)
        {
            var size = new Vector2(rx, rz);
            Paint(center - size * 1.25f, center + size * 1.25f, (p, old) =>
            {
                Vector2 d = p - center;
                float radius = new Vector2(d.x / rx, d.y / rz).magnitude;
                float noise = Mathf.PerlinNoise(p.x*.44f + 84, p.y*.43f + 67) - .5f;
                float weight = density * (1 - Mathf.SmoothStep(0, 1, (radius + noise*.56f - .16f) / .86f));
                old.g = Math.Max(old.g, Byte(weight * (1 - old.r/305f)));
                return old;
            });
        }

        public void Write(string path)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 old = pixels[i];
                if (old.r < 8) continue;
                Vector2 p = Coordinate(i % width, i / width);
                float large = Mathf.PerlinNoise(p.x * .33f + 12, p.y * .32f + 29);
                float grain = Mathf.PerlinNoise(p.x * 2.39f + 8, p.y * 2.33f + 51);
                old.r = Byte(old.r/255f * (.57f + large*.33f + grain*.14f));
                old.b = Math.Max(old.b, Byte(old.r/255f * grain*.19f));
                pixels[i] = old;
            }

            foreach (Vector2[] trail in traverse)
            {
                for (int i = 1; i < trail.Length; i++)
                {
                    Vector2 a = trail[i - 1], b = trail[i];
                    float taper = Mathf.Clamp01(.38f + .62f * i/(trail.Length - 1f));
                    Vector2 reach = Vector2.one * 1.35f;
                    Paint(Vector2.Min(a,b) - reach, Vector2.Max(a,b) + reach, (p, old) =>
                    {
                        float mottling = Mathf.PerlinNoise(p.x*.42f+38, p.y*.43f+10);
                        float width = (.48f + mottling*.53f) * taper;
                        float d = Mathf.Sqrt(SegmentDistance(p,a,b));
                        float worn = (1 - Mathf.SmoothStep(0,1,(d-.10f)/width)) * taper;
                        float grit = Mathf.PerlinNoise(p.x*2.7f+22,p.y*2.3f+79);
                        old.r = Math.Max(old.r,Byte(worn*(.49f + grit*.26f)));
                        old.b = Math.Max(old.b,Byte(worn*(.13f + mottling*.19f)));
                        return old;
                    });
                }
            }
            var image = new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            try
            {
                image.SetPixels32(pixels);
                image.Apply();
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        private static byte Byte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value)*255);
        private Vector2 Coordinate(int x,int y) => new Vector2(extents.xMin + (x+.5f)*extents.width/width,
            extents.yMin + (y+.5f)*extents.height/height);

        private void Paint(Vector2 low, Vector2 high, Func<Vector2,Color32,Color32> blend)
        {
            int X(float x) => Mathf.Clamp(Mathf.FloorToInt((x-extents.xMin)*width/extents.width),0,width-1);
            int Y(float y) => Mathf.Clamp(Mathf.FloorToInt((y-extents.yMin)*height/extents.height),0,height-1);
            int endX=X(high.x), endY=Y(high.y);
            for (int y=Y(low.y);y<=endY;y++)
                for (int x=X(low.x);x<=endX;x++)
                    pixels[y*width+x] = blend(Coordinate(x,y),pixels[y*width+x]);
        }
    }
}
