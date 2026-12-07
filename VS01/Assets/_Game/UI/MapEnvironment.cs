using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private readonly Arena map;
        private readonly MapEnvironmentKit kit;
        private readonly Dictionary<string, MapEnvironmentKit.Model> models;
        private readonly Dictionary<string, MapEnvironmentKit.Model> referenceModels = new();
        private readonly System.Random random = new System.Random(71271);
        private readonly Action<Mesh> recordMesh;
        private Transform group;
        public Transform Root { get; }
        public int ModelInstances { get; private set; }
        public int TreeInstances { get; private set; }
        public int MeadowPatches { get; private set; }

        private MapEnvironment(Arena map, MapEnvironmentKit kit, Transform parent, Action<Mesh> recordMesh)
        {
            this.map = map;
            this.kit = kit;
            this.recordMesh = recordMesh;
            models = kit.Index();
            foreach (var model in kit.referenceModels)
            {
                if (models.ContainsKey(model.id))
                    referenceModels.Add(model.id, model);
                else
                    models.Add(model.id, model);
            }
            ruinClearings = FindRuinClearings();
            Root = Node("VS04 · Environment", parent);
        }

        public static MapEnvironment Build(Arena map, Transform parent, MapEnvironmentKit kit, Action<Mesh> recordMesh)
        {
            var environment = new MapEnvironment(map, kit, parent, recordMesh);
            environment.BuildTerrain();
            environment.BuildRiver();
            environment.BuildBases();
            environment.BuildVegetation();
            environment.BuildRuinsAndRocks();
            environment.BuildLandmarks();
            environment.BuildValleyRim();
            environment.BuildTurfVerge();
            environment.BuildBotanicalLayer();
            environment.BuildStoneDressing();
            return environment;
        }

        public static Rect GroundBounds(Arena map)
        {
            var b = map.Bounds;
            return Rect.MinMaxRect(b.xMin - 18, b.yMin - 18, b.xMax + 18, b.yMax + 18);
        }

        private static Color32 RGB(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        private static Vector3 Position(Vector2 p, float y = 0) => new Vector3(p.x, y, p.y);
        private static Vector2 P(float x, float y) => new Vector2(x, y);
        private float Rand(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        private T Pick<T>(T[] options) => options[random.Next(options.Length)];

        private static Transform Node(string name, Transform parent)
        {
            var transform = new GameObject(name).transform;
            transform.SetParent(parent, false);
            return transform;
        }

        private void Group(string name) => group = Node(name, Root);

        private Transform Model(string id, Vector2 p, float y = 0, float yaw = 0, float size = 1)
            => Model(id, p, y, yaw, Vector3.one * size);

        private Transform Model(string id, Vector2 p, float y, float yaw, Vector3 scale)
        {
            var placement = models[id];
            var model = referenceModels.TryGetValue(id, out var replacement) ? replacement : placement;
            bool forestModel = id.StartsWith("oak_", StringComparison.Ordinal) || id.StartsWith("pine_", StringComparison.Ordinal);
            var instance = Node(id, group);
            instance.localPosition = Position(p, y);
            instance.localRotation = Quaternion.Euler(0, yaw, 0);
            instance.localScale = scale;
            var levels = new LOD[model.levels.Length];
            for (int i = 0; i < levels.Length; ++i)
            {
                var part = levels.Length == 1 ? instance : Node($"LOD{i}", instance);
                var filter = part.gameObject.AddComponent<MeshFilter>();
                filter.sharedMesh = model.levels[i];
                var renderer = part.gameObject.AddComponent<MeshRenderer>();
                if (model.materials != null && model.materials.Length > 0)
                    renderer.sharedMaterials = model.materials;
                else
                    renderer.sharedMaterial = kit.atlas;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                if (filter.sharedMesh.bounds.size.y * scale.y < .45f)
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                float height = i == levels.Length - 1 ? 0 : i == 0
                    ? (forestModel ? .24f : .10f)
                    : (forestModel ? .11f : .042f);
                levels[i] = new LOD(height, new Renderer[] { renderer });
            }
            if (levels.Length > 1)
            {
                var lodGroup = instance.gameObject.AddComponent<LODGroup>();
                lodGroup.SetLODs(levels);
                lodGroup.RecalculateBounds();
            }
            if (BlocksCentralCrossing(id, p, yaw, scale, placement.levels[0].bounds))
                instance.gameObject.SetActive(false);
            AddFireEffect(id, instance);
            ModelInstances++;
            if (id.StartsWith("oak_", StringComparison.Ordinal) || id.StartsWith("pine_", StringComparison.Ordinal))
                TreeInstances++;
            if (id == "meadow_grass")
                MeadowPatches++;
            if (id.StartsWith("rock_", StringComparison.Ordinal))
                placedRockTypes.Add(id);
            return instance;
        }

        private bool BlocksCentralCrossing(string id, Vector2 p, float yaw, Vector3 scale, Bounds bounds)
        {
            if (id is "bridge_arch" or "bridge_flat" or "old_road") return false;
            Rect passage = map.CentralBridgePassage;
            if (passage.width <= 0 || Arena.Distance(p, passage) > 15) return false;
            Vector3 center = Quaternion.Euler(0, yaw, 0) * Vector3.Scale(bounds.center, scale);
            Vector3 extent = Vector3.Scale(bounds.extents, scale);
            float c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad));
            float s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            Vector2 half = P(c * extent.x + s * extent.z, s * extent.x + c * extent.z);
            return passage.Overlaps(new Rect(p + P(center.x, center.z) - half, half * 2));
        }

        private sealed class Surface
        {
            public readonly List<Vector3> positions = new List<Vector3>();
            public readonly List<Color32> colors = new List<Color32>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> indices = new List<int>();

            public int Vertex(Vector3 p, Color32 color, Vector2 texcoord = default)
            {
                int index = positions.Count;
                positions.Add(p);
                colors.Add(color);
                uv.Add(texcoord);
                return index;
            }

            public void Quad(int a, int b, int c, int d)
            {
                Triangle(a, b, c);
                Triangle(a, c, d);
            }

            public void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }
        }

        private void Draw(string name, Surface surface, Material material)
        {
            var node = Node(name, group).gameObject;
            var mesh = new Mesh { name = name };
            if (surface.positions.Count > 65535)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(surface.positions);
            mesh.SetColors(surface.colors);
            mesh.SetUVs(0, surface.uv);
            mesh.SetTriangles(surface.indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            recordMesh(mesh);
        }

        private static Color32 Blend(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);

        private static Color32 Grass(Vector2 p, bool raised)
        {
            float large = Mathf.PerlinNoise(p.x * .017f + 13, p.y * .017f + 18);
            float fine = Mathf.PerlinNoise(p.x * .11f + 17, p.y * .11f + 8);
            return raised
                ? Blend(RGB(115, 145, 42), RGB(163, 181, 66), large * .76f + fine * .24f)
                : Blend(RGB(91, 123, 43), RGB(149, 171, 53), large * .78f + fine * .22f);
        }

        private static void Grid(Surface surface, Rect bounds, float y, float step, Func<Vector2, Color32> color)
        {
            int rows = Mathf.Max(1, Mathf.CeilToInt(bounds.height / step));
            int cols = Mathf.Max(1, Mathf.CeilToInt(bounds.width / step));
            int start = surface.positions.Count;
            for (int r = 0; r <= rows; r++)
            for (int c = 0; c <= cols; c++)
            {
                Vector2 p = P(Mathf.Lerp(bounds.xMin, bounds.xMax, c / (float)cols),
                    Mathf.Lerp(bounds.yMin, bounds.yMax, r / (float)rows));
                surface.Vertex(Position(p, y), color(p));
            }
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int a = start + r * (cols + 1) + c;
                surface.Quad(a, a + cols + 1, a + cols + 2, a + 1);
            }
        }

        private void BuildTerrain()
        {
            Group("01 · Ground and routes");
            var ground = new Surface();
            Grid(ground, GroundBounds(map), .008f, 3f, p => Grass(p, false));
            Draw("Valley floor", ground, kit.ground);
        }

        private void BuildRiver()
        {
            Group("02 · River and crossings");
            var water = new Surface();
            var profile = new List<(float z, float west, float east)>(map.Water.Count * 5);
            for (float z = map.Bounds.yMin - 15; z <= map.Bounds.yMax + 15; z += 1.5f)
            {
                var span = BankSpan(z);
                profile.Add((z, span.x, span.y));
            }
            var lanes = new[] { 0f, .11f, .34f, .66f, .89f, 1f };
            for (int j = 0; j < profile.Count; j++)
            {
                var row = profile[j];
                foreach (float t in lanes)
                {
                    var p = P(Mathf.Lerp(row.west, row.east, t), row.z);
                    float depth = Mathf.Min(t, 1 - t) * 2;
                    Color32 c = Blend(RGB(93, 177, 154), RGB(31, 119, 142), depth);
                    c = Blend(c, RGB(53, 146, 155), .21f + .18f * Mathf.Sin(row.z * .13f + t * 9));
                    water.Vertex(Position(p, .065f), c, P(t, row.z));
                }
                if (j == 0) continue;
                int offset = (j - 1) * lanes.Length;
                for (int k = 0; k < lanes.Length - 1; k++)
                    water.Quad(offset + k, offset + k + lanes.Length, offset + k + lanes.Length + 1, offset + k + 1);
            }
            Draw("River ribbon", water, kit.water);
            for (int i = 0; i < map.Water.Count; i++)
            {
                Rect strip = map.Water[i];
                if (IsBridge(strip.center.y)) continue;
                foreach (float z in new[] { strip.yMin + 2.45f, strip.yMax - 2.45f })
                {
                    Vector2 span = BankSpan(z);
                    float drift = BankSpan(z + 1).x - BankSpan(z - 1).x;
                    float angle = Mathf.Atan2(drift, 2) * Mathf.Rad2Deg;
                    string section = Mathf.Abs(angle) > 9 ? "bank_bend" : "bank";
                    Model(section, P(span.x - .17f, z), -.003f, 90 + angle, new Vector3(.82f, 1, .82f));
                    Model(section, P(span.y + .17f, z), -.003f, -90 + angle, new Vector3(.82f, 1, .82f));
                }
                for (int j = 0; j < 3; j++)
                {
                    float x = j % 2 == 0 ? strip.xMin - Rand(.11f, .78f) : strip.xMax + Rand(.11f, .78f);
                    float z = strip.yMin + Rand(.6f, 9.4f);
                    if (map.PermanentSpace(P(x, z), .12f) && RoadDistance(P(x, z)) > 2.2f)
                        Model(j == 1 ? "talus" : "reeds", P(x, z), 0, Rand(0, 360), Rand(.76f, 1.11f));
                }
            }
            for (int i = 0; i < map.Bridges.Count; i++)
            {
                var r = map.Bridges[i];
                Model(i == 1 ? "bridge_flat" : "bridge_arch", r.center, .105f, 0,
                    new Vector3(r.width / 14, .63f, r.height / 10));
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Model("lantern_stone", P(r.center.x + edge * (r.width * .5f + .65f), r.yMin + .31f), 0, 0, .87f);
                    Model("curbs", P(r.center.x + edge * (r.width * .5f + 1.1f), r.yMax - .30f), 0, 0, .84f);
                }
            }
        }

        private Vector2 BankSpan(float z)
        {
            float origin = map.Water[0].center.y;
            float step = map.Water[0].height;
            float index = Mathf.Clamp((z - origin) / step, 0, map.Water.Count - 1);
            int previous = Mathf.FloorToInt(index);
            int next = Mathf.Min(previous + 1, map.Water.Count - 1);
            float blend = Mathf.SmoothStep(0, 1, index - previous);
            return P(Mathf.Lerp(map.Water[previous].xMin, map.Water[next].xMin, blend),
                Mathf.Lerp(map.Water[previous].xMax, map.Water[next].xMax, blend));
        }

        private bool IsBridge(float z)
        {
            foreach (var bridge in map.Bridges)
                if (z > bridge.yMin && z < bridge.yMax) return true;
            return false;
        }

        private void BuildBases()
        {
            Group("03 · Ten elven terraces");
            var plateau = new Surface();
            var escarpments = new Surface();
            var masonry = new Surface();
            foreach (var plot in map.Plots)
            {
                foreach (var part in plot.Platforms())
                    Grid(plateau, part, Arena.PlateauHeight, 1.65f, p => TerraceGrass(plot, p));
                AddTerraceRim(plot, escarpments);
                AddTerraceCourses(plot, masonry);
                DecorateTerraceCutout(plot);
                BuildApproach(plot);
                var normal = P(-plot.ExitDirection.y, plot.ExitDirection.x);
                foreach (float sign in new[] { -1f, 1f })
                {
                    Vector2 p = plot.Gate + normal * (sign * 4.23f) + plot.ExitDirection * .88f;
                    float angle = Mathf.Atan2(plot.ExitDirection.x, plot.ExitDirection.y) * Mathf.Rad2Deg;
                    TryScenery("banner_elf", p, 2.04f, angle, .76f);
                    TryScenery("flowers", p + plot.ExitDirection * .30f, 1.50f, 50 * sign, .80f);
                }
            }
            Draw("Grassy building platforms", plateau, kit.terrain);
            Draw("Continuous stone escarpments", escarpments, kit.terrain);
            Draw("Elven terrace masonry", masonry, kit.terrain);
        }

        private float RoadDistance(Vector2 position)
        {
            float result = float.PositiveInfinity;
            foreach (var (a, b) in map.Roads)
            {
                result = Mathf.Min(result, SegmentDistanceSquared(position, a, b));
            }
            return Mathf.Sqrt(result);
        }

        private void BuildVegetation()
        {
            Group("04 · Groves and undergrowth");
            foreach (Rect patch in map.Woods)
            {
                for (float x = patch.xMin + 2; x < patch.xMax - 1; x += 3.9f)
                for (float z = patch.yMin + 1.9f; z < patch.yMax - 1; z += 4.1f)
                {
                    Vector2 p = P(x + Rand(-.76f, .76f), z + Rand(-.71f, .71f));
                    Model(Pick(new[] { "oak_adult", "oak_young", "pine_adult", "pine_young", "oak_spread" }),
                        p, 0, Rand(0, 360), Rand(.8f, 1.13f));
                    Model(Pick(new[] { "bush", "bush_berry", "mushrooms", "fern", "stump" }),
                        p + P(Rand(-1.3f, 1.3f), Rand(-1.32f, 1.32f)), 0, Rand(0, 360), Rand(.65f, .99f));
                }
            }
            PlaceForestBelts();

            string[] ground = { "meadow_grass", "meadow_grass", "flowers", "fern", "meadow_grass", "mushrooms", "grass", "meadow_grass" };
            Rect bounds = map.Bounds;
            for (float x = bounds.xMin + 3; x < bounds.xMax - 3; x += 4.4f)
            for (float z = bounds.yMin + 3; z < bounds.yMax - 3; z += 4.4f)
            {
                if (Rand(0, 1) > .70f) continue;
                Vector2 p = P(x + Rand(-1.6f, 1.6f), z + Rand(-1.6f, 1.6f));
                if (map.SurfaceHeight(p) > .015f || !map.PermanentSpace(p, 1f) ||
                    map.ElfSafeZone.Contains(p) || Vector2.Distance(p, map.TrollSpawn) < 14 ||
                    RoadDistance(p) < 2.45f || NearRuin(p, 2.7f))
                    continue;
                TryScenery(Pick(ground), p, 0, Rand(0, 360), Rand(.56f, 1.04f));
            }
        }

        private void BuildRuinsAndRocks()
        {
            Group("05 · Rocks, ancient ruins and deposits");
            int formationId = 0;
            foreach (Rect formation in map.Rocks)
            {
                var c = formation.center;
                TryScenery(StoneVariants[formationId * 2 % StoneVariants.Length], c,
                    -.035f, Rand(0, 360), Rand(1.52f, 1.86f));
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * Mathf.PI / 3;
                    var p = c + P(Mathf.Cos(angle) * formation.width * .34f, Mathf.Sin(angle) * formation.height * .34f);
                    string asset = i % 2 == 0 ? StoneVariants[(formationId * 2 + 1) % StoneVariants.Length] :
                        Pick(new[] { "talus", "crystals", "ore", "bush_berry" });
                    TryScenery(asset, p, 0, Rand(0, 360), Rand(.74f, 1.11f));
                }
                formationId++;
            }
            int id = 0;
            foreach (Vector2 p in map.RuinSites)
            {
                float rotation = 18 + id * 102;
                Model("old_road", p, .006f, rotation, 1.35f);
                Model("ruin_arch", p + P(-.95f, .75f), 0, rotation, 1.26f);
                Model("ruin_pillar", p + P(2.4f, .12f), 0, rotation + 6, 1.16f);
                Model("ruin_wall", p + P(.93f, -2.52f), 0, rotation + 36);
                Model("rune_stone", p + P(-2.20f, -2.4f), 0, rotation - 11, 1.2f);
                Model("crystals", p + P(1.06f, 2.02f), 0, 17, .87f);
                Model("log", p + P(2.80f, 2.58f), 0, rotation + 16, .95f);
                Model("flowers", p + P(-.82f, -1.94f), 0, 0);
                id++;
            }
            PlaceNewRuins();
        }

        private void BuildLandmarks()
        {
            Group("06 · Settlement and start clearing");
            Vector2 troll = map.TrollSpawn;
            Vector2 start = map.ElfSafeZone.center;
            Model("troll_hut", map.CampHut.center, 0, 0, 1f);
            Model("shared_market", map.ShopCenter, 0, 0, 1f);
            Model("campfire", troll + P(-3.2f, .18f), 0, 0, 1.06f);
            Model("firewood", map.CampHut.center + P(-4.52f, -2.86f), 0, 19, .9f);
            Model("old_road", map.ShopCenter + P(0, -2.65f), -.025f, 90, new Vector3(.91f, .58f, 2.42f));
            for (int s = -1; s <= 1; s += 2)
            {
                Model("banner_troll", troll + P(s * 9.0f, -4.3f), 0, 11 * s);
                Model("brazier", troll + P(s * 8.96f, -2.25f), 0, 34 * s);
                var store = map.ShopCenter + P(s * 6.85f, .98f + .38f * s);
                Model("crate", store + P(s * .88f, .42f), 0, 21 * s);
                Model("barrel", store, 0, 35 * s, .92f);
                if (s < 0) Model("sack", store + P(.36f, -.55f), 0, 19, .82f);
                Model("torch", troll + P(s * 4.51f, 2.15f), 0, 25 * s, .88f);
                Model("lantern_wood", start + P(s * 10.19f, -4.9f), 0, 16 * s);
                Model("banner_elf", start + P(s * 7.54f, 6.65f), 0, -23 * s, 1.07f);
                Model("flowers", start + P(s * 8.8f, 7.82f), 0, 51 * s, 1.05f);
                Model("rune_stone", start + P(s * 9.67f, 6.77f), 0, 14 * s, .80f);
            }
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8;
                Vector2 offset = P(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 p = start + Vector2.Scale(offset, P(11.9f, 10.1f));
                if (map.PermanentSpace(p, 1) && RoadDistance(p) > 2.7f)
                    Model(i % 3 == 0 ? "bush_berry" : i % 3 == 1 ? "flowers" : "fern",
                        p, 0, i * 40, Rand(.76f, 1.06f));
                p = troll + Vector2.Scale(offset, P(11.65f, 7.48f));
                if (map.PermanentSpace(p, 1) && RoadDistance(p) > 2.7f && (p.x < 3 || p.y > 4))
                    Model(i % 3 == 0 ? "talus" : "grass", p, 0, i * 24, Rand(.88f, 1.24f));
            }
            if (models.ContainsKey("elf_start_stone"))
            {
                Model("elf_start_stone", start + P(0, 8.6f), 0, 12, 1.12f);
                for (int side = -1; side <= 1; side += 2)
                {
                    TryScenery("camp_fence", start + P(side * 10.1f, 4.8f), 0, 78 * side, 1);
                    TryScenery("camp_pot", start + P(side * 9.6f, -5.8f), 0, 24 * side, .86f);
                }
            }
        }

        private void BuildValleyRim()
        {
            Group("07 · Mountain silhouettes");
            Rect b = map.Bounds;
            for (int s = -1; s <= 1; s += 2)
            {
                for (float z = b.yMin - 2; z < b.yMax + 9; z += 12)
                    Rim(P(s * (b.xMax + Rand(7, 13)), z), s * 90);
                for (float x = b.xMin + 1; x < b.xMax; x += 12)
                    if (x < -5 || x > 32)
                        Rim(P(x, s * (b.yMax + Rand(7, 13))), s == 1 ? 180 : 0);
            }
        }

        private void Rim(Vector2 p, float yaw)
        {
            Model("mountain", p, -.04f, yaw + Rand(-13, 13),
                new Vector3(Rand(1.85f, 2.78f), Rand(2.1f, 4.1f), Rand(3.2f, 5.2f)));
            Vector2 inward = new Vector2(p.x / map.Bounds.width, p.y / map.Bounds.height).normalized;
            Model(Pick(new[] { "oak_adult", "pine_adult", "pine_adult", "pine_young" }),
                p - inward * Rand(3.5f, 5.2f), 0, Rand(0, 360), Rand(.72f, 1.28f));
        }
    }
}
