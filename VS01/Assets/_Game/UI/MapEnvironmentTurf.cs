using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private void BuildTurfVerge()
        {
            if (kit.turfVerge == null) return;

            var scatter = new System.Random(14011);
            var occupied = new HashSet<Vector2Int>();
            var chunks = new Dictionary<Vector2Int, Surface>();
            foreach (var (a, b) in map.Roads)
                AddVerge(a, b, scatter, occupied, chunks);

            foreach (Rect woods in map.Woods)
                AddTurfPerimeter(woods, scatter, occupied, chunks);
            foreach (Rect formation in map.Rocks)
                AddTurfPerimeter(formation, scatter, occupied, chunks);
            foreach (var clearing in ruinClearings)
            {
                for (int i = 0; i < 24; ++i)
                {
                    float angle = (i + Sample(scatter)) * Mathf.PI / 12;
                    float radius = 2.45f + Sample(scatter) * 1.48f;
                    var point = clearing + P(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    AddTurfAt(point, scatter, occupied, chunks, true);
                }
            }

            Group("08 · Road and forest verge");
            foreach (var (key, blades) in chunks)
                Draw($"Turf {key.x}, {key.y}", blades, kit.turfVerge);
        }

        private void AddTurfPerimeter(Rect area, System.Random scatter, HashSet<Vector2Int> occupied,
            Dictionary<Vector2Int, Surface> chunks)
        {
            var a = P(area.xMin - .1f, area.yMin - .1f);
            var c = P(area.xMax + .1f, area.yMax + .1f);
            var b = P(c.x, a.y);
            var d = P(a.x, c.y);
            AddVerge(a, b, scatter, occupied, chunks, true);
            AddVerge(b, c, scatter, occupied, chunks, true);
            AddVerge(c, d, scatter, occupied, chunks, true);
            AddVerge(d, a, scatter, occupied, chunks, true);
        }

        private void AddVerge(Vector2 a, Vector2 b, System.Random scatter, HashSet<Vector2Int> occupied,
            Dictionary<Vector2Int, Surface> chunks, bool perimeter = false)
        {
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < .01f) return;

            var side = P(-delta.y, delta.x).normalized;
            int steps = Mathf.CeilToInt(delta.magnitude / (perimeter ? .60f : .91f));
            for (int step = 0; step < steps; ++step)
            {
                var center = a + delta * ((step + .13f + Sample(scatter) * .74f) / steps);
                for (int flank = -1; flank <= 1; flank += 2)
                {
                    if (Sample(scatter) < .16f || perimeter && flank == 1) continue;
                    float offset = perimeter ? .52f + Sample(scatter) : 1.74f + Sample(scatter) * 1.16f;
                    AddTurfAt(center + side * (offset * flank), scatter, occupied, chunks, perimeter);
                }
            }
        }

        private void AddTurfAt(Vector2 point, System.Random scatter, HashSet<Vector2Int> occupied,
            Dictionary<Vector2Int, Surface> chunks, bool perimeter)
        {
            var cell = Vector2Int.FloorToInt(point / .58f);
            if (!occupied.Add(cell) || map.SurfaceHeight(point) > .02f ||
                !map.PermanentSpace(point, .38f) || RoadDistance(point) < 1.62f ||
                IntersectsBuildArea(new Rect(point - Vector2.one * .36f, Vector2.one * .72f)))
                return;

            var key = Vector2Int.FloorToInt(point / 22);
            if (!chunks.TryGetValue(key, out var surface))
            {
                surface = new Surface();
                chunks.Add(key, surface);
            }
            AddTurfTuft(surface, point, scatter);
            if (Sample(scatter) < (perimeter ? .67f : .31f))
                AddMeadowFlowers(surface, point, scatter);
        }

        private static float Sample(System.Random scatter) => (float)scatter.NextDouble();

        private static void AddTurfTuft(Surface surface, Vector2 center, System.Random scatter)
        {
            float hue = Sample(scatter);
            var rootColor = Blend(RGB(83, 109, 27), RGB(105, 129, 32), hue);
            var tipColor = Blend(RGB(135, 157, 36), RGB(171, 183, 59), hue);
            var middleColor = Blend(rootColor, tipColor, .69f);
            int count = 6 + scatter.Next(3);
            for (int i = 0; i < count; ++i)
            {
                float angle = Sample(scatter) * Mathf.PI * 2;
                var direction = P(Mathf.Cos(angle), Mathf.Sin(angle));
                var across = P(-direction.y, direction.x);
                var root = center + direction * (.03f + Sample(scatter) * .13f);
                float height = .12f + Sample(scatter) * .19f;
                float width = .024f + Sample(scatter) * .022f;
                var knee = root + direction * height * .32f;
                var tip = root + direction * height * .79f;
                var blade = P(-2, 0);
                int a = surface.Vertex(Position(root - across * width, .015f), rootColor, blade);
                int b = surface.Vertex(Position(root + across * width, .015f), rootColor, blade);
                int c = surface.Vertex(Position(knee + across * width * .54f, height * .63f), middleColor, blade);
                int d = surface.Vertex(Position(knee - across * width * .54f, height * .63f), middleColor, blade);
                int e = surface.Vertex(Position(tip, height), tipColor, blade);
                surface.Quad(a, b, c, d);
                surface.Triangle(d, c, e);
            }
        }

        private static void AddMeadowFlowers(Surface surface, Vector2 center, System.Random scatter)
        {
            var cream = RGB(235, 222, 164);
            var gold = RGB(189, 158, 53);
            var detail = P(-2, 0);
            int blooms = 3 + scatter.Next(4);
            for (int bloom = 0; bloom < blooms; ++bloom)
            {
                var point = center + P(Sample(scatter) - .5f, Sample(scatter) - .5f) * .43f;
                float height = .052f + Sample(scatter) * .115f;
                float radius = .033f + Sample(scatter) * .029f;
                int middle = surface.Vertex(Position(point, height + .014f), gold, detail);
                float rotation = Sample(scatter) * Mathf.PI;
                int ring = surface.positions.Count;
                for (int i = 0; i < 10; ++i)
                {
                    float angle = rotation - i * Mathf.PI / 5;
                    float reach = (i % 2 == 0 ? 1f : .54f) * radius;
                    var petal = point + P(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
                    surface.Vertex(Position(petal, height), cream, detail);
                    if (i > 0) surface.Triangle(middle, ring + i - 1, ring + i);
                }
                surface.Triangle(middle, ring + 9, ring);
            }
        }
    }
}
