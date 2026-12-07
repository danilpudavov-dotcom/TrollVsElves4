using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private static readonly string[] StoneVariants =
        {
            "rock_blunt_slab", "rock_twin_spires", "rock_rounded_moss", "rock_split_granite",
            "rock_layered_shelf", "rock_ore_seam", "rock_violet_shale", "rock_warm_sandstone",
            "rock_broken_crown", "rock_low_scree"
        };

        private static readonly string[] RuinVariants =
        {
            "ruin_gate", "ruin_sanctuary", "ruin_fallen_arc", "ruin_moon_altar"
        };

        private static readonly Vector2[] RuinSeeds =
        {
            P(-111, -14), P(32, 69), P(-22, -72), P(131, 7), P(-33, 40), P(114, -64),
            P(-72, 17), P(35, -27), P(-132, -54), P(98, 68), P(-98, 90), P(67, -107)
        };

        private readonly List<Vector2> ruinClearings;
        private readonly HashSet<string> placedRockTypes = new HashSet<string>();
        public IReadOnlyList<Vector2> RuinClearings => ruinClearings;
        public int PlacedRockTypes => placedRockTypes.Count;
        public int TerraceTrees { get; private set; }
        public int NewRuinsPlaced { get; private set; }

        private List<Vector2> FindRuinClearings()
        {
            var clearings = new List<Vector2>(map.RuinSites);
            foreach (Vector2 seed in RuinSeeds)
            {
                if (clearings.Count >= map.RuinSites.Count + 7) break;
                for (int attempt = 0; attempt < 17; attempt++)
                {
                    float angle = (attempt - 1) * Mathf.PI / 4;
                    float radius = attempt == 0 ? 0 : attempt <= 8 ? 4.5f : 8.5f;
                    Vector2 point = seed + P(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    if (!map.PermanentSpace(point, 4.4f) || RoadDistance(point) < 6.3f ||
                        Vector2.Distance(point, map.TrollSpawn) < 24 || Arena.Distance(point, map.ElfSafeZone) < 6 ||
                        IntersectsBuildArea(new Rect(point - Vector2.one * 4.4f, Vector2.one * 8.8f)) ||
                        clearings.Exists(other => (other - point).sqrMagnitude < 21 * 21)) continue;
                    clearings.Add(point);
                    break;
                }
            }
            return clearings;
        }

        private bool NearRuin(Vector2 point, float radius) =>
            ruinClearings.Exists(ruin => (point - ruin).sqrMagnitude < radius * radius);

        private bool IntersectsBuildArea(Rect footprint)
        {
            foreach (BasePlot plot in map.Plots)
            {
                if (plot.Ramp.Overlaps(footprint) || (plot.Bounds.Overlaps(footprint) &&
                    (plot.Cutout.width <= 0 || !Arena.Contains(plot.Cutout, footprint)))) return true;
            }
            foreach (Rect bridge in map.Bridges)
                if (bridge.Overlaps(footprint)) return true;
            return false;
        }

        private bool TryScenery(string asset, Vector2 point, float y, float yaw, float size)
        {
            Bounds bounds = models[asset].levels[0].bounds;
            Vector3 center = Quaternion.Euler(0, yaw, 0) * (bounds.center * size);
            float c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad));
            float s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            float width = size * (c * bounds.extents.x + s * bounds.extents.z) + .08f;
            float depth = size * (s * bounds.extents.x + c * bounds.extents.z) + .08f;
            var footprint = new Rect(point + P(center.x - width, center.z - depth), P(width * 2, depth * 2));
            if (IntersectsBuildArea(footprint)) return false;
            Model(asset, point, y, yaw, size);
            return true;
        }

        private void PlaceNewRuins()
        {
            Group("05b · Elven ruins, shrines and fallen masonry");
            for (int i = map.RuinSites.Count; i < ruinClearings.Count; i++)
            {
                int index = i - map.RuinSites.Count;
                Vector2 point = ruinClearings[i];
                float yaw = 23 + index * 71;
                if (!TryScenery(RuinVariants[index % RuinVariants.Length], point, .008f, yaw, 1)) continue;
                if (kit.northRuinStyleSample != null && Vector2.Distance(point, P(32, 69)) < 9f)
                {
                    Transform original = group.GetChild(group.childCount - 1);
                    var originalRenderers = original.GetComponentsInChildren<MeshRenderer>();
                    var sample = UnityEngine.Object.Instantiate(kit.northRuinStyleSample, original, false);
                    sample.name = "North crossing · Broken elven arch";
                    sample.transform.rotation = Quaternion.Euler(0, 62, 0);
                    foreach (var renderer in originalRenderers) renderer.enabled = false;
                }
                NewRuinsPlaced++;
                TryScenery("old_road", point - P(.3f, .8f), -.012f, yaw, 1.65f);
                for (int j = 0; j < 5; j++)
                {
                    float angle = (yaw + j * 72) * Mathf.Deg2Rad;
                    Vector2 p = point + P(Mathf.Cos(angle), Mathf.Sin(angle)) * Rand(3.2f, 4.3f);
                    if (!map.PermanentSpace(p, .65f) || RoadDistance(p) < 2.8f) continue;
                    string asset = j == 0 ? StoneVariants[(index + 2) % StoneVariants.Length] :
                        j == 1 ? "fern" : j == 2 ? "flowers" : "meadow_grass";
                    TryScenery(asset, p, 0, Rand(0, 360), Rand(.58f, .91f));
                }
            }
        }

        private static Color32 TerraceGrass(BasePlot plot, Vector2 point)
        {
            var yard = Grass(point, true);
            Rect bounds = plot.Bounds;
            float edge = Mathf.Min(Mathf.Min(point.x - bounds.xMin, bounds.xMax - point.x),
                Mathf.Min(point.y - bounds.yMin, bounds.yMax - point.y));
            if (plot.Cutout.width > 0) edge = Mathf.Min(edge, Arena.Distance(point, plot.Cutout));
            float clumps = Mathf.PerlinNoise(point.x * .21f + 36, point.y * .21f + 22);
            yard = Blend(yard, RGB(90, 132, 66), Mathf.InverseLerp(.30f, .73f, clumps) *
                (1 - Mathf.SmoothStep(0, 1, edge / 4.4f)) * .69f);
            Vector2 hall = (Vector2)plot.HallCell * 2 + P(4, 4);
            float distance = Mathf.Sqrt(SegmentDistanceSquared(point, plot.Gate, hall));
            float tread = (1 - Mathf.SmoothStep(0, 1, (distance - .66f) / 1.9f)) * (.55f + clumps * .26f);
            return Blend(yard, RGB(173, 151, 92), tread);
        }

        private void DecorateTerraceCutout(BasePlot plot)
        {
            if (plot.Cutout.width <= 0) return;
            Vector2 point = plot.Cutout.center;
            if (RoadDistance(point) < 3.8f) return;
            if (TryScenery(plot.Id % 2 == 0 ? "oak_young" : "pine_young", point, 0, Rand(0, 360), .78f))
                TerraceTrees++;
            Vector2 towardCorner = (plot.Cutout.center - plot.Bounds.center).normalized;
            TryScenery(Pick(StoneVariants), point + towardCorner * 1.38f, 0, Rand(0, 360), .55f);
            TryScenery("fern", point - towardCorner * .95f, 0, Rand(0, 360), .76f);
            TryScenery("flowers", point + P(-towardCorner.y, towardCorner.x) * 1.57f, 0, Rand(0, 360), .86f);
        }
    }
}
