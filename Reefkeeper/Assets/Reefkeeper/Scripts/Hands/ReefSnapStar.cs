using UnityEngine;
using UnityEngine.XR.Hands;

namespace Reefkeeper.Hands
{
    /// <summary>
    /// Right-hand finger snap: a star pops up in front of the eyes with sparkles and a chime.
    /// Only the right hand, because a left middle pinch opens the palm menu.
    /// A snap is the thumb and middle fingertip touching for a moment, then, within a short window,
    /// the middle tip whipping into the palm (speed measured relative to the palm, so moving the whole
    /// hand does not count) and leaving the thumb. Fast snaps often drop hand tracking for a few frames,
    /// so a hand re-acquired with the middle finger already landed also counts.
    /// Runs on its own (created after the first scene loads); no scene setup.
    /// </summary>
    public sealed class ReefSnapStar : MonoBehaviour
    {
        const int Hand = 1;
        // Tuning (metres / seconds). Read the "Snap:" line on the glide debug panel to tune on device.
        public static float ContactOn = .025f, ContactOff = .035f;   // thumb to middle tip
        public static float ArmSeconds = .06f;                       // touch at least this long first
        public static float WindowSeconds = .22f, RetrackSeconds = .35f;
        public static float MinSpeed = 1f;                           // middle tip vs palm, m/s
        public static float MinDrop = .025f;                         // middle tip lands this much closer to the palm
        public static float MinThumbGap = .04f;                      // and leaves the thumb
        public static float Cooldown = .5f;
        /// <summary>Numbers of the last released touch, for the debug panel.</summary>
        public static string LastCandidate = "-";
        public static event System.Action Snapped;

