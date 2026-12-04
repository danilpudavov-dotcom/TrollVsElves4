using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    // Remembers only positive sightings and locations that were actually inspected.
    internal sealed class TrollRecon
    {
        private struct Sighting
        {
            public int Towers;
            public bool Wall;
            public bool Destroyed;
            public Rect? Hall;
        }

        private readonly Dictionary<int, Sighting> known = new Dictionary<int, Sighting>();
        private readonly Dictionary<int, double> inspectedUntil = new Dictionary<int, double>();
        private readonly List<int> visited = new List<int>();
        private const double EmptyRecheckSeconds = 150;

        public bool IsKnownActive(int baseId) => known.TryGetValue(baseId, out var seen) && !seen.Destroyed;

        public void Observe(IReadOnlyList<BuildingState> visible, Vector2 position, float sightRange)
        {
            visited.Clear();
            foreach (var building in visible)
            {
                if (building.BaseId <= 0 || visited.Contains(building.BaseId)) continue;
                visited.Add(building.BaseId);
                int towers = 0;
                bool wall = false, ruin = false;
                Rect? hall = null;
                foreach (var other in visible)
                {
                    if (other.BaseId != building.BaseId) continue;
                    ruin |= other.Ruin;
                    if (other.Ruin) continue;
                    wall |= other.Kind == BuildingKind.Wall;
                    if (other.Kind == BuildingKind.Hall) hall = other.Area;
                    if (other.Kind is BuildingKind.Archer or BuildingKind.Ice or BuildingKind.Magic) towers++;
                }
                known[building.BaseId] = new Sighting { Towers = towers, Wall = wall, Destroyed = ruin, Hall = hall ?? (known.TryGetValue(building.BaseId, out var old) ? old.Hall : null) };
            }
            // A previously seen hall that is absent from a point where it would be visible
            // can be retired even when the base left no ruins.
            visited.Clear();
            foreach (var pair in known)
            {
                if (pair.Value.Destroyed || !pair.Value.Hall.HasValue ||
                    Arena.Distance(position, pair.Value.Hall.Value) > sightRange) continue;
                bool hallPresent = false;
                foreach (var building in visible)
                    if (building.BaseId == pair.Key && building.Kind == BuildingKind.Hall && !building.Ruin)
                    {
                        hallPresent = true;
                        break;
                    }
                if (!hallPresent) visited.Add(pair.Key);
            }
            foreach (int id in visited) known[id] = new Sighting { Destroyed = true };
        }

        public void Inspect(int baseId, double now)
        {
            if (IsKnownActive(baseId))
                known[baseId] = new Sighting { Destroyed = true };
            else if (!known.ContainsKey(baseId))
                inspectedUntil[baseId] = now + EmptyRecheckSeconds;
        }

        public void InspectVisibleFoundations(IReadOnlyList<BasePlot> plots, Arena map, Vector2Int hallSize, float cellSize,
            Vector2 position, float sight, double now)
        {
            foreach (var plot in plots)
            {
                if (known.ContainsKey(plot.Id)) continue;
                var hallArea = map.Footprint(plot.HallCell, hallSize, cellSize);
                if (Arena.Distance(position, hallArea) < sight - .5f) Inspect(plot.Id, now);
            }
        }

        public BasePlot Pick(IReadOnlyList<BasePlot> plots, Vector2 position, int current, double now,
            float healthFraction, IReadOnlyDictionary<int, double> avoided, System.Random random, float mistakes)
        {
            bool thereAreKnownTargets = false;
            foreach (var plot in plots)
                thereAreKnownTargets |= IsKnownActive(plot.Id);

            bool Eligible(BasePlot plot)
            {
                if (avoided.TryGetValue(plot.Id, out var retry) && retry > now) return false;
                if (known.TryGetValue(plot.Id, out var seen)) return !seen.Destroyed;
                return !thereAreKnownTargets && (!inspectedUntil.TryGetValue(plot.Id, out var inspect) || inspect <= now);
            }

            // Hold the destination while travelling around obstacles. Newly spotted bases can preempt exploration.
            foreach (var plot in plots)
                if (plot.Id == current && Eligible(plot)) return plot;

            BasePlot selected = null;
            float best = float.PositiveInfinity;
            foreach (var plot in plots)
            {
                if (!Eligible(plot)) continue;
                float score = Vector2.Distance(position, plot.Gate);
                if (known.TryGetValue(plot.Id, out var seen))
                    score += seen.Towers * (healthFraction < .6f ? 12 : 5) + (seen.Wall ? 6 : 0);
                if (random.NextDouble() < mistakes) score += 12;
                if (score >= best) continue;
                best = score;
                selected = plot;
            }
            return selected;
        }
    }
}
