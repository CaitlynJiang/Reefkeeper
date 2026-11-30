using System;
using UnityEngine;

namespace Reefkeeper.UnderWater
{
    /// <summary>Everything about the water that changes with the time of day.</summary>
    [Serializable]
    public struct UnderwaterLook
    {
        [Header("Water colour 水色")]
        public Color shallowColor;
        public Color deepColor;

        [Header("Fog 雾")]
        [Range(0f, 0.2f)] public float fogDensity;
        [Min(0f)] public float fogStart;
        public Vector3 absorptionPerMeter;

        [Header("Sun or moon glow 日月光晕")]
        public Color sunGlowColor;
        [Range(1f, 64f)] public float sunGlowTightness;
        [Range(0f, 2f)] public float sunGlowStrength;
        [Range(0f, 0.2f)] public float depthLightFalloff;

        [Header("Ambient 环境光")]
        [Range(0f, 4f)] public float ambientStrength;
        public Color shadowTint;

        [Header("Caustics 焦散")]
        public Color causticsColor;
        [Range(0f, 4f)] public float causticsStrength;

        public static UnderwaterLook Lerp(in UnderwaterLook a, in UnderwaterLook b, float t) => new UnderwaterLook
        {
            shallowColor = Color.Lerp(a.shallowColor, b.shallowColor, t),
            deepColor = Color.Lerp(a.deepColor, b.deepColor, t),
            fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
            fogStart = Mathf.Lerp(a.fogStart, b.fogStart, t),
            absorptionPerMeter = Vector3.Lerp(a.absorptionPerMeter, b.absorptionPerMeter, t),
            sunGlowColor = Color.Lerp(a.sunGlowColor, b.sunGlowColor, t),
            sunGlowTightness = Mathf.Lerp(a.sunGlowTightness, b.sunGlowTightness, t),
            sunGlowStrength = Mathf.Lerp(a.sunGlowStrength, b.sunGlowStrength, t),
            depthLightFalloff = Mathf.Lerp(a.depthLightFalloff, b.depthLightFalloff, t),
            ambientStrength = Mathf.Lerp(a.ambientStrength, b.ambientStrength, t),
            shadowTint = Color.Lerp(a.shadowTint, b.shadowTint, t),
            causticsColor = Color.Lerp(a.causticsColor, b.causticsColor, t),
            causticsStrength = Mathf.Lerp(a.causticsStrength, b.causticsStrength, t)
        };
    }

    /// <summary>The scene light (sun by day, moon by night) and whatever follows it.</summary>
    [Serializable]
    public struct UnderwaterSceneLight
    {
        public Color sunColor;
        [Range(0f, 4f)] public float sunIntensity;
        public Vector3 sunAngles;
        [Range(0f, 1f)] public float shadowStrength;

        [Header("Sky seen through the surface 从水下看到的天空")]
        public Color skyOverhead;
        public Color skyHorizon;
        public Color discColor;
        [Tooltip("0 keeps the surface material's daylight sky.\n0 = 沿用水面材质的白天天空")]
        [Range(0f, 1f)] public float skyOverride;

        [Header("Plain URP materials 普通材质")]
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        [Range(0f, 1f)] public float reflections;

        [Tooltip("Tint of shading that ignores the scene lights (toon base light).\n不受灯光影响的部分的染色")]
        public Color unlitTint;

        [Tooltip("Light shafts, on top of the sun's own brightness.")]
        [Range(0f, 1f)] public float shaftStrength;

