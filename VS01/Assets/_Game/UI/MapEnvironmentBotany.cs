using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private static readonly string[] MeadowPlants =
        {
            "flora_meadow_tuft", "flora_ivory_blossoms", "flora_golden_blossoms", "flora_rosette"
        };
        private static readonly string[] EdgePlants =
        {
            "flora_woodland_fern", "flora_rosette", "flora_broad_sedge", "flora_ivory_blossoms"
        };

        private void BuildBotanicalLayer()
        {
            if (!models.ContainsKey(MeadowPlants[0])) return;

            var scatter = new System.Random(68753);
            var occupied = new HashSet<Vector2Int>();
            var shop = map.ShopCenter;
            var shopApproach = new Rect(shop - P(6.6f, 5.2f), P(13.2f, 7.65f));
            Group("09 · Ground plants and wildflowers");
            foreach (var (a, b) in map.Roads)
            {
                if (Sample(scatter) > .35f) continue;
                var dir = (b - a).normalized;
                var side = P(-dir.y, dir.x) * (Sample(scatter) < .5f ? -1 : 1);
                var point = Vector2.Lerp(a, b, Sample(scatter)) + side * (2.65f + Sample(scatter) * 1.12f);
                PlaceBotany(point, MeadowPlants, scatter, occupied, shopApproach);
            }

            for (float z = map.Bounds.yMin + 3; z < map.Bounds.yMax; z += 5.7f)
            {
                int side = Sample(scatter) < .5f ? -1 : 1;
                float center = z + Sample(scatter) * 2.1f;
                for (int i = 0; i < 3; i++)
                {
                    float along = center + (i - 1) * 1.25f;
                    if (IsBridgeApproach(along)) continue;
                    Vector2 banks = BankSpan(along);
                    float bank = side < 0 ? banks.x : banks.y;
                    var point = P(bank + side * (.72f + i * .38f), along);
                    PlaceBotany(point, EdgePlants, scatter, occupied, shopApproach);
                }
            }

            foreach (Rect woods in map.Woods)
                PlaceBotanyRing(woods.center, woods.size * .5f + P(1.0f, .8f), 18, EdgePlants, scatter, occupied, shopApproach);
            foreach (Rect rock in map.Rocks)
                PlaceBotanyRing(rock.center, rock.size * .5f + P(1.0f, .8f), 12, EdgePlants, scatter, occupied, shopApproach);
            foreach (Vector2 clearing in ruinClearings)
                PlaceBotanyRing(clearing, P(3.3f, 3.2f), 11, EdgePlants, scatter, occupied, shopApproach);
            PlaceBotanyRing(map.CampHut.center, map.CampHut.size * .5f + P(.75f, .75f), 21, EdgePlants, scatter, occupied, shopApproach);
            PlaceBotanyRing(shop, P(7.7f, 3.6f), 14, MeadowPlants, scatter, occupied, shopApproach);
        }

        private bool IsBridgeApproach(float along)
        {
            foreach (Rect bridge in map.Bridges)
                if (along >= bridge.yMin - 2 && along <= bridge.yMax + 2) return true;
            return false;
        }

        private void PlaceBotanyRing(Vector2 center, Vector2 radius, int count, string[] options,
            System.Random scatter, HashSet<Vector2Int> occupied, Rect shopApproach)
        {
            for (int i = 0; i < count; ++i)
            {
                float angle = (i + Sample(scatter)) * 2 * Mathf.PI / count;
                var point = center + Vector2.Scale(radius, P(Mathf.Cos(angle), Mathf.Sin(angle))) * (.89f + Sample(scatter) * .32f);
                PlaceBotany(point, options, scatter, occupied, shopApproach);
            }
        }

        private void PlaceBotany(Vector2 point, string[] options, System.Random scatter,
            HashSet<Vector2Int> occupied, Rect shopApproach)
        {
            var cell = Vector2Int.FloorToInt(point / 1.14f);
            if (!occupied.Add(cell) || map.SurfaceHeight(point) > .02f ||
                !map.PermanentSpace(point, .66f) || shopApproach.Contains(point) ||
                RoadDistance(point) < 2.12f || Vector2.Distance(point, map.TrollSpawn) < 2.5f)
                return;
            TryScenery(options[scatter.Next(options.Length)], point, .008f,
                Sample(scatter) * 360f, .78f + Sample(scatter) * .52f);
        }
    }
}
