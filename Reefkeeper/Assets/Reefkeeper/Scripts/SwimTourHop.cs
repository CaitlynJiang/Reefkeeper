using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    /// <summary>
    /// A glowing spark that hops from a reached <see cref="SwimTourPoint"/> to the next one in a few
    /// bouncing arcs, trailing sparkles and puffing a little burst at every landing, and arrives just as
    /// the next stop lights up. Runs on its own and removes itself. 收集后粒子一跳一跳飞向下一个点。
    /// </summary>
    public sealed class SwimTourHop : MonoBehaviour
    {
        static Material sparkMaterial;
        static Mesh quad;

        Vector3 from, to;
        float seconds, age, landedAt = -1;
        int hops, lastHop = -1;
        Color colorA, colorB;
        ParticleSystem trail, bursts;
        Transform head;
        Renderer headRenderer;
        MaterialPropertyBlock block;

        public static SwimTourHop Launch(Vector3 from, Vector3 to, float seconds, Color a, Color b)
        {
            Build();
            var go = new GameObject("Tour hop spark");
            go.transform.position = from;
            var hop = go.AddComponent<SwimTourHop>();
            hop.from = from; hop.to = to; hop.seconds = Mathf.Max(.5f, seconds);
            hop.colorA = a; hop.colorB = b;
            hop.hops = Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(from, to) / 4f), 2, 6);
            hop.Setup();
            return hop;
        }

        void Setup()
        {
            block = new MaterialPropertyBlock();
            var h = new GameObject("Head", typeof(MeshFilter), typeof(MeshRenderer));
            h.transform.SetParent(transform, false);
            h.GetComponent<MeshFilter>().sharedMesh = quad;
            headRenderer = h.GetComponent<MeshRenderer>();
            headRenderer.sharedMaterial = sparkMaterial;
            headRenderer.shadowCastingMode = ShadowCastingMode.Off;
            head = h.transform;
            trail = Particles("Trail", 90, .35f, .7f, .012f, .03f, .05f, .2f);
            var trailEmission = trail.emission; trailEmission.rateOverDistance = 26f;
            bursts = Particles("Bursts", 80, .4f, .8f, .01f, .028f, .25f, .7f);
            var shape = bursts.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .05f;
            bursts.Play();   // rate 0: only the bursts emitted below
            bursts.Emit(16);
            trail.Play();
        }

        ParticleSystem Particles(string name, int max, float lifeMin, float lifeMax, float sizeMin, float sizeMax, float speedMin, float speedMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, Color.Lerp(colorB, Color.white, .4f));
            main.gravityModifier = -.02f;   // drift up a touch, like bubbles
            var emission = ps.emission; emission.rateOverTime = 0;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .02f;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0)));
            var color = ps.colorOverLifetime; color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial; r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (landedAt >= 0)
            {
                if (age - landedAt > 1.2f) Destroy(gameObject);
                return;
            }
            float t = Mathf.Clamp01(age / seconds);
            // Each hop: quick take-off, floaty top, quick landing.
            float scaled = t * hops;
            int hop = Mathf.Min(hops - 1, Mathf.FloorToInt(scaled));
            float local = scaled - hop;
            if (hop != lastHop) { if (lastHop >= 0) bursts.Emit(8); lastHop = hop; }
            Vector3 a = Vector3.Lerp(from, to, hop / (float)hops), b = Vector3.Lerp(from, to, (hop + 1f) / hops);
            float length = Vector3.Distance(a, b);
            float arc = (.5f + length * .3f) * 4f * local * (1f - local);
            transform.position = Vector3.Lerp(a, b, local) + Vector3.up * arc;
            var cam = Camera.main;
            if (cam) head.rotation = Quaternion.LookRotation(head.position - cam.transform.position, cam.transform.up);
            // Squash at the bottom of each hop, stretch in the air.
            float squash = 1f - .35f * Mathf.Exp(-local * 10f) - .35f * Mathf.Exp(-(1f - local) * 10f);
            head.localScale = new Vector3(.12f / squash, .12f * squash, 1f);
            block.SetColor("_Color", Color.Lerp(colorA, colorB, .5f + .5f * Mathf.Sin(age * 12f)));
            headRenderer.SetPropertyBlock(block);
            if (t >= 1f)
            {
                transform.position = to;
                bursts.Emit(24);
                trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                head.gameObject.SetActive(false);
                landedAt = age;
            }
        }

        static void Build()
        {
            if (sparkMaterial) return;
            sparkMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Tour hop spark", mainTexture = Dot(), renderQueue = 3100 };
            quad = new Mesh { name = "Tour hop quad" };
            quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f) };
            quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            quad.RecalculateBounds();
        }

        // Soft round glow with a small bright core.
        static Texture2D Dot()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Tour hop dot" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n * 2f - 1f, v = (y + .5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Max(Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f), Mathf.Clamp01(1f - d * 4f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