        public static UnderwaterSceneLight Lerp(in UnderwaterSceneLight a, in UnderwaterSceneLight b, float t) => new UnderwaterSceneLight
        {
            sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
            sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
            sunAngles = t <= 0f ? a.sunAngles : t >= 1f ? b.sunAngles
                : Quaternion.Slerp(Quaternion.Euler(a.sunAngles), Quaternion.Euler(b.sunAngles), t).eulerAngles,
            shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),
            skyOverhead = Color.Lerp(a.skyOverhead, b.skyOverhead, t),
            skyHorizon = Color.Lerp(a.skyHorizon, b.skyHorizon, t),
            discColor = Color.Lerp(a.discColor, b.discColor, t),
            skyOverride = Mathf.Lerp(a.skyOverride, b.skyOverride, t),
            ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
            ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
            ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
            reflections = Mathf.Lerp(a.reflections, b.reflections, t),
            unlitTint = Color.Lerp(a.unlitTint, b.unlitTint, t),
            shaftStrength = Mathf.Lerp(a.shaftStrength, b.shaftStrength, t)
        };
    }

    /// <summary>
    /// Dusk and night versions of the water. Sits next to <see cref="UnderwaterEnvironment"/>, whose own
    /// fields stay the daytime look, and blends between them with <see cref="timeBlend"/>
    /// (0 day, 1 dusk, 2 night). Drag the slider, or use the component's context menu, to preview in
    /// the editor; disabling this object puts the daytime scene light back.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(UnderwaterEnvironment))]
    public sealed class UnderwaterTimeOfDay : MonoBehaviour
    {
        public const float Day = 0f, Dusk = 1f, Night = 2f;

        // Height in the water column whose colour plain URP fog uses (as in the V2 scene migration).
        const float FogColorHeight = 0.44f;

        [Tooltip("0 = day 白天, 1 = dusk 黄昏, 2 = night 夜晚")]
        [Range(Day, Night)] public float timeBlend;

        [Tooltip("Empty = RenderSettings.sun.")]
        public Light sun;
        [Tooltip("Daytime end of the linear fog used by plain URP materials.\n白天普通材质的雾终点")]
        public float dayFogEnd = 48f;

        [Header("Day 白天 (its water look is on Underwater Environment)")]
        public UnderwaterSceneLight dayLight = new UnderwaterSceneLight
        {
            sunColor = new Color(0.95f, 1f, 0.92f), sunIntensity = 1.6f, sunAngles = new Vector3(62, 335, 0), shadowStrength = 0.58f,
            skyOverhead = Color.white, skyHorizon = Color.white, discColor = Color.white, skyOverride = 0f, shaftStrength = 1f,
            ambientSky = new Color(0.43f, 0.65f, 0.69f), ambientEquator = new Color(0.17f, 0.40f, 0.37f),
            ambientGround = new Color(0.09f, 0.25f, 0.19f), reflections = 1f, unlitTint = Color.white
        };

        [Header("Dusk 黄昏")]
        public UnderwaterLook dusk = new UnderwaterLook
        {
            shallowColor = new Color(0.80f, 0.64f, 0.50f), deepColor = new Color(0.07f, 0.34f, 0.44f),
            fogDensity = 0.034f, fogStart = 3f, absorptionPerMeter = new Vector3(0.018f, 0.014f, 0.010f),
            sunGlowColor = new Color(1f, 0.50f, 0.20f), sunGlowTightness = 5f, sunGlowStrength = 0.75f,
            depthLightFalloff = 0.022f, ambientStrength = 1.3f, shadowTint = new Color(0.66f, 0.66f, 1f),
            causticsColor = new Color(1f, 0.78f, 0.50f), causticsStrength = 1.8f
        };
        public UnderwaterSceneLight duskLight = new UnderwaterSceneLight
        {
            sunColor = new Color(1f, 0.72f, 0.50f), sunIntensity = 1.6f, sunAngles = new Vector3(40, 225, 0), shadowStrength = 0.55f,
            skyOverhead = new Color(0.62f, 0.60f, 0.74f), skyHorizon = new Color(1f, 0.62f, 0.34f),
            discColor = new Color(1f, 0.72f, 0.42f), skyOverride = 1f, shaftStrength = 0.8f,
            ambientSky = new Color(0.66f, 0.54f, 0.50f), ambientEquator = new Color(0.38f, 0.38f, 0.40f),
            ambientGround = new Color(0.18f, 0.22f, 0.28f), reflections = 0.6f, unlitTint = new Color(0.95f, 0.84f, 0.76f)
        };

        [Header("Night 夜晚")]
        public UnderwaterLook night = new UnderwaterLook
        {
            shallowColor = new Color(0.055f, 0.26f, 0.40f), deepColor = new Color(0.006f, 0.035f, 0.095f),
            fogDensity = 0.048f, fogStart = 2f, absorptionPerMeter = new Vector3(0.08f, 0.018f, 0.006f),
            sunGlowColor = new Color(0.20f, 0.60f, 0.75f), sunGlowTightness = 10f, sunGlowStrength = 0.22f,
            depthLightFalloff = 0.035f, ambientStrength = 1.7f, shadowTint = new Color(0.50f, 0.62f, 1f),
            causticsColor = new Color(0.45f, 0.85f, 1f), causticsStrength = 1.4f
        };
        public UnderwaterSceneLight nightLight = new UnderwaterSceneLight
        {
            sunColor = new Color(0.28f, 0.58f, 1f), sunIntensity = 0.30f, sunAngles = new Vector3(66, 320, 0), shadowStrength = 0.55f,
            skyOverhead = new Color(0.16f, 0.40f, 0.56f), skyHorizon = new Color(0.03f, 0.13f, 0.26f),
            discColor = new Color(0.70f, 0.90f, 1f), skyOverride = 1f, shaftStrength = 0.45f,
            ambientSky = new Color(0.07f, 0.22f, 0.36f), ambientEquator = new Color(0.03f, 0.10f, 0.20f),
            ambientGround = new Color(0.01f, 0.04f, 0.10f), reflections = 0.06f, unlitTint = new Color(0.14f, 0.29f, 0.46f)
        };

        static readonly int UnlitDimId = Shader.PropertyToID("_UW_UnlitDim");
        static readonly int SkyOverheadId = Shader.PropertyToID("_UW_SkyOverhead");
        static readonly int SkyHorizonId = Shader.PropertyToID("_UW_SkyHorizon");
        static readonly int SunDiscId = Shader.PropertyToID("_UW_SunDisc");
        static readonly int NightGlowId = Shader.PropertyToID("_UW_NightGlow");

        /// <summary>How much living things glow: 0 until the end of dusk, 1 at night.</summary>
        public static float NightGlow { get; private set; }

        /// <summary>The time of day being shown: 0 day, 1 dusk, 2 night.</summary>
        public static float CurrentBlend { get; private set; }

        static void SetNightGlow(float value)
        {
            NightGlow = value;
            Shader.SetGlobalFloat(NightGlowId, value);
        }

        [ContextMenu("Preview: Day 白天")] void PreviewDay() => SetTime(Day);
        [ContextMenu("Preview: Dusk 黄昏")] void PreviewDusk() => SetTime(Dusk);
        [ContextMenu("Preview: Night 夜晚")] void PreviewNight() => SetTime(Night);

        public void SetTime(float blend)
        {
            timeBlend = Mathf.Clamp(blend, Day, Night);
            GetComponent<UnderwaterEnvironment>().Apply();
        }

        void OnEnable() => GetComponent<UnderwaterEnvironment>().Apply();

        void OnDisable()
        {
            // The surface opening switches the water off and lights itself from the daytime sun.
            var env = GetComponent<UnderwaterEnvironment>();
            ApplySceneLight(dayLight, Color.Lerp(env.deepColor, env.shallowColor, FogColorHeight), dayFogEnd);
            // The shader values stay, so the reef seen from the boat keeps its time of day.
        }

        /// <summary>Blends the authored looks, drives the scene light, and returns the water look to show.</summary>
        internal UnderwaterLook Resolve(in UnderwaterLook day)
        {
            bool late = timeBlend > Dusk;
            float t = late ? timeBlend - Dusk : timeBlend;
            var look = late ? UnderwaterLook.Lerp(dusk, night, t) : UnderwaterLook.Lerp(day, dusk, t);
            var light = late ? UnderwaterSceneLight.Lerp(duskLight, nightLight, t) : UnderwaterSceneLight.Lerp(dayLight, duskLight, t);
            float fogEnd = dayFogEnd * day.fogDensity / Mathf.Max(look.fogDensity, 0.001f);
            ApplySceneLight(light, Color.Lerp(look.deepColor, look.shallowColor, FogColorHeight), fogEnd);
            ApplyShaderValues(light);
            CurrentBlend = timeBlend;
            SetNightGlow(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.15f, 1.85f, timeBlend)));
            return look;
        }

        void ApplySceneLight(in UnderwaterSceneLight light, Color fogColor, float fogEnd)
        {
            var source = sun ? sun : RenderSettings.sun;
            if (source)
            {
                source.color = light.sunColor;
                source.intensity = light.sunIntensity;
                source.shadowStrength = light.shadowStrength;
                source.transform.rotation = Quaternion.Euler(light.sunAngles);
            }
            RenderSettings.ambientSkyColor = light.ambientSky;
            RenderSettings.ambientEquatorColor = light.ambientEquator;
            RenderSettings.ambientGroundColor = light.ambientGround;
            RenderSettings.reflectionIntensity = light.reflections;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogEndDistance = fogEnd;
        }

        /// <summary>Plain daylight, for water without a time of day (globals outlive the scene that set them).</summary>
        internal static void ClearShaderValues()
        {
            Shader.SetGlobalVector(UnlitDimId, Vector4.zero);
            Shader.SetGlobalVector(SkyOverheadId, Vector4.zero);
            Shader.SetGlobalVector(SkyHorizonId, Vector4.zero);
            Shader.SetGlobalVector(SunDiscId, Vector4.zero);
            CurrentBlend = Day;
            SetNightGlow(0f);
        }

        static void ApplyShaderValues(in UnderwaterSceneLight light)
        {
            Color tint = light.unlitTint.linear;
            Shader.SetGlobalVector(UnlitDimId, new Vector4(1 - tint.r, 1 - tint.g, 1 - tint.b, 1 - light.shaftStrength));
            Vector4 overhead = light.skyOverhead.linear;
            overhead.w = light.skyOverride;
            Shader.SetGlobalVector(SkyOverheadId, overhead);
            Shader.SetGlobalVector(SkyHorizonId, (Vector4)light.skyHorizon.linear);
            Vector4 disc = light.discColor.linear;
            disc.w = light.skyOverride;
            Shader.SetGlobalVector(SunDiscId, disc);
        }
    }
}
