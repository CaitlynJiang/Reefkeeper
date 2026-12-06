using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// A cluster of glowing seed pods hanging on a glow kelp. The pods are their own model; this makes
    /// them sway with the stalk at the height where they hang: it hands the pod and halo shaders the
    /// stalk material's sway settings, the stalk's phase and the plant's root.
    /// Edit the sway on the kelp's material; the seeds follow.
    /// At night the cluster also lights the leaves around it (<see cref="CoralGlowRenderer"/>).
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class GlowKelpSeed : GlowLightSource
    {
        [Tooltip("The kelp stalk this cluster grows on (its renderer holds the sway settings).\n所在的海藻茎")]
        public Renderer stalk;
        [Tooltip("Where the cluster hangs on the stalk: 0 at the root, 1 at the tip.\n在茎上的高度 0–1")]
        [Range(0f, 1f)] public float weight = 0.8f;
        [Tooltip("The stalk's sway phase (from the model).\n茎的摇摆相位")]
        public float phase;
        [Tooltip("Pods and halo.")]
        public Renderer[] renderers = new Renderer[0];

        [Header("Night light 夜间照亮周围")]
        [Tooltip("Colour of the light on the surroundings.\n照亮周围的颜色")]
        public Color lightColor = new Color(1f, 0.55f, 0.15f);
        [Tooltip("Light on the surroundings.\n照亮周围的强度")]
        [Range(0f, 3f)] public float lightStrength = 0.35f;
        [Tooltip("How far it reaches (m), for a plant at scale 1.\n照亮半径")]
        [Min(0.1f)] public float lightRadius = 2.2f;
        [Tooltip("Centre of the light, below the node where the bulbs hang (local).\n光源中心（相对种子串）")]
        public Vector3 lightOffset = new Vector3(0f, -0.1f, 0f);

        static readonly int AmountId = Shader.PropertyToID("_SwayAmount");
        static readonly int SpeedId = Shader.PropertyToID("_SwaySpeed");
        static readonly int FlutterId = Shader.PropertyToID("_Flutter");
        static readonly int DirId = Shader.PropertyToID("_SwayDir");
        static readonly int HeightId = Shader.PropertyToID("_SwayHeight");
        static readonly int WeightId = Shader.PropertyToID("_SwayWeight");
        static readonly int PhaseId = Shader.PropertyToID("_SwayPhase");
        static readonly int RootId = Shader.PropertyToID("_SwayRoot");

        MaterialPropertyBlock block;
        // the stalk's sway, cached from its material for the light (same maths as SeaweedSway.hlsl)
        float swayAmount, swaySpeed, flutter, swayHeight = 1f;
        Vector2 swayDir;

        protected override void OnEnable() { Apply(); base.OnEnable(); }
        void OnValidate() => Apply();

        internal override bool TryGetLight(float time, out Vector3 position, out float reach, out Color color)
        {
            position = transform.TransformPoint(lightOffset);
            reach = lightRadius * (stalk ? stalk.transform.lossyScale.y : 1f);
            color = default;
            if (lightStrength <= 0f || !stalk) return false;
            // _Time.y in the shaders is the time since the scene loaded
            float t = Time.timeSinceLevelLoad * swaySpeed;
            var root = stalk.transform.position;
            float ph = phase * 6.2831f + root.x * 0.7f + root.z * 1.3f;
            var lean = new Vector2(Mathf.Sin(t + ph), Mathf.Cos(t * 0.83f + ph * 1.3f) * 0.6f) + swayDir * 0.6f;
            float flick = Mathf.Sin(t * 2.7f + weight * 5f + ph * 3f);
            var off = lean * (swayAmount * weight * weight) + new Vector2(0.6f, 0.8f) * (flick * flutter * weight);
            position += new Vector3(off.x, -off.sqrMagnitude * 0.5f / Mathf.Max(swayHeight, 0.05f), off.y);
            float breathe = 0.88f + 0.12f * Mathf.Sin(time * 0.9f + phase * 6.2831f + position.y * 3f);
            color = lightColor.linear * (lightStrength * breathe);
            return true;
        }

        void LateUpdate()
        {
            // Plants are static in play; in the editor, follow moves and material edits.
            if (!Application.isPlaying || (stalk && stalk.transform.hasChanged)) Apply();
        }

        public void Apply()
        {
            if (!stalk || renderers == null) return;
            var mat = stalk.sharedMaterial;
            if (!mat) return;
            swayAmount = mat.GetFloat(AmountId);
            swaySpeed = mat.GetFloat(SpeedId);
            flutter = mat.GetFloat(FlutterId);
            swayHeight = mat.GetFloat(HeightId);
            swayDir = mat.GetVector(DirId);
            block ??= new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(AmountId, mat.GetFloat(AmountId));
                block.SetFloat(SpeedId, mat.GetFloat(SpeedId));
                block.SetFloat(FlutterId, mat.GetFloat(FlutterId));
                block.SetVector(DirId, mat.GetVector(DirId));
                block.SetFloat(HeightId, mat.GetFloat(HeightId));
                block.SetFloat(WeightId, weight);
                block.SetFloat(PhaseId, phase);
                block.SetVector(RootId, stalk.transform.position);
                r.SetPropertyBlock(block);
            }
        }
    }
}
