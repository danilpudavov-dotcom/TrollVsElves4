using System;
using UnityEngine;
using UnityEngine.UI;

namespace Vs01
{
    internal sealed class SafeViewport : MonoBehaviour
    {
        private Rect previous;

        private void OnEnable() => Update();

        private void Update()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            var safe = Screen.safeArea;
            var normalized = new Rect(safe.x / Screen.width, safe.y / Screen.height,
                safe.width / Screen.width, safe.height / Screen.height);
            if (normalized == previous) return;
            previous = normalized;
            var rect = (RectTransform)transform;
            rect.anchorMin = normalized.min;
            rect.anchorMax = normalized.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }

    internal static class InterfaceLayout
    {
        internal static readonly Color Ink = new(.92f, .96f, .92f);
        internal static readonly Color Mint = new(.62f, .89f, .67f);
        internal static readonly Color Panel = new(.045f, .095f, .11f, .98f);

        internal static RectTransform Canvas(Transform parent, int order, out RectTransform safe)
        {
            var obj = new GameObject("Interface", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            obj.transform.SetParent(parent, false);
            var canvas = obj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var rect = (RectTransform)obj.transform;
            safe = Rect(rect, "Safe area");
            Stretch(safe);
            safe.gameObject.AddComponent<SafeViewport>();
            return rect;
        }

        internal static RectTransform Rect(RectTransform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static RectTransform Place(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var rect = Rect(parent, name);
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        internal static Image Image(RectTransform rect, Color color, bool input = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = input;
            return image;
        }

        internal static Text Text(RectTransform parent, string value, int size, float x, float y,
            float width, float height, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var text = Place(parent, value, x, y, width, height).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            text.color = Ink;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        internal static Button Button(RectTransform parent, string title, float x, float y,
            float width, float height, Action action)
        {
            var rect = Place(parent, title, x, y, width, height);
            var image = Image(rect, new Color(.15f, .28f, .29f), true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.interactable = action != null;
            if (action != null) button.onClick.AddListener(() => { InterfaceAudio.Click(); action(); });
            Text(rect, title, 26, 0, 0, width - 18, height, TextAnchor.MiddleCenter).name = "Label";
            return button;
        }

        internal static void Slider(RectTransform parent, string label, float y, float min, float max,
            float start, Action<float> changed)
        {
            Text(parent, label, 25, -195, y, 390, 48);
            var rect = Place(parent, label + " slider", 160, y, 280, 46);
            var track = Place(rect, "Track", 0, 0, 280, 12);
            Image(track, new Color(.27f, .4f, .4f), true);
            var handle = Place(rect, "Handle", 0, 0, 32, 42);
            Image(handle, Mint, true);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = start;
            slider.onValueChanged.AddListener(value => changed(value));
        }
    }
}
