using Reefkeeper.Corals;
using Reefkeeper.Creatures;
using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper
{
    /// <summary>
    /// Reef tour after the swim lesson: the <see cref="SwimTourPoint"/> children light up one at a time,
    /// in hierarchy order, each in a spot that calls for one of the lesson's moves. Swimming into one pays
    /// its scallops; the last one (at the tool table) closes the tour with a bonus. A card in front of the
    /// view names the next stop and its swim tip, and an arrow at the edge of the view points to it.
    /// Finished once per save slot. 巡礁挑战：游泳教学结束后依次点亮珊瑚点，最后回到工具台。
    /// </summary>
    [DefaultExecutionOrder(360)]
    public sealed class SwimTour : MonoBehaviour
    {
        public static SwimTour Instance { get; private set; }
        public static bool Running => Instance && Instance.running;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; replayQueued = false; }

        [Tooltip("Start when the swim lesson is completed.\n游泳教学结束后开始")]
        public bool startAfterSwimLesson = true;
        [Tooltip("Also start after the first dive when no swim lesson is shown.\n没有游泳教学时，入水后直接开始")]
        public bool startOnDiveWithoutLesson;
        [Tooltip("Seconds after the lesson (or the dive) before the tour card appears.\n开始前的等待")]
        [Min(0)] public float startDelay = 1.8f;
        [Tooltip("Seconds the intro card shows before the first coral lights up.\n开场卡片时长")]
        [Min(0)] public float introSeconds = 2.5f;
        [Tooltip("Seconds a stop's card stays before it fades (the arrow stays).\n提示卡片显示时长")]
        [Min(1)] public float cardSeconds = 3.5f;
        [Tooltip("Extra scallops for finishing the tour.\n完成奖励")]
        [Min(0)] public int finishBonus = 2;
        [Tooltip("Hide the arrow when the target is within this angle of the view centre.\n目标在视野内时隐藏箭头")]
        [Range(5, 60)] public float arrowHideAngle = 26f;
        public string introTitle = "Reef tour";
        public string introLine = "Glowing scallops lit up around the reef. Swim to each one!";
        public string finishTitle = "Reef tour complete!";
        public string finishLine = "Lucky Cat has a job for you next.";
        [Tooltip("What Lucky Cat says when a full (first) tour ends.\n首次完成时 Lucky 的台词")]
        public string finishSpeech = "Welcome back! You know your way around the reef now.";
        [Tooltip("Repeat laps run without cards or arrow: scallops per stop, no finish bonus.\n重复挑战：每个点的扇贝，无完成奖励")]
        [Min(0)] public int replayReward = 1;
        [Tooltip("First lap: scallops per stop (overrides each stop's own reward; 0 = use the stop's).\n首次挑战每个点的扇贝")]
        [Min(0)] public int lapReward = 3;
        [Tooltip("When a tour starts, the seal pup turns up near the stop by its kelp forest.\n挑战开始时小海豹出现在它那一站附近")]
        public bool sealAtItsStop = true;
        /// <summary>Lucky Cat keeps quiet while a tour runs, so her speech never covers the tour's cards.</summary>
        public static bool MutesLucky => Instance && Instance.running && !Instance.finishing;
        public string replaySpeech = "Nice lap! Come back anytime.";
        [Header("Glow")]
        [Tooltip("Give every stop the same glow colours below (overrides each stop's own).\n所有点统一发光颜色")]
        public bool unifyGlow = true;
        public Color glowA = new Color(1f, .42f, .72f);
        public Color glowB = new Color(1f, .72f, .88f);
        [Tooltip("After a stop is reached, sparks hop over to the next one.\n收集后粒子跳到下一个点")]
        public bool hopToNext = true;
        /// <summary>A repeat lap: no cards, arrow or objective line, and smaller rewards.</summary>
        public bool Quiet { get; private set; }
        /// <summary>Raised when the last stop is reached; the argument says it was a quiet repeat lap.</summary>
        public static event System.Action<bool> Finished;

        const string SaveKey = "Reefkeeper.SwimTour.Done";
        public static string SaveKeyFor(int slot) => ReefSaveSlots.KeyFor(slot, SaveKey);
        static bool replayQueued;
        /// <summary>The journal asked for the tutorial again.</summary>
        public static bool ReplayQueued => replayQueued;

        static readonly Color HintYellow = new Color(.953f, .808f, .388f);
        static readonly Color Cream = new Color(.97f, .93f, .81f);
        static readonly Color Success = new Color(.55f, 1f, .84f);
        const float StillSpeed = .3f;
        const float ArrowRing = 360f; // canvas units from the view centre (about 16 degrees)

        SwimTourPoint[] points = new SwimTourPoint[0];
        int index = -1;
        bool running, finishing;
        float startAt = -1, lightAt = -1, cardUntil, hold;
        // A card waiting for the one on screen to fade out (see ShowCard).
        (string heading, string line, Color color, string note)? pendingCard;
        float pendingAt;
        bool inside;
        bool autoStartChecked;
        ReefScallopReward wallet;
        CoralShop shop;
        OpeningDiveSequence opening;

        Camera view;
        DiveMotor desktop;
        ReefXRSwim xr;
        GameObject ui;
        CanvasGroup cardGroup, arrowGroup;
        RectTransform arrow;
        Text headingLabel, noteLabel, actionLabel, distanceLabel;
        Texture2D arrowTexture;
        Sprite arrowSprite;

        /// <summary>Done earlier in this save slot.</summary>
        public bool Done => PlayerPrefs.GetInt(ReefSaveSlots.Key(SaveKey), 0) == 1;
        public SwimTourPoint Target => running && index >= 0 && index < points.Length ? points[index] : null;
        public int CurrentStop => index;
        public int StopCount => points.Length;
        /// <summary>Objective line for the HUD and palm card; empty when not running.</summary>
        public string Objective => !running || finishing || Quiet ? "" : Target
            ? $"Swim to {Target.title} ({index + 1}/{points.Length})"
            : "Follow the glowing scallops";

        /// <summary>The journal's tutorial toggle: the next lesson ends in the tour even if already done.</summary>
        public static void QueueReplay() => replayQueued = true;

        /// <summary>Stops a running tour and forgets a queued replay.</summary>
        public static void StopTour()
        {
            replayQueued = false;
            if (Instance) Instance.End(false);
        }

        /// <summary>
        /// Debug: forgets that this save finished the tour, brings every shell back and starts again from
        /// the first stop: right away while swimming, otherwise after the swim lesson as on a fresh save.
        /// Returns true when it started right away.
        /// </summary>
        public static bool ResetChallenge()
        {
            replayQueued = false;
            PlayerPrefs.DeleteKey(ReefSaveSlots.Key(SaveKey));
            PlayerPrefs.Save();
            var tour = Instance;
            if (!tour) return false;
            tour.End(false);
            tour.running = false; tour.finishing = false;
            tour.DestroyUI();
            foreach (var p in tour.points) p.ResetDormant();
            bool swimming = !tour.opening || tour.opening.State == OpeningDiveSequence.Phase.Swimming;
            if (!swimming || SwimLesson.Running) return false;
            tour.Begin();
            return true;
        }

        void Awake()
        {
            Instance = this;
            points = GetComponentsInChildren<SwimTourPoint>(true);
            if (unifyGlow) foreach (var p in points) { p.colorA = glowA; p.colorB = glowB; }
        }

        void OnEnable() => SwimLesson.Completed += OnLessonCompleted;
        void OnDisable() => SwimLesson.Completed -= OnLessonCompleted;

        void Start()
        {
            opening = FindFirstObjectByType<OpeningDiveSequence>();
            shop = FindFirstObjectByType<CoralShop>();
            // Shells stay hidden until a tour starts (Lucky's Reef Rush flyer, or the journal's replay).
            foreach (var p in points) if (!running) p.ShowCollected();
            seal = FindFirstObjectByType<SealPup>(FindObjectsInactive.Include);
            if (seal)
            {
                // The stop named for it, else the one closest to its kelp forest.
                float best = 3f;
                foreach (var p in points)
                {
                    if (p.title.ToLowerInvariant().Contains("seal")) { sealStop = p; break; }
                    float d = Vector3.Distance(seal.zone.ClosestPoint(p.Centre), p.Centre);
                    if (d < best) { best = d; sealStop = p; }
                }
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            DestroyUI();
        }

        void OnLessonCompleted()
        {
            if (!startAfterSwimLesson && !replayQueued) return;
            if (Done && !replayQueued) return;
            Begin();
        }

        /// <summary>Starts (or restarts) the tour from the first stop.</summary>
        public void Begin(bool quiet = false)
        {
            replayQueued = false;
            Quiet = quiet;
            if (points.Length == 0) { Debug.LogWarning("[SwimTour] No tour points.", this); return; }
            foreach (var p in points) p.ResetDormant();
            if (sealAtItsStop && seal && sealStop) seal.SpawnNear(SealSpot(System.Array.IndexOf(points, sealStop)));
            running = true; finishing = false;
            index = -1; hold = 0;
            startAt = Time.time + (quiet ? .6f : startDelay);
            lightAt = -1;
        }

        void End(bool completed)
        {
            if (!running) return;
            // Read before clearing running (Target is null once stopped). Collected shells stay gone;
            // only the lit, unreached one goes back to resting.
            running = false; finishing = false;
            // Unreached shells hide again until the next tour.
            if (!completed) foreach (var p in points) if (p && !p.Collected) p.ShowCollected();
            index = -1;
            if (completed)
            {
                PlayerPrefs.SetInt(ReefSaveSlots.Key(SaveKey), 1);
                PlayerPrefs.Save();
            }
            else DestroyUI();
        }

        void Update()
        {
            CheckAutoStart();
            if (!running) return;
            if (!EnsureView()) return;
            float now = Time.time;

            if (startAt >= 0)
            {
                if (now < startAt) { ShowUI(false); return; }
                startAt = -1;
                float wait = ShowCard(introTitle, introLine, HintYellow);
                cardUntil = now + wait + Timing.Hold(introSeconds, introLine);
                lightAt = Quiet ? now : cardUntil;
            }
            if (lightAt >= 0)
            {
                if (now < lightAt) { UpdatePresentation(null); return; }
                lightAt = -1;
                Advance();
            }
            if (finishing)
            {
                UpdatePresentation(null);
                if (now >= cardUntil + 1f) { running = false; finishing = false; DestroyUI(); }
                return;
            }

            var target = Target;
            if (!target) { End(false); return; }
            float distance = Vector3.Distance(view.transform.position, target.Centre);
            bool wasInside = inside;
            inside = distance <= target.radius;
            if (wasInside && !inside && hold > 0) ShowStopCard(target);
            if (inside)
            {
                if (target.holdSeconds <= 0) { Reach(target); return; }
                bool still = Speed() < StillSpeed;
                hold = still ? hold + Time.deltaTime : Mathf.Max(0, hold - Time.deltaTime * 2);
                actionLabel.text = still ? $"Hold still... {Mathf.RoundToInt(100 * Mathf.Clamp01(hold / target.holdSeconds))}%" : StopHint();
                actionLabel.color = still ? Success : Cream;
                cardUntil = Mathf.Max(cardUntil, now + 1f);
                if (hold >= target.holdSeconds) { Reach(target); return; }
            }
            else hold = 0;
            UpdatePresentation(target);
        }

        void CheckAutoStart()
        {
            if (autoStartChecked || !startOnDiveWithoutLesson) return;
            if (!opening) { autoStartChecked = true; return; }
            if (opening.State != OpeningDiveSequence.Phase.Swimming) return;
            autoStartChecked = true;
            if (!running && !Done && !SwimLesson.Running) Begin();
        }

        void Advance()
        {
            index++;
            hold = 0; inside = false;
            if (index >= points.Length) { End(false); return; }
            var target = points[index];
            target.Light();
            ShowStopCard(target);
        }

        void ShowStopCard(SwimTourPoint target)
        {
            SwimLesson.Describe((int)target.move, view, out var moveTitle, out var moveHint);
            string name = target.title.Length > 0 ? char.ToUpperInvariant(target.title[0]) + target.title.Substring(1) : "";
            string heading = $"{index + 1}/{points.Length}   {name}";
            string tip = target.move == SwimTourPoint.Move.None ? "" : $"{moveTitle}: {moveHint}";
            float wait = ShowCard(heading, tip, Cream, target.note);
            cardUntil = Time.time + wait + Timing.Hold(cardSeconds, tip + target.note);
        }

        void Reach(SwimTourPoint target)
        {
            target.Collect();
            bool last = index == points.Length - 1;
            int amount = Quiet ? replayReward : (lapReward > 0 ? lapReward : target.reward) + (last ? finishBonus : 0);
            if (!wallet) wallet = FindFirstObjectByType<ReefScallopReward>();
            if (wallet && amount > 0) wallet.Award(amount, target.Centre);
            if (last)
            {
                string closing = (amount > 0 ? $"+{amount} scallops.  " : "") + finishLine;
                float wait = ShowCard(finishTitle, closing, Success, instant: true);
                cardUntil = Time.time + wait + Timing.Hold(cardSeconds, closing);
                End(true);
                // Keep the card up a little longer; End(true) leaves the UI for the closing card.
                running = true; finishing = true; index = points.Length;
                if (shop) shop.Speak(Quiet ? replaySpeech : finishSpeech, LuckyCat.Mood.Happy, 5f);
                Finished?.Invoke(Quiet);
                return;
            }
            // "Well done!", fade out, an empty pause to get ready, then the next stop fades in.
            // Praise shows at once, as feedback for reaching the stop.
            float shown = ShowCard("Well done!", amount > 0 ? $"+{amount} scallop{(amount == 1 ? "" : "s")}" : "", Success, instant: true);
            cardUntil = Time.time + shown + Timing.wellDoneSeconds;
            lightAt = cardUntil + Timing.stepFadeOutSeconds + Timing.stepGapSeconds;
            // Sparks hop from this shell to the next one and land as it lights up.
            if (hopToNext && index + 1 < points.Length && points[index + 1])
                SwimTourHop.Launch(target.Centre, points[index + 1].Centre, Mathf.Max(.8f, lightAt - Time.time), glowA, glowB);
        }

        SealPup seal;
        SwimTourPoint sealStop;

        // Just past the stop, on the far side from where the player comes in, inside its forest.
        Vector3 SealSpot(int stop)
        {
            var centre = points[stop].Centre;
            var from = stop > 0 && points[stop - 1] ? points[stop - 1].Centre : view ? view.transform.position : centre - Vector3.forward;
            var dir = Vector3.ProjectOnPlane(centre - from, Vector3.up);
            dir = dir.sqrMagnitude > .01f ? dir.normalized : Vector3.forward;
            var spot = centre + dir * 1.5f + Vector3.up * .1f;
            var zone = seal.zone;
            spot.x = Mathf.Clamp(spot.x, zone.min.x + .5f, zone.max.x - .5f);
            spot.z = Mathf.Clamp(spot.z, zone.min.z + .5f, zone.max.z - .5f);
            return spot;
        }

        string StopHint()
        {
            SwimLesson.Describe((int)SwimTourPoint.Move.Stop, view, out var t, out var h);
            return $"{t}: {h}";
        }

        float Speed() => desktop ? desktop.Velocity.magnitude : xr ? xr.Velocity.magnitude : 0f;

        // ------------------------------------------------------------------ presentation

        bool EnsureView()
        {
            var main = Camera.main;
            if (!main) return false;
            if (main == view && ui) return true;
            DestroyUI();
            view = main;
            desktop = view.GetComponentInParent<DiveMotor>();
            xr = view.GetComponentInParent<ReefXRSwim>();
            BuildUI();
            // Rebuilt mid-tour (desktop/headset switch): bring the current stop's card back.
            if (Target && Target.Lit) ShowStopCard(Target);
            return true;
        }

        void UpdatePresentation(SwimTourPoint target)
        {
            bool blocked = DiveCardMock.BlocksControls || ReefToolMenu.Instance && ReefToolMenu.Instance.IsOpen;
            ShowUI(!blocked);
            if (blocked) return;
            float dt = Time.unscaledDeltaTime;
            if (pendingCard.HasValue)
            {
                // Old text fades out, a short gap, then the new card fades in.
                cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, 0, dt / Timing.fadeOutSeconds);
                if (cardGroup.alpha <= 0 && pendingAt < 0) pendingAt = Time.time + Timing.gapSeconds;
                if (pendingAt >= 0 && Time.time >= pendingAt) ApplyPendingCard();
            }
            else
            {
                bool show = Time.time < cardUntil;
                cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, show ? 1 : 0,
                    dt / (show ? Timing.fadeInSeconds : Timing.stepFadeOutSeconds));
            }

            bool showArrow = false;
            if (target)
            {
                var eye = view.transform;
                var toTarget = target.Centre - eye.position;
                float distance = toTarget.magnitude;
                var local = eye.InverseTransformDirection(toTarget);
                float angle = Vector3.Angle(Vector3.forward, local);
                showArrow = angle > arrowHideAngle && distance > target.radius;
                var flat = new Vector2(local.x, local.y);
                // Straight behind: point sideways rather than at an arbitrary direction.
                if (flat.sqrMagnitude < 1e-4f) flat = new Vector2(1, 0);
                flat.Normalize();
                arrow.anchoredPosition = flat * ArrowRing;
                arrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(flat.y, flat.x) * Mathf.Rad2Deg);
                distanceLabel.rectTransform.anchoredPosition = flat * (ArrowRing - 64f);
                distanceLabel.text = $"{Mathf.RoundToInt(distance)} m";
            }
            arrowGroup.alpha = Mathf.MoveTowards(arrowGroup.alpha, showArrow ? 1 : 0, dt * 4f);
        }

        /// <summary>Heading, an optional note row and an action row; empty rows close up.</summary>
        static ReefUITiming Timing => ReefUITiming.Get;

        /// <summary>Shows a card. When another card is on screen it fades out first; returns the seconds until the new one shows.</summary>
        float ShowCard(string heading, string line, Color headingColor, string note = "", bool instant = false)
        {
            if (!headingLabel) return 0;
            pendingCard = null;
            // Same heading (e.g. the stop's card coming back): just update the text.
            if (!instant && cardGroup.alpha > .01f && headingLabel.text != heading)
            {
                pendingCard = (heading, line, headingColor, note);
                pendingAt = -1;
                return cardGroup.alpha * Timing.fadeOutSeconds + Timing.gapSeconds;
            }
            SetCard(heading, line, headingColor, note);
            return 0;
        }

        void ApplyPendingCard()
        {
            var c = pendingCard.Value;
            pendingCard = null;
            SetCard(c.heading, c.line, c.color, c.note);
        }

        void SetCard(string heading, string line, Color headingColor, string note)
        {
            headingLabel.text = heading;
            headingLabel.color = headingColor;
            noteLabel.text = note;
            noteLabel.enabled = note.Length > 0;
            actionLabel.text = line;
            actionLabel.color = Cream;
            actionLabel.enabled = line.Length > 0;
            int rows = 1 + (note.Length > 0 ? 1 : 0) + (line.Length > 0 ? 1 : 0);
            float top = rows == 3 ? 36 : rows == 2 ? 21 : 0;
            headingLabel.rectTransform.anchoredPosition = new Vector2(0, top);
            noteLabel.rectTransform.anchoredPosition = new Vector2(0, top - 36);
            actionLabel.rectTransform.anchoredPosition = new Vector2(0, top - (note.Length > 0 ? 72 : 42));
            ((RectTransform)headingLabel.transform.parent).sizeDelta = new Vector2(760, rows == 3 ? 150 : 112);
            cardGroup.alpha = Mathf.Max(cardGroup.alpha, .01f);
        }

        void ShowUI(bool visible) { if (Quiet) visible = false; if (ui && ui.activeSelf != visible) ui.SetActive(visible); }

        void BuildUI()
        {
            ui = new GameObject("Reef tour guide");
            ui.transform.SetParent(view.transform, false);
            ui.transform.localPosition = new Vector3(0, -.04f, 1.05f);

            var hud = FindFirstObjectByType<CoralGameplayHUD>(FindObjectsInactive.Include);
            var font = hud && hud.font ? hud.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var bold = hud && hud.boldFont ? hud.boldFont : font;

            // Card, in the swim lesson's place and style.
            var card = new GameObject("Tour card", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Image));
            var rect = (RectTransform)card.transform;
            rect.SetParent(ui.transform, false);
            var canvas = card.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = view;
            rect.localPosition = Vector3.down * .23f;
            rect.localScale = Vector3.one * .00085f;
            rect.sizeDelta = new Vector2(760, 112);
            cardGroup = card.GetComponent<CanvasGroup>();
            cardGroup.alpha = 0; cardGroup.blocksRaycasts = false; cardGroup.interactable = false;
            var panel = card.GetComponent<Image>();
            panel.raycastTarget = false;
            panel.color = new Color(.15f, .22f, .28f, .94f);
            if (hud && hud.panel) { panel.sprite = hud.panel; panel.type = Image.Type.Sliced; panel.pixelsPerUnitMultiplier = 2; }
            headingLabel = SwimLesson.CardLabel(rect, "Stop", 21, 44, 32, bold, HintYellow);
            noteLabel = SwimLesson.CardLabel(rect, "Note", -15, 34, 23, font, new Color(.80f, .90f, .90f));
            actionLabel = SwimLesson.CardLabel(rect, "Tip", -21, 40, 25, font, Cream);
            headingLabel.alignment = noteLabel.alignment = actionLabel.alignment = TextAnchor.MiddleCenter;
            actionLabel.resizeTextForBestFit = true; actionLabel.resizeTextMinSize = 18; actionLabel.resizeTextMaxSize = 25;

            // Arrow at the edge of the view towards an off-screen target.
            var guide = new GameObject("Tour arrow", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            var guideRect = (RectTransform)guide.transform;
            guideRect.SetParent(ui.transform, false);
            guideRect.localPosition = new Vector3(0, .04f, 0);
            guideRect.localScale = Vector3.one * .00085f;
            guideRect.sizeDelta = new Vector2(10, 10);
            var guideCanvas = guide.GetComponent<Canvas>();
            guideCanvas.renderMode = RenderMode.WorldSpace;
            guideCanvas.worldCamera = view;
            arrowGroup = guide.GetComponent<CanvasGroup>();
            arrowGroup.alpha = 0; arrowGroup.blocksRaycasts = false; arrowGroup.interactable = false;
            if (!arrowSprite) BuildArrowSprite();
            var arrowImage = new GameObject("Arrow", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            arrow = arrowImage.rectTransform;
            arrow.SetParent(guideRect, false);
            arrow.sizeDelta = new Vector2(84, 84);
            arrowImage.sprite = arrowSprite;
            arrowImage.color = HintYellow;
            arrowImage.raycastTarget = false;
            var shadow = arrowImage.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, .04f, .05f, .45f);
            shadow.effectDistance = new Vector2(0, -3);
            distanceLabel = SwimLesson.CardLabel(guideRect, "Distance", 0, 40, 26, bold, Cream);
            var distanceRect = distanceLabel.rectTransform;
            distanceRect.anchorMin = distanceRect.anchorMax = new Vector2(.5f, .5f);
            distanceRect.sizeDelta = new Vector2(120, 40);
            distanceLabel.alignment = TextAnchor.MiddleCenter;
        }

        void BuildArrowSprite()
        {
            const int size = 64, samples = 4;
            arrowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Tour arrow", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < samples; sy++)
                        for (int sx = 0; sx < samples; sx++)
                        {
                            // An arrowhead pointing right, with a notch at the back.
                            float px = x + (sx + .5f) / samples, py = Mathf.Abs(y + (sy + .5f) / samples - size * .5f);
                            if (px <= 58 && px >= 10 + py * .55f && py <= (58 - px) * .62f) inside++;
                        }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * inside / (samples * samples)));
                }
            arrowTexture.SetPixels32(pixels);
            arrowTexture.Apply(false, true);
            arrowSprite = Sprite.Create(arrowTexture, new Rect(0, 0, size, size), Vector2.one * .5f, 100);
        }

        void DestroyUI()
        {
            if (ui) Destroy(ui);
            ui = null;
        }
    }
}
