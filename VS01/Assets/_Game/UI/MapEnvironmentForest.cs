using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        public static IReadOnlyList<(Vector2 from, Vector2 to, float width)> ForestBelts { get; } =
            Array.AsReadOnly(new[]
            {
                (P(-146, -111), P(-133, -68), 15f),
                (P(-133, -68), P(-99, -61), 15f),
                (P(-99, -61), P(-72, -45), 14f),
                (P(-142, -9), P(-85, 6), 13f),
                (P(-85, 6), P(-60, 25), 14f),
                (P(-91, 56), P(-55, 62), 16f),
                (P(-55, 62), P(-31, 89), 16f),
                (P(-32, 90), P(-5, 113), 16f),
                (P(33, 111), P(120, 110), 12f),
                (P(34, 41), P(61, 44), 14f),
                (P(61, 44), P(91, 43), 15f),
                (P(89, 39), P(116, 22), 13f),
                (P(51, 10), P(94, -4), 16f),
                (P(94, -4), P(139, -14), 14f),
                (P(143, -40), P(132, -68), 14f),
                (P(94, -58), P(57, -68), 16f),
                (P(57, -68), P(33, -87), 15f),
                (P(31, -95), P(66, -112), 15f),
                (P(-68, -111), P(-33, -91), 15f),
                (P(-128, 22), P(-100, 36), 13f),
                (P(-90, -29), P(-46, -37), 14f),
                (P(-49, -42), P(-28, -65), 12f),
                (P(-25, 30), P(-10, 52), 12f),
                (P(35, 57), P(68, 61), 15f),
                (P(104, 51), P(130, 73), 14f),
                (P(34, -35), P(53, -49), 14f),
                (P(98, -103), P(129, -110), 12f),
            });

        private static float SegmentDistanceSquared(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 track = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, track) / Mathf.Max(track.sqrMagnitude, .0001f));
            return (point - a - track * t).sqrMagnitude;
        }

        private static float GroveStrength(Vector2 point)
        {
            float strength = 0;
            foreach (var (a, b, width) in ForestBelts)
                strength = Mathf.Max(strength, 1 - Mathf.Sqrt(SegmentDistanceSquared(point, a, b)) / width);
            return strength;
        }

        private bool CanPlant(Vector2 point)
        {
            if (!map.PermanentSpace(point, .95f) || Vector2.Distance(point, map.TrollSpawn) < 20 ||
                Arena.Distance(point, map.ElfSafeZone) < 4.7f || RoadDistance(point) < 5f)
                return false;
            foreach (var plot in map.Plots)
                if (Arena.Distance(point, plot.Bounds) < 4.8f || Arena.Distance(point, plot.Ramp) < 3.4f)
                    return false;
            foreach (var crossing in map.Bridges)
                if (Arena.Distance(point, crossing) < 4.1f)
                    return false;
            return !NearRuin(point, 6.5f);
        }

        private void PlaceForestBelts()
        {
            Group("04b · Woodland belts, edges and glades");
            string[] oak = { "oak_adult", "oak_spread", "oak_spread", "oak_young", "pine_young" };
            string[] pine = { "pine_adult", "pine_adult", "pine_young", "oak_adult", "oak_young" };
            string[] edge = { "bush", "bush_berry", "fern", "meadow_grass", "meadow_grass", "mushrooms" };
            var bounds = map.Bounds;
            const float spacing = 4.35f;
            for (float x = bounds.xMin + 2.5f; x < bounds.xMax - 2; x += spacing)
            for (float z = bounds.yMin + 2.6f; z < bounds.yMax - 2; z += spacing)
            {
                var p = P(x + Rand(-1.43f, 1.43f), z + Rand(-1.43f, 1.43f));
                float strength = GroveStrength(p);
                if (strength < .04f || !CanPlant(p))
                    continue;
                float canopy = Mathf.PerlinNoise(p.x * .046f + 36, p.y * .046f + 13);
                float density = .32f + strength * .76f + (canopy - .48f) * .54f;
                if (Rand(0, 1) > density)
                {
                    if (Rand(0, 1) < .57f)
                        TryScenery(Pick(edge), p, 0, Rand(0, 360), Rand(.66f, 1.18f));
                    continue;
                }
                float style = Mathf.PerlinNoise(p.x * .029f + 41, p.y * .029f + 32);
                TryScenery(Pick(style > .54f ? pine : oak), p, 0, Rand(0, 360), Rand(.69f, 1.08f));
                if (Rand(0, 1) < .68f)
                    TryScenery(Pick(edge), p + P(Rand(-1.45f, 1.45f), Rand(-1.45f, 1.45f)),
                        0, Rand(0, 360), Rand(.68f, .97f));
            }
        }
    }
}
