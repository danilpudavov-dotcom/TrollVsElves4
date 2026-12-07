using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private static readonly float[] RockHeights = { -.06f, .32f, .97f, 1.72f, 2.35f, 2.79f, 3f };
        private static readonly float[] RockOffsets = { 1.71f, 1.80f, 1.47f, 1.08f, .74f, .43f, 0 };

        private static List<Vector2> TerraceOutline(BasePlot plot)
        {
            var bounds = plot.Bounds;
            var outer = new[]
            {
                P(bounds.xMin, bounds.yMin), P(bounds.xMax, bounds.yMin),
                P(bounds.xMax, bounds.yMax), P(bounds.xMin, bounds.yMax)
            };
            var result = new List<Vector2>(8);
            Rect cutout = plot.Cutout;
            for (int i = 0; i < outer.Length; i++)
            {
                Vector2 corner = outer[i];
                if (cutout.width <= 0 ||
                    corner.x < cutout.xMin - .001f || corner.x > cutout.xMax + .001f ||
                    corner.y < cutout.yMin - .001f || corner.y > cutout.yMax + .001f)
                {
                    result.Add(corner);
                    continue;
                }
                Vector2 previous = (outer[(i + 3) % 4] - corner).normalized;
                Vector2 next = (outer[(i + 1) % 4] - corner).normalized;
                Vector2 a = Vector2.Scale(previous, cutout.size);
                Vector2 b = Vector2.Scale(next, cutout.size);
                result.Add(corner + a);
                result.Add(corner + a + b);
                result.Add(corner + b);
            }
            return result;
        }

        private static Vector2 Outward(Vector2 direction) => P(direction.y, -direction.x);

        private void AddTerraceRim(BasePlot plot, Surface surface)
        {
            var outline = TerraceOutline(plot);
            var samples = new List<(Vector2 point, Vector2 normal, float clearance)>();
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                Vector2 direction = (b - a).normalized;
                Vector2 normal = Outward(direction);
                Vector2 before = Outward((a - outline[(i + outline.Count - 1) % outline.Count]).normalized);
                float length = Vector2.Distance(a, b);
                int pieces = Mathf.Max(1, Mathf.RoundToInt(length / 2.35f));
                bool entrance = Vector2.Dot(normal, plot.ExitDirection) > .99f &&
                    Mathf.Abs(Vector2.Dot(plot.Gate - a, normal)) < .01f;
                float gate = Vector2.Dot(plot.Gate - a, direction);
                var offsets = new List<float>(pieces + 6) { 0 };
                for (int s = 1; s < pieces; s++)
                    offsets.Add((s + Rand(-.20f, .20f)) * length / pieces);
                if (entrance)
                    foreach (float offset in new[] { -4.18f, -3.08f, 0, 3.08f, 4.18f })
                        if (gate + offset > .01f && gate + offset < length - .01f)
                            offsets.Add(gate + offset);
                offsets.Sort();
                float last = -1;
                foreach (float distance in offsets)
                {
                    if (distance - last < .08f) continue;
                    last = distance;
                    float clearance = entrance
                        ? Mathf.SmoothStep(0, 1, (Mathf.Abs(distance - gate) - 3.06f) / 1.10f)
                        : 1;
                    samples.Add((a + direction * distance,
                        distance < .001f ? (normal + before).normalized : normal, clearance));
                }
                DecorateRim(plot, a, direction, normal, length, entrance, gate);
            }

            int stride = RockHeights.Length;
            var vertices = new Vector3[samples.Count * stride];
            var tones = new Color32[vertices.Length];
            for (int i = 0; i < samples.Count; i++)
            {
                var (p, normal, clearance) = samples[i];
                float swell = Mathf.PerlinNoise(p.x * .31f + 23, p.y * .31f + 31);
                for (int band = 0; band < RockHeights.Length; band++)
                {
                    bool crest = band == RockHeights.Length - 1;
                    float irregular = Mathf.Sin(p.x * .46f + p.y * .32f + band * 1.59f);
                    float spread = RockOffsets[band] * (.67f + swell * .58f)
                        + (crest ? 0 : irregular * .35f);
                    float y = RockHeights[band] + (band == 0 || crest ? 0 : irregular * .26f);
                    var point = p + normal * (Mathf.Max(0, spread) * clearance * .64f);
                    float tone = Mathf.Clamp01(.26f + swell * .64f + irregular * .14f);
                    var rock = Blend(RGB(105, 97, 114), RGB(161, 143, 143), tone);
                    if (band is 1 or 4) rock = Blend(rock, RGB(107, 96, 114), .28f);
                    if (crest)
                        rock = TerraceGrass(plot, p);
                    else if (band == RockHeights.Length - 2)
                        rock = Blend(rock, RGB(107, 134, 66), .32f + swell * .62f);
                    vertices[i * stride + band] = Position(point, y);
                    tones[i * stride + band] = rock;
                }
            }
            for (int i = 0; i < samples.Count; i++)
            {
                int a = i * stride;
                int b = (i + 1) % samples.Count * stride;
                for (int band = 0; band < stride - 1; band++)
                {
                    int lowA = a + band, highA = lowA + 1, lowB = b + band, highB = lowB + 1;
                    surface.Quad(surface.Vertex(vertices[lowA], tones[lowA]),
                        surface.Vertex(vertices[highA], tones[highA]),
                        surface.Vertex(vertices[highB], tones[highB]),
                        surface.Vertex(vertices[lowB], tones[lowB]));
                }
            }
        }

        private void DecorateRim(BasePlot plot, Vector2 start, Vector2 direction, Vector2 normal,
            float length, bool entrance, float gate)
        {
            bool planted = false;
            for (float distance = Rand(1.6f, 3.2f); distance < length - .8f; distance += Rand(3.3f, 5.7f))
            {
                if (entrance && Mathf.Abs(distance - gate) < 6.35f) continue;
                Vector2 p = start + direction * distance;
                float yaw = Mathf.Atan2(-direction.y, direction.x) * Mathf.Rad2Deg;
                if (Rand(0, 1) < .76f)
                    Model("cliff_shelf", p + normal * Rand(1.73f, 2.15f), -.13f, yaw + Rand(-32, 32),
                        new Vector3(Rand(.63f, 1.15f), Rand(.35f, .61f), Rand(.46f, .84f)));
                if (Rand(0, 1) < .63f)
                    TryScenery(Pick(StoneVariants), p + normal * Rand(2.0f, 2.72f) + direction * Rand(-1.2f, 1.2f),
                        -.045f, yaw + Rand(-46, 46), Rand(.59f, .92f));
                if (Rand(0, 1) < .80f)
                {
                    TryScenery(Rand(0, 1) > .68f ? "flowers" : "meadow_grass", p + normal * 1.02f,
                        1.78f, yaw + Rand(0, 180), Rand(.46f, .67f));
                    TryScenery("meadow_grass", p + normal * Rand(2.16f, 3.4f), -.025f,
                        yaw + Rand(0, 180), Rand(.55f, .81f));
                    if (Rand(0, 1) < .29f)
                        TryScenery(Rand(0, 1) < .45f ? "fern" : "bush_berry",
                            p + normal * Rand(2.52f, 3.61f), -.02f, Rand(0, 360), Rand(.69f, .95f));
                }
                if (planted || length < 9 || distance < 3.6f || distance > length - 3.4f || Rand(0, 1) > .49f)
                    continue;
                Vector2 tree = p + normal * Rand(3.2f, 4.05f);
                if (!map.PermanentSpace(tree, .70f) || RoadDistance(tree) < 4.3f || NearRuin(tree, 5.6f)) continue;
                planted = TryScenery(Rand(0, 1) > .48f ? "pine_young" : "oak_young", tree, -.025f,
                    Rand(0, 360), Rand(.58f, .79f));
                if (planted) TerraceTrees++;
            }
        }
    }
}