        static ReefSnapStar instance;
        /// <summary>Off for now: it fired at odd moments. Set true to bring the snap star back.</summary>
        public static bool Enabled = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled || instance) return;
            instance = new GameObject("Snap star detector").AddComponent<ReefSnapStar>();
            DontDestroyOnLoad(instance.gameObject);
        }

        bool contact, released;
        float contactTime, releaseTime, releaseDist, minDist, peakSpeed, cooldownUntil, lastTime;
        Vector3 lastMid;
        bool hadLast;

        void Update()
        {
            float now = Time.unscaledTime;
            var hand = ReefHands.TrackedHand(Hand);
            Vector3 palm = default, thumb = default, mid = default;
            bool tracked = ReefInput.HandsMode && hand.isTracked && Read(hand, out palm, out thumb, out mid);
            if (!tracked)
            {
                hadLast = false;
                // Tracking lost while armed: the snap itself may be what blurred the hand.
                if (!released && contact && contactTime >= ArmSeconds && now >= cooldownUntil)
                { released = true; releaseTime = now; minDist = releaseDist; peakSpeed = 0; }
                contact = false; contactTime = 0;
                if (released && now - releaseTime > RetrackSeconds) { LastCandidate = "miss  (tracking lost, not re-acquired)"; Finish(false, now); }
                return;
            }
            var state = ReefHands.Get(Hand);
            if (ReefInput.HandBusy(Hand) || state.Pinch || Photos.ReefPhotoMode.OwnsHands
                || DiveCardMock.Instance && DiveCardMock.Instance.OwnsHand(Hand))
            {
                contact = released = false; contactTime = 0; hadLast = false;
                return;
            }

            Vector3 midRel = mid - palm;
            float midPalm = midRel.magnitude, thumbMid = Vector3.Distance(thumb, mid);
            bool retracked = !hadLast;
            float speed = !retracked && now > lastTime ? (midRel - lastMid).magnitude / (now - lastTime) : 0;
            lastMid = midRel; lastTime = now; hadLast = true;

            if (!released)
            {
                contact = contact ? thumbMid < ContactOff : thumbMid < ContactOn;
                if (contact) { contactTime += Time.unscaledDeltaTime; releaseDist = midPalm; return; }
                bool armed = contactTime >= ArmSeconds && now >= cooldownUntil;
                contactTime = 0;
                if (!armed) return;
                released = true; releaseTime = now; minDist = midPalm; peakSpeed = speed;
            }
            else
            {
                minDist = Mathf.Min(minDist, midPalm);
                peakSpeed = Mathf.Max(peakSpeed, speed);
            }

            float drop = releaseDist - minDist;
            // A tracking gap hides the whip, so a re-acquired hand only needs to have landed.
            if ((peakSpeed >= MinSpeed || retracked) && drop >= MinDrop && thumbMid >= MinThumbGap)
            {
                LastCandidate = Describe(drop, thumbMid, retracked, true);
                Finish(true, now);
                return;
            }
            if (now - releaseTime > (retracked ? RetrackSeconds : WindowSeconds))
            {
                LastCandidate = Describe(drop, thumbMid, retracked, false);
                Finish(false, now);
            }
        }

        string Describe(float drop, float gap, bool retracked, bool fired) =>
            $"{(fired ? "SNAP" : "miss")}  peak {peakSpeed:F1} m/s  drop {drop * 100:F1} cm  gap {gap * 100:F1} cm{(retracked ? "  (re-tracked)" : "")}";

        void Finish(bool fired, float now)
        {
            released = contact = false; contactTime = 0;
            if (!fired) { if (LastCandidate != "-") Debug.Log("[Snap] " + LastCandidate); return; }
            cooldownUntil = now + Cooldown;
            Debug.Log("[Snap] " + LastCandidate);
            Snapped?.Invoke();
            var cam = Camera.main;
            if (cam) ReefSnapStarFx.Spawn(cam.transform);
        }

        static bool Read(XRHand hand, out Vector3 palm, out Vector3 thumb, out Vector3 mid)
        {
            palm = thumb = mid = default;
            if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out var p)
                || !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var t)
                || !hand.GetJoint(XRHandJointID.MiddleTip).TryGetPose(out var m)) return false;
            palm = p.position; thumb = t.position; mid = m.position;
            return true;
        }
    }

    /// <summary>
    /// The star itself: a faceted gold star that pops, spins and floats in front of the eyes for under
    /// two seconds, with a sparkle burst, a soft halo and a short chime. Moves with the body
    /// (parented to the camera offset) but not with head turns. Uses Sprites/Default, which always ships.
    /// </summary>
    public sealed class ReefSnapStarFx : MonoBehaviour
    {
        const float Life = 1.8f, Distance = .45f;
        static Mesh starMesh, haloMesh;
        static Material starMat, sparkleMat, haloMat;
        static AudioClip chime;

        Transform star, halo;
        MaterialPropertyBlock block;
        MeshRenderer starRenderer, haloRenderer;
        float age, spinOffset;

        public static void Spawn(Transform view)
        {
            Build();
            var root = new GameObject("Snap star");
            if (view.parent) root.transform.SetParent(view.parent, true);
            var pos = view.position + view.forward * Distance + view.up * .02f;
            root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - view.position, view.up));
            root.AddComponent<ReefSnapStarFx>();
        }

        void Awake()
        {
            block = new MaterialPropertyBlock();
            spinOffset = Random.Range(-20f, 20f);
            star = Part("Star", starMesh, starMat, out starRenderer);
            halo = Part("Halo", haloMesh, haloMat, out haloRenderer);
            halo.localPosition = new Vector3(0, 0, .01f);
            Sparkles();
            var audio = gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false; audio.spatialBlend = .5f; audio.volume = .55f;
            audio.PlayOneShot(chime);
            Update();
        }

        Transform Part(string name, Mesh mesh, Material material, out MeshRenderer renderer)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        void Sparkles()
        {
            var go = new GameObject("Sparkles");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .55f);
            main.startSize = new ParticleSystem.MinMaxCurve(.008f, .022f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .86f, .35f), new Color(1f, 1f, .92f));
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 80;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 34), new ParticleSystem.Burst(.14f, 14) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .02f;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true; limit.limit = .04f; limit.dampen = .12f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .4f), new Keyframe(.15f, 1f), new Keyframe(1, 0)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .6f), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sparkleMat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play(true);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Life) { Destroy(gameObject); return; }
            float t = age;
            // Pop with overshoot, hold, then shrink away.
            float pop = t < .28f ? Back(t / .28f) : 1f;
            float outT = Mathf.Clamp01((t - (Life - .4f)) / .4f);
            float scale = pop * (1f - outT * outT);
            star.localScale = Vector3.one * scale;
            float spin = (1f - Mathf.Pow(1f - Mathf.Clamp01(t / .6f), 3f)) * 360f + t * 35f + spinOffset;
            star.localRotation = Quaternion.Euler(0, Mathf.Sin(t * 5f) * 14f, spin);
            transform.localPosition += transform.parent ? transform.parent.InverseTransformVector(transform.up) * (.02f * Time.deltaTime) : Vector3.zero;
            float glow = (.75f + .25f * Mathf.Sin(t * 14f)) * (1f - outT);
            halo.localScale = Vector3.one * (Mathf.Lerp(.4f, 1f, pop) * (.9f + .15f * Mathf.Sin(t * 9f)));
            block.SetColor("_Color", new Color(1f, .9f, .55f, .55f * glow));
            haloRenderer.SetPropertyBlock(block);
            block.SetColor("_Color", new Color(1f, 1f, 1f, 1f - outT));
            starRenderer.SetPropertyBlock(block);
        }

        static float Back(float x)
        {
            const float c1 = 1.9f, c3 = c1 + 1f;
            x -= 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        static void Build()
        {
            if (starMat) return;
            var shader = Shader.Find("Sprites/Default");
            starMat = new Material(shader) { name = "Snap star" };
            starMat.renderQueue = 3100;
            sparkleMat = new Material(shader) { name = "Snap sparkles", mainTexture = Sparkle(true) };
            sparkleMat.renderQueue = 3101;
            haloMat = new Material(shader) { name = "Snap star halo", mainTexture = Sparkle(false) };
            haloMat.renderQueue = 3099;
            starMesh = Star(.055f, .024f, .014f);
            haloMesh = Quad(.17f);
            chime = Chime();
        }

        // Five points, faceted: each facet runs from the raised centre to the rim, shaded light/dark.
        static Mesh Star(float outer, float inner, float depth)
        {
            var rim = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI * .5f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? outer : inner;
                rim[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0);
            }
            var v = new Vector3[60]; var c = new Color[60]; var tri = new int[60];
            Color light = new Color(1f, .95f, .55f), dark = new Color(1f, .70f, .16f), backLight = new Color(.98f, .80f, .30f), backDark = new Color(.85f, .55f, .10f);
            for (int i = 0, k = 0; i < 10; i++)
            {
                var a = rim[i]; var b = rim[(i + 1) % 10];
                // front (towards the viewer, -z)
                v[k] = new Vector3(0, 0, -depth); v[k + 1] = b; v[k + 2] = a;
                c[k] = c[k + 1] = c[k + 2] = i % 2 == 0 ? light : dark;
                tri[k] = k; tri[k + 1] = k + 1; tri[k + 2] = k + 2; k += 3;
                v[k] = new Vector3(0, 0, depth); v[k + 1] = a; v[k + 2] = b;
                c[k] = c[k + 1] = c[k + 2] = i % 2 == 0 ? backLight : backDark;
                tri[k] = k; tri[k + 1] = k + 1; tri[k + 2] = k + 2; k += 3;
            }
            var mesh = new Mesh { name = "Snap star", vertices = v, colors = c, triangles = tri };
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Quad(float size)
        {
            float h = size * .5f;
            var mesh = new Mesh { name = "Snap star halo" };
            mesh.vertices = new[] { new Vector3(-h, -h), new Vector3(h, -h), new Vector3(-h, h), new Vector3(h, h) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Soft dot; with flare, a four-pointed twinkle.
        static Texture2D Sparkle(bool flare)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = flare ? "Snap sparkle" : "Snap halo" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n * 2f - 1f, w = (y + .5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + w * w);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), flare ? 3f : 2f);
                    if (flare)
                    {
                        float cross = Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(u) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(w)),
                                                Mathf.Clamp01(1f - Mathf.Abs(w) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(u)));
                        a = Mathf.Max(a, cross * cross);
                    }
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // A quick rising E-major sparkle: E6, G#6, B6, E7.
        static AudioClip Chime()
        {
            const int rate = 44100; const float length = .9f;
            int count = (int)(rate * length);
            var data = new float[count];
            float[] notes = { 1318.5f, 1661.2f, 1975.5f, 2637f };
            for (int j = 0; j < notes.Length; j++)
            {
                int start = (int)(rate * .055f * j);
                for (int i = start; i < count; i++)
                {
                    float t = (i - start) / (float)rate;
                    float env = Mathf.Min(1f, t * 400f) * Mathf.Exp(-t * 6f);
                    data[i] += (Mathf.Sin(2 * Mathf.PI * notes[j] * t) + .3f * Mathf.Sin(2 * Mathf.PI * notes[j] * 2.01f * t)) * env * .16f;
                }
            }
            var clip = AudioClip.Create("Snap chime", count, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
