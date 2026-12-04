using System;
using System.IO;
using UnityEngine;

namespace Vs01
{
    internal sealed class MapLandscapeMask
    {
        private const int Resolution = 1024;
        private readonly Rect extents;
        private readonly Color32[] pixels = new Color32[Resolution * Resolution];

        private MapLandscapeMask(Rect extents)
        {
            this.extents = extents;
        }

        public static void Write(Arena map, string file)
        {
            var canvas = new MapLandscapeMask(MapEnvironment.GroundBounds(map));
            foreach (var (a, b) in map.Roads)
                canvas.Road(a, b, 2.12f);
            foreach (var crossing in map.Bridges)
            {
                var middle = crossing.center.y;
                canvas.Road(new Vector2(crossing.xMin - 5.6f, middle), new Vector2(crossing.xMin + 1.2f, middle), 2.16f);
                canvas.Road(new Vector2(crossing.xMax - 1.2f, middle), new Vector2(crossing.xMax + 5.6f, middle), 2.16f);
            }
            Rect passage = map.CentralBridgePassage;
            if (passage.width > 0)
                canvas.Road(new Vector2(passage.xMin, passage.center.y), new Vector2(passage.xMax, passage.center.y), 2.90f);
            foreach (var plot in map.Plots)
            {
                var foot = plot.Gate + plot.ExitDirection * 8;
                canvas.Road(foot - plot.ExitDirection * .35f, foot + plot.ExitDirection * 1.25f, 2.24f);
            }
            foreach (var woods in map.Woods)
                canvas.Ellipse(woods.center, woods.size * .62f, 1, .84f);
            foreach (var (a, b, width) in MapEnvironment.ForestBelts)
                canvas.Woodland(a, b, width);
            canvas.Ellipse(map.ElfSafeZone.center, map.ElfSafeZone.size * .55f, 3, .92f);
            canvas.Ellipse(map.TrollSpawn + new Vector2(-.3f, -.2f), new Vector2(10.1f, 8.5f), 2, 1);
            canvas.Ellipse(map.TrollSpawn + new Vector2(0, -5.9f), new Vector2(11.6f, 4.8f), 2, .95f);
            var image = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true);
            try
            {
                image.SetPixels32(canvas.pixels);
                image.Apply();
                File.WriteAllBytes(file, image.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private void Woodland(Vector2 a, Vector2 b, float radius)
        {
            var reach = Vector2.one * (radius + 1.3f);
            var delta = b - a;
            Paint(Vector2.Min(a, b) - reach, Vector2.Max(a, b) + reach, 1, p =>
            {
                float t = Mathf.Clamp01(Vector2.Dot(p - a, delta) / delta.sqrMagnitude);
                float distance = Vector2.Distance(p, a + delta * t);
                float leafMold = (Mathf.PerlinNoise(p.x * .113f + 32, p.y * .113f + 54) - .5f) * .28f;
                return .72f * (1 - Mathf.SmoothStep(0, 1, (distance / radius - .34f + leafMold) / .70f));
            });
        }

        private void Road(Vector2 a, Vector2 b, float radius)
        {
            var reach = Vector2.one * (radius + .5f);
            var low = Vector2.Min(a, b) - reach;
            var high = Vector2.Max(a, b) + reach;
            var delta = b - a;
            if (delta.sqrMagnitude < .0001f) return;
            Paint(low, high, 0, p =>
            {
                float t = Mathf.Clamp01(Vector2.Dot(p - a, delta) / delta.sqrMagnitude);
                float d = Vector2.Distance(p, a + delta * t);
                float ripple = (Mathf.PerlinNoise(p.x * .73f + 14, p.y * .73f + 21) - .5f) * .55f;
                return 1 - Mathf.SmoothStep(0, 1, (d - .87f + ripple) / (radius - .87f));
            });
        }

        private void Ellipse(Vector2 center, Vector2 radii, int channel, float opacity)
        {
            var max = radii * 1.12f;
            Paint(center - max, center + max, channel, p =>
            {
                var diff = p - center;
                var point = new Vector2(diff.x / radii.x, diff.y / radii.y);
                float grain = (Mathf.PerlinNoise(p.x * .35f + 9, p.y * .35f + 14) - .5f) * .24f;
                return opacity * (1 - Mathf.SmoothStep(0, 1, (point.magnitude - .52f + grain) / .48f));
            });
        }

        private void Paint(Vector2 low, Vector2 high, int channel, Func<Vector2, float> value)
        {
            int beginX = Limit((low.x - extents.xMin) / extents.width);
            int endX = Limit((high.x - extents.xMin) / extents.width);
            int beginZ = Limit((low.y - extents.yMin) / extents.height);
            int endZ = Limit((high.y - extents.yMin) / extents.height);
            for (int z = beginZ; z <= endZ; z++)
            for (int x = beginX; x <= endX; x++)
            {
                var p = new Vector2(extents.xMin + extents.width * (x + .5f) / Resolution,
                    extents.yMin + extents.height * (z + .5f) / Resolution);
                byte mask = (byte)Mathf.RoundToInt(Mathf.Clamp01(value(p)) * 255);
                int slot = z * Resolution + x;
                var old = pixels[slot];
                switch (channel)
                {
                    case 0: old.r = Math.Max(old.r, mask); break;
                    case 1: old.g = Math.Max(old.g, mask); break;
                    case 2: old.b = Math.Max(old.b, mask); break;
                    case 3: old.a = Math.Max(old.a, mask); break;
                }
                pixels[slot] = old;
            }
        }

        private static int Limit(float t) => Mathf.Clamp(Mathf.FloorToInt(t * Resolution), 0, Resolution - 1);
    }
}
