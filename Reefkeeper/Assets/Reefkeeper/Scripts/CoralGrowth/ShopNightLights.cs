using Reefkeeper.UnderWater;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The cat's stall after dark: its lantern and the string of paper lamps come on at dusk, and their
    /// warm light falls on the counter, the cat, the records and the coral cart. The underwater shaders
    /// read the lamps as globals; one small point light covers plain URP materials.
    /// Built by Reefkeeper/Shop/Build cat stall night lights. One stall per scene.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class ShopNightLights : MonoBehaviour
    {
        /// <summary>Matches UW_LAMPS in UnderwaterCommon.hlsl.</summary>
        const int MaxLamps = 3;

        [System.Serializable]
        public struct Lamp
        {
            [Tooltip("Where the light comes from.")] public Transform point;
            [Min(0.1f)] public float reach;
            [Range(0f, 4f)] public float strength;
            [Tooltip("Candle-like flicker.")] [Range(0f, 0.3f)] public float flicker;
        }

        [Tooltip("暖光颜色")] public Color color = new Color(1f, 0.82f, 0.57f);
        [Tooltip("Overall brightness.\n整体亮度")] [Range(0f, 3f)] public float brightness = 1f;
        public Lamp[] lamps = new Lamp[0];

        [Header("When 开灯时间 (0 day, 1 dusk, 2 night)")]
        [Range(0f, 2f)] public float startsAt = 0.4f;
        [Range(0f, 2f)] public float fullAt = 1.6f;

        [Header("Parts")]
        [Tooltip("Glowing lantern and paper lamps.")] public Renderer bulbs;
        [Tooltip("Soft halos around them.")] public Renderer halos;
        [Tooltip("For plain URP materials only.")] public Light plainLight;

        static readonly int LampsId = Shader.PropertyToID("_UW_Lamp");
        static readonly int LampColorsId = Shader.PropertyToID("_UW_LampColor");
        static readonly int LampAreaId = Shader.PropertyToID("_UW_LampArea");
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        readonly Vector4[] positions = new Vector4[MaxLamps], colors = new Vector4[MaxLamps];
        MaterialPropertyBlock block;

        /// <summary>0 off, 1 full.</summary>
        public float On { get; private set; }

        void OnEnable() => Apply();
        void OnDisable() { On = 0f; Show(0f); }
        void LateUpdate() => Apply();

        void Apply()
        {
            float blend = UnderwaterTimeOfDay.CurrentBlend;
            On = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(startsAt, Mathf.Max(startsAt + 0.01f, fullAt), blend));
            Show(On);
        }

        void Show(float on)
        {
            bool lit = on > 0.001f;
            if (bulbs) bulbs.enabled = lit;
            if (halos) halos.enabled = lit;
            if (plainLight) plainLight.enabled = lit;
            if (!lit) { Shader.SetGlobalVector(LampAreaId, Vector4.zero); return; }

            block ??= new MaterialPropertyBlock();
            block.SetFloat(IntensityId, on);
            if (bulbs) bulbs.SetPropertyBlock(block);
            if (halos) halos.SetPropertyBlock(block);
            if (plainLight)
            {
                plainLight.color = color;
                plainLight.intensity = on * brightness * 1.6f;
            }

            var tint = color.linear;
            var area = new Bounds();
            int count = 0;
            float time = Application.isPlaying ? Time.time : 0f;
            for (int i = 0; i < MaxLamps; i++)
            {
                positions[i] = colors[i] = Vector4.zero;
                if (i >= lamps.Length || !lamps[i].point) continue;
                var lamp = lamps[i];
                var at = lamp.point.position;
                float wobble = 1f + lamp.flicker * (Mathf.PerlinNoise(time * 2.3f, i * 7.7f) - 0.5f) * 2f;
                var c = tint * (lamp.strength * brightness * on * wobble);
                positions[i] = new Vector4(at.x, at.y, at.z, 1f / Mathf.Max(0.1f, lamp.reach));
                colors[i] = new Vector4(c.r, c.g, c.b, 0f);
                var box = new Bounds(at, Vector3.one * lamp.reach * 2f);
                if (count++ == 0) area = box; else area.Encapsulate(box);
            }
            // Everything outside this sphere skips the lamps.
            float radius = area.extents.magnitude;
            Shader.SetGlobalVectorArray(LampsId, positions);
            Shader.SetGlobalVectorArray(LampColorsId, colors);
            Shader.SetGlobalVector(LampAreaId, new Vector4(area.center.x, area.center.y, area.center.z, count > 0 ? radius * radius : 0f));
        }
    }
}
