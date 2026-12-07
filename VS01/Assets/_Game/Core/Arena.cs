using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class Arena
    {
        public Rect Bounds { get; } = Rect.MinMaxRect(-28, -40, 28, 22);
        public Rect Base { get; } = Rect.MinMaxRect(-18, -16, 18, 16);
        public Vector2 TrollSpawn { get; } = new Vector2(1, -33);
        public Vector2 ElfSpawn { get; } = new Vector2(1, 0);
        public Vector2Int HallCell { get; } = new Vector2Int(-2, 1);
        public Vector2Int WallCell { get; } = new Vector2Int(-1, -9);
        public IReadOnlyList<Rect> Obstacles { get; } = System.Array.AsReadOnly(new[]
        {
            Rect.MinMaxRect(-20, -18, -2, -16), Rect.MinMaxRect(4, -18, 20, -16),
            Rect.MinMaxRect(-20, -16, -18, 18), Rect.MinMaxRect(18, -16, 20, 18),
            Rect.MinMaxRect(-18, 16, 18, 18),
            new Rect(-12, -30, 6, 4), new Rect(8, -29, 5, 6)
        });

        public bool TryMerchant(Merchant merchant, out Vector2 position)
        {
            if (merchant < Merchant.Smith || merchant > Merchant.Artifacts)
            {
                position = default;
                return false;
            }
            if (FullMap)
            {
                position = ShopCenter + new Vector2((1 - (int)merchant) * 3.8f, -2.75f);
                return true;
            }
            position = merchant switch
            {
                Merchant.Smith => new Vector2(-5, -35),
                Merchant.Shaman => new Vector2(1, -37),
                Merchant.Artifacts => new Vector2(7, -35),
                _ => default
            };
            return true;
        }

        public Vector2 ShopCenter => TrollSpawn + new Vector2(0, FullMap ? -6.75f : -4f);

        public Rect Footprint(Vector2Int cell, Vector2Int size, float meters) =>
            new Rect(cell.x * meters, cell.y * meters, size.x * meters, size.y * meters);

        public static float Distance(Vector2 point, Rect rect) =>
            Vector2.Distance(point, new Vector2(Mathf.Clamp(point.x, rect.xMin, rect.xMax),
                Mathf.Clamp(point.y, rect.yMin, rect.yMax)));

        public static bool Contains(Rect area, Rect rect) =>
            rect.xMin >= area.xMin && rect.xMax <= area.xMax &&
            rect.yMin >= area.yMin && rect.yMax <= area.yMax;

        public bool PermanentSpace(Vector2 point, float radius)
        {
            if (!Contains(Bounds, new Rect(point - Vector2.one * radius, Vector2.one * radius * 2)))
                return false;
            foreach (var obstacle in Obstacles)
                if (Distance(point, obstacle) < radius)
                    return false;
            return true;
        }

        public bool HasAttackApproach(Rect hall, float radius, float range)
        {
            // Search permanent geometry. In this arena every removable footprint can be
            // attacked from the approach side because contact is within melee range.
            var start = Vector2Int.RoundToInt(TrollSpawn);
            var open = new Queue<Vector2Int>();
            var seen = new HashSet<Vector2Int> { start };
            var directions = new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            open.Enqueue(start);
            while (open.Count != 0)
            {
                var cell = open.Dequeue();
                if (Distance(cell, hall) <= range)
                    return true;
                foreach (var direction in directions)
                {
                    var next = cell + direction;
                    Vector2 middle = (Vector2)cell + (Vector2)direction * .5f;
                    if (!seen.Contains(next) && PermanentSpace(next, radius) && PermanentSpace(middle, radius) &&
                        Distance(next, hall) >= radius && Distance(middle, hall) >= radius)
                    {
                        seen.Add(next);
                        open.Enqueue(next);
                    }
                }
            }
            return false;
        }
    }
}
