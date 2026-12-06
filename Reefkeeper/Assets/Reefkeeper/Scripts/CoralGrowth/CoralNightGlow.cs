using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Marks a coral as bioluminescent. The coral's own surface glows through the "Lit Coral" shader
    /// (material toggle "Glows at night"); this adds what spills out of it: soft halos around the coral
    /// and its tips, and light on whatever is nearby. All of it is drawn by <see cref="CoralGlowRenderer"/>
    /// and follows the time of day (none by day, full at night).
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CoralGrowth))]
    public sealed class CoralNightGlow : GlowLightSource
    {
        [Tooltip("The two colours the light drifts between.\n光在两种颜色之间缓慢变化")]
        public Color colorA = new Color(0.62f, 0.30f, 1f);
        public Color colorB = new Color(0.16f, 0.80f, 1f);
        [Tooltip("Light on the surroundings.\n照亮周围的强度")]
        [Range(0f, 3f)] public float lightStrength = 1f;
        [Tooltip("Reach of that light for a full-grown coral (m); young corals reach less.\n成熟珊瑚的照亮半径")]
        [Min(0.1f)] public float lightRadius = 2.2f;
        [Tooltip("Halo around the coral and its tips.\n光晕强度")]
        [Range(0f, 2f)] public float haloStrength = 1f;

        const int MaxTips = 14;

        CoralGrowth coral;
        Transform shown;
        readonly List<Vector3> tips = new List<Vector3>();   // stage space
        Bounds bounds;                                        // stage space
        float phase;

        internal float Phase => phase;
        internal IReadOnlyList<Vector3> Tips => tips;
        internal Transform Stage => coral ? coral.Current : null;
        /// <summary>Middle of the coral, a little above the half (the tips are the brightest).</summary>
        internal Vector3 Centre => shown.TransformPoint(bounds.center + Vector3.up * bounds.extents.y * 0.3f);
        /// <summary>Rough size of the current stage in metres.</summary>
        internal float Size => Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) * shown.lossyScale.y;
        internal float Reach => lightRadius * Mathf.Lerp(0.4f, 1f, coral.Maturity) * Mathf.Max(0.35f, transform.lossyScale.y);
        internal float Power => Mathf.Lerp(0.5f, 1f, coral.Maturity);

        internal Color ColorAt(float time) => Color.Lerp(colorA, colorB, 0.5f + 0.5f * Mathf.Sin(time * 0.35f + phase));
        internal float PulseAt(float time) => 0.86f + 0.14f * Mathf.Sin(time * 1.1f + phase * 2f);

        void Awake()
        {
            coral = GetComponent<CoralGrowth>();
            phase = Mathf.Repeat(transform.position.x * 5.1f + transform.position.z * 3.7f, Mathf.PI * 2f);
        }

        internal static new readonly List<CoralNightGlow> Active = new List<CoralNightGlow>();   // for the halos

        protected override void OnEnable() { Active.Add(this); base.OnEnable(); }
        protected override void OnDisable() { Active.Remove(this); base.OnDisable(); }

        internal override bool TryGetLight(float time, out Vector3 position, out float reach, out Color color)
        {
            position = default; reach = 0f; color = default;
            if (lightStrength <= 0f || !Refresh()) return false;
            position = Centre;
            reach = Reach;
            color = ColorAt(time).linear * (lightStrength * PulseAt(time) * Power);
            return true;
        }

        /// <summary>Re-reads the shape when the coral has changed stage. False if there is nothing to show.</summary>
        internal bool Refresh()
        {
            var stage = Stage;
            if (!stage || !stage.gameObject.activeInHierarchy) return false;
            if (stage == shown) return true;
            shown = stage;
            tips.Clear();
            bool any = false;
            foreach (var filter in stage.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || filter.GetComponentInParent<CoralGrowth>(true) != coral) continue;
                var toStage = stage.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var b = filter.sharedMesh.bounds;
                var centre = toStage.MultiplyPoint3x4(b.center);
                var size = toStage.MultiplyVector(b.size);
                var part = new Bounds(centre, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
                if (any) bounds.Encapsulate(part); else bounds = part;
                any = true;
                if (CoralBitePoints.TryGet(filter.sharedMesh, out var surface)) PickTips(surface.points, toStage);
            }
            return any;
        }

        // The outermost points, spread apart: tentacle tips reach out from the base in every direction.
        void PickTips(Vector3[] points, Matrix4x4 toStage)
        {
            var sorted = new List<Vector3>(points.Length);
            foreach (var p in points) sorted.Add(toStage.MultiplyPoint3x4(p));
            sorted.Sort((a, b) => b.sqrMagnitude.CompareTo(a.sqrMagnitude));
            float apart = bounds.extents.magnitude * 0.17f;
            foreach (var p in sorted)
            {
                if (tips.Count >= MaxTips || p.magnitude < bounds.extents.magnitude * 0.5f) break;
                bool clear = true;
                foreach (var t in tips) if ((t - p).sqrMagnitude < apart * apart) { clear = false; break; }
                if (clear) tips.Add(p);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();
    }
}
