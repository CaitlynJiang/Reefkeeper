using System.Collections.Generic;
using Reefkeeper.UnderWater;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Draws the halos of every <see cref="CoralNightGlow"/> as one mesh (the headset renders without
    /// bloom, so the glow has to be drawn), and lets the nearest few <see cref="GlowLightSource"/>s
    /// (corals, glow kelp seeds) light their surroundings: the
    /// underwater shaders read them as globals, plain URP materials get small point lights.
    /// Created on demand; does nothing by day.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class CoralGlowRenderer : MonoBehaviour
    {
        /// <summary>Matches UW_GLOW_LIGHTS in UnderwaterCommon.hlsl.</summary>
        const int MaxLights = 4;
        const float FadePerSecond = 1.5f;

        static CoralGlowRenderer instance;
        static readonly int CountId = Shader.PropertyToID("_UW_GlowCount");
        static readonly int LightsId = Shader.PropertyToID("_UW_GlowLight");
        static readonly int ColorsId = Shader.PropertyToID("_UW_GlowColor");

        struct Slot { public GlowLightSource coral; public float weight; public Vector3 position; public float reach; public Color color; }

        readonly Slot[] slots = new Slot[MaxLights];
        readonly Light[] lights = new Light[MaxLights];
        readonly Vector4[] lightData = new Vector4[MaxLights], colorData = new Vector4[MaxLights];
        readonly List<GlowLightSource> nearest = new List<GlowLightSource>();

        static Vector3 sortEye;
        static readonly System.Comparison<GlowLightSource> ByDistance = (a, b) =>
            (a.transform.position - sortEye).sqrMagnitude.CompareTo((b.transform.position - sortEye).sqrMagnitude);

        Mesh mesh;
        MeshRenderer meshRenderer;
        Material material;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> corners = new List<Vector3>();   // xy: corner, z: radius (m)
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        internal static void Ensure()
        {
            if (instance || !Application.isPlaying) return;
            var go = new GameObject("Coral night glow");
            instance = go.AddComponent<CoralGlowRenderer>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            Shader.SetGlobalFloat(CountId, 0);
        }

        void Awake()
        {
            var shader = Resources.Load<Shader>("CoralGlow/GlowHalo");
            mesh = new Mesh { name = "Coral halos" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            material = shader ? new Material(shader) : null;
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.enabled = false;
            for (int i = 0; i < MaxLights; i++)
            {
                var go = new GameObject("Coral light " + i);
                go.transform.SetParent(transform, false);
                var light = lights[i] = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.enabled = false;
            }
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(CountId, 0);
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
            if (instance == this) instance = null;
        }

        void LateUpdate()
        {
            float night = UnderwaterTimeOfDay.NightGlow;
            var view = Camera.main;
            if (night <= 0.001f || !view || GlowLightSource.Active.Count == 0) { Hide(); return; }
            float time = Time.time;
            BuildHalos(night, time);
            UpdateLights(night, time, view.transform.position);
        }

        void Hide()
        {
            if (meshRenderer.enabled) meshRenderer.enabled = false;
            for (int i = 0; i < MaxLights; i++) { slots[i] = default; lights[i].enabled = false; }
            Shader.SetGlobalFloat(CountId, 0);
        }

        // ------------------------------------------------------------------ halos

        void BuildHalos(float night, float time)
        {
            vertices.Clear(); corners.Clear(); colors.Clear(); triangles.Clear();
            var bounds = new Bounds();
            foreach (var coral in CoralNightGlow.Active)
            {
                if (coral.haloStrength <= 0f || !coral.Refresh()) continue;
                float strength = night * coral.haloStrength * coral.PulseAt(time) * coral.Power;
                var centre = coral.Centre;
                float size = coral.Size;
                if (vertices.Count == 0) bounds = new Bounds(centre, Vector3.one);
                bounds.Encapsulate(new Bounds(centre, Vector3.one * size * 5f));
                Halo(centre, size * 2.3f, coral.ColorAt(time).linear * (0.30f * strength), 1f);
                for (int i = 0; i < coral.Tips.Count; i++)
                {
                    float twinkle = 0.65f + 0.35f * Mathf.Sin(time * 1.6f + coral.Phase + i * 2.4f);
                    var tip = coral.Stage.TransformPoint(coral.Tips[i]);
                    var colour = Color.Lerp(coral.colorA, coral.colorB, i % 3 == 0 ? 0.9f : 0.15f);
                    Halo(tip, Mathf.Max(0.03f, size * 0.26f), colour.linear * (0.55f * strength * twinkle), 0f);
                }
            }
            meshRenderer.enabled = vertices.Count > 0 && material;
            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, corners);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = bounds;   // the renderer sits at the origin, so world space is object space
        }

        void Halo(Vector3 centre, float radius, Color colour, float thinBelow)
        {
            colour.a = thinBelow;
            int start = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(centre);
                corners.Add(new Vector3(i == 1 || i == 2 ? 1 : -1, i >= 2 ? 1 : -1, radius));
                colors.Add(colour);   // linear
            }
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
            triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
        }

        // ------------------------------------------------------------------ light on the surroundings

        void UpdateLights(float night, float time, Vector3 eye)
        {
            nearest.Clear();
            foreach (var source in GlowLightSource.Active)
                if (source.TryGetLight(time, out _, out _, out _)) nearest.Add(source);
            sortEye = eye;
            nearest.Sort(ByDistance);
            if (nearest.Count > MaxLights) nearest.RemoveRange(MaxLights, nearest.Count - MaxLights);

            float step = FadePerSecond * Time.deltaTime;
            for (int i = 0; i < MaxLights; i++)
            {
                // A coral that is no longer among the nearest fades out before its slot is reused.
                bool keep = slots[i].coral && nearest.Remove(slots[i].coral);
                slots[i].weight = Mathf.MoveTowards(slots[i].weight, keep ? 1f : 0f, step);
                if (!keep && slots[i].weight <= 0f) slots[i].coral = null;
            }
            for (int i = 0; i < MaxLights && nearest.Count > 0; i++)
            {
                if (slots[i].coral || slots[i].weight > 0f) continue;
                slots[i].coral = nearest[0];
                nearest.RemoveAt(0);
            }

            int count = 0;
            for (int i = 0; i < MaxLights; i++)
            {
                var coral = slots[i].coral;
                if (coral && coral.isActiveAndEnabled && coral.TryGetLight(time, out var at, out var reach, out var colour))
                {
                    slots[i].position = at;
                    slots[i].reach = reach;
                    slots[i].color = colour;
                }
                float strength = slots[i].weight * night;
                var light = lights[i];
                light.enabled = strength > 0.001f;
                if (!light.enabled) continue;
                var c = slots[i].color * (strength * 1.8f);
                light.transform.position = slots[i].position;
                light.range = slots[i].reach * 1.6f;
                light.color = slots[i].color.gamma;
                light.intensity = strength * slots[i].reach * slots[i].reach * 0.12f;
                lightData[count] = new Vector4(slots[i].position.x, slots[i].position.y, slots[i].position.z, 1f / Mathf.Max(0.05f, slots[i].reach));
                colorData[count] = new Vector4(c.r, c.g, c.b, 0f);
                count++;
            }
            Shader.SetGlobalVectorArray(LightsId, lightData);
            Shader.SetGlobalVectorArray(ColorsId, colorData);
            Shader.SetGlobalFloat(CountId, count);
        }
    }
}
