using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Lucky Cat's coral shop. Aim at the cat and press G (desktop), or point a controller ray at it
    /// and press that hand's Grip, or touch it with a controller, to talk.
    /// With <see cref="sellFromCart"/> (default) corals are on display in the wheelbarrow
    /// (<see cref="CoralCart"/>): look at or point at one to see its price, grab it to buy it.
    /// Otherwise the cat hands over a random coral from the stock, at its smallest stage.
    /// </summary>
    [DefaultExecutionOrder(115)]
    public sealed class CoralShop : MonoBehaviour
    {
        public LuckyCat cat;
        [Tooltip("The cat's aim/touch collider.")] public Collider catCollider;
        public ReefWorkshop workshop;
        public ReefCoralPickup corals;
        [Tooltip("Corals the cart offers (growth prefabs).")] public CoralGrowth[] stock = new CoralGrowth[0];
        public Material outline;
        public float reach = 4f;
        [Tooltip("With real controllers: how close a hand must come to the cat (m).")]
        public float touchReach = 0.35f;
        public float lineSeconds = 3.5f;
        [Header("Nearby wallet")]
        [Tooltip("Keep the existing scallop balance visible within this distance of the counter (m). Zero disables it.")]
        [Min(0)] public float walletRadius = 5.5f;
        [Tooltip("Extra distance before hiding the wallet, to prevent flicker at the boundary (m).")]
        [Min(0)] public float walletExitMargin = .75f;
        [Tooltip("With real controllers: how far a controller ray reaches the cat (m).")]
        public float rayReach = 8f;
        [SerializeField] AudioClip purrMeow, shortMeow;
        [Tooltip("VR: where the cat sets a coral down on the counter for the player to pick up.\nVR 珊瑚放在柜台上的位置")]
        public Transform counterSpot;
        [Tooltip("Optional camera gift spawn pose. Move this scene marker to adjust where the camera appears.")]
        public Transform cameraGiftSpawn;
        [Tooltip("Sell corals on display in the wheelbarrow (look or point to see the price, grab to buy) instead of the cat handing one over.\n小车展示售卖")]
        public bool sellFromCart = true;
        /// <summary>The wheelbarrow display, when selling from the cart.</summary>
        public CoralCart Cart { get; private set; }
        /// <summary>Camera gift and photo rewards, with the vinyl shop available from the start.</summary>
        public LuckyCatProgress Progress { get; private set; }
        /// <summary>Raised each time the player talks to the cat.</summary>
        public event System.Action Talked;

        public bool AimingCat { get; private set; }
        /// <summary>The cat has handed over the dive journal and waits for the player to open and close it.</summary>
        public bool AwaitingJournal { get; private set; }
        /// <summary>Button that opens the journal on the current setup.</summary>
        public static string JournalKey => UnityEngine.XR.XRSettings.isDeviceActive ? "Y" : "J";
        /// <summary>How to open the journal on the current setup, as an instruction.</summary>
        static string OpenJournal => Hands.ReefInput.HandsMode ? "Turn your left palm up and tap Journal" : $"Press {JournalKey}";
        /// <summary>Screen hint while the handed-over journal is still unopened.</summary>
        public string JournalPrompt => AwaitingJournal && DiveCardMock.Instance && !DiveCardMock.Instance.IsOpen
            ? "[[TODO L069]]" : "";
        public string Prompt => AimingCat ? (corals.Held ? "Plant your coral first"
            : aimingHand >= 0 && Hands.ReefInput.HandsMode ? "Pinch to talk to Lucky Cat" : "Talk to Lucky Cat") : "";
        public string PromptKey => !AimingCat || corals.Held || aimingHand >= 0 && Hands.ReefInput.HandsMode ? ""
            : aimingHand == 0 ? "quest_grip_left" : aimingHand == 1 ? "quest_grip_right" : "keyboard_g";
        /// <summary>What the cat is saying, empty when quiet.</summary>
        public string Line => Time.time < lineUntil ? line : "";
        /// <summary>VR: the coral waiting on the counter (or being carried to a spot), until it is planted.</summary>
        public ReefCoralFragment CounterCoral => counterCoral;
        /// <summary>VR: hint for the coral on the counter, empty when none applies.</summary>
        public string CounterPrompt => !counterCoral ? ""
            : counterCoral.isSelected ? "[[TODO L070]]"
            : counterCoral.isHovered ? (Hands.ReefInput.HandsMode ? "Pinch or make a fist to pick up coral" : "Hold grip to pick up coral")
            : "";
        public bool Automated { get; set; }

        readonly RaycastHit[] hits = new RaycastHit[32];
        // Index 0 = left, 1 = right.
        int aimingHand = -1;
        CoralPlanting planting;
        ReefCoralFragment counterCoral;
        bool journalSeenOpen;
        bool cartLineSaid;
        /// <summary>Headset with real hands or controllers: corals go on the counter instead of into the hand.</summary>
        bool CounterHandover => counterSpot && workshop.xrGroup.activeSelf && !corals.CenterAimMode;
        string line = "";
        float lineUntil, nextTouch;
        Coroutine mood;
        AudioSource meowSource;

        void Awake()
        {
            if (cat && (purrMeow || shortMeow))
            {
                meowSource = cat.gameObject.AddComponent<AudioSource>();
                meowSource.playOnAwake = false;
                meowSource.spatialBlend = 1f;
                meowSource.dopplerLevel = 0f;
            }
        }

        void Start()
        {
            // With the tutorial running, the journal is the cat's to hand over (see Talk).
            planting = FindFirstObjectByType<CoralPlanting>();
#if REEF_JOURNAL_HANDOVER   // retired: the dive card is now a debug tool (Reefkeeper > Build options)
            if (planting && DiveCardMock.Instance) DiveCardMock.Instance.Available = false;
#endif
            // A counter coral let go away from a planting spot goes back on the counter.
            corals.ReturnOnRelease = fragment =>
            {
                if (!fragment) return false;
                if (fragment == counterCoral) { PutOnCounter(fragment); return true; }
                // A coral bought from the cart stays where it is let go, like the brush.
                if (fragment.leaveWhereReleased && !corals.CenterAimMode)
                {
                    foreach (var c in fragment.colliders) if (c) c.isTrigger = false;
                    CoralCart.IgnoreBodies(fragment);
                    return true;
                }
                return false;
            };
            var cartSocket = sellFromCart ? transform.Find("Cart 珊瑚推车 (empty)") : null;
            bool hasRecords = cat && counterSpot && workshop;
            if (cartSocket || hasRecords)
            {
                var sales = gameObject.AddComponent<CoralCart>();
                sales.Initialize(this, cartSocket);
                if (cartSocket) Cart = sales;
                if (hasRecords) VinylPlayer.Install(this, sales);
                if (hasRecords)
                {
                    Progress = gameObject.AddComponent<LuckyCatProgress>();
                    Progress.Initialize(this);
                }
            }
        }

        void OnDestroy() { if (corals) corals.ReturnOnRelease = null; }

        void PutOnCounter(ReefCoralFragment fragment)
        {
            fragment.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            fragment.transform.SetPositionAndRotation(counterSpot.position, Quaternion.Euler(0, counterSpot.eulerAngles.y, 0));
            // Held corals turn their colliders into triggers; on the counter they are solid again so hands find them.
            foreach (var c in fragment.colliders) if (c) c.isTrigger = false;
        }

        void Update()
        {
            AimingCat = false; aimingHand = -1;
            // Runs before the input block below: the open journal blocks world input.
            if (AwaitingJournal && DiveCardMock.Instance)
            {
                if (DiveCardMock.Instance.IsOpen) journalSeenOpen = true;
                else if (journalSeenOpen && !DiveCardMock.BlocksControls)
                {
                    AwaitingJournal = false; journalSeenOpen = false;
                    if (Cart) Say("[[TODO L006]]", LuckyCat.Mood.Beckon, 5f);
                    else GiveCoral("[[TODO L007]] ");
                }
            }
            if (ReefToolMenu.BlocksWorldInput) return;
            bool canAct = Automated || corals.Automated || workshop.xrGroup.activeSelf || Cursor.lockState == CursorLockMode.Locked;
            if (!canAct || !corals.View) return;
            if (corals.CenterAimMode)
            {
                var view = corals.View.transform;
                AimingCat = RayHitsCat(new Ray(view.position, view.forward), reach);
                if (AimingCat && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) Talk();
            }
            else if (workshop.xrGroup.activeSelf)
            {
                // Point a controller or hand ray at the cat and press Grip (controller) or pinch (hand).
                // Both rays may be on the cat; the hand that presses is the one that talks.
                for (int i = 0; i < 2; i++)
                {
                    var origin = Hands.ReefInput.PointerRay(i);
                    if (!origin) continue;
                    if (!RayHitsCat(new Ray(origin.position, origin.forward), rayReach)) continue;
                    if (!AimingCat) { AimingCat = true; aimingHand = i; }
                    if (Hands.ReefInput.TalkDown(i)) { aimingHand = i; nextTouch = Time.time + 2f; Talk(); break; }
                }
                // Or reach out and touch the cat.
                if (Time.time >= nextTouch)
                    for (int i = 0; i < 2; i++)
                        if (Hands.ReefInput.TryGetPosition(i, out var at) &&
                            Vector3.Distance(catCollider.ClosestPoint(at), at) <= touchReach)
                        { nextTouch = Time.time + 2f; Talk(); break; }
            }
        }

        bool RayHitsCat(Ray ray, float distance)
        {
            int count = Physics.RaycastNonAlloc(ray, hits, distance, ~0, QueryTriggerInteraction.Collide);
            float nearest = float.PositiveInfinity; Collider first = null;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                if (corals.Held && c.transform.IsChildOf(corals.Held.transform)) continue;
                if (c.isTrigger && c != catCollider) continue;
                if (hits[i].distance < nearest) { nearest = hits[i].distance; first = c; }
            }
            return first == catCollider;
        }

        /// <summary>
        /// Talks to the cat. In the tutorial: before three spots are clean the cat asks for that;
        /// the first talk after hands over the dive journal, and closing the journal brings the
        /// first coral. Otherwise hands the player a random coral. Returns it, or null.
        /// </summary>
        public ReefCoralFragment Talk()
        {
            Talked?.Invoke();
#if REEF_JOURNAL_HANDOVER   // retired journal hand-over in the tutorial; the tutorial has changed
            var journal = DiveCardMock.Instance;
            if (journal && !journal.Available && planting)
            {
                if (!planting.ClearedFirstSpots)
                {
                    Say(Cart ? "[[TODO L002]]"
                        : "[[TODO L003]]", LuckyCat.Mood.Beckon, Cart ? 6f : 0f);
                    return null;
                }
                journal.Available = true;
                if (ReefBuildOptions.DiveCard)
                {
                    AwaitingJournal = true; journalSeenOpen = false;
                    Say("[[TODO L004]]", LuckyCat.Mood.Happy, 6f);
                    return null;
                }
                // No dive card in this build: straight on to the first coral, as if it had been opened and closed.
                if (Cart) { Say("[[TODO L006]]", LuckyCat.Mood.Beckon, 5f); return null; }
                return GiveCoral("[[TODO L007]] ");
            }
            if (AwaitingJournal)
            {
                Say("[[TODO L005]]", LuckyCat.Mood.Beckon);
                return null;
            }
#endif
            if (corals.Held)
            {
                Say("Plant that one first, then come back!", LuckyCat.Mood.Beckon);
                return null;
            }
            if (counterCoral)
            {
                Say("[[TODO L012]]", LuckyCat.Mood.Beckon);
                return null;
            }
            if (Cart)
            {
                if (Progress && Progress.TalkLine(out var story, out var face)) { Say(story, face, 5f); return null; }
                // First time: where the corals are and how to see a price; after that, a short line.
                Say(cartLineSaid ? "The cart's all stocked. Pick one you like!"
                    : "Fresh corals in my cart, right beside me! Get close for a price tag.", LuckyCat.Mood.Beckon);
                cartLineSaid = true;
                return null;
            }
            return GiveCoral("");
        }

        ReefCoralFragment GiveCoral(string intro)
        {
            if (corals.Held || counterCoral) return null;
            var prefab = stock[Random.Range(0, stock.Length)];
            var coral = Instantiate(prefab, corals.hand.transform.position, Quaternion.identity);
            string species = CoralRules.Species(prefab.gameObject);
            coral.name = species;
            coral.SetStage(0, false);
            var fragment = CoralSeating.MakePickable(coral, corals, outline, corals.GetComponent<XRInteractionManager>());
            if (CounterHandover)
            {
                // Headset: set it on the counter; the player picks it up like a tool and plants it.
                PutOnCounter(fragment);
                counterCoral = fragment;
                Say($"{intro}[[TODO L013]]", LuckyCat.Mood.Happy, 5f);
                return fragment;
            }
            corals.Give(fragment);
            Say($"{intro}[[TODO L014]]", LuckyCat.Mood.Happy);
            return fragment;
        }

        /// <summary>A coral was bought from the cart.</summary>
        public void Sold(string species, int price)
        {
            Say($"A {CoralRules.DisplayName(species)}, {price} scallops. Thank you! {CoralRules.Needs(species)}.", LuckyCat.Mood.Happy, 4f);
        }

        /// <summary>The player tried to take a coral they can't afford.</summary>
        public void TooExpensive(string species, int price, int balance)
        {
            int missing = price - balance;
            Say($"The {CoralRules.DisplayName(species)} is {price} scallops. {missing} more! Clean algae on the rack to earn some.", LuckyCat.Mood.Sad, 4f);
        }

        /// <summary>The cat says something (speech bubble, meow and mood).</summary>
        public void Speak(string text, LuckyCat.Mood face, float seconds = 0) => Say(text, face, seconds);

        void Say(string text, LuckyCat.Mood face, float seconds = 0)
        {
            if (SwimTour.MutesLucky) return;   // the tour's cards would overlap the speech
            // Long enough to read (ReefUITiming), plus time for the previous line to fade out first.
            var timing = ReefUITiming.Get;
            line = text; lineUntil = Time.time + timing.Hold(seconds > 0 ? seconds : lineSeconds, text) + timing.SwapSeconds;
            if (!cat) return;
            if (meowSource)
            {
                bool playPurr = purrMeow && (!shortMeow || Random.value < 0.5f);
                meowSource.clip = playPurr ? purrMeow : shortMeow;
                meowSource.volume = playPurr ? 0.8f : 0.55f;
                meowSource.Play();
            }
            if (mood != null) StopCoroutine(mood);
            mood = StartCoroutine(Mood(face));
        }

        IEnumerator Mood(LuckyCat.Mood face)
        {
            cat.Play(face);
            yield return new WaitForSeconds(2f);
            cat.Play(LuckyCat.Mood.Idle);
        }
    }
}
