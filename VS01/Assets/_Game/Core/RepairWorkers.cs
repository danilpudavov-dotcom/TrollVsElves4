using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Vs01
{
    public sealed class WorkerState
    {
        internal WorkerState(int id, int ownerId, Vector2 position, int hp)
        {
            Id = id;
            OwnerId = ownerId;
            Position = position;
            Hp = hp;
        }

        public int Id { get; }
        public int OwnerId { get; }
        public Vector2 Position { get; internal set; }
        public double Hp { get; internal set; }
        public int ManualTarget { get; internal set; }
        public int Target { get; internal set; }
        public bool Repairing { get; internal set; }
        internal Queue<Vector2> Route { get; } = new Queue<Vector2>();
    }

    public sealed partial class MatchSimulation
    {
        private const float NavCell = .5f;
        private const int ReplanTicks = TicksPerSecond / 2;
        private static readonly Vector2Int[] NavDirections =
            { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        private readonly List<WorkerState> workers = new List<WorkerState>();

        public WorkerState FindWorker(int id) => workers.Find(worker => worker.Id == id);

        public DevelopmentStatus AssignWorker(Role issuer, int workerId, int buildingId)
        {
            var status = CheckElfCommand(issuer);
            if (status != DevelopmentStatus.Allowed) return status;
            var worker = FindWorker(workerId);
            var building = FindBuilding(buildingId);
            if (worker == null || worker.OwnerId != ActiveElf.Id || (buildingId != NoTarget &&
                (building == null || building.Ruin || building.OwnerId != worker.OwnerId)))
                return DevelopmentStatus.InvalidTarget;
            if (building != null)
            {
                if (!building.Complete(Elapsed)) return DevelopmentStatus.NotReady;
                if (building.Hp >= building.MaxHp) return DevelopmentStatus.NotDamaged;
                if (workers.Count(other => other != worker &&
                    (other.ManualTarget == buildingId || other.Target == buildingId)) >= balance.Worker.perTarget)
                    return DevelopmentStatus.Capacity;
            }
            worker.ManualTarget = buildingId;
            ReleaseTarget(worker);
            return DevelopmentStatus.Allowed;
        }

        private void CompleteWorkerOrder(ElfMember owner)
        {
            var workshop = buildings.Find(building => building.OwnerId == owner.Id && building.Kind == BuildingKind.Workshop);
            if (workshop == null || workers.Count(worker => worker.OwnerId == owner.Id) >= Capacity(owner)) return;
            Vector2 origin = workshop.Area.center;
            for (float ring = 0; ring <= Mathf.Max(workshop.Area.width, workshop.Area.height) / 2 + balance.Worker.repairRange; ring += NavCell)
            {
                for (float y = -ring; y <= ring; y += NavCell)
                for (float x = -ring; x <= ring; x += NavCell)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring) continue;
                    Vector2 point = origin + new Vector2(x, y);
                    if (!(Map.PlotById(owner.BaseId)?.Bounds ?? Map.Base).Contains(point) || !WorkerSpace(point, null) || !CanReachForRepair(point, workshop)) continue;
                    workers.Add(new WorkerState(++nextBuildingId, owner.Id, point, balance.Worker.hp));
                    owner.WorkerReadyAt = 0;
                    return;
                }
            }
        }

        private void AdvanceWorkers(int trollTarget)
        {
            if (workers.Count == 0) return;
            foreach (var worker in workers)
            {
                worker.Repairing = false;
                var manual = FindBuilding(worker.ManualTarget);
                if (manual == null || manual.Hp >= manual.MaxHp) worker.ManualTarget = NoTarget;
                var target = FindBuilding(worker.Target);
                if (!WorkerMayRepair(target, trollTarget)) ReleaseTarget(worker);
            }

            if (ticks % ReplanTicks == 0)
            {
                var candidates = buildings.Where(building => WorkerMayRepair(building, trollTarget))
                    .OrderBy(building => RepairPriority(building.Kind)).ThenBy(building => building.Id).ToArray();

                // Reallocate in priority order, preserving a route when its target remains valid.
                var assigned = new Dictionary<int, int>();
                foreach (var worker in workers)
                    if (worker.ManualTarget != NoTarget &&
                        !PlanAssignment(worker, FindBuilding(worker.ManualTarget), trollTarget, assigned))
                        ReleaseTarget(worker);
                foreach (var worker in workers)
                    if (worker.ManualTarget == NoTarget &&
                        !candidates.Any(candidate => PlanAssignment(worker, candidate, trollTarget, assigned)))
                        ReleaseTarget(worker);
            }

            foreach (var worker in workers)
            {
                var target = FindBuilding(worker.Target);
                if (!WorkerMayRepair(target, trollTarget)) continue;
                if (CanReachForRepair(worker.Position, target))
                {
                    RestoreHp(target, balance.Worker.repairRate, FindElf(worker.OwnerId));
                    worker.Repairing = true;
                    continue;
                }
                MoveWorker(worker);
            }
        }

        private static int RepairPriority(BuildingKind kind) => kind switch
        {
            BuildingKind.Hall => 0,
            BuildingKind.Wall => 1,
            BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic => 2,
            _ => 3
        };

        private bool WorkerMayRepair(BuildingState building, int trollTarget) =>
            RepairAllowed(building, trollTarget) && building.Hp < building.MaxHp;

        private static void ReleaseTarget(WorkerState worker)
        {
            worker.Target = NoTarget;
            worker.Route.Clear();
        }

        private bool PlanAssignment(WorkerState worker, BuildingState target, int trollTarget,
            Dictionary<int, int> assigned)
        {
            if (!WorkerMayRepair(target, trollTarget) || target.OwnerId != worker.OwnerId) return false;
            assigned.TryGetValue(target.Id, out int count);
            if (count >= balance.Worker.perTarget) return false;

            bool hasRoute = worker.Target == target.Id &&
                (worker.Route.Count != 0 || CanReachForRepair(worker.Position, target));
            if (!hasRoute && !PlanRoute(worker, target))
            {
                ReleaseTarget(worker);
                return false;
            }

            worker.Target = target.Id;
            assigned[target.Id] = count + 1;
            return true;
        }

        private void MoveWorker(WorkerState worker)
        {
            if (worker.Route.Count == 0) return;
            Vector2 goal = worker.Route.Peek();
            Vector2 point = Vector2.MoveTowards(worker.Position, goal, balance.Worker.speed * (float)Step);
            if (!WorkerSpace(point, worker))
            {
                worker.Route.Clear();
                return;
            }
            worker.Position = point;
            if (point == goal) worker.Route.Dequeue();
        }

        private bool WorkerSpace(Vector2 point, WorkerState worker)
        {
            float radius = balance.Worker.radius;
            var owner = worker == null ? null : FindElf(worker.OwnerId);
            return (owner == null || (Map.PlotById(owner.BaseId)?.Bounds ?? Map.Base).Contains(point)) &&
                Map.PermanentSpace(point, radius) &&
                !buildings.Exists(building => Arena.Distance(point, building.Area) < radius) &&
                !elves.Exists(elf => elf.Hero.Alive && Vector2.Distance(point, elf.Hero.Position) < radius + balance.Hero(Role.Elf).radius) &&
                (!Troll.Alive || Vector2.Distance(point, Troll.Position) >= radius + balance.Hero(Role.Troll).radius) &&
                !workers.Exists(other => other != worker && Vector2.Distance(point, other.Position) < 2 * radius);
        }

        private bool CanReachForRepair(Vector2 position, BuildingState target)
        {
            if (Arena.Distance(position, target.Area) > balance.Worker.repairRange) return false;
            Vector2 edge = new Vector2(Mathf.Clamp(position.x, target.Area.xMin, target.Area.xMax),
                Mathf.Clamp(position.y, target.Area.yMin, target.Area.yMax));
            int samples = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(edge, position) / .16f));
            for (int i = 1; i < samples; i++)
            {
                var point = Vector2.Lerp(position, edge, (float)i / samples);
                foreach (var obstacle in Map.Obstacles)
                    if (obstacle.Contains(point)) return false;
                if (buildings.Exists(building => building != target && building.Area.Contains(point))) return false;
            }
            return true;
        }

        private bool WorkerSegment(Vector2 from, Vector2 to, WorkerState worker)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / .16f));
            for (int i = 1; i <= steps; i++)
                if (!WorkerSpace(Vector2.Lerp(from, to, (float)i / steps), worker)) return false;
            return true;
        }

        private bool PlanRoute(WorkerState worker, BuildingState target)
        {
            worker.Route.Clear();
            if (CanReachForRepair(worker.Position, target)) return true;

            var origin = Vector2Int.RoundToInt(worker.Position / NavCell);
            var frontier = new Queue<Vector2Int>();
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            // Seed nearby grid points connected to the worker's continuous position.
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                var seed = origin + new Vector2Int(x, y);
                if (!WorkerSegment(worker.Position, (Vector2)seed * NavCell, worker)) continue;
                parent.Add(seed, seed);
                frontier.Enqueue(seed);
            }

            while (frontier.Count > 0)
            {
                var cell = frontier.Dequeue();
                Vector2 center = (Vector2)cell * NavCell;
                if (CanReachForRepair(center, target))
                {
                    var path = new Stack<Vector2>();
                    while (true)
                    {
                        path.Push((Vector2)cell * NavCell);
                        if (parent[cell] == cell) break;
                        cell = parent[cell];
                    }
                    while (path.Count > 0) worker.Route.Enqueue(path.Pop());
                    return true;
                }

                foreach (var direction in NavDirections)
                {
                    var next = cell + direction;
                    if (parent.ContainsKey(next) || !WorkerSegment(center, (Vector2)next * NavCell, worker)) continue;
                    parent.Add(next, cell);
                    frontier.Enqueue(next);
                }
            }
            return false;
        }
    }
}
