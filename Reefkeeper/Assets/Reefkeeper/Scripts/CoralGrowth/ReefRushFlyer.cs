using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Lucky's Reef Rush: a flyer pinned by its top edge to the counter under the turntable, its bottom
    /// swaying a little in the water. Picking it up (a pinch, like the instant camera) makes Lucky Cat ask
    /// whether the player wants to race the reef tour; the answers show above her speech bubble
    /// (left pinch = Sure, right pinch = Nah). Letting go sends the flyer back to its pin.
    /// Its pin can be placed in the scene: <see cref="ReefRushFlyerPin"/>.
    /// Sure: Lucky says so, the view fades to black, the player is moved in front of the first scallop and
    /// the <see cref="SwimTour"/> starts. The first lap in a save slot has the tour's cards, arrow and full
    /// rewards; later laps run quietly with <see cref="SwimTour.replayReward"/> per stop.
    /// Nah: "Maybe next time". Created at runtime beside the shop: no scene setup. 巡礁挑战传单。
    /// </summary>
    public sealed class ReefRushFlyer : MonoBehaviour
    {
        const float ChoiceTimeout = 15f, WalkAway = 5f;
        float Width = .21f, Height = .29f;   // 30 % larger than the first 16 x 22 cm
        float swayDegrees = 6f, swaySpeed = .8f;

        /// <summary>
        /// Set once the player has really finished a first (guided) Reef Rush lap from this flyer, in this save
        /// slot. Until then every offer is the first one, however often they said "Nah" or gave up halfway.
        /// Not the swim tour's own Done flag, which older saves may have set before the flyer existed.
        /// </summary>
        public const string FirstLapKey = "Reefkeeper.ReefRush.FirstLapDone";
        public static string FirstLapKeyFor(int slot) => ReefSaveSlots.KeyFor(slot, FirstLapKey);
        static bool FirstLapDone => PlayerPrefs.GetInt(ReefSaveSlots.Key(FirstLapKey), 0) == 1;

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
            if (FindFirstObjectByType<ReefRushFlyer>()) return;
            var shop = FindFirstObjectByType<CoralShop>();
            var tour = FindFirstObjectByType<SwimTour>(FindObjectsInactive.Include);
            if (!shop || !tour) return;
            new GameObject("Reef Rush flyer").AddComponent<ReefRushFlyer>().Init(shop, tour);
        }

        CoralShop shop;
        SwimTour tour;
        ShopCounterItem item;
        Pose home;
        Vector3 customer;
        bool choosing, launching, returning;
        float choiceOpenedAt, swayPhase;
        Font font, boldFont;
        Material paperMaterial;

        static readonly Color Paper = new Color(.99f, .95f, .84f);
        static readonly Color Coral = new Color(.95f, .45f, .40f);
        static readonly Color Mint = new Color(.55f, .92f, .80f);
        static readonly Color Ink = new Color(.12f, .30f, .36f);

        void Init(CoralShop owner, SwimTour reefTour)
        {
            shop = owner; tour = reefTour;
            // The tour now only starts from this flyer (or the journal's tutorial replay).
            tour.startAfterSwimLesson = false;
            tour.startOnDiveWithoutLesson = false;
            tour.introTitle = "Lucky's Reef Rush";
            tour.finishBonus = 5;
            tour.introLine = $"Swim to each glowing scallop: {tour.lapReward} scallops a stop. Ready, set, go!";
            tour.finishTitle = "Reef Rush complete!";
            tour.finishLine = "Grab Lucky's flyer anytime for another lap.";
            tour.finishSpeech = "You did it! Come race again anytime.";
            if (!tour.gameObject.activeSelf) tour.gameObject.SetActive(true);
            SwimTour.Finished += OnTourFinished;
            var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
            font = hud && hud.font ? hud.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            boldFont = hud && hud.boldFont ? hud.boldFont : font;
            StartCoroutine(Setup());
        }

        IEnumerator Setup()
        {
            // The turntable is placed on the counter by LuckyCatProgress once the shop starts.
            Transform turntable = null;
            for (float t = 0; t < 10f && !turntable; t += .25f)
            {
                var player = shop.GetComponentInChildren<VinylPlayer>(true);
                if (player && player.turntableModel && player.turntableModel.gameObject.activeInHierarchy) turntable = player.turntableModel;
                if (!turntable) yield return new WaitForSeconds(.25f);
            }
            var pin = FindFirstObjectByType<ReefRushFlyerPin>(FindObjectsInactive.Include);
            if (pin)
            {
                home = new Pose(pin.transform.position, pin.transform.rotation);
                var pinSize = ReefRushFlyerPin.Upgrade(pin.size);
                Width = pinSize.x; Height = pinSize.y; swayDegrees = pin.swayDegrees; swaySpeed = pin.swaySpeed;
                var c = shop.counterSpot ? shop.counterSpot.position : shop.transform.position;
                customer = Vector3.ProjectOnPlane(-pin.transform.forward, Vector3.up).normalized;
                if (customer.sqrMagnitude < .01f) customer = Vector3.ProjectOnPlane(c - pin.transform.position, Vector3.up).normalized;
            }
            else
            {
                home = PinPose(turntable);
                home.position += Vector3.up * Height * .5f;   // the pin is at the top edge
            }
            swayPhase = Random.Range(0f, 10f);
            Build();
            Debug.Log($"[ReefRush] Flyer pinned at {home.position:F2}" + (turntable ? " under the turntable" : " (no turntable found)"));
        }

        // On the counter's front face, just under the turntable, facing the customer.
        Pose PinPose(Transform turntable)
        {
            var counter = shop.counterSpot ? shop.counterSpot.position : shop.transform.position;
            customer = shop.cat ? Vector3.ProjectOnPlane(counter - shop.cat.transform.position, Vector3.up) : Vector3.zero;
            if (customer.sqrMagnitude < .01f) customer = Vector3.ProjectOnPlane(shop.transform.forward, Vector3.up);
            customer.Normalize();
            Vector3 anchor = counter;
            if (turntable)
            {
                var b = new Bounds(turntable.position, Vector3.zero);
                foreach (var r in turntable.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                anchor = new Vector3(b.center.x, b.min.y - .11f, b.center.z);
            }
            var from = anchor + customer * 1f;
            foreach (var hit in Physics.RaycastAll(from, -customer, 1.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<CharacterController>() || Vector3.Dot(hit.normal, customer) < .5f) continue;
                return new Pose(hit.point + hit.normal * .004f, Quaternion.LookRotation(-hit.normal, Vector3.up));
            }
            return new Pose(anchor + customer * .3f, Quaternion.LookRotation(-customer, Vector3.up));
        }

        // ------------------------------------------------------------------ the flyer

        void Build()
        {
            var go = gameObject;
            go.SetActive(false);
            transform.SetPositionAndRotation(home.position, home.rotation);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Width, Height, .012f);
            box.center = new Vector3(0, -Height * .5f, 0);   // hangs below its pin
            var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Paper";
            Destroy(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(transform, false);
            sheet.transform.localPosition = new Vector3(0, -Height * .5f, 0);
            sheet.transform.localScale = new Vector3(Width, Height, .002f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            paperMaterial = new Material(shader) { name = "Reef Rush flyer paper" };
            paperMaterial.SetColor("_BaseColor", Paper);
            paperMaterial.SetColor("_Color", Paper);
            var paperRenderer = sheet.GetComponent<MeshRenderer>();
            paperRenderer.sharedMaterial = paperMaterial;
            paperRenderer.shadowCastingMode = ShadowCastingMode.Off;
            // A red pin through the top edge.
            var tack = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tack.name = "Pin";
            DestroyImmediate(tack.GetComponent<Collider>());
            tack.transform.SetParent(transform, false);
            // Just above the top edge, overlapping the paper by a few millimetres, clear of the banner text.
            tack.transform.localPosition = new Vector3(0, .003f, -.004f);
            tack.transform.localScale = Vector3.one * .014f;
            var tackMaterial = new Material(shader) { name = "Reef Rush flyer pin" };
            tackMaterial.SetColor("_BaseColor", Coral); tackMaterial.SetColor("_Color", Coral);
            tack.GetComponent<MeshRenderer>().sharedMaterial = tackMaterial;
            BuildPrint();

            item = go.AddComponent<ShopCounterItem>();
            item.price = 0; item.progress = null; item.label = "Reef Rush flyer";
            item.outlineMaterial = shop.outline;
            item.interactionManager = shop.corals ? shop.corals.GetComponent<XRInteractionManager>() : FindFirstObjectByType<XRInteractionManager>();
            item.colliders.Clear();
            item.colliders.Add(box);
            item.selectEntered.AddListener(_ => Taken());
            item.selectExited.AddListener(_ => { if (!launching) StartCoroutine(ReturnHome()); });
            go.SetActive(true);
            item.BuildOutline();
            foreach (var swimmer in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (swimmer) Physics.IgnoreCollision(swimmer, box, true);
        }

        // The printed side faces the customer (-forward).
        void BuildPrint()
        {
            var canvasGo = new GameObject("Print", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(transform, false);
            var rect = (RectTransform)canvasGo.transform;
            rect.sizeDelta = new Vector2(240, 320);
            rect.localScale = Vector3.one * (Width / 240f);
            rect.localPosition = new Vector3(0, -Height * .5f, -.0013f);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

            var band = Box(rect, "Banner", new Vector2(0, 118), new Vector2(240, 84), Coral);
            Label(band.rectTransform, "LUCKY'S", new Vector2(0, 20), new Vector2(230, 30), 22, boldFont, Paper);
            Label(band.rectTransform, "REEF RUSH", new Vector2(0, -12), new Vector2(236, 46), 38, boldFont, Paper);
            Label(rect, "Need more scallops?", new Vector2(0, 46), new Vector2(228, 40), 24, boldFont, Ink);
            var shell = Resources.Load<Texture2D>("EAWelcome/MintScallop");
            if (shell)
            {
                var icon = new GameObject("Scallop", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                icon.transform.SetParent(rect, false);
                icon.texture = shell; icon.raycastTarget = false;
                icon.rectTransform.sizeDelta = new Vector2(84, 84);
                icon.rectTransform.anchoredPosition = new Vector2(0, -20);
            }
            Label(rect, "Swim the reef.\nWin scallops!", new Vector2(0, -92), new Vector2(228, 64), 22, font, Ink);
            Label(rect, "Pinch to join", new Vector2(0, -138), new Vector2(228, 30), 18, boldFont, Coral);
        }

        static Image Box(RectTransform parent, string name, Vector2 at, Vector2 size, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color; image.raycastTarget = false;
            image.rectTransform.sizeDelta = size; image.rectTransform.anchoredPosition = at;
            return image;
        }

        static Text Label(RectTransform parent, string value, Vector2 at, Vector2 size, int pixels, Font f, Color color)
        {
            var text = new GameObject(value, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.text = value; text.font = f; text.fontSize = pixels; text.color = color;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.rectTransform.sizeDelta = size; text.rectTransform.anchoredPosition = at;
            return text;
        }

        IEnumerator ReturnHome()
        {
            returning = true;
            yield return null;   // not from inside the select event
            var t = transform;
            Vector3 from = t.position; Quaternion turn = t.rotation;
            for (float k = 0; k < 1f && item && !item.isSelected; k += Time.deltaTime / .35f)
            {
                float e = Mathf.SmoothStep(0, 1, k);
                t.SetPositionAndRotation(Vector3.Lerp(from, home.position, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * .06f,
                    Quaternion.Slerp(turn, home.rotation, e));
                yield return null;
            }
            if (item && !item.isSelected) t.SetPositionAndRotation(home.position, home.rotation);
            returning = false;
        }

        // The bottom edge drifts out from the counter and back, never into it.
        void Sway()
        {
            if (!item || item.isSelected || returning || launching) return;
            float t = Time.time * swaySpeed + swayPhase;
            float out1 = .5f + .5f * Mathf.Sin(t);
            float flutter = .5f + .5f * Mathf.Sin(t * 2.3f + 1.1f);
            float tilt = swayDegrees * (.75f * out1 + .25f * flutter);
            float twist = swayDegrees * .25f * Mathf.Sin(t * .7f + .4f);
            transform.SetPositionAndRotation(home.position, home.rotation * Quaternion.Euler(tilt, 0f, twist));
        }

        // ------------------------------------------------------------------ Lucky's question

        void Taken()
        {
            if (launching) return;
            if (SwimTour.Running) { shop.Speak("You're already in the Reef Rush! Follow the glowing scallops.", LuckyCat.Mood.Happy, 3.5f); return; }
            if (SwimLesson.Running || choosing) return;
            bool first = !FirstLapDone;
            int each = first ? tour.lapReward : tour.replayReward;
            string scallops = each == 1 ? "1 scallop" : each + " scallops";
            shop.Speak(first
                ? $"Want more scallops? Race around the reef in my Reef Rush! {scallops} for every glowing stop, plus a bonus at the finish!"
                : $"Another lap of the Reef Rush? {scallops} for every stop!", LuckyCat.Mood.Beckon, ChoiceTimeout);
            OpenChoice();
        }

        void OpenChoice()
        {
            choosing = true;
            choiceOpenedAt = Time.time;
            if (!UnityEngine.XR.XRSettings.isDeviceActive) CoralGameplayHUD.SetChoice("Y", "Sure!", "N", "Nah");
            else if (Hands.ReefInput.HandsMode) CoralGameplayHUD.SetChoice("Left pinch", "Sure!", "Right pinch", "Nah", hands: true);
            else CoralGameplayHUD.SetChoice("Left trigger", "Sure!", "Right trigger", "Nah");
        }

        void CloseChoice()
        {
            choosing = false;
            CoralGameplayHUD.ClearChoice();
        }

        void Update()
        {
            Sway();
            // Desktop: G on the flyer under the crosshair, like the shop's other counter items.
            if (!choosing && !launching && item && item.Highlighted && shop.corals && shop.corals.CenterAimMode
                && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) Taken();
            if (!choosing) return;
            var view = Camera.main;
            if (!view) return;
            float far = Vector3.Distance(view.transform.position, home.position);
            if (Time.time - choiceOpenedAt > ChoiceTimeout || far > WalkAway || SwimTour.Running) { CloseChoice(); return; }
            if (Time.time - choiceOpenedAt < .35f) return;   // the pinch that took the flyer is not an answer

            int answer = 0;   // 1 = Sure, 2 = Nah
            if (!UnityEngine.XR.XRSettings.isDeviceActive)
            {
                var keys = Keyboard.current;
                if (keys != null && keys.yKey.wasPressedThisFrame) answer = 1;
                else if (keys != null && keys.nKey.wasPressedThisFrame) answer = 2;
            }
            else if (Hands.ReefInput.HandsMode)
            {
                if (Hands.ReefHands.Get(0).PinchDown) answer = 1;
                else if (Hands.ReefHands.Get(1).PinchDown) answer = 2;
            }
            else
            {
                if (Hands.ReefInput.UseDown(0)) answer = 1;
                else if (Hands.ReefInput.UseDown(1)) answer = 2;
            }
            if (answer == 0) return;
            CloseChoice();
            if (answer == 1) StartCoroutine(Launch(!FirstLapDone));
            else shop.Speak("Maybe next time! Come back anytime.", LuckyCat.Mood.Happy, 3.5f);
        }

        // ------------------------------------------------------------------ off to the first scallop

        IEnumerator Launch(bool firstLap)
        {
            launching = true;
            shop.Speak("Great! Let's get you ready...", LuckyCat.Mood.Happy, 5f);
            yield return new WaitForSecondsRealtime(3.2f);
            if (item && item.isSelected)
                item.interactionManager.CancelInteractableSelection((IXRSelectInteractable)item);
            transform.SetPositionAndRotation(home.position, home.rotation);
            var view = Camera.main;
            var points = tour.GetComponentsInChildren<SwimTourPoint>(true);
            if (view && points.Length > 0)
            {
                var fade = ScreenFade.Create(view);
                yield return fade.To(1f, .5f);
                var start = FindFirstObjectByType<ReefRushStart>(FindObjectsInactive.Include);
                var (eye, yaw, pitch) = start ? AuthoredPose(start.transform) : StartPose(points[0]);
                MovePlayer(view, eye, yaw, pitch);
                yield return new WaitForSecondsRealtime(.35f);
                tour.Begin(quiet: !firstLap);
                points[0].Light();   // already glowing when the view clears
                yield return fade.To(0f, .9f);
                fade.Dispose();
            }
            else Debug.LogWarning("[ReefRush] No camera or tour points; the race cannot start.", this);
            launching = false;
        }

        // The scene's ReefRushStart: its position is the eyes, its forward the way they face.
        static (Vector3, float, float) AuthoredPose(Transform start)
        {
            var f = start.forward;
            return (start.position, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(-f.y, -1f, 1f)) * Mathf.Rad2Deg);
        }

        /// <summary>The automatic start, for the editor menu that places an editable one: eyes, then facing.</summary>
        public static Pose DefaultStart(SwimTourPoint first, Vector3 shop, float height = 4f, float back = 2.2f)
        {
            var centre = first.Centre;
            var dir = Vector3.ProjectOnPlane(shop - centre, Vector3.up);
            dir = dir.sqrMagnitude > .01f ? dir.normalized : Vector3.back;
            var eye = centre + dir * Mathf.Max(back, first.radius + .4f) + Vector3.up * height;
            var env = FindFirstObjectByType<UnderWater.UnderwaterEnvironment>(FindObjectsInactive.Include);
            if (env) eye.y = Mathf.Min(eye.y, env.surfaceY - .8f);
            return new Pose(eye, Quaternion.LookRotation(centre - eye, Vector3.up));
        }

        [Tooltip("Start this high above the first scallop (m), capped below the surface.")]
        public float startHeight = 4f;
        [Tooltip("And this far back from it, horizontally (m), so it sits ahead and below.")]
        public float startBack = 2.2f;

        // Above and a little behind the first stop, facing it, so the glowing shell is ahead and below.
        (Vector3 eye, float yaw, float pitch) StartPose(SwimTourPoint first)
        {
            var env = FindFirstObjectByType<UnderWater.UnderwaterEnvironment>(FindObjectsInactive.Include);
            float surface = env ? env.surfaceY - .8f : float.MaxValue;
            var centre = first.Centre;
            var back = Vector3.ProjectOnPlane(home.position - centre, Vector3.up);
            back = back.sqrMagnitude > .01f ? back.normalized : Vector3.back;
            Vector3 best = Vector3.zero; bool found = false;
            foreach (float height in new[] { startHeight, startHeight * .7f, startHeight * .45f })
            {
                for (int i = 0; i < 8 && !found; i++)
                {
                    var dir = Quaternion.Euler(0, i * 45f, 0) * back;
                    var eye = centre + dir * Mathf.Max(startBack, first.radius + .4f) + Vector3.up * height;
                    eye.y = Mathf.Min(surface, Mathf.Max(eye.y, Ground(eye) + 1.1f));
                    var to = centre - eye;
                    bool blocked = Physics.Raycast(eye, to.normalized, to.magnitude - .3f, ~0, QueryTriggerInteraction.Ignore)
                        || Physics.CheckSphere(eye, .3f, ~0, QueryTriggerInteraction.Ignore);
                    if (best == Vector3.zero) best = eye;
                    if (!blocked) { best = eye; found = true; }
                }
                if (found) break;
            }
            var look = centre - best;
            float flat = new Vector2(look.x, look.z).magnitude;
            return (best, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, Mathf.Atan2(-look.y, Mathf.Max(flat, .01f)) * Mathf.Rad2Deg);
        }

        static float Ground(Vector3 p)
        {
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 30f, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.GetComponentInParent<CharacterController>()) return hit.point.y;
            return p.y - 1.1f;
        }

        // Desktop gets the downward pitch too; a headset's pitch is the player's own head.
        static void MovePlayer(Camera view, Vector3 eye, float yaw, float pitch)
        {
            foreach (var scooter in FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None)) scooter.StopImmediately();
            var desktop = view.GetComponentInParent<DiveMotor>();
            var origin = view.GetComponentInParent<XROrigin>();
            if (desktop) { desktop.ResetDive(); desktop.SetViewAngles(yaw, Mathf.Clamp(pitch, 0f, 70f)); }
            else if (origin) origin.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0, yaw, 0) * Vector3.forward);
            Transform player = desktop ? desktop.transform : origin ? origin.transform : null;
            if (!player) return;
            var controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller && controller.enabled;
            if (controller) controller.enabled = false;
            player.position += eye - view.transform.position;
            if (controller) controller.enabled = wasEnabled;
            var xr = view.GetComponentInParent<ReefXRSwim>();
            if (xr) xr.ClearPropulsionVelocity();
            Physics.SyncTransforms();
        }

        void OnTourFinished(bool quiet)
        {
            if (quiet) return;
            PlayerPrefs.SetInt(ReefSaveSlots.Key(FirstLapKey), 1);
            PlayerPrefs.Save();
        }

        void OnDestroy()
        {
            SwimTour.Finished -= OnTourFinished;
            if (paperMaterial) Destroy(paperMaterial);
            if (choosing) CoralGameplayHUD.ClearChoice();
        }

        /// <summary>A dark curtain over both eyes (a quad just past the near plane) or over the desktop view.</summary>
        sealed class ScreenFade
        {
            Camera view; GameObject quad, overlay; Material material; Image curtain;
            static readonly Color Dark = new Color(.015f, .035f, .045f, 0f);

            public static ScreenFade Create(Camera view)
            {
                var f = new ScreenFade { view = view };
                f.quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                f.quad.name = "Reef Rush fade";
                Destroy(f.quad.GetComponent<Collider>());
                var opening = FindFirstObjectByType<OpeningDiveSequence>(FindObjectsInactive.Include);
                f.material = opening && opening.fadeTemplate ? new Material(opening.fadeTemplate) : new Material(Shader.Find("Sprites/Default"));
                var r = f.quad.GetComponent<MeshRenderer>();
                r.sharedMaterial = f.material; r.shadowCastingMode = ShadowCastingMode.Off;
                f.overlay = new GameObject("Reef Rush desktop fade", typeof(RectTransform), typeof(Canvas));
                var canvas = f.overlay.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = short.MaxValue;
                f.curtain = new GameObject("Curtain", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                f.curtain.transform.SetParent(f.overlay.transform, false);
                f.curtain.raycastTarget = false;
                f.curtain.rectTransform.anchorMin = Vector2.zero; f.curtain.rectTransform.anchorMax = Vector2.one;
                f.curtain.rectTransform.offsetMin = f.curtain.rectTransform.offsetMax = Vector2.zero;
                f.Set(0);
                return f;
            }

            public IEnumerator To(float target, float seconds)
            {
                float from = alpha;
                for (float t = 0; t < seconds; t += Time.unscaledDeltaTime) { Set(Mathf.Lerp(from, target, Mathf.SmoothStep(0, 1, t / seconds))); yield return null; }
                Set(target);
            }

            float alpha;
            void Set(float a)
            {
                alpha = a;
                var c = Dark; c.a = a;
                material.SetColor("_Color", c); material.SetColor("_BaseColor", c);
                curtain.color = c;
                bool xr = UnityEngine.XR.XRSettings.isDeviceActive;
                quad.SetActive(xr && a > .0001f);
                overlay.SetActive(!xr && a > .0001f);
                if (view)
                {
                    float d = view.nearClipPlane + .02f;
                    quad.transform.SetPositionAndRotation(view.transform.position + view.transform.forward * d, view.transform.rotation);
                    quad.transform.localScale = Vector3.one * Mathf.Max(2, d * 12);
                }
            }

            public void Dispose()
            {
                if (quad) Destroy(quad);
                if (overlay) Destroy(overlay);
                if (material) Destroy(material);
            }
        }
    }
}
