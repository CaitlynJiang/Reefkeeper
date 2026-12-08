using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// A one-shot burst of twinkling four-point sparkles (and an optional soft flash) for coral moments:
    /// mint when fertilizer takes, gold and bigger when a coral becomes fully grown. Builds its own particle
    /// system and removes itself; Sprites/Default, which always ships. 珊瑚施肥/成熟的闪光特效。
    /// </summary>
    public static class ReefCoralSparkle
    {
        public static readonly Color FertilizeA = new Color(.55f, 1f, .84f), FertilizeB = new Color(.92f, 1f, .96f);
        public static readonly Color MatureA = new Color(1f, .84f, .36f), MatureB = new Color(1f, .97f, .82f);

        static Material sparkMaterial, flashMaterial;

        /// <summary>Fertilizer took: a mint burst around the coral.</summary>
        public static void Fertilized(Bounds coral) => Burst(coral, FertilizeA, FertilizeB, 22, 1f, false);

        /// <summary>Fully grown: a bigger gold burst with a soft flash.</summary>
        public static void Matured(Bounds coral) => Burst(coral, MatureA, MatureB, 40, 1.5f, true);

        public static void Burst(Bounds coral, Color a, Color b, int count, float scale, bool flash)
        {
            Build();
            float size = Mathf.Clamp(coral.extents.magnitude, .05f, .4f);
            var go = new GameObject("Coral sparkle");
            go.transform.position = coral.center;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.6f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.08f * scale, .3f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(.02f * scale, .055f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = -.03f;   // drift upward, like bubbles
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 8;
            var emission = ps.emission; emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(count * .7f)), new ParticleSystem.Burst(.15f, (short)(count * .3f)) });
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = size * .8f;
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.limit = .05f; drag.dampen = .1f;
            var spin = ps.rotationOverLifetime; spin.enabled = true; spin.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var grow = ps.sizeOverLifetime; grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .3f), new Keyframe(.15f, 1f), new Keyframe(.6f, .8f), new Keyframe(1, 0)));
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();

            if (flash)
            {
                var glow = new GameObject("Glow");
                glow.transform.SetParent(go.transform, false);
                var gs = glow.AddComponent<ParticleSystem>();
                gs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var gm = gs.main;
                gm.duration = .5f; gm.loop = false; gm.playOnAwake = false; gm.maxParticles = 1;
                gm.startLifetime = .7f; gm.startSpeed = 0f; gm.startSize = size * 3.2f;
                gm.startColor = new Color(a.r, a.g, a.b, .5f);
                gm.simulationSpace = ParticleSystemSimulationSpace.World;
                var ge = gs.emission; ge.rateOverTime = 0; ge.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
                var gshape = gs.shape; gshape.enabled = false;
                var gsize = gs.sizeOverLifetime; gsize.enabled = true;
                gsize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .4f), new Keyframe(1, 1.2f)));
                var gcol = gs.colorOverLifetime; gcol.enabled = true;
                var gg = new Gradient();
                gg.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                           new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(0, 1) });
                gcol.color = gg;
                var gr = glow.GetComponent<ParticleSystemRenderer>();
                gr.sharedMaterial = flashMaterial; gr.shadowCastingMode = ShadowCastingMode.Off;
                gs.Play();
            }
            Object.Destroy(go, 2f);
        }

        static void Build()
        {
            if (sparkMaterial) return;
            var shader = Shader.Find("Sprites/Default");
            sparkMaterial = new Material(shader) { name = "Coral sparkle", mainTexture = Texture(true), renderQueue = 3100 };
            flashMaterial = new Material(shader) { name = "Coral sparkle flash", mainTexture = Texture(false), renderQueue = 3099 };
        }

        // With star: a small bright core and four thin rays (a twinkle); without: a soft round glow.
        static Texture2D Texture(bool star)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = star ? "Coral twinkle" : "Coral glow" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n * 2f - 1f, v = (y + .5f) / n * 2f - 1f, d = Mathf.Sqrt(u * u + v * v);
                    float alpha = star
                        ? Mathf.Max(Mathf.Pow(Mathf.Clamp01(1f - d * 2.2f), 2f),
                            Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(u) * 18f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), 2f),
                                      Mathf.Clamp01(1f - Mathf.Abs(v) * 18f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2f)))
                        : Mathf.Pow(Mathf.Clamp01(1f - d), 2.4f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
