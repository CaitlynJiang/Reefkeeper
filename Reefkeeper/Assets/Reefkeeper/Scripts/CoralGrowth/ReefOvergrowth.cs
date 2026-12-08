using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Keeps the nursery needing care. Algae comes back sooner on growing corals and also on random cleared,
    /// empty spots; scraped fire coral grows back after a while. Fire coral that is still there slows every
    /// coral within <see cref="fireRadius"/>, and looks it: slow, sparse orange and yellow fumes and a few
    /// embers drift up from it, enough to read as toxic (Kenney Particle Pack, CC0).
    /// Regrowth waits until the opening task (clear three spots) is done. Created at runtime if the scene
    /// has none, so it needs no scene setup; tune it on the "Nursery overgrowth" object in Play mode.
    /// 苗圃杂草：藻类更快长回、空位随机长藻、火珊瑚会长回并抑制周围珊瑚生长（橙黄毒烟特效）。
    /// </summary>
    public sealed class ReefOvergrowth : MonoBehaviour
    {
        [Header("Algae 藻类")]
        [Tooltip("On a growing coral's spot, algae returns after this many seconds (was 25-50).\n种了珊瑚的位置多久重新长藻")]
        public Vector2 plantedAlgaeSeconds = new Vector2(12f, 25f);
        [Tooltip("Every this many seconds, one cleared empty algae spot grows over again.\n每隔多久随机一个空位置长回藻类")]
        public Vector2 emptyAlgaeSeconds = new Vector2(30f, 60f);
        [Header("Fire coral 火珊瑚")]
        [Tooltip("Scraped fire coral grows back after this many seconds.\n火珊瑚刮掉后多久长回")]
        public Vector2 fireRegrowSeconds = new Vector2(60f, 120f);
        [Tooltip("Corals this close to fire coral grow slower (m).\n抑制半径")]
        public float fireRadius = .6f;
        [Range(0f, 1f), Tooltip("Growth speed inside the radius (1 = no effect).\n范围内珊瑚的生长速度")]
        public float fireGrowthRate = .35f;
        [Header("Toxic fumes 毒烟")]
        public Color fumeOrange = new Color(1f, .45f, .12f);
        public Color fumeYellow = new Color(1f, .82f, .22f);
        [Tooltip("Puffs per second (slow on purpose).\n每秒冒几团烟")]
        public float fumesPerSecond = .4f;
        [Tooltip("Effects only run while the player is this close (m).")]
        public float visibleDistance = 9f;

        static bool hooked;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { hooked = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!hooked) { hooked = true; SceneManager.sceneLoaded += (_, __) => TryCreate(); }
            TryCreate();
        }

        static void TryCreate()
        {
            if (FindFirstObjectByType<ReefOvergrowth>() || !FindFirstObjectByType<CoralPlanting>()) return;
            new GameObject("Nursery overgrowth").AddComponent<ReefOvergrowth>();
        }

        sealed class Fire
        {
            public RackDirtPatch patch;
            public Vector3 centre, normal;
            public GameObject effects;
            public ParticleSystem fumes, embers;
            public float regrowAt = -1f;
        }

        CoralPlanting planting;
        readonly List<Fire> fires = new List<Fire>();
        readonly List<RackSocket> sockets = new List<RackSocket>();
        float nextScan, nextEmptyAlgae;
        Material fumeMaterial, emberMaterial;

        void Start()
        {
            planting = FindFirstObjectByType<CoralPlanting>();
            if (planting) planting.mossReturnSeconds = plantedAlgaeSeconds;
            sockets.AddRange(FindObjectsByType<RackSocket>(FindObjectsSortMode.None));
            foreach (var patch in FindObjectsByType<RackDirtPatch>(FindObjectsSortMode.None))
            {
                if (patch.surfaceKind != ReefSurfaceKind.FireCoral) continue;
                var visual = patch.dirtVisual;
                fires.Add(new Fire
                {
                    patch = patch,
                    centre = visual ? visual.transform.position : patch.transform.position,
                    normal = visual ? visual.transform.up : Vector3.up,
                });
            }
            nextEmptyAlgae = Time.time + Random.Range(emptyAlgaeSeconds.x, emptyAlgaeSeconds.y);
            BuildMaterials();
            Debug.Log($"[Overgrowth] {sockets.Count} planting spots, {fires.Count} fire coral patch(es).");
        }

        void Update()
        {
            if (Time.time >= nextScan) { nextScan = Time.time + .5f; Scan(); }
            var view = Camera.main;
            foreach (var fire in fires) Animate(fire, view);
        }

        // ------------------------------------------------------------------ rules

        void Scan()
        {
            // The opening asks the player to clear three spots: nothing grows back before that is done.
            bool regrow = !planting || planting.ClearedFirstSpots;
            var nurtures = FindObjectsByType<CoralNurture>(FindObjectsSortMode.None);
            foreach (var n in nurtures) { n.mossReturnSeconds = plantedAlgaeSeconds; n.fireSuppression = 1f; }

            foreach (var fire in fires)
            {
                if (!fire.patch) continue;
                if (!fire.patch.Complete)
                {
                    fire.regrowAt = -1f;
                    foreach (var n in nurtures)
                    {
                        if (n.socket && n.socket.moss == fire.patch) continue;   // its own spot already stops it
                        if (Vector3.Distance(n.transform.position, fire.centre) <= fireRadius)
                            n.fireSuppression = Mathf.Min(n.fireSuppression, fireGrowthRate);
                    }
                }
                else if (regrow)
                {
                    if (fire.regrowAt < 0f) fire.regrowAt = Time.time + Random.Range(fireRegrowSeconds.x, fireRegrowSeconds.y);
                    else if (Time.time >= fire.regrowAt) { fire.patch.ResetDirt(); fire.regrowAt = -1f; }
                }
            }

            if (regrow && Time.time >= nextEmptyAlgae)
            {
                nextEmptyAlgae = Time.time + Random.Range(emptyAlgaeSeconds.x, emptyAlgaeSeconds.y);
                var candidates = new List<RackSocket>();
                foreach (var s in sockets)
                    if (s && s.IsFree && s.moss && s.moss.surfaceKind == ReefSurfaceKind.Algae && s.moss.Complete) candidates.Add(s);
                if (candidates.Count > 0) candidates[Random.Range(0, candidates.Count)].moss.ResetDirt();
            }
        }

        // ------------------------------------------------------------------ toxic fumes

        void Animate(Fire fire, Camera view)
        {
            bool show = fire.patch && !fire.patch.Complete && view
                && Vector3.Distance(view.transform.position, fire.centre) <= visibleDistance;
            if (!show)
            {
                if (fire.effects && fire.effects.activeSelf) fire.effects.SetActive(false);
                return;
            }
            if (!fire.effects) BuildEffects(fire);
            if (!fire.effects.activeSelf) fire.effects.SetActive(true);
        }

        void BuildEffects(Fire fire)
        {
            fire.effects = new GameObject("Fire coral fumes");
            fire.effects.transform.SetParent(transform, false);
            fire.effects.transform.position = fire.centre + fire.normal * .02f;
            var orange = fumeOrange; orange.a = .6f;
            var yellow = fumeYellow; yellow.a = .55f;
            // Slow, sparse puffs that swell and thin out: read as toxic, not as fire.
            fire.fumes = Particles(fire, "Fumes", fumeMaterial, fumesPerSecond, new Vector2(3f, 4.5f), new Vector2(.2f, .34f),
                new Vector2(.04f, .09f), orange, yellow, 2.8f);
            var ember = Color.Lerp(fumeOrange, Color.white, .3f);
            fire.embers = Particles(fire, "Embers", emberMaterial, .2f, new Vector2(1.4f, 2.2f), new Vector2(.01f, .022f),
                new Vector2(.08f, .15f), ember, Color.Lerp(fumeYellow, Color.white, .3f), .6f);
        }

        ParticleSystem Particles(Fire fire, string name, Material material, float rate, Vector2 life, Vector2 size, Vector2 rise, Color a, Color b, float grow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(fire.effects.transform, false);
            go.transform.rotation = Quaternion.identity;   // world up, whatever the surface tilt
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.maxParticles = 12;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startSpeed = 0f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);   // each puff picks between the two
            var emission = ps.emission; emission.rateOverTime = rate;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = Mathf.Min(.2f, fireRadius * .4f);
            var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.025f, .025f);
            velocity.y = new ParticleSystem.MinMaxCurve(rise.x, rise.y);
            velocity.z = new ParticleSystem.MinMaxCurve(-.025f, .025f);
            var sizeLife = ps.sizeOverLifetime; sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, .6f), new Keyframe(1, grow)));
            var colorLife = ps.colorOverLifetime; colorLife.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .25f), new GradientAlphaKey(.6f, .6f), new GradientAlphaKey(0, 1) });
            colorLife.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void BuildMaterials()
        {
            var shader = Shader.Find("Sprites/Default");   // always ships; vertex colour and alpha blend
            fumeMaterial = new Material(shader) { name = "Fire coral fumes", mainTexture = Resources.Load<Texture2D>("FireCoralHeat/HeatHaze"), renderQueue = 3051 };
            emberMaterial = new Material(shader) { name = "Fire coral embers", mainTexture = Resources.Load<Texture2D>("FireCoralHeat/Ember"), renderQueue = 3052 };
        }

        void OnDestroy()
        {
            if (fumeMaterial) Destroy(fumeMaterial);
            if (emberMaterial) Destroy(emberMaterial);
        }
    }
}
