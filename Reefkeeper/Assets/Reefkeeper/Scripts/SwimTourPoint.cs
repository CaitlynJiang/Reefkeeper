using System.Collections.Generic;
using Reefkeeper.Corals;
using Reefkeeper.UnderWater;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    /// <summary>
    /// One stop of the <see cref="SwimTour"/>: a scallop shell that glows while it is the tour's current
    /// target (halo, rising motes and a light pillar that stays readable from afar), sways gently while
    /// it waits, and hops and spins when the player swims into it. Drawn with the coral glow halo shader,
    /// by day and night. 巡礁挑战的一个贝壳点：轮到它时发光，玩家游到后贝壳弹跳并发放扇贝。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SwimTourPoint : GlowLightSource
    {
        /// <summary>Swim move this stop practises; matches the swim lesson's steps.</summary>
        public enum Move { None = -1, Forward = 0, Stop = 1, Back = 2, Left = 3, Right = 4, Up = 5, Down = 6 }

        [Tooltip("Landmark name shown on the tour card.\n地点名称")]
        public string title = "Glowing coral";
        [Tooltip("Short line shown under the title, before the swim tip.\n简短说明")]
        public string note = "";
        [Tooltip("Swim move this stop practises (its tip comes from the swim lesson).\n练习的游泳动作")]
        public Move move = Move.Forward;
        [Tooltip("Scallops for reaching it.\n奖励扇贝数")]
        [Min(0)] public int reward = 1;
        [Tooltip("How close the eye must come to the glow centre (m).\n触发半径")]
        [Min(.3f)] public float radius = 1.6f;
        [Tooltip("Seconds to hover still inside the radius (0 = reaching it is enough).\n需要悬停的秒数")]
        [Min(0)] public float holdSeconds;
        [Tooltip("Glow centre, relative to this point.\n发光中心偏移")]
        public Vector3 centreOffset = new Vector3(0, .45f, 0);
        [Tooltip("Shell model that sways while lit and hops when reached (optional).\n贝壳模型")]
        public Transform model;
        public Color colorA = new Color(.30f, 1f, .86f);
        public Color colorB = new Color(1f, .86f, .42f);
        [Range(0, 3)] public float glowStrength = 1f;
        [Tooltip("Height of the light pillar above the coral (m).\n光柱高度")]
        [Min(0)] public float beaconHeight = 5f;

        public Vector3 Centre => transform.TransformPoint(centreOffset);
        public bool Lit => state == State.Lit;
        public bool Collected => state == State.Collected;

        enum State { Dormant, Lit, Collected }
        const int Motes = 12, BurstMotes = 16, BeaconHalos = 9;
        const float FadeIn = .7f, BurstSeconds = 1.3f;

        const float HopSeconds = .9f, VanishSeconds = .3f;

        State state;
        float glow, burstAge = -1, hopAge = -1, sway;
        Vector3 modelPosition, modelScale;
        Quaternion modelRotation;
        static Shader haloShader;
        Material material;
        Mesh mesh;
        MeshRenderer meshRenderer;
        Transform glowRoot;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> corners = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        void Awake()
        {
            if (!haloShader) haloShader = Resources.Load<Shader>("CoralGlow/GlowHalo");
            if (!haloShader) { Debug.LogError("[SwimTour] Missing CoralGlow/GlowHalo shader.", this); return; }
            var go = new GameObject("Tour glow");
            // Unparented: the halo shader needs an unrotated, unscaled object space.
            glowRoot = go.transform;
            mesh = new Mesh { name = "Tour coral glow" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = go.AddComponent<MeshRenderer>();
            material = new Material(haloShader) { name = "Tour coral glow" };
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.enabled = false;
            if (model) { modelPosition = model.localPosition; modelRotation = model.localRotation; modelScale = model.localScale; }
            ResetDormant();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (meshRenderer) meshRenderer.enabled = false;
        }

        void OnDestroy()
        {
            if (glowRoot) Destroy(glowRoot.gameObject);
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
        }

        /// <summary>Back to an unlit, resting shell.</summary>
        public void ResetDormant()
        {
            state = State.Dormant; glow = 0; burstAge = hopAge = -1; sway = 0;
            PoseModel(0, -1);
            if (model) model.gameObject.SetActive(true);
        }

        /// <summary>Becomes the tour's current target: starts glowing.</summary>
        public void Light() { if (state != State.Collected) state = State.Lit; }

        /// <summary>Reached: the glow bursts and fades, the shell hops, spins, then shrinks away.</summary>
        public void Collect()
        {
            if (state == State.Collected) return;
            state = State.Collected; burstAge = 0; hopAge = 0;
        }

        /// <summary>Tour finished earlier in this save: shell gone, no glow.</summary>
        public void ShowCollected()
        {
            state = State.Collected; glow = 0; burstAge = hopAge = -1; sway = 0;
            PoseModel(0, -1);
            if (model) model.gameObject.SetActive(false);
        }

        void AnimateModel(float dt)
        {
            if (!model) return;
            if (!model.gameObject.activeSelf) return;
            // A slow sway while lit (eased in and out); when reached, a springy hop with one full turn,
            // then the shell shrinks away and is hidden.
            sway = Mathf.MoveTowards(sway, state == State.Lit ? 1 : 0, dt / FadeIn);
            if (hopAge >= 0)
            {
                hopAge += dt;
                if (hopAge > HopSeconds + VanishSeconds) { hopAge = -1; model.gameObject.SetActive(false); return; }
            }
            PoseModel(sway, hopAge);
        }

        void PoseModel(float swayWeight, float hop)
        {
            if (!model) return;
            float t = Time.time;
            float lift = swayWeight * .03f * Mathf.Sin(t * 1.3f);
            float yaw = swayWeight * 6f * Mathf.Sin(t * .9f);
            float squash = 1, spin = 0, size = 1;
            if (hop >= 0)
            {
                float u = hop / HopSeconds;
                lift += .3f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / .7f));
                spin = 360f * Mathf.SmoothStep(0, 1, Mathf.Clamp01(u / .8f));
                squash = 1 + .22f * Mathf.Exp(-5f * u) * Mathf.Sin(u * 22f);
                // After landing: a small swell, then shrink to nothing.
                float v = Mathf.Clamp01((hop - HopSeconds) / VanishSeconds);
                size = v <= 0 ? 1 : (1 + .25f * Mathf.Sin(Mathf.PI * Mathf.Min(v / .35f, 1))) * (1 - Mathf.SmoothStep(0, 1, v));
            }
            model.localPosition = modelPosition + Vector3.up * lift;
            model.localRotation = Quaternion.Euler(0, yaw + spin, 0) * modelRotation;
            float side = 1 / Mathf.Sqrt(squash);
            model.localScale = Vector3.Scale(modelScale, new Vector3(side, squash, side)) * size;
        }

        internal override bool TryGetLight(float time, out Vector3 position, out float reach, out Color color)
        {
            position = Centre; reach = 2.6f;
            color = Color.Lerp(colorA, colorB, .5f + .5f * Mathf.Sin(time * .7f)).linear * (glow * glowStrength * 1.2f);
            return glow > .01f && isActiveAndEnabled;
        }

        void LateUpdate()
        {
            if (!meshRenderer) return;
            float dt = Time.deltaTime;
            AnimateModel(dt);
            if (state == State.Lit) glow = Mathf.MoveTowards(glow, 1, dt / FadeIn);
            else if (state == State.Collected && burstAge >= 0) glow = Mathf.MoveTowards(glow, 0, dt / BurstSeconds);
            else glow = Mathf.MoveTowards(glow, 0, dt / FadeIn);
            if (burstAge >= 0) { burstAge += dt; if (burstAge > BurstSeconds) burstAge = -1; }
            var view = Camera.main;
            if ((glow <= .001f && burstAge < 0) || !view) { meshRenderer.enabled = false; return; }
            Build(Time.time, view.transform.position);
        }

        void Build(float time, Vector3 eye)
        {
            vertices.Clear(); corners.Clear(); colors.Clear(); triangles.Clear();
            var centre = Centre;
            glowRoot.SetPositionAndRotation(centre, Quaternion.identity);
            // Additive light reads weaker against bright day water than in the dark.
            float strength = glowStrength * Mathf.Lerp(1.7f, 1f, UnderwaterTimeOfDay.NightGlow);
            float pulse = .82f + .18f * Mathf.Sin(time * 2.2f);
            Color Mix(float t) => Color.Lerp(colorA, colorB, t).linear;
            float g = glow * strength;

            Halo(Vector3.zero, 1.15f, Mix(.3f) * (.34f * g * pulse), 1f);
            Halo(Vector3.zero, .36f, Color.Lerp(Mix(.2f), Color.white, .5f) * (.55f * g * pulse), 0f);

            // A light pillar, kept a readable size from far away; its brightness drifts upward.
            float far = Mathf.Max(1f, Vector3.Distance(eye, centre) / 12f);
            for (int i = 0; i < BeaconHalos && beaconHeight > 0; i++)
            {
                float f = (i + .5f) / BeaconHalos;
                float ripple = .7f + .3f * Mathf.Sin(time * 2.4f - f * 9f);
                Halo(Vector3.up * (.35f + f * beaconHeight), Mathf.Lerp(.42f, .22f, f) * far,
                    Mix(f) * (.24f * g * ripple * Mathf.Pow(1 - f, 1.4f)), 0f);
            }

            // Motes spiralling up around the coral.
            for (int i = 0; i < Motes; i++)
            {
                float life = Mathf.Repeat(time * .23f + i / (float)Motes, 1f);
                float angle = i * 2.39996f + time * .55f;
                float r = .32f + .22f * Mathf.Sin(i * 1.7f + time * .8f);
                var at = new Vector3(Mathf.Cos(angle) * r, -.25f + life * 1.7f, Mathf.Sin(angle) * r);
                float fade = Mathf.Sin(life * Mathf.PI);
                Halo(at, .055f, Mix(i % 3 == 0 ? .9f : .1f) * (.9f * g * fade), 0f);
            }

            // Reached: a flash and a ring of motes bursting outward.
            if (burstAge >= 0)
            {
                float t = burstAge / BurstSeconds, ease = 1 - (1 - t) * (1 - t), fade = (1 - t) * (1 - t);
                Halo(Vector3.zero, 1.3f + ease * 1.4f, Mix(.6f) * (.55f * strength * fade), 1f);
                for (int i = 0; i < BurstMotes; i++)
                {
                    float a = i * Mathf.PI * 2 / BurstMotes;
                    var dir = new Vector3(Mathf.Cos(a), .35f + .3f * Mathf.Sin(i * 2.1f), Mathf.Sin(a));
                    Halo(dir * (.25f + ease * 1.6f), .08f, Mix(i % 2) * (1.1f * strength * fade), 0f);
                }
            }

            meshRenderer.enabled = vertices.Count > 0;
            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, corners);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.up * beaconHeight * .5f, new Vector3(10, beaconHeight + 10, 10) * Mathf.Max(1, far));
        }

        void Halo(Vector3 at, float radius, Color colour, float thinBelow)
        {
            colour.a = thinBelow;
            int start = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(at);
                corners.Add(new Vector3(i == 1 || i == 2 ? 1 : -1, i >= 2 ? 1 : -1, radius));
                colors.Add(colour);
            }
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
            triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(colorA.r, colorA.g, colorA.b, .5f);
            Gizmos.DrawWireSphere(Centre, radius);
        }
#endif
    }
}
