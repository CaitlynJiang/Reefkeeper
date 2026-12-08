using System.Collections.Generic;
using Reefkeeper.Corals;
using Reefkeeper.UnderWater;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// Who comes to a picked mucus ball. Warm balls call small fish out of their schools: only those that
    /// are within <see cref="fishRadius"/>, one after another, and never more than <see cref="maxFish"/> at
    /// a time. Glow balls draw light-loving plankton, which brings the manta (<see cref="MantaVisitor"/>).
    /// Also gives planted corals their <see cref="MucusProducer"/> and draws all the glow in one mesh.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public sealed class MucusAttraction : MonoBehaviour
    {
        [Header("Small fish 小鱼")]
        [Tooltip("Only fish this close to the ball notice it (m).\n只有这个距离内的鱼会注意到")] public float fishRadius = 4f;
        [Tooltip("Seconds until the first one notices.")] public float firstDelay = 0.6f;
        [Tooltip("Seconds between one fish noticing and the next (random in this range).\n两条鱼先后被吸引的间隔")] public Vector2 recruitGap = new Vector2(1.4f, 3f);
        [Tooltip("At most this many around one ball. 1 = strictly one at a time.\n同时最多几条")] public int maxFish = 3;
        [Tooltip("A fish is full after this many mouthfuls and swims home.")] public int mouthfulsPerFish = 5;
        [Tooltip("How much of the ball one mouthful takes.")] public float biteSize = 0.03f;

        [Header("Plankton 浮游生物 (glow balls)")]
        public int plankton = 36;
        [Tooltip("How far around the ball it gathers from (m).")] public float planktonRadius = 1.6f;

        public static MucusAttraction Instance { get; private set; }

        readonly List<ReefFishSchool> schools = new List<ReefFishSchool>();
        readonly List<(ReefFishSchool school, int index, float distance)> near = new List<(ReefFishSchool, int, float)>();
        MucusHalos halos;
        float nextScan, nextAdopt;
        CoralPlanting planting;
        MucusBall carried;   // desktop only
        ReefPickupInteractor desktopHand;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        /// <summary>
        /// Scene merges have dropped the scene's copy before, and then no coral ever bore mucus. Any scene with a
        /// coral nursery gets one (and the manta its night behaviour) even if its own is missing.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => Ensure();

        static void Ensure()
        {
            if (!FindAnyObjectByType<CoralPlanting>(FindObjectsInactive.Include)) return;
            if (!FindAnyObjectByType<MucusAttraction>(FindObjectsInactive.Include))
            {
                new GameObject("Mucus attraction 黏液吸引 (added at runtime)").AddComponent<MucusAttraction>();
                Debug.LogWarning("[Mucus] The scene had no MucusAttraction; added one at runtime.");
            }
            foreach (var school in FindObjectsByType<ReefFishSchool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (school.fish != null && school.fish.Length > 0 && school.fish[0] && school.fish[0].name.StartsWith("Manta") && !school.GetComponent<MantaVisitor>())
                {
                    school.gameObject.AddComponent<MantaVisitor>();
                    Debug.LogWarning("[Mucus] The manta had no MantaVisitor; added one at runtime.");
                }
        }

        void OnEnable() { Instance = this; CoralPlanting.CoralPlanted += OnPlanted; }
        void OnDisable() { CoralPlanting.CoralPlanted -= OnPlanted; if (Instance == this) Instance = null; }
        void Start() => halos = new MucusHalos();
        void OnDestroy() => halos?.Dispose();

        static void OnPlanted(CoralNurture coral)
        {
            if (MucusProducer.Makes(coral.species) && !coral.GetComponent<MucusProducer>())
                coral.gameObject.AddComponent<MucusProducer>().species = coral.species;
        }

        void Update()
        {
            DesktopHand();
            // Corals that reached the racks some other way (a restored save, a new planting path) bear mucus too.
            if (Time.time > nextAdopt)
            {
                nextAdopt = Time.time + 2f;
                if (!planting) planting = FindAnyObjectByType<CoralPlanting>();
                if (planting) foreach (var coral in planting.Planted) if (coral) OnPlanted(coral);
            }
            if (MucusBall.All.Count == 0) return;
            if (Time.time > nextScan)
            {
                nextScan = Time.time + 1f;
                schools.Clear();
                schools.AddRange(FindObjectsByType<ReefFishSchool>(FindObjectsSortMode.None));
            }
            foreach (var ball in MucusBall.All)
            {
                if (!ball || ball.Lure != MucusKind.Warm) continue;   // includes glow balls taken by day
                if (ball.Bait) RecruitFor(ball);
                // While it still hangs there, one curious fish shows that fish like it.
                else if (ball.State == MucusBall.Phase.Ripe && !ball.Scouted && Recruit(ball, true)) ball.Scouted = true;
            }
        }

        void RecruitFor(MucusBall ball)
        {
            if (ball.NextRecruit < 0f) ball.NextRecruit = Time.time + firstDelay;
            if (Time.time < ball.NextRecruit || ball.Visitors >= maxFish || ball.Food < 0.1f) return;
            if (Recruit(ball, false)) ball.NextRecruit = Time.time + Random.Range(recruitGap.x, recruitGap.y);
        }

        bool Recruit(MucusBall ball, bool scout)
        {
            near.Clear();
            foreach (var school in schools)
            {
                if (!school || !school.isActiveAndEnabled || school.fish == null) continue;
                for (int i = 0; i < school.fish.Length; i++)
                {
                    var fish = school.fish[i];
                    if (!fish || !fish.gameObject.activeInHierarchy || school.IsBorrowed(i) || !IsSmallFish(fish)) continue;
                    float d = Vector3.Distance(fish.position, ball.Position);
                    if (d <= fishRadius) near.Add((school, i, d));
                }
            }
            if (near.Count == 0) return false;
            // One of the three nearest, so it isn't always the same fish.
            near.Sort((a, b) => a.distance.CompareTo(b.distance));
            var pick = near[Random.Range(0, Mathf.Min(3, near.Count))];
            pick.school.fish[pick.index].gameObject.AddComponent<MucusVisitorFish>().Begin(pick.school, pick.index, ball, scout, this);
            return true;
        }

        static bool IsSmallFish(Transform fish) => Photos.ReefSpecies.FromObjectName(fish.name).StartsWith("Fish");

        void LateUpdate()
        {
            if (MucusBall.All.Count == 0) { if (halos.Any) { halos.Begin(); halos.End(); } return; }
            float night = UnderwaterTimeOfDay.NightGlow;
            halos.Begin();
            foreach (var ball in MucusBall.All)
            {
                if (!ball) continue;
                ball.DrawHalos(halos, night);
                if (ball.Lure == MucusKind.Glow && ball.Bait && night > 0.01f) DrawPlankton(ball, night);
            }
            halos.End();
        }

        void DrawPlankton(MucusBall ball, float night)
        {
            float time = Time.time, gather = Mathf.SmoothStep(0f, 1f, (time - ball.PickedAt) / 7f);
            for (int i = 0; i < plankton; i++)
            {
                float a = i * 2.399f, h = Mathf.Repeat(i * 0.618f, 1f) * 2f - 1f;
                var far = new Vector3(Mathf.Cos(a) * Mathf.Sqrt(1 - h * h), h * 0.6f, Mathf.Sin(a) * Mathf.Sqrt(1 - h * h)) * (planktonRadius * (0.6f + 0.4f * Mathf.Repeat(i * 0.37f, 1f)));
                float spin = time * (0.5f + 0.3f * Mathf.Repeat(i * 0.73f, 1f)) + a;
                var close = new Vector3(Mathf.Cos(spin), Mathf.Sin(time * 0.8f + i) * 0.7f, Mathf.Sin(spin)) * (0.09f + 0.16f * Mathf.Repeat(i * 0.29f, 1f));
                halos.Add(ball.Position + Vector3.Lerp(far, close, gather), 0.009f, new Color(0.45f, 1f, 0.95f),
                    night * ball.Food * Mathf.Lerp(0.2f, 1.1f, gather) * (0.6f + 0.4f * Mathf.Sin(time * 3f + i)));
            }
        }

        // ------------------------------------------------------------------ keyboard and mouse

        // G takes the ball in the middle of the view, G again lets it go (like the corals).
        void DesktopHand()
        {
            var view = Camera.main;
            if (carried && (!carried.Bait || !carried.isSelected)) carried = null;
            if (!view || Keyboard.current == null || Cursor.lockState != CursorLockMode.Locked || ReefToolMenu.BlocksWorldInput) return;
            if (desktopHand && desktopHand.transform.parent != view.transform) Seat(desktopHand.transform, view);
            if (!Keyboard.current.gKey.wasPressedThisFrame) return;
            if (carried) { desktopHand.EndManualInteraction(); carried = null; return; }
            MucusBall best = null; float nearest = 2.5f;
            foreach (var ball in MucusBall.All)
            {
                if (!ball || ball.State != MucusBall.Phase.Ripe && ball.State != MucusBall.Phase.Floating) continue;
                var to = ball.Position - view.transform.position;
                if (to.magnitude > nearest || Vector3.Cross(view.transform.forward, to).magnitude > 0.1f || Vector3.Dot(view.transform.forward, to) < 0) continue;
                best = ball; nearest = to.magnitude;
            }
            if (!best) return;
            if (!desktopHand)
            {
                desktopHand = new GameObject("Mucus desktop hand").AddComponent<ReefPickupInteractor>();
                Seat(desktopHand.transform, view);
            }
            best.useDynamicAttach = false;
            desktopHand.Requested = best;
            desktopHand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)best);
            carried = best;
        }

        static void Seat(Transform hand, Camera view)
        {
            hand.SetParent(view.transform, false);
            hand.localPosition = new Vector3(0.12f, -0.12f, 0.55f);
        }
    }
}
