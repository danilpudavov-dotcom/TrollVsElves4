using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    [Serializable]
    public struct WorldBalance
    {
        public float claimRange, elfSight, buildingSight, trollSight, goldTransferSeconds;
    }

    public enum EntranceSide { South, North, West, East }

    public sealed class BasePlot
    {
        public int Id { get; }
        public int Group { get; }
        public Rect Bounds { get; }
        public Rect Cutout { get; }
        public EntranceSide Side { get; }
        public Vector2 Gate { get; }
        public Vector2Int WallCell { get; }
        public Vector2Int HallCell { get; }
        public Vector2 ExitDirection { get; }
        public Vector2 Respawn { get; }
        public bool WallRotated => Side == EntranceSide.West || Side == EntranceSide.East;
        public float Area => Bounds.width * Bounds.height - Cutout.width * Cutout.height;

        internal BasePlot(int id, int group, Rect bounds, EntranceSide side, Rect cutout = default)
        {
            Id = id;
            Group = group;
            Bounds = bounds;
            Cutout = cutout;
            Side = side;
            var center = bounds.center;
            ExitDirection = side switch
            {
                EntranceSide.South => Vector2.down,
                EntranceSide.North => Vector2.up,
                EntranceSide.West => Vector2.left,
                _ => Vector2.right
            };
            Gate = side switch
            {
                EntranceSide.South => new Vector2(2 * Mathf.Floor(center.x / 2) + 1, bounds.yMin),
                EntranceSide.North => new Vector2(2 * Mathf.Floor(center.x / 2) + 1, bounds.yMax),
                EntranceSide.West => new Vector2(bounds.xMin, 2 * Mathf.Floor(center.y / 2) + 1),
                _ => new Vector2(bounds.xMax, 2 * Mathf.Floor(center.y / 2) + 1)
            };
            var wallCenter = Gate + ExitDirection;
            WallCell = Vector2Int.RoundToInt((wallCenter - (WallRotated ? new Vector2(1, 3) : new Vector2(3, 1))) / 2);
            HallCell = Vector2Int.RoundToInt((center - new Vector2(4, 4)) / 2);
            Respawn = center + ExitDirection * 5.5f;
        }

        public bool Contains(Rect area) => Arena.Contains(Bounds, area) && !Cutout.Overlaps(area);

        public Rect Ramp
        {
            get
            {
                var a = Gate + ExitDirection * 8;
                if (WallRotated) return Rect.MinMaxRect(Mathf.Min(a.x, Gate.x), Gate.y - 3,
                    Mathf.Max(a.x, Gate.x), Gate.y + 3);
                return Rect.MinMaxRect(Gate.x - 3, Mathf.Min(a.y, Gate.y),
                    Gate.x + 3, Mathf.Max(a.y, Gate.y));
            }
        }

        internal void AddCliffs(List<Rect> output)
        {
            void Horizontal(float y, bool gap)
            {
                float start = Bounds.xMin - 2, end = Bounds.xMax + 2;
                if (!gap) output.Add(new Rect(start, y, end - start, 2));
                else
                {
                    output.Add(new Rect(start, y, Gate.x - 3 - start, 2));
                    output.Add(new Rect(Gate.x + 3, y, end - Gate.x - 3, 2));
                }
            }

            void Vertical(float x, bool gap)
            {
                float start = Bounds.yMin, end = Bounds.yMax;
                if (!gap) output.Add(new Rect(x, start, 2, end - start));
                else
                {
                    output.Add(new Rect(x, start, 2, Gate.y - 3 - start));
                    output.Add(new Rect(x, Gate.y + 3, 2, end - Gate.y - 3));
                }
            }

            Horizontal(Bounds.yMin - 2, Side == EntranceSide.South);
            Horizontal(Bounds.yMax, Side == EntranceSide.North);
            Vertical(Bounds.xMin - 2, Side == EntranceSide.West);
            Vertical(Bounds.xMax, Side == EntranceSide.East);
            if (Cutout.width > 0) output.Add(Cutout);
        }

        public IEnumerable<Rect> Platforms()
        {
            if (Cutout.width == 0)
            {
                yield return Bounds;
                yield break;
            }
            float mainBottom = Cutout.yMin == Bounds.yMin ? Cutout.yMax : Bounds.yMin;
            float mainTop = Cutout.yMin == Bounds.yMin ? Bounds.yMax : Cutout.yMin;
            yield return Rect.MinMaxRect(Bounds.xMin, mainBottom, Bounds.xMax, mainTop);
            float stripLeft = Cutout.xMin == Bounds.xMin ? Cutout.xMax : Bounds.xMin;
            float stripRight = Cutout.xMin == Bounds.xMin ? Bounds.xMax : Cutout.xMin;
            yield return Rect.MinMaxRect(stripLeft, Cutout.yMin, stripRight, Cutout.yMax);
        }
    }

    public sealed partial class Arena
    {
        public bool FullMap { get; }
        public IReadOnlyList<BasePlot> Plots { get; }
        public IReadOnlyList<Rect> Cliffs { get; }
        public IReadOnlyList<Rect> Water { get; }
        public IReadOnlyList<Rect> Bridges { get; }
        public IReadOnlyList<Rect> Woods { get; }
        public IReadOnlyList<Rect> Rocks { get; }
        public IReadOnlyList<Vector2> RuinSites { get; }
        public Rect ElfSafeZone { get; }
        public Rect CampHut { get; }
        public Rect CentralBridgePassage
        {
            get
            {
                if (!FullMap) return default;
                Rect bridge = Bridges[1];
                return Rect.MinMaxRect(bridge.xMin - 13, bridge.yMin + .6f, bridge.xMax + 8, bridge.yMax - .6f);
            }
        }
        public const float PlateauHeight = 3;

        public Arena(bool fullMap = false)
        {
            FullMap = fullMap;
            Plots = Array.AsReadOnly(Array.Empty<BasePlot>());
            Cliffs = Water = Bridges = Woods = Rocks = Array.AsReadOnly(Array.Empty<Rect>());
            RuinSites = Array.AsReadOnly(Array.Empty<Vector2>());
            if (!fullMap) return;

            Bounds = Rect.MinMaxRect(-150, -120, 150, 120);
            TrollSpawn = new Vector2(-10, 12);
            CampHut = new Rect(-21, 14, 8, 8);
            ElfSpawn = new Vector2(-49, -42);
            ElfSafeZone = new Rect(-59, -51, 24, 21);
            Plots = Array.AsReadOnly(new[]
            {
                Plot(1, 1, -124, 76, 36, 32, EntranceSide.East, 0),
                Plot(2, 1, -74, 92, 40, 30, EntranceSide.South, 1),
                Plot(3, 1, -114, 28, 36, 34, EntranceSide.North, 2),
                Plot(4, 2, -112, -30, 36, 32, EntranceSide.East, 3),
                Plot(5, 2, -76, -87, 38, 30, EntranceSide.North, 0),
                Plot(6, 3, 49, 88, 38, 32, EntranceSide.South, 2),
                Plot(7, 3, 104, 87, 36, 34, EntranceSide.West, 1),
                Plot(8, 3, 119, 43, 38, 32, EntranceSide.South, 3),
                Plot(9, 4, 63, -36, 36, 32, EntranceSide.West, 0),
                Plot(10, 4, 110, -88, 36, 32, EntranceSide.North, 2)
            });

            var cliffs = new List<Rect>();
            foreach (var plot in Plots) plot.AddCliffs(cliffs);
            Cliffs = cliffs.AsReadOnly();

            int[] eastBank = { 19, 20, 21, 22, 23, 24, 22, 20, 18, 17, 15, 14,
                13, 14, 16, 18, 20, 22, 23, 22, 21, 20, 18, 17 };
            var water = new List<Rect>();
            var bridges = new List<Rect>();
            var blockers = new List<Rect>(cliffs);
            for (int i = 0; i < eastBank.Length; i++)
            {
                float y = -120 + 10 * i;
                var strip = new Rect(eastBank[i] - 8, y, 8, 10);
                water.Add(strip);
                if (i == 5 || i == 11 || i == 17)
                    bridges.Add(new Rect(strip.xMin - 3, y, strip.width + 6, 10));
                else blockers.Add(strip);
            }
            Water = water.AsReadOnly();
            Bridges = bridges.AsReadOnly();
            Woods = Array.AsReadOnly(new[] { new Rect(-93, 1, 21, 9), new Rect(-68, 51, 18, 12),
                new Rect(-37, 75, 12, 20), new Rect(35, 29, 22, 10), new Rect(79, -8, 24, 12),
                new Rect(126, -54, 16, 11), new Rect(-139, -88, 16, 18) });
            Rocks = Array.AsReadOnly(new[] { new Rect(-108, -66, 12, 9), new Rect(-22, 29, 9, 13),
                new Rect(34, -88, 15, 14), new Rect(75, 45, 10, 9), new Rect(129, 83, 13, 11) });
            RuinSites = Array.AsReadOnly(new[] { new Vector2(-54, 16), new Vector2(79, 24), new Vector2(85, -82) });
            blockers.AddRange(Woods);
            blockers.AddRange(Rocks);
            blockers.Add(CampHut);
            Obstacles = blockers.AsReadOnly();
        }

        private static BasePlot Plot(int id, int group, int x, int z, int width, int depth, EntranceSide side, int shape)
        {
            // Align all foundations to the common two-metre lattice.
            float left = 2 * Mathf.Floor((x - width / 2f) / 2), bottom = 2 * Mathf.Floor((z - depth / 2f) / 2);
            var bounds = new Rect(left, bottom, width, depth);
            int notchWidth = shape == 0 ? 0 : shape == 3 ? 8 : 6;
            // Shift centres of odd cell widths onto the lattice for doors and halls.
            var cut = notchWidth == 0 ? default : new Rect(shape == 2 ? bounds.xMax - notchWidth : left,
                shape == 3 ? bottom : bounds.yMax - 6, notchWidth, 6);
            return new BasePlot(id, group, bounds, side, cut);
        }

        private IReadOnlyList<(Vector2 from, Vector2 to)> roads;
        public IReadOnlyList<(Vector2 from, Vector2 to)> Roads => roads ??= BuildRoads();

        private IReadOnlyList<(Vector2 from, Vector2 to)> BuildRoads()
        {
            // The main junction serves the valley independently of the camp entrance.
            var start = new Vector2Int(-3, 0);
            var parents = new Dictionary<Vector2Int, Vector2Int> { [start] = start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            var directions = new[]
            {
                Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down,
                new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(-1, -1), new Vector2Int(1, -1)
            };
            var destinations = new List<Vector2Int> { Vector2Int.RoundToInt(TrollSpawn / 2) };
            foreach (var plot in Plots)
                destinations.Add(Vector2Int.RoundToInt((plot.Gate + plot.ExitDirection * 8) / 2));
            foreach (var bridge in Bridges)
            {
                destinations.Add(Vector2Int.RoundToInt(new Vector2(bridge.xMin - 5, bridge.center.y) / 2));
                destinations.Add(Vector2Int.RoundToInt(new Vector2(bridge.xMax + 5, bridge.center.y) / 2));
            }
            var goals = new HashSet<Vector2Int>(destinations);
            while (queue.Count > 0 && goals.Count > 0)
            {
                var cell = queue.Dequeue();
                goals.Remove(cell);
                foreach (var direction in directions)
                {
                    var next = cell + direction;
                    if (parents.ContainsKey(next) || !PermanentSpace((Vector2)next * 2, 1.4f) ||
                        !PermanentSpace((Vector2)(cell + next), 1.4f)) continue;
                    parents.Add(next, cell);
                    queue.Enqueue(next);
                }
            }

            var segments = new List<(Vector2 from, Vector2 to)>();
            var edges = new HashSet<Vector2Int>();
            foreach (var gate in destinations)
                for (var point = gate; parents.TryGetValue(point, out var previous) && previous != point; point = previous)
                {
                    if (!edges.Add(point)) break;
                    segments.Add(((Vector2)point * 2, (Vector2)previous * 2));
                }
            return segments.AsReadOnly();
        }
        public BasePlot PlotById(int id) => id > 0 && id <= Plots.Count ? Plots[id - 1] : null;

        public float SurfaceHeight(Vector2 point)
        {
            foreach (var plot in Plots)
            {
                if (plot.Bounds.Contains(point) && !plot.Cutout.Contains(point)) return PlateauHeight;
                if (plot.Ramp.Contains(point))
                    return PlateauHeight * (1 - Mathf.Clamp01(Vector2.Dot(point - plot.Gate, plot.ExitDirection) / 8));
            }
            foreach (var bridge in Bridges)
                if (bridge.Contains(point)) return .3f;
            return 0;
        }
    }
}
