using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    internal sealed class BotNavigation
    {
        private const int Cell = 2;
        private static readonly Vector2Int[] Directions =
        {
            Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down,
            new Vector2Int(1,1), new Vector2Int(-1,1), new Vector2Int(-1,-1), new Vector2Int(1,-1)
        };
        private readonly Arena map;
        private readonly int width, height;
        private readonly bool[] elfSpace, trollSpace, roadCells;
        private readonly int[] visited, closed, parent, blocked;
        private readonly float[] cost;
        private readonly List<(int node, float score)> heap = new List<(int, float)>();
        private int search;

        public BotNavigation(Arena map, float elfRadius, float trollRadius)
        {
            this.map = map;
            width = (int)map.Bounds.width / Cell + 1;
            height = (int)map.Bounds.height / Cell + 1;
            int size = width * height;
            elfSpace = new bool[size];
            trollSpace = new bool[size];
            roadCells = new bool[size];
            foreach (var road in map.Roads)
            {
                var from = Grid(road.from);
                var to = Grid(road.to);
                roadCells[from.x + from.y * width] = roadCells[to.x + to.y * width] = true;
            }
            visited = new int[size];
            closed = new int[size];
            parent = new int[size];
            blocked = new int[size];
            cost = new float[size];
            for (int i = 0; i < size; i++)
            {
                var point = Point(i);
                elfSpace[i] = map.PermanentSpace(point, elfRadius);
                trollSpace[i] = map.PermanentSpace(point, trollRadius) &&
                    Arena.Distance(point, map.ElfSafeZone) >= trollRadius;
            }
        }

        public bool Plan(Vector2 origin, bool troll, List<BuildingState> buildings, Rect goal, float range,
            float radius, List<Vector2> path)
        {
            path.Clear();
            heap.Clear();
            search++;
            var passable = troll ? trollSpace : elfSpace;
            foreach (var building in buildings)
            {
                var rect = building.Area;
                var min = Grid(rect.min - Vector2.one * radius);
                var max = Grid(rect.max + Vector2.one * radius);
                for (int y = min.y; y <= max.y; y++)
                for (int x = min.x; x <= max.x; x++)
                {
                    int node = x + y * width;
                    if (Arena.Distance(Point(node), rect) < radius) blocked[node] = search;
                }
            }

            var start = Grid(origin);
            for (int y = Mathf.Max(0, start.y - 1); y <= Mathf.Min(height - 1, start.y + 1); y++)
            for (int x = Mathf.Max(0, start.x - 1); x <= Mathf.Min(width - 1, start.x + 1); x++)
            {
                int node = x + y * width;
                if (!Open(node, passable) || !EntryClear(origin, Point(node), troll, radius, buildings)) continue;
                Record(node, -1, Vector2.Distance(origin, Point(node)), goal);
            }

            int expanded = 0;
            while (heap.Count > 0 && expanded < 6000)
            {
                int node = Pop();
                if (closed[node] == search) continue;
                closed[node] = search;
                expanded++;
                var point = Point(node);
                if (Arena.Distance(point, goal) <= range)
                {
                    while (node >= 0)
                    {
                        path.Add(Point(node));
                        node = parent[node];
                    }
                    path.Reverse();
                    return true;
                }

                int x = node % width, y = node / width;
                foreach (var delta in Directions)
                {
                    int nx = x + delta.x, ny = y + delta.y;
                    if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;
                    int next = nx + ny * width;
                    if (!Open(next, passable) || closed[next] == search) continue;
                    bool diagonal = delta.x != 0 && delta.y != 0;
                    if (diagonal && (!Open(nx + y * width, passable) || !Open(x + ny * width, passable))) continue;
                    float nextCost = cost[node] + (diagonal ? 2.828427f : Cell) *
                        (roadCells[next] && roadCells[node] ? .88f : 1);
                    if (visited[next] != search || nextCost < cost[next]) Record(next, node, nextCost, goal);
                }
            }
            return false;
        }

        private bool EntryClear(Vector2 from, Vector2 to, bool troll, float radius, List<BuildingState> buildings)
        {
            for (int i = 1; i <= 4; i++)
            {
                var point = Vector2.Lerp(from, to, i / 4f);
                if (!map.PermanentSpace(point, radius) ||
                    (troll && Arena.Distance(point, map.ElfSafeZone) < radius)) return false;
                foreach (var building in buildings)
                    if (Arena.Distance(point, building.Area) < radius) return false;
            }
            return true;
        }

        private bool Open(int node, bool[] space) => space[node] && blocked[node] != search;
        private Vector2 Point(int node) => map.Bounds.min + new Vector2(node % width * Cell, node / width * Cell);
        private Vector2Int Grid(Vector2 point) => new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt((point.x - map.Bounds.xMin) / Cell), 0, width - 1),
            Mathf.Clamp(Mathf.RoundToInt((point.y - map.Bounds.yMin) / Cell), 0, height - 1));

        private void Record(int node, int previous, float distance, Rect goal)
        {
            visited[node] = search;
            parent[node] = previous;
            cost[node] = distance;
            var entry = (node, score: distance + Arena.Distance(Point(node), goal) * .88f);
            int index = heap.Count;
            heap.Add(entry);
            while (index > 0)
            {
                int prior = (index - 1) / 2;
                if (heap[prior].score <= entry.score) break;
                heap[index] = heap[prior];
                index = prior;
            }
            heap[index] = entry;
        }

        private int Pop()
        {
            int result = heap[0].node;
            int count = heap.Count - 1;
            var last = heap[count];
            heap.RemoveAt(count);
            if (count == 0) return result;
            int index = 0;
            while (index * 2 + 1 < count)
            {
                int next = index * 2 + 1;
                if (next + 1 < count && heap[next + 1].score < heap[next].score) next++;
                if (heap[next].score >= last.score) break;
                heap[index] = heap[next];
                index = next;
            }
            heap[index] = last;
            return result;
        }
    }

    internal sealed class BotSight
    {
        public readonly List<BuildingState> Buildings = new List<BuildingState>();
        public readonly List<(int id, Vector2 position, double hp)> Enemies = new List<(int, Vector2, double)>();

        public void Observe(MatchSimulation match, Role role)
        {
            Buildings.Clear();
            Enemies.Clear();
            foreach (var building in match.Buildings)
                if (match.IsBuildingVisible(role, building)) Buildings.Add(building);
            if (role == Role.Elf)
            {
                if (match.IsHeroVisible(role, match.Troll))
                    Enemies.Add((match.Troll.Id, match.Troll.Position, match.Troll.Hp));
                return;
            }
            foreach (var elf in match.Elves)
                if (match.IsHeroVisible(role, elf.Hero) && !match.Map.ElfSafeZone.Contains(elf.Hero.Position))
                    Enemies.Add((elf.Id, elf.Hero.Position, elf.Hero.Hp));
            foreach (var worker in match.Workers)
                if (match.IsWorkerVisible(role, worker)) Enemies.Add((worker.Id, worker.Position, worker.Hp));
        }
    }
}
