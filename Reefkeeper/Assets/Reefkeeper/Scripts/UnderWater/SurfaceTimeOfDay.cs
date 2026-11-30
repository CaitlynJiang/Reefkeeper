using System;
using UnityEngine;

namespace Reefkeeper.UnderWater
{
    /// <summary>
    /// Dusk and night above the water, for the boat opening. OpeningDiveSequence calls
    /// <see cref="Begin"/> after it has set up its daytime look and <see cref="End"/> when the dive
    /// leaves the surface. At blend 0 nothing is changed, so the daytime opening stays as authored.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceTimeOfDay : MonoBehaviour
    {
        [Serializable]
        public struct Look
        {
            public Color sunColor;
            [Range(0f, 4f)] public float sunIntensity;
            public Vector3 sunAngles;
            public Color ambient;
            [Range(0f, 1f)] public float reflections;
            [Tooltip("Multiplies the ocean's colours.\n海面颜色的染色")]
            public Color water;
            [Tooltip("Multiplies the sun glitter on the waves.\n海面高光的染色")]
            public Color glitter;

            [Header("Sky 天空")]
            public Color zenith;
            public Color horizon;
            public Color clouds;
            public Color disc;
            [Range(0f, 2f)] public float glow;
            [Range(0f, 1f)] public float stars;

            public static Look Lerp(in Look a, in Look b, float t) => new Look
            {
                sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
                sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                sunAngles = Vector3.Lerp(a.sunAngles, b.sunAngles, t),
                ambient = Color.Lerp(a.ambient, b.ambient, t),
                reflections = Mathf.Lerp(a.reflections, b.reflections, t),
                water = Color.Lerp(a.water, b.water, t),
                glitter = Color.Lerp(a.glitter, b.glitter, t),
                zenith = Color.Lerp(a.zenith, b.zenith, t),
                horizon = Color.Lerp(a.horizon, b.horizon, t),
                clouds = Color.Lerp(a.clouds, b.clouds, t),
                disc = Color.Lerp(a.disc, b.disc, t),
                glow = Mathf.Lerp(a.glow, b.glow, t),
                stars = Mathf.Lerp(a.stars, b.stars, t)
            };
        }

        [Tooltip("Reefkeeper/Surface Sky material.")]
        public Material skyTemplate;

        [Header("Dusk 黄昏")]
        public Look dusk = new Look
        {
            sunColor = new Color(1f, 0.62f, 0.36f), sunIntensity = 1.3f, sunAngles = new Vector3(11, 180, 0),
            ambient = new Color(0.60f, 0.48f, 0.50f), reflections = 0.7f,
            water = new Color(0.80f, 0.62f, 0.66f), glitter = new Color(1f, 0.62f, 0.36f),
            zenith = new Color(0.36f, 0.34f, 0.55f), horizon = new Color(1f, 0.60f, 0.34f),
            clouds = new Color(0.82f, 0.45f, 0.45f), disc = new Color(1f, 0.80f, 0.58f), glow = 0.6f, stars = 0f
        };

        [Header("Night 夜晚")]
        public Look night = new Look
        {
            sunColor = new Color(0.55f, 0.72f, 1f), sunIntensity = 0.35f, sunAngles = new Vector3(22, 180, 0),
            ambient = new Color(0.12f, 0.18f, 0.30f), reflections = 0.1f,
            water = new Color(0.14f, 0.17f, 0.27f), glitter = new Color(0.12f, 0.19f, 0.28f),
            zenith = new Color(0.02f, 0.05f, 0.13f), horizon = new Color(0.10f, 0.20f, 0.33f),
            clouds = new Color(0.08f, 0.14f, 0.25f), disc = new Color(0.80f, 0.89f, 1f), glow = 0.2f, stars = 1f
        };

        static readonly string[] WaterColors =
            { "_Color_Shallow", "_Color_Deep", "_Wave_Top_Color", "_ShadowColor", "_Underwater_Color" };
        const string Glitter = "_Specular_Color";

        ReefClock clock;
        Light sun;
        Material daySky, sky, dayWater, water;
        Renderer ocean;
        Look day;
        bool active;

        /// <summary>Takes the surface as it is now for daytime and shows the clock's time of day on it.</summary>
        public void Begin(ReefClock reefClock, Light sunLight, Renderer oceanRenderer)
        {
            if (active || !reefClock || !sunLight || !skyTemplate) return;
            clock = reefClock; sun = sunLight; ocean = oceanRenderer;
            daySky = RenderSettings.skybox;
            sky = new Material(skyTemplate);
            if (daySky && daySky.HasProperty("_MainTex")) sky.SetTexture("_MainTex", daySky.GetTexture("_MainTex"));
            if (ocean)
            {
                dayWater = ocean.sharedMaterial;
                water = new Material(dayWater);
            }
            day = new Look
            {
                sunColor = sun.color, sunIntensity = sun.intensity, sunAngles = sun.transform.eulerAngles,
                ambient = RenderSettings.ambientLight, reflections = RenderSettings.reflectionIntensity,
                water = Color.white, glitter = Color.white
            };
            active = true;
            Show(clock.Blend);
        }

        public void End()
        {
            if (!active) return;
            active = false;
            Show(0);
            if (sky) Destroy(sky);
            if (water) Destroy(water);
        }

        void Update() { if (active) Show(clock.Blend); }
        void OnDestroy() => End();

        void Show(float blend)
        {
            bool daytime = blend <= 0f;
            // Sky colours have no daytime value: the panorama shows instead, and _Blend fades to these.
            var from = dusk;
            from.sunColor = day.sunColor; from.sunIntensity = day.sunIntensity; from.sunAngles = day.sunAngles;
            from.ambient = day.ambient; from.reflections = day.reflections;
            from.water = day.water; from.glitter = day.glitter;
            var look = blend <= 1f ? Look.Lerp(from, dusk, blend) : Look.Lerp(dusk, night, blend - 1f);

            if (sun)
            {
                sun.color = look.sunColor;
                sun.intensity = look.sunIntensity;
                sun.transform.rotation = Quaternion.Euler(look.sunAngles);
            }
            RenderSettings.ambientLight = look.ambient;
            RenderSettings.reflectionIntensity = look.reflections;
            RenderSettings.skybox = daytime ? daySky : sky;
            sky.SetFloat("_Blend", Mathf.Clamp01(blend));
            sky.SetColor("_Zenith", look.zenith);
            sky.SetColor("_Horizon", look.horizon);
            sky.SetColor("_Cloud", look.clouds);
            sky.SetColor("_Disc", look.disc);
            sky.SetFloat("_Glow", look.glow);
            sky.SetFloat("_Stars", look.stars);

            if (!ocean) return;
            ocean.sharedMaterial = daytime ? dayWater : water;
            foreach (string name in WaterColors) Tint(name, look.water);
            Tint(Glitter, look.glitter);
        }

        void Tint(string property, Color tint)
        {
            if (!dayWater.HasProperty(property)) return;
            Color c = dayWater.GetColor(property);
            water.SetColor(property, new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a));
        }
    }
}
