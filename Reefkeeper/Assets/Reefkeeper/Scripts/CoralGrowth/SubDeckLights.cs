using System.Collections.Generic;
using Reefkeeper.UnderWater;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// A sub's lights. Every lamp gets a soft halo; the red ones blink slowly like a mooring beacon and the warm
    /// ones breathe a little. After dusk the cabin glows from inside and lights the sand around it, and the brightest
    /// lamp at the nose throws a beam of light ahead (the reef's underwater shaders take both lights, like the
    /// glowing corals). Off while the sub is being built (the object is inactive then).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SubDeckLights : GlowLightSource
    {
        [Tooltip("Halo sprite material (additive particles).")] public Material haloMaterial;
        [Tooltip("Beam material (Reefkeeper/UnderWater/Light Shaft).")] public Material beamMaterial;
        [Range(0, 2)] public float haloSize = 1f;
        [Tooltip("How far the cabin light reaches after dark (m).")] public float cabinReach = 6f;
        public Color cabinColor = new Color(1f, .82f, .55f);
        [Tooltip("Seconds per beacon blink.")] public float blinkSeconds = 1.8f;
        [Tooltip("Length of the nose beam (m).")] public float beamLength = 7f;

        struct Lamp { public Vector3 local; public float size; public Color color; public bool blink; public float phase; }
        readonly List<Lamp> lamps = new List<Lamp>();
        ParticleSystem halos;
        ParticleSystem.Particle[] particles;
        Transform beam;
        Material beamInstance;
        Vector3 cabinLocal;

        void Start()
        {
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(r.bounds);
            cabinLocal = transform.InverseTransformPoint(b.center + Vector3.down * b.extents.y * .25f);
            Collect("LampRed", new Color(1f, .35f, .25f), true);
            Collect("LampOrange", new Color(1f, .62f, .25f), false);
            Collect("LampWarm", new Color(1f, .86f, .55f), false);
            BuildHalos();
            BuildBeam(b);
        }

        void Collect(string word, Color color, bool blink)
        {
            foreach (var p in SubDeckParts.Find(gameObject, word))
                lamps.Add(new Lamp
                {
                    local = transform.InverseTransformPoint(p.center), size = Mathf.Clamp(p.size.magnitude * 2.6f, .25f, 1.1f) * haloSize,
                    color = color, blink = blink, phase = Random.value,
                });
        }

        void BuildHalos()
        {
            if (!haloMaterial || lamps.Count == 0) return;
            var go = new GameObject("Lamp halos");
            go.transform.SetParent(transform, false);
            halos = go.AddComponent<ParticleSystem>();
            halos.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = halos.main;
            main.loop = false; main.playOnAwake = false; main.startLifetime = 1e6f; main.startSpeed = 0;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; main.maxParticles = lamps.Count;
            var emission = halos.emission; emission.enabled = false;
            var shape = halos.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = haloMaterial; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.sortingFudge = -10;
            foreach (var l in lamps) halos.Emit(new ParticleSystem.EmitParams { position = l.local, startSize = l.size, startColor = l.color }, 1);
            particles = new ParticleSystem.Particle[lamps.Count];
        }

        /// <summary>A soft cone of light from the lamp furthest out along the sub's length (its nose).</summary>
        void BuildBeam(Bounds whole)
        {
            if (!beamMaterial || lamps.Count == 0) return;
            int nose = -1; float far = 0;
            for (int i = 0; i < lamps.Count; i++)
                if (!lamps[i].blink && Mathf.Abs(lamps[i].local.z) > far) { far = Mathf.Abs(lamps[i].local.z); nose = i; }
            if (nose < 0 || far < 1.5f) return;
            var start = lamps[nose].local;
            var dir = new Vector3(0, -.12f, Mathf.Sign(start.z)).normalized;
            var go = new GameObject("Nose beam");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = start;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.down, dir);   // the cone mesh opens along -Y
            go.AddComponent<MeshFilter>().sharedMesh = Cone(.18f, 1.6f, beamLength, 16);
            var r = go.AddComponent<MeshRenderer>();
            beamInstance = new Material(beamMaterial);
            r.sharedMaterial = beamInstance; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam = go.transform;
        }

        static Mesh Cone(float r0, float r1, float length, int seg)
        {
            var v = new List<Vector3>(); var t = new List<int>(); var c = new List<Color>(); var uv = new List<Vector2>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * r0, 0, Mathf.Sin(a) * r0));
                v.Add(new Vector3(Mathf.Cos(a) * r1, -length, Mathf.Sin(a) * r1));
                c.Add(new Color(Random.value, 1, 0)); c.Add(new Color(Random.value, 1, 0));
                uv.Add(new Vector2(i / (float)seg, 0)); uv.Add(new Vector2(i / (float)seg, 1));   // the shader fades along uv.y
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            var m = new Mesh { name = "Sub beam" };
            m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        float Night => Mathf.Clamp01(UnderwaterTimeOfDay.NightGlow);

        void LateUpdate()
        {
            float night = Night, time = Time.time;
            var view = Camera.main;
            if (halos && particles != null)
            {
                int n = halos.GetParticles(particles);
                for (int i = 0; i < n && i < lamps.Count; i++)
                {
                    var l = lamps[i];
                    float on = l.blink ? Mathf.SmoothStep(0, 1, Mathf.PingPong((time / blinkSeconds + l.phase) * 2, 1) * 1.6f - .3f)
                                       : .85f + Mathf.Sin((time + l.phase * 9) * 1.3f) * .15f;
                    float strength = Mathf.Lerp(.45f, 1f, night) * on;
                    if (view) strength *= Mathf.SmoothStep(.15f, 1f, Vector3.Distance(view.transform.position, transform.TransformPoint(l.local)) / 3f);   // no glare from inside the cabin
                    var c = l.color * strength; c.a = 1;
                    particles[i].startColor = c;
                    particles[i].startSize = l.size * Mathf.Lerp(.75f, 1.25f, night) * (l.blink ? Mathf.Lerp(.7f, 1f, on) : 1f);
                }
                halos.SetParticles(particles, n);
            }
            if (beam && beamInstance)
            {
                beam.gameObject.SetActive(night > .05f);
                beamInstance.SetFloat("_Intensity", .45f * night);
            }
        }

        internal override bool TryGetLight(float time, out Vector3 position, out float reach, out Color color)
        {
            position = transform.TransformPoint(cabinLocal);
            reach = cabinReach;
            float night = Night;
            color = cabinColor.linear * (1.2f * night);
            return night > .05f;
        }

        void OnDestroy() { if (beamInstance) Destroy(beamInstance); }
    }
}
