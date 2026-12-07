using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    public static class VS04Daylight
    {
        public static void Apply(Light sun)
        {
            sun.transform.rotation = Quaternion.Euler(46, 25, 0);
            sun.color = new Color(1f, .944f, .835f);
            sun.intensity = 1.24f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .85f;
            sun.shadowBias = .09f;
            sun.shadowNormalBias = .29f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.52f, .62f, .65f);
            RenderSettings.ambientEquatorColor = new Color(.42f, .47f, .42f);
            RenderSettings.ambientGroundColor = new Color(.31f, .30f, .24f);
        }
    }
}
