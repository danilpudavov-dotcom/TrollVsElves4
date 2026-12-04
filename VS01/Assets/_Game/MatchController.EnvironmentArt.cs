using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MatchController
    {
        internal Arena EnvironmentMap => match?.Map;

        internal bool TryGetEnvironmentGrid(out Rect area, out float cellSize)
        {
            area = match == null ? default : match.Map.Bounds;
            cellSize = balance.CellSize;
            return match != null && match.Map.FullMap;
        }

        internal void CollectVisibleFoundations(List<Rect> foundations)
        {
            foundations.Clear();
            foreach (var building in match.Buildings)
                if (building.BaseId > 0 && match.IsBuildingVisible(match.ActiveRole, building))
                    foundations.Add(building.Area);
        }
    }
}
