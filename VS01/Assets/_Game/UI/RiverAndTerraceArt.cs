using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    [DisallowMultipleComponent]
    public sealed class RiverAndTerraceArt : MonoBehaviour
    {
        private static readonly int OccupiedMask = Shader.PropertyToID("_OccupiedMask");
        [SerializeField] private Renderer[] meadowRenderers = Array.Empty<Renderer>();
        [SerializeField] private Material riverMaterial;
        [SerializeField] private Transform terraceDecor;

        private readonly List<Rect> foundations = new List<Rect>();
        private readonly List<(GameObject obj, Rect area)> removableDecor = new List<(GameObject, Rect)>();
        private MatchController controller;
        private Rect area;
        private float cell;
        private Texture2D mask;
        private byte[] next;
        private byte[] current;

        private void Start()
        {
            controller = FindAnyObjectByType<MatchController>();
            if (controller == null || controller.gameObject.scene != gameObject.scene ||
                !controller.TryGetEnvironmentGrid(out area, out cell)) return;

            Transform river = controller.transform.Find("VS04 · Environment/02 · River and crossings");
            if (river != null)
            {
                foreach (Transform piece in river)
                    if (UsesReplacement(piece.name)) piece.gameObject.SetActive(false);
                var water = river.Find("River ribbon");
                if (water != null && riverMaterial != null)
                    water.GetComponent<MeshRenderer>().sharedMaterial = riverMaterial;
            }

            int width = Mathf.RoundToInt(area.width / cell);
            int height = Mathf.RoundToInt(area.height / cell);
            mask = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                { name = "VS04 · Visible foundations", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            next = new byte[width * height * 4];
            current = new byte[next.Length];
            mask.SetPixelData(current, 0);
            mask.Apply(false);
            var block = new MaterialPropertyBlock();
            foreach (var renderer in meadowRenderers)
            {
                renderer.GetPropertyBlock(block);
                block.SetTexture(OccupiedMask, mask);
                renderer.SetPropertyBlock(block);
            }

            ReadDecor(terraceDecor);
            foreach (GameObject layer in gameObject.scene.GetRootGameObjects())
            {
                Transform olderDecor = layer.transform.Find("Top-edge gardens · ten elven terraces");
                if (olderDecor != null) ReadDecor(olderDecor);
            }
        }

        private void ReadDecor(Transform group)
        {
            if (group == null) return;
            foreach (Transform terrace in group)
            foreach (Transform prop in terrace)
            {
                var lod = prop.Find("LOD0");
                if (lod == null || !lod.TryGetComponent<Renderer>(out var renderer)) continue;
                Bounds bounds = renderer.bounds;
                removableDecor.Add((prop.gameObject, Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z)));
            }
        }

        private void LateUpdate()
        {
            if (mask == null || controller == null) return;
            controller.CollectVisibleFoundations(foundations);
            Array.Clear(next, 0, next.Length);
            foreach (Rect foundation in foundations)
            {
                int left = Mathf.Clamp(Mathf.RoundToInt((foundation.xMin - area.xMin) / cell), 0, mask.width);
                int right = Mathf.Clamp(Mathf.RoundToInt((foundation.xMax - area.xMin) / cell), 0, mask.width);
                int bottom = Mathf.Clamp(Mathf.RoundToInt((foundation.yMin - area.yMin) / cell), 0, mask.height);
                int top = Mathf.Clamp(Mathf.RoundToInt((foundation.yMax - area.yMin) / cell), 0, mask.height);
                for (int z = bottom; z < top; z++)
                for (int x = left; x < right; x++)
                    next[4 * (z * mask.width + x)] = 255;
            }

            if (next.AsSpan().SequenceEqual(current)) return;
            mask.SetPixelData(next, 0);
            mask.Apply(false);
            (current, next) = (next, current);

            foreach (var (prop, footprint) in removableDecor)
            {
                bool visible = true;
                foreach (Rect foundation in foundations)
                    if (foundation.Overlaps(footprint)) { visible = false; break; }
                if (prop.activeSelf != visible) prop.SetActive(visible);
            }
        }

        private void OnDestroy()
        {
            if (mask != null) Destroy(mask);
        }

        public static bool UsesReplacement(string name) => name is "bank" or "bank_bend" or "bridge_flat" or
            "bridge_arch" or "reeds" or "talus" or "lantern_stone" or "curbs";
    }
}
