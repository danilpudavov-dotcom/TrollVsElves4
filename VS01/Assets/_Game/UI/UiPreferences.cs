using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;

namespace Vs01
{
    internal static class UiPreferences
    {
        private const string Prefix = "VS06.settings.";
        internal static float Master => Read("master", .8f);
        internal static float Music => Read("music", .25f);
        internal static float Effects => Read("effects", .55f);
        internal static float Ui => Read("ui", .40f);
        internal static float Scale => Read("size", 1f);
        internal static float Alpha => Read("alpha", .9f);
        internal static float Camera => Read("camera", 1f);
        internal static int Quality => PlayerPrefs.GetInt(Prefix + "quality", 1);
        private static float Read(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);

        internal static void Apply()
        {
            AudioListener.volume = Master;
            InterfaceAudio.ApplyVolumes();
            QualitySettings.SetQualityLevel(Quality == 0 ? 0 : QualitySettings.names.Length - 1);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
                pipeline.renderScale = Quality switch { 0 => .7f, 1 => .85f, _ => 1f };
        }

        internal static void Draw(RectTransform parent, Action close, Action refresh)
        {
            InterfaceLayout.Text(parent, "Настройки", 48, 0, 360, 800, 70, TextAnchor.MiddleCenter);
            string[] levels = { "Низкое", "Среднее", "Высокое" };
            for (int i = 0; i < levels.Length; i++)
            {
                int choice = i;
                InterfaceLayout.Button(parent, (Quality == i ? "✓  " : "") + levels[i], (i - 1) * 244, 267,
                    224, 56, () =>
                    {
                        PlayerPrefs.SetInt(Prefix + "quality", choice);
                        PlayerPrefs.Save();
                        Apply();
                        refresh();
                    });
            }
            AddSlider(parent, "Общая громкость", "master", 174, 0, 1, Master);
            AddSlider(parent, "Музыка", "music", 108, 0, 1, Music);
            AddSlider(parent, "Игровые эффекты", "effects", 42, 0, 1, Effects);
            AddSlider(parent, "Звуки интерфейса", "ui", -24, 0, 1, Ui);
            AddSlider(parent, "Размер экранных кнопок", "size", -90, .85f, 1.15f, Scale);
            AddSlider(parent, "Прозрачность кнопок", "alpha", -156, .45f, 1, Alpha);
            AddSlider(parent, "Чувствительность камеры", "camera", -222, .5f, 1.8f, Camera);
            InterfaceLayout.Button(parent, "По умолчанию", -138, -332, 254, 60, () =>
            {
                foreach (string key in new[] { "master", "music", "effects", "ui", "size", "alpha", "camera", "quality" })
                    PlayerPrefs.DeleteKey(Prefix + key);
                PlayerPrefs.Save();
                Apply();
                refresh();
            });
            InterfaceLayout.Button(parent, "Назад", 138, -332, 254, 60, close);
        }

        private static void AddSlider(RectTransform parent, string title, string key, float y,
            float min, float max, float start) =>
            InterfaceLayout.Slider(parent, title, y, min, max, start, value =>
            {
                PlayerPrefs.SetFloat(Prefix + key, value);
                PlayerPrefs.Save();
                AudioListener.volume = Master;
                InterfaceAudio.ApplyVolumes();
            });
    }
}
