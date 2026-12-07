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
    /// Lucky's Reef Rush: a small flyer pinned to the counter under the turntable. Picking it up (a pinch,
    /// like the instant camera) makes Lucky Cat ask whether the player wants to race the reef tour, with
    /// "Sure!" / "Nah" buttons; letting go sends the flyer back to its pin.
    /// Sure: Lucky says so, the view fades to black, the player is moved in front of the first scallop and
    /// the <see cref="SwimTour"/> starts. The first lap in a save slot has the tour's cards, arrow and full
    /// rewards; later laps run quietly with <see cref="SwimTour.replayReward"/> per stop.
    /// Nah: "Maybe next time". Created at runtime beside the shop: no scene setup. 巡礁挑战传单。
    /// </summary>
    public sealed class ReefRushFlyer : MonoBehaviour
    {
        const float Width = .12f, Height = .16f;                 // metres, about A6
        const float ChoiceTimeout = 15f, WalkAway = 5f;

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
        bool choosing, launching;
        float choiceOpenedAt;
        GameObject choiceUI;
        RectTransform sureButton, nahButton;
        Image sureImage, nahImage;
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
            home = PinPose(turntable);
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
            var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Paper";
            Destroy(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(transform, false);
            sheet.transform.localScale = new Vector3(Width, Height, .002f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            paperMaterial = new Material(shader) { name = "Reef Rush flyer paper" };
            paperMaterial.SetColor("_BaseColor", Paper);
            paperMaterial.SetColor("_Color", Paper);
            var paperRenderer = sheet.GetComponent<MeshRenderer>();
            paperRenderer.sharedMaterial = paperMaterial;
            paperRenderer.shadowCastingMode = ShadowCastingMode.Off;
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
            rect.localPosition = new Vector3(0, 0, -.0013f);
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
        }

        // ------------------------------------------------------------------ Lucky's question

        void Taken()
        {
            if (launching) return;
            if (SwimTour.Running) { shop.Speak("You're already in the Reef Rush! Follow the glowing scallops.", LuckyCat.Mood.Happy, 3.5f); return; }
            if (SwimLesson.Running || choosing) return;
            bool first = !tour.Done;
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
            if (!choiceUI) BuildChoice();
            choiceUI.SetActive(true);
            PlaceChoice();
        }

        void CloseChoice()
        {
            choosing = false;
            if (choiceUI) choiceUI.SetActive(false);
        }

        void BuildChoice()
        {
            choiceUI = new GameObject("Reef Rush choice", typeof(RectTransform), typeof(Canvas));
            var rect = (RectTransform)choiceUI.transform;
            rect.sizeDelta = new Vector2(420, 120);
            rect.localScale = Vector3.one * .0007f;     // about 29 x 8 cm
            var canvas = choiceUI.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 900;
            sureImage = Box(rect, "Sure", new Vector2(-105, 0), new Vector2(190, 92), Mint);
            sureButton = sureImage.rectTransform;
            Label(sureButton, "Sure!", Vector2.zero, new Vector2(186, 88), 40, boldFont, Ink);
            nahImage = Box(rect, "Nah", new Vector2(105, 0), new Vector2(190, 92), Paper);
            nahButton = nahImage.rectTransform;
            Label(nahButton, "Nah", Vector2.zero, new Vector2(186, 88), 40, boldFont, Ink);
        }

        // Above the counter, between the cat and the player, turned to the player's eyes.
        void PlaceChoice()
        {
            var view = Camera.main;
            if (!view || !choiceUI) return;
            var pos = home.position + Vector3.up * .42f + customer * .35f;
            var away = pos - view.transform.position;
            choiceUI.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(away.sqrMagnitude > 1e-4f ? away : customer * -1f, Vector3.up));
        }

        void Update()
        {
            // Desktop: G on the flyer under the crosshair, like the shop's other counter items.
            if (!choosing && !launching && item && item.Highlighted && shop.corals && shop.corals.CenterAimMode
                && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) Taken();
            if (!choosing) return;
            var view = Camera.main;
            if (!view) return;
            PlaceChoice();
            float far = Vector3.Distance(view.transform.position, home.position);
            if (Time.time - choiceOpenedAt > ChoiceTimeout || far > WalkAway || SwimTour.Running) { CloseChoice(); return; }

            int hover = 0;
            bool press = false;
            bool armed = Time.time - choiceOpenedAt > .35f;   // the pinch that took the flyer is not an answer
            // Controller rays and hand pinch rays.
            for (int i = 0; i < 2; i++)
            {
                var origin = Hands.ReefInput.RayOrigin(i);
                if (!origin || Hands.ReefInput.HandBusy(i)) continue;
                int hit = Hit(new Ray(origin.position, origin.forward));
                if (hit == 0) continue;
                hover = hit;
                if (armed && Hands.ReefInput.UseDown(i)) press = true;
            }
            // Bare fingertips pressing a button.
            if (Hands.ReefInput.HandsMode)
                for (int i = 0; i < 2 && !press; i++)
                {
                    var hand = Hands.ReefHands.Get(i);
                    if (!hand.Tracked || Hands.ReefInput.HandBusy(i)) continue;
                    var tip = view.transform.parent ? view.transform.parent.TransformPoint(hand.IndexTip.position) : hand.IndexTip.position;
                    int touched = Touch(tip);
                    if (touched != 0) { hover = touched; press = armed; }
                }
            // Desktop: click the button the cursor (or the screen centre) points at, or press Y / N.
            if (!UnityEngine.XR.XRSettings.isDeviceActive)
            {
                var mouse = Mouse.current;
                Vector2 at = Cursor.lockState == CursorLockMode.Locked || mouse == null
                    ? new Vector2(Screen.width * .5f, Screen.height * .5f) : mouse.position.ReadValue();
                int hit = Hit(view.ScreenPointToRay(at));
                if (hit != 0) { hover = hit; if (armed && mouse != null && mouse.leftButton.wasPressedThisFrame) press = true; }
                var keys = Keyboard.current;
                if (armed && keys != null)
                {
                    if (keys.yKey.wasPressedThisFrame) { hover = 1; press = true; }
                    else if (keys.nKey.wasPressedThisFrame) { hover = 2; press = true; }
                }
            }
            sureImage.color = hover == 1 ? Color.Lerp(Mint, Color.white, .45f) : Mint;
            nahImage.color = hover == 2 ? Color.Lerp(Paper, Color.white, .6f) : Paper;
            if (!press || hover == 0) return;
            CloseChoice();
            if (hover == 1) StartCoroutine(Launch(!tour.Done));
            else shop.Speak("Maybe next time! Come back anytime.", LuckyCat.Mood.Happy, 3.5f);
        }

        int Hit(Ray ray)
        {
            if (Inside(sureButton, ray)) return 1;
            return Inside(nahButton, ray) ? 2 : 0;
        }

        static bool Inside(RectTransform rect, Ray ray) =>
            rect && new Plane(rect.forward, rect.position).Raycast(ray, out float d) && d < 8f
            && rect.rect.Contains(rect.InverseTransformPoint(ray.GetPoint(d)));

        int Touch(Vector3 tip)
        {
            foreach (var (rect, id) in new[] { (sureButton, 1), (nahButton, 2) })
            {
                var local = rect.InverseTransformPoint(tip);
                float depth = Vector3.Dot(tip - rect.position, rect.forward);
                if (Mathf.Abs(depth) < .03f && rect.rect.Contains((Vector2)local)) return id;
            }
            return 0;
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
                var (eye, yaw, pitch) = StartPose(points[0]);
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

        void OnDestroy()
        {
            if (paperMaterial) Destroy(paperMaterial);
            if (choiceUI) Destroy(choiceUI);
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
