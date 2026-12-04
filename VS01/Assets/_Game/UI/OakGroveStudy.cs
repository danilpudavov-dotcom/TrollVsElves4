using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    // Reversible visual dressing for the GameMap woodland review.
    [DefaultExecutionOrder(200)]
    public sealed class OakGroveStudy : MonoBehaviour
    {
        [SerializeField] private GameObject[] variants;
        [SerializeField] private Vector2 center = new(87, 2);
        private readonly List<GameObject> originals = new();
        private Transform display;
        private bool started;

        private void Start() { started = true; Place(); }
        private void OnEnable() { if (started) Place(); }

        private void Place()
        {
            if (display != null || variants == null || variants.Length != 4 ||
                System.Array.Exists(variants, v => v == null)) return;
            var forest = transform.Find("VS04 · Environment");
            var map = GetComponent<MatchController>()?.EnvironmentMap;
            if (!forest || map == null) return;
            var candidates = new List<Transform>();
            foreach (Transform layer in forest)
            {
                if (!layer.name.StartsWith("04")) continue;
                foreach (Transform tree in layer)
                {
                    if (!tree.gameObject.activeSelf || !(tree.name.StartsWith("oak_") || tree.name.StartsWith("pine_"))) continue;
                    if ((XZ(tree) - center).sqrMagnitude <= 38 * 38) candidates.Add(tree);
                }
            }
            candidates.Sort((a,b) => (XZ(a)-center).sqrMagnitude.CompareTo((XZ(b)-center).sqrMagnitude));
            var chosen = new List<Transform>();
            foreach (var tree in candidates)
            {
                var point = XZ(tree);
                float clearance = chosen.Count % 4 == 2 ? 10f : 7f;
                if (NearRoad(map, point, clearance) ||
                    chosen.Exists(other => (XZ(other) - point).sqrMagnitude < 7f * 7f)) continue;
                chosen.Add(tree);
                if (chosen.Count == 20) break;
            }
            if (chosen.Count < 15) return;
            display = new GameObject("ART-ENV-01 · Oak grove").transform;
            display.SetParent(forest, false);
            var random = new System.Random(1203);
            for (int i = 0; i < chosen.Count; i++)
            {
                var old = chosen[i];
                var tree = Instantiate(variants[i % variants.Length], old.position,
                    Quaternion.Euler(0, (float)random.NextDouble() * 360, 0), display);
                tree.name = variants[i % variants.Length].name;
                tree.transform.localScale *= .72f + .10f * (float)random.NextDouble();
                originals.Add(old.gameObject);
                old.gameObject.SetActive(false);
            }
        }

        private static Vector2 XZ(Transform obj) => new(obj.position.x, obj.position.z);
        private static bool NearRoad(Arena map, Vector2 point, float clearance)
        {
            foreach (var (start, end) in map.Roads)
            {
                var segment = end - start;
                float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) /
                    Mathf.Max(.0001f, segment.sqrMagnitude));
                if ((point - (start + segment * t)).sqrMagnitude < clearance * clearance) return true;
            }
            return false;
        }
        private void OnDisable()
        {
            foreach (var old in originals) if (old) old.SetActive(true);
            originals.Clear();
            if (display) { display.gameObject.SetActive(false); Destroy(display.gameObject); }
            display = null;
        }
    }
}
