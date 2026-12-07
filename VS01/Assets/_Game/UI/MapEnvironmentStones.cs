using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private void BuildStoneDressing()
        {
            if (!models.ContainsKey("stone_waterline_shingle")) return;
            Group("10 · Stone details");
            var scatter = new System.Random(8125);
            float start = map.Bounds.yMin + 5.3f;
            for (float z = start; z < map.Bounds.yMax - 3; z += 5.6f)
            {
                if (IsBridge(z)) continue;
                Vector2 banks = BankSpan(z);
                Vector2 next = BankSpan(z + 1);
                int side = Sample(scatter) < .5f ? -1 : 1;
                float bank = side < 0 ? banks.x : banks.y;
                float tangent = (side < 0 ? next.x : next.y) - bank;
                var point = P(bank + side * (.74f + Sample(scatter) * .63f), z);
                string asset = Sample(scatter) < .58f ? "stone_waterline_shingle" : "rock_low_scree";
                AddLooseStone(asset, point, 90 - Mathf.Atan(tangent) * Mathf.Rad2Deg + (Sample(scatter) - .5f) * 29,
                    .56f + Sample(scatter) * .26f);
            }

            foreach (Rect formation in map.Rocks)
            {
                for (int i = 0; i < 9; i++)
                {
                    float angle = (i + Sample(scatter)) * Mathf.PI * 2 / 9;
                    var direction = P(Mathf.Cos(angle), Mathf.Sin(angle));
                    var point = formation.center + Vector2.Scale(direction, formation.size * (.44f + Sample(scatter) * .16f));
                    AddLooseStone(i % 3 == 0 ? "stone_path_chips" : "stone_woodland_fragments",
                        point, Sample(scatter) * 360, .73f + Sample(scatter) * .34f);
                }
            }
            foreach (Vector2 clearing in ruinClearings)
            {
                float angle = Sample(scatter) * Mathf.PI * 2;
                var direction = P(Mathf.Cos(angle), Mathf.Sin(angle));
                AddLooseStone("stone_woodland_fragments", clearing + direction * 3.75f, angle * Mathf.Rad2Deg, .86f);
            }
        }

        private void AddLooseStone(string asset, Vector2 point, float yaw, float size)
        {
            if (map.SurfaceHeight(point) > .02f || !map.PermanentSpace(point, .34f) ||
                RoadDistance(point) < 2.50f || Vector2.Distance(point, map.TrollSpawn) < 9 ||
                map.ElfSafeZone.Contains(point))
                return;
            foreach (Rect bridge in map.Bridges)
                if (Arena.Distance(point, bridge) < 2) return;
            TryScenery(asset, point, -.025f, yaw, size);
        }
    }
}
