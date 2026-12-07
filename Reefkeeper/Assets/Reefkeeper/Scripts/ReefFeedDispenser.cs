using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>Physical fertilizer. Only emitted pellets that hit a ready, clean coral count.</summary>
    [SelectionBase] // Scene-view selection moves the grab body together with its visible model.
    [DefaultExecutionOrder(115)]
    public sealed class ReefFeedDispenser : XRGrabInteractable
    {
        public ReefWorkshop workshop;
        public ReefFeedRefill refill;
        public CoralPlanting planting;
        public Transform visual, nozzle, flap;
        public Material pelletMaterial, meterMaterial;
        public Mesh pelletMesh;
        public int capacity = 60, pelletsPerDose = 6;
        [Min(0f), Tooltip("Extra feeding tolerance around each planted coral, in metres. Does not enlarge physical colliders.")]
        public float feedingPadding = .08f;
        public float pelletsPerSecond = 10f, pourAngle = 65f;
        [Min(.01f)] public float hookSnapRadius = .22f;
        const float HookHoldSeconds = .16f;
        const float HookExitMargin = .05f;
        public float Remaining { get; private set; } = 1f;
        public bool Empty => remaining <= 0;
        public bool Pouring { get; private set; }
        public bool Held => isSelected;
        public ReefCargoDock CargoDock { get; internal set; }
        public int PelletsRemaining => remaining;
        public int EmptyFeedbackCount { get; private set; }
        public bool DesktopHeld => desktopHand && desktopHand.Holding && isSelected;
        public bool Automated { get; set; }
        public bool Consumed { get; private set; }
        public Material shopOutlineMaterial;
        static readonly HashSet<ReefFeedDispenser> heldBoxes = new HashSet<ReefFeedDispenser>();
        public static bool AnyHeld => heldBoxes.Any(item => item && item.Held && !item.Consumed);
        readonly List<MeshRenderer> shopOutlines = new List<MeshRenderer>();

        struct Pellet { public Transform visual; public Vector3 velocity; public float life; }
        struct Dose { public int stage, count; }
        readonly Pellet[] pellets = new Pellet[64];
        readonly RaycastHit[] hits = new RaycastHit[48];
        readonly Dictionary<CoralNurture, Dose> doses = new Dictionary<CoralNurture, Dose>();
        ReefFeedDesktopInteractor desktopHand;
        ReefCoralPickup coralPickup;
        Rigidbody body;
        Transform pelletRoot, meter;
        RectTransform meterFill;
        Canvas meterCanvas;
        Quaternion flapClosed;
        Vector3 visualRest;
        int remaining, nextPellet;
        float emission, shakeLeft, emptyRetryAt;
        bool wasAttempting, focused = true, selectionActive;
        ReefCargoDock takenFromHook, nearbyHook;
        IXRSelectInteractor waitForRelease;
        float nearHookSince;

        protected override void Awake()
        {
            base.Awake();
            body = GetComponent<Rigidbody>();
            coralPickup = workshop.GetComponent<ReefCoralPickup>();
            ReefUnderwaterThrow.Install(this);
            remaining = Mathf.Max(1, capacity);
            visualRest = visual.localPosition;
            flapClosed = flap ? flap.localRotation : Quaternion.identity;
            var hand = new GameObject("Feed desktop hand");
            hand.transform.SetParent(workshop.transform, false);
            desktopHand = hand.AddComponent<ReefFeedDesktopInteractor>();
            desktopHand.interactionManager = interactionManager;
            BuildPellets(); BuildMeter();
        }

        protected override void AddDefaultSingleGrabTransformer()
        {
            base.AddDefaultSingleGrabTransformer();
            var pose = GetComponent<ReefFeedHandPose>();
            if (!pose) pose = gameObject.AddComponent<ReefFeedHandPose>();
            AddSingleGrabTransformer(pose);
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !Consumed && !ReferenceEquals(interactor, waitForRelease) && (!refill || refill.CanTake(this)) &&
            (!ReefToolMenu.BlocksWorldInput || isSelected) &&
            (!ReefInput.TryGetBareHand(interactor, out int hand) || ReefHands.Get(hand).Pinch) &&
            (isSelected || !coralPickup || !coralPickup.CenterAimMode || ReferenceEquals(interactor, desktopHand)) && base.IsSelectableBy(interactor);

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            !Consumed && !ReefToolMenu.BlocksWorldInput && base.IsHoverableBy(interactor);

        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            takenFromHook = CargoDock;
            nearbyHook = null;
            if (CargoDock) CargoDock.Release();
            base.OnSelectEntering(args);
        }
        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (refill && !refill.OnTaken(this))
            {
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
                return;
            }
            selectionActive = true;
            workshop.ReleaseHeldTools(this);
            coralPickup.ClearHeld();
            foreach (var c in colliders) c.isTrigger = true;
            heldBoxes.Add(this);
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            bool placed = selectionActive && !args.isCanceled;
            selectionActive = false;
            base.OnSelectExited(args);
            foreach (var c in colliders) c.isTrigger = false;
            Pouring = false; emission = 0; wasAttempting = false;
            heldBoxes.Remove(this);
            nearbyHook = takenFromHook = null;
            if (!placed || isSelected || Consumed || refill && refill.IsStock(this)) return;
            if (refill && refill.InRefillPosition(this)) refill.TryPlace(this);
            else ReefCargoDock.TryStoreReleased(this);
        }

        void Update()
        {
            if (Consumed)
            {
                // The box is gone, but its final emitted dose must still reach the coral.
                AdvancePellets(Time.deltaTime);
                if (pellets.All(p => p.life <= 0)) Destroy(gameObject);
                return;
            }
            if (waitForRelease != null)
            {
                if (waitForRelease is Object source && !source ||
                    (ReefInput.TryGetBareHand(waitForRelease, out int handIndex)
                        ? !ReefHands.Get(handIndex).Pinch : !waitForRelease.isSelectActive))
                    waitForRelease = null;
            }
            float dt = Time.deltaTime;
            bool usable = focused && !ReefToolMenu.BlocksWorldInput;
            var view = coralPickup.View;
            if (coralPickup.CenterAimMode && view && usable &&
                (Automated || workshop.xrGroup.activeSelf || Cursor.lockState == CursorLockMode.Locked))
            {
                if (!Held && Keyboard.current?.gKey.wasPressedThisFrame == true && Aimed(view)) GrabDesktop();
                else if (DesktopHeld && Keyboard.current?.hKey.wasPressedThisFrame == true) ReleaseDesktop();
            }
            bool desktopPour = DesktopHeld && usable && Mouse.current?.leftButton.isPressed == true;
            if (DesktopHeld && view)
            {
                // Tilt the actual held box. The same nozzle/particle collision path serves VR and desktop.
                var aim = DesktopAim(view);
                var rotation = desktopPour
                    ? Quaternion.Euler(180, view.transform.eulerAngles.y, 0)
                    : Quaternion.Euler(0, view.transform.eulerAngles.y, 0);
                var attach = attachTransform ? attachTransform : transform;
                var attachLocal = transform.InverseTransformPoint(attach.position);
                var nozzleLocal = transform.InverseTransformPoint(nozzle.position);
                Vector3 grip = desktopPour ? aim + Vector3.up * .2f + rotation * Vector3.Scale(attachLocal - nozzleLocal, transform.lossyScale)
                    : view.transform.TransformPoint(new Vector3(.23f, -.23f, .48f));
                desktopHand.transform.SetPositionAndRotation(grip, rotation);
            }
            bool tracking = true;
            if (Held && interactorsSelecting.Count > 0 && ReefInput.TryGetBareHand(interactorsSelecting[0], out int hand))
                tracking = ReefHands.Get(hand).Tracked;
            // A small return-angle margin prevents hand tracking jitter from flickering the stream.
            float threshold = wasAttempting ? Mathf.Max(0, pourAngle - 10f) : pourAngle;
            bool attempting = usable && tracking && Held && (DesktopHeld ? desktopPour :
                Vector3.Angle(nozzle.forward, Vector3.up) >= threshold);
            if (attempting && Empty && !wasAttempting && Time.unscaledTime >= emptyRetryAt) EmptyFeedback();
            Pouring = attempting && !Empty;
            if (Pouring)
            {
                emission += dt * Mathf.Max(1, pelletsPerSecond);
                while (emission >= 1 && !Empty) { emission -= 1; EmitPellet(); }
                if (Empty) Consume();
            }
            else emission = 0;
            wasAttempting = attempting;
            if (flap) flap.localRotation = Quaternion.Slerp(flap.localRotation,
                flapClosed * Quaternion.Euler(Pouring ? -109 : 0, 0, 0), 1 - Mathf.Exp(-18 * dt));
            AdvancePellets(dt);
        }

        void LateUpdate()
        {
            if (Consumed) return;
            UpdateHookSnap();
            shakeLeft = Mathf.Max(0, shakeLeft - Time.unscaledDeltaTime);
            float shake = shakeLeft > 0 ? Mathf.Sin(shakeLeft * 95) * .009f * Mathf.Clamp01(shakeLeft / .15f) : 0;
            var view = coralPickup.View;
            visual.localPosition = visualRest;
            visual.position += (view ? view.transform.right : transform.right) * shake;
            Remaining = Mathf.Clamp01((float)remaining / Mathf.Max(1, capacity));
            meterFill.anchorMax = new Vector2(1, Remaining);
            meterCanvas.enabled = Held && view && !ReefToolMenu.BlocksWorldInput;
            if (!meterCanvas.enabled) return;
            meter.position = transform.position + view.transform.right * .14f + Vector3.up * .12f + view.transform.right * shake;
            meter.rotation = Quaternion.LookRotation(meter.position - view.transform.position, view.transform.up);
        }

        void UpdateHookSnap()
        {
            if (!Held || !focused || ReefToolMenu.BlocksWorldInput || Pouring ||
                refill && refill.InRefillPosition(this) || interactorsSelecting.Count != 1)
            {
                nearbyHook = null;
                return;
            }

            var interactor = interactorsSelecting[0];
            if (ReefInput.TryGetBareHand(interactor, out int hand) && !ReefHands.Get(hand).Tracked)
            {
                nearbyHook = null;
                return;
            }

            // Give the player room to lift the handle off this hook before its magnet re-arms.
            var grip = attachTransform ? attachTransform.position : transform.position;
            if (takenFromHook && Vector3.Distance(grip, takenFromHook.Hook.position) > hookSnapRadius + HookExitMargin)
                takenFromHook = null;

            var nearest = ReefCargoDock.NearestFree(this, takenFromHook);
            if (nearest != nearbyHook)
            {
                nearbyHook = nearest;
                nearHookSince = Time.unscaledTime;
            }
            if (!nearest || Time.unscaledTime - nearHookSince < HookHoldSeconds) return;

            // Holding the same pinch through the snap must not immediately pick the box up again.
            waitForRelease = interactor;
            ReleaseForOtherActivity();
            nearest.Store(this);
        }

        internal bool Aimed(Camera view)
        {
            int count = Physics.RaycastNonAlloc(new Ray(view.transform.position, view.transform.forward), hits, 3f, ~0, QueryTriggerInteraction.Ignore);
            Collider best = null; float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                if (hits[i].distance < distance) { distance = hits[i].distance; best = c; }
            }
            return best && best.GetComponentInParent<ReefFeedDispenser>() == this;
        }

        Vector3 DesktopAim(Camera view)
        {
            var ray = new Ray(view.transform.position, view.transform.forward);
            int count = Physics.RaycastNonAlloc(ray, hits, 2.5f, ~0, QueryTriggerInteraction.Collide);
            float best = 2.5f; Vector3 aim = ray.GetPoint(1.05f);
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(transform) || c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                if (c.isTrigger && !CoralAt(c)) continue;
                if (hits[i].distance >= best) continue;
                best = hits[i].distance;
                var care = CoralAt(c);
                aim = care ? c.bounds.center + Vector3.up * c.bounds.extents.y : hits[i].point;
            }
            return aim;
        }

        public void GrabDesktop()
        {
            if (!isActiveAndEnabled || Consumed || refill && !refill.CanTake(this) || Held || ReefToolMenu.BlocksWorldInput) return;
            desktopHand.transform.SetPositionAndRotation(attachTransform.position, attachTransform.rotation);
            desktopHand.Begin(this);
        }

        public void ReleaseDesktop()
        {
            if (desktopHand) desktopHand.End();
        }

        public void ReleaseForOtherActivity()
        {
            if (isSelected) interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            ReleaseDesktop();
            GetComponent<ReefUnderwaterThrow>()?.StopMotion();
        }

        public void ResetDispenser()
        {
            if (Consumed || refill && refill.IsStock(this)) return;
            ReleaseForOtherActivity(); remaining = Mathf.Max(1, capacity); Remaining = 1;
            doses.Clear(); emission = 0; shakeLeft = 0; wasAttempting = false;
            for (int i = 0; i < pellets.Length; i++) { pellets[i].life = 0; pellets[i].visual.gameObject.SetActive(false); }
            refill.SeatInitially();
        }

        void EmitPellet()
        {
            int index = -1;
            for (int i = 0; i < pellets.Length; i++)
            {
                int candidate = (nextPellet + i) % pellets.Length;
                if (pellets[candidate].life <= 0) { index = candidate; break; }
            }
            if (index < 0) return; // Never consume invisible feed when the presentation pool is full.
            nextPellet = (index + 1) % pellets.Length;
            var p = pellets[index];
            p.life = 4f;
            // At the gentler pour angle, feed falls out instead of firing upwards from the opening.
            p.velocity = (nozzle.forward + Vector3.down).normalized * .35f + Random.insideUnitSphere * .045f;
            p.visual.SetPositionAndRotation(nozzle.position, Random.rotation);
            p.visual.gameObject.SetActive(true);
            pellets[index] = p;
            remaining--;
        }

        void AdvancePellets(float dt)
        {
            for (int i = 0; i < pellets.Length; i++)
            {
                var p = pellets[i];
                if (p.life <= 0) continue;
                float step = Mathf.Min(dt, .05f);
                p.velocity += Vector3.down * (.65f * step);
                p.velocity *= Mathf.Exp(-.45f * step);
                Vector3 move = p.velocity * step;
                int count = move.sqrMagnitude > 0 ? Physics.RaycastNonAlloc(new Ray(p.visual.position, move.normalized), hits,
                    move.magnitude + .006f, ~0, QueryTriggerInteraction.Collide) : 0;
                Collider closest = null; float best = float.PositiveInfinity;
                for (int h = 0; h < count; h++)
                {
                    var c = hits[h].collider;
                    if (c.transform.IsChildOf(transform) || c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                    var nurture = CoralAt(c);
                    if (c.isTrigger && !nurture) continue;
                    if (hits[h].distance < best) { best = hits[h].distance; closest = c; }
                }
                p.life -= dt;
                var nearbyCoral = NearbyFeedingTarget(p.visual.position, move, best);
                if (nearbyCoral) { AcceptPellet(nearbyCoral); p.life = 0; }
                else if (closest) { AcceptPellet(CoralAt(closest)); p.life = 0; }
                p.visual.position += move;
                if (p.life <= 0) p.visual.gameObject.SetActive(false);
                pellets[i] = p;
            }
        }

        // Extend only the feeding target. Keep grab/touch and player collision unchanged,
        // and never accept a target behind the first solid hit along the pellet's path.
        CoralNurture NearbyFeedingTarget(Vector3 start, Vector3 move, float obstructionDistance)
        {
            if (!planting || feedingPadding <= 0f || move.sqrMagnitude <= 0f) return null;
            var ray = new Ray(start, move.normalized);
            float nearest = Mathf.Min(move.magnitude + .006f, obstructionDistance);
            CoralNurture result = null;
            foreach (var target in planting.Planted)
            {
                if (!target || !target.isActiveAndEnabled || !target.Ready || target.Paused ||
                    !target.TryGetComponent<Collider>(out var collider) || !collider.enabled) continue;
                var bounds = collider.bounds;
                bounds.Expand(Mathf.Max(0f, feedingPadding) * 2f);
                float distance = 0f;
                if (!bounds.Contains(start) && !bounds.IntersectRay(ray, out distance)) continue;
                if (distance > nearest) continue;
                nearest = distance;
                result = target;
            }
            return result;
        }

        static CoralNurture CoralAt(Collider c)
        {
            return c.GetComponentInParent<CoralNurture>();
        }

        bool AcceptPellet(CoralNurture target)
        {
            if (!target || !target.isActiveAndEnabled || !target.Ready || target.Paused || !planting.Planted.Contains(target)) return false;
            doses.TryGetValue(target, out var dose);
            if (dose.stage != target.Stage) dose = new Dose { stage = target.Stage };
            dose.count++;
            if (dose.count >= Mathf.Max(1, pelletsPerDose))
            {
                doses.Remove(target);
                return planting.Fertilize(target);
            }
            doses[target] = dose;
            return false;
        }

        void EmptyFeedback()
        {
            shakeLeft = .32f; emptyRetryAt = Time.unscaledTime + .6f; EmptyFeedbackCount++;
        }

        void Consume()
        {
            if (Consumed) return;
            Consumed = true;
            Pouring = false; emission = 0; Remaining = 0;
            ReleaseForOtherActivity();
            if (CargoDock) CargoDock.Release();
            foreach (var c in colliders) if (c) c.enabled = false;
            body.isKinematic = true; body.detectCollisions = false;
            visual.gameObject.SetActive(false);
            if (meterCanvas) meterCanvas.enabled = false;
            heldBoxes.Remove(this);
            if (refill) { refill.Detach(this); refill.OnDepleted(this); }
        }

        public void SetShopAim(bool value)
        {
            value = value && !Consumed && !Held;
            if (value && shopOutlines.Count == 0 && shopOutlineMaterial)
            {
                foreach (var mesh in visual.GetComponentsInChildren<MeshFilter>(true))
                {
                    var shell = new GameObject("Fertilizer shop outline");
                    shell.transform.SetParent(mesh.transform, false);
                    shell.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                    var renderer = shell.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = shopOutlineMaterial;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    shopOutlines.Add(renderer);
                }
            }
            foreach (var renderer in shopOutlines) if (renderer) renderer.enabled = value;
        }

        public bool Fill()
        {
            if (Consumed || !Empty || Held) return false;
            remaining = Mathf.Max(1, capacity); Remaining = 1; emission = 0;
            shakeLeft = 0; wasAttempting = false; doses.Clear();
            return true;
        }

        void BuildPellets()
        {
            pelletRoot = new GameObject("Feed pellets").transform;
            pelletRoot.SetParent(workshop.transform, false);
            for (int i = 0; i < pellets.Length; i++)
            {
                var go = new GameObject("Pellet", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(pelletRoot, false); go.transform.localScale = new Vector3(.012f, .008f, .01f);
                go.GetComponent<MeshFilter>().sharedMesh = pelletMesh;
                var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = pelletMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                go.SetActive(false); pellets[i].visual = go.transform;
            }
        }

        void BuildMeter()
        {
            var go = new GameObject("Feed remaining", typeof(RectTransform), typeof(Canvas));
            meter = go.transform; meter.SetParent(workshop.transform, false);
            meterCanvas = go.GetComponent<Canvas>(); meterCanvas.renderMode = RenderMode.WorldSpace;
            meterCanvas.sortingOrder = 81; meterCanvas.enabled = false;
            var rect = (RectTransform)meter; rect.sizeDelta = new Vector2(12, 110); rect.localScale = Vector3.one * .001f;
            RectTransform Layer(string name, Transform parent, Color color)
            {
                var layer = new GameObject(name, typeof(RectTransform), typeof(Image));
                var r = (RectTransform)layer.transform; r.SetParent(parent, false);
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                var img = layer.GetComponent<Image>(); img.color = color; img.raycastTarget = false; img.material = meterMaterial;
                return r;
            }
            var track = Layer("Track", meter, new Color(.15f, .22f, .28f, .94f));
            var inset = Layer("Inset", track, new Color(.97f, .93f, .81f, .22f));
            inset.offsetMin = new Vector2(3, 3); inset.offsetMax = new Vector2(-3, -3);
            meterFill = Layer("Fill", inset, new Color(.68f, .79f, .36f));
        }

        void OnApplicationFocus(bool value) { focused = value; if (!value) { Pouring = false; emission = 0; } }
        protected override void OnDisable()
        {
            ReleaseDesktop(); heldBoxes.Remove(this); Pouring = false;
            waitForRelease = null;
            nearbyHook = takenFromHook = null;
            if (meterCanvas) meterCanvas.enabled = false;
            base.OnDisable();
        }
        protected override void OnDestroy()
        {
            if (pelletRoot) Destroy(pelletRoot.gameObject);
            if (meter) Destroy(meter.gameObject);
            if (desktopHand) Destroy(desktopHand.gameObject);
            base.OnDestroy();
        }
    }
}
