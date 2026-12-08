using System.Collections;
using System.Collections.Generic;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    [DefaultExecutionOrder(1120)]
    public sealed class ReefCoralCapsule : XRGrabInteractable
    {
        public int Species { get; private set; }
        public bool IsMounted => MountedDock;
        public ReefCargoDock MountedDock => isActiveAndEnabled && dock && dock.Occupant == this ? dock : null;
        public bool IsSpent { get; private set; }
        public bool DesktopHeld { get; private set; }
        public bool IsHeld => isSelected || DesktopHeld;
        public bool IsFlying => flight && flight.Flying;
        public bool IsTransforming { get; private set; }
        public bool IsReturning { get; private set; }
        /// <summary>Free in the water and ready to hang in a scooter hook's net bag.</summary>
        public bool CanHang => isActiveAndEnabled && !IsSpent && !IsReturning && !IsTransforming && !IsHeld;
        ReefScooterBasketLid intake;
        bool pinchOnly;   // a harvested capsule stays held only while the pinch is closed
        float nextIntakeCheck;

        static readonly Dictionary<ShipwreckHabitat, ReefCoralCapsule> issued = new Dictionary<ShipwreckHabitat, ReefCoralCapsule>();
        readonly RaycastHit[] aimHits = new RaycastHit[32];
        ShipwreckHabitat habitat;
        ReefCargoDock dock;
        ReefCoralCapsuleShell shell;
        ReefUnderwaterThrow flight;
        SphereCollider hitVolume;
        Rigidbody body;
        int releaseFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => issued.Clear();

        public static bool CanIssue(ShipwreckHabitat habitat) => habitat &&
            (!issued.TryGetValue(habitat, out var previous) || !previous || !previous.isActiveAndEnabled ||
             previous.IsSpent || (!previous.IsTransforming && !previous.IsReturning && !previous.IsHeld && !previous.IsFlying && previous.releaseFrame != Time.frameCount));

        internal ShipwreckHabitat Owner => habitat;

        public static ReefCoralCapsule Create(ShipwreckHabitat habitat, int species, ReefCargoDock displayDock, Pose? spawn = null)
            => CreateInternal(habitat, species, displayDock, false, spawn);

        static ReefCoralCapsule CreateInternal(ShipwreckHabitat habitat, int species, ReefCargoDock displayDock, bool harvest, Pose? spawn = null)
        {
            if (!CanIssue(habitat) || (!harvest && habitat.Count(species) < 1) || habitat.species == null || species < 0 || species >= habitat.species.Length ||
                !habitat.species[species] || (!displayDock && spawn == null && !Camera.main)) return null;
            if (issued.TryGetValue(habitat, out var previous) && previous && previous.isActiveAndEnabled && !previous.IsSpent)
            {
                if (displayDock && previous.MountedDock == displayDock && previous.Species == species) return previous;
                // One capsule per habitat: one left hanging on the scooter goes back into the basket
                // (its coral was never spent) instead of blinking out of the net.
                if (!previous.SendHungBackToBasket()) previous.Discard();
            }

            var item = new GameObject("Mature coral capsule");
            item.SetActive(false);
            SceneManager.MoveGameObjectToScene(item, habitat.gameObject.scene);
            var body = item.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.mass = .12f;
            var volume = item.AddComponent<SphereCollider>();
            volume.radius = ReefCoralCapsuleShell.Radius;
            // NearFarInteractor ignores triggers while looking for something to pinch.
            volume.isTrigger = false;

            var capsule = item.AddComponent<ReefCoralCapsule>();
            capsule.habitat = habitat;
            capsule.Species = species;
            capsule.body = body;
            capsule.hitVolume = volume;
            capsule.colliders.Add(volume);
            capsule.movementType = MovementType.Instantaneous;
            capsule.throwOnDetach = false;
            capsule.attachEaseInTime = 0f;
            capsule.shell = ReefCoralCapsuleShell.Create(item.transform, habitat.Icon(species));
            if (displayDock)
                item.transform.SetPositionAndRotation(displayDock.Hook.position, displayDock.transform.rotation);
            else if (spawn is Pose pose)
                item.transform.SetPositionAndRotation(pose.position, pose.rotation);
            else
            {
                var view = Camera.main.transform;
                item.transform.SetPositionAndRotation(view.TransformPoint(new Vector3(.12f, -.13f, .42f)), view.rotation);
            }
            item.SetActive(true);
            capsule.IgnoreSwimmer();
            if (displayDock && !displayDock.Store(capsule))
            {
                capsule.Discard();
                return null;
            }
            issued[habitat] = capsule;
            habitat.SaveReloading += capsule.Discard;
            // Only one capsule exists per habitat, so a hand-issued one also empties the scooter.
            habitat.SetScooterCapsule(displayDock ? species : -1);
            return capsule;
        }

        public static ReefCoralCapsule CreateHarvest(ShipwreckHabitat habitat, int species, Transform mature,
            IXRSelectInteractor hand, float delay)
        {
            if (!mature || (hand != null && hand.hasSelection)) return null;
            var capsule = CreateInternal(habitat, species, null, true);
            if (!capsule) return null;
            capsule.pinchOnly = true;
            capsule.IsTransforming = true;
            capsule.useDynamicAttach = true;
            capsule.matchAttachPosition = capsule.matchAttachRotation = true;
            capsule.snapToColliderVolume = false;
            Vector3 position = hand != null ? hand.GetAttachTransform(capsule).position : mature.position;
            capsule.SetPose(position, Quaternion.identity);
            var visual = ReefCoralHarvestVisual.Capture(mature, capsule.transform);
            capsule.shell.gameObject.SetActive(false);
            if (hand != null) capsule.interactionManager.SelectEnter(hand, (IXRSelectInteractable)capsule);
            else capsule.GrabDesktop();
            if (!capsule.IsHeld)
            {
                capsule.Discard();
                return null;
            }
            capsule.StartCoroutine(capsule.TransformHarvest(visual, delay));
            return capsule;
        }

        public void CancelHarvest() => Discard();

        IEnumerator TransformHarvest(ReefCoralHarvestVisual visual, float delay)
        {
            yield return new WaitForSeconds(Mathf.Max(0, delay));
            yield return visual.Dissolve();
            shell.gameObject.SetActive(true);
            yield return shell.Appear();
            IsTransforming = false;
        }

        protected override void Awake()
        {
            base.Awake();
            flight = ReefUnderwaterThrow.Install(this);
            flight.maximumSpeed = 3f;
            flight.waterDamping = .85f;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !IsSpent && !IsReturning && !DesktopHeld && (!ReefToolMenu.BlocksWorldInput || isSelected) &&
            (!ReefInput.TryGetBareHand(interactor, out int hand) ||
                (pinchOnly ? ReefHands.Get(hand).Pinch : ReefHands.Get(hand).Pinch || ReefHands.Get(hand).Fist)) &&
            base.IsSelectableBy(interactor);

        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            DetachHook();
            flight.StopMotion();
            hitVolume.isTrigger = true;
            base.OnSelectEntering(args);
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            // ReefUnderwaterThrow decides in LateUpdate whether this tracked release starts a flight.
            if (!args.isCanceled) releaseFrame = Time.frameCount;
            base.OnSelectExited(args);
            if (!isSelected) hitVolume.isTrigger = false;
            // Let go over the scooter basket: back into storage (inventory was never spent).
            // Beside a free side hook (closer than the mouth): hang in its net bag instead.
            if (!args.isCanceled && !isSelected && !ReefScooterCargo.TryDeposit(this)) ReefCargoDock.TryStoreReleased(this);
        }

        void IgnoreSwimmer()
        {
            foreach (var player in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Physics.IgnoreCollision(hitVolume, player);
        }

        // The dock owns the hanging pose and the scooter contacts; the capsule only remembers where it hangs.
        internal void Mount(ReefCargoDock hook)
        {
            flight.StopMotion();
            dock = hook;
        }

        internal void Unmount(ReefCargoDock hook)
        {
            if (dock == hook) dock = null;
        }

        void DetachHook()
        {
            var hook = dock;
            dock = null;
            if (hook && hook.Occupant == this) hook.Release();
        }

        bool SendHungBackToBasket()
        {
            var hook = MountedDock;
            if (!hook) return false;
            var scooter = hook.GetComponentInParent<ReefScooterPrototype>(true);
            var lid = (scooter ? scooter.transform : hook.transform.root).GetComponentInChildren<ReefScooterBasketLid>();
            DetachHook();
            return BeginReturnToBasket(lid);
        }

        void SetPose(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

        void LateUpdate()
        {
            if (IsReturning) return;
            if (dock && !MountedDock) dock = null;
            if (!IsSpent && !IsTransforming && !IsHeld && !IsMounted && releaseFrame >= 0 && Time.time >= nextIntakeCheck)
            {
                nextIntakeCheck = Time.time + .1f;
                if (TryReturnToBasket()) return;
            }
            if (IsSpent || isSelected || XRSettings.isDeviceActive || ReefToolMenu.BlocksWorldInput) return;
            var camera = Camera.main;
            var keys = Keyboard.current;
            if (!camera || keys == null) return;
            var view = camera.transform;
            if (DesktopHeld)
            {
                SetPose(view.TransformPoint(new Vector3(.12f, -.13f, .42f)), view.rotation);
                if (keys.hKey.wasPressedThisFrame) ThrowDesktop(view.forward);
            }
            else if (keys.gKey.wasPressedThisFrame && VisibleFrom(camera))
                GrabDesktop();
        }

        // The scooter and the habitat use the same answer when G is pressed over a capsule.
        public static bool OwnsDesktopAim(Camera view)
        {
            var habitat = ShipwreckHabitat.Instance;
            return habitat && issued.TryGetValue(habitat, out var item) && item && !item.IsSpent &&
                (item.DesktopHeld || item.VisibleFrom(view));
        }

        bool VisibleFrom(Camera view)
        {
            if (!view || !isActiveAndEnabled) return false;
            var ray = new Ray(view.transform.position, view.transform.forward);
            if (!hitVolume.Raycast(ray, out var capsuleHit, 2.5f)) return false;
            int count = Physics.RaycastNonAlloc(ray, aimHits, capsuleHit.distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == aimHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var blocker = aimHits[i].collider;
                if (blocker != hitVolume && !(blocker is CharacterController)) return false;
            }
            return true;
        }

        public void GrabDesktop()
        {
            if (IsSpent || IsReturning || IsHeld || ReefToolMenu.BlocksWorldInput) return;
            var tools = FindFirstObjectByType<ReefBrushPickup>();
            var corals = FindFirstObjectByType<ReefCoralPickup>();
            if (tools && tools.Carrying || corals && corals.Held || ReefFeedDispenser.AnyHeld ||
                Photos.ReefPhotoMode.OwnsHands || ReefScooterPrototype.Active && ReefScooterPrototype.Active.DesktopHeld) return;
            DetachHook();
            flight.StopMotion();
            hitVolume.isTrigger = true;
            DesktopHeld = true;
        }

        public void ThrowDesktop(Vector3 direction)
        {
            if (!DesktopHeld || direction.sqrMagnitude < .0001f) return;
            DesktopHeld = false;
            releaseFrame = Time.frameCount;
            if (!IsTransforming && (TryReturnToBasket() || ReefCargoDock.TryStoreReleased(this))) return;
            flight.Launch(direction.normalized * flight.maximumSpeed);
        }

        public bool TryReturnToBasket()
        {
            if (IsSpent || IsReturning || IsTransforming || IsHeld || IsMounted || ReefToolMenu.BlocksWorldInput) return false;
            return ReefScooterCargo.TryDeposit(this);
        }

        // Cargo has already resolved the nearest mouth versus the side hooks.
        internal bool BeginReturnToBasket(ReefScooterBasketLid lid)
        {
            if (IsSpent || IsReturning || IsTransforming || IsHeld || IsMounted || ReefToolMenu.BlocksWorldInput ||
                !lid || !lid.TryBeginIntake(lid.IntakePosition)) return false;
            intake = lid;
            IsReturning = true;
            flight.StopMotion();
            hitVolume.enabled = false;
            StartCoroutine(ReturnToBasket());
            return true;
        }

        IEnumerator ReturnToBasket()
        {
            Vector3 start = transform.position;
            Quaternion rotation = transform.rotation;
            float elapsed = 0, duration = Mathf.Max(.7f, intake.animationSeconds * 2 + .15f);
            while (elapsed < duration && intake && intake.isActiveAndEnabled)
            {
                float t = Mathf.Clamp01(elapsed / duration);
                float travel = Mathf.SmoothStep(0, 1, t);
                Vector3 end = intake.IntakePosition - intake.transform.up * .12f;
                SetPose(Vector3.Lerp(start, end, travel) + intake.transform.up * (.16f * Mathf.Sin(t * Mathf.PI)), rotation);
                shell.transform.localScale = Vector3.one * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, 1, t)));
                elapsed += Time.deltaTime;
                yield return null;
            }
            if (!intake || !intake.isActiveAndEnabled)
            {
                if (intake) intake.EndIntake();
                intake = null; IsReturning = false; hitVolume.enabled = true; shell.transform.localScale = Vector3.one;
                yield break;
            }
            intake.EndIntake(); intake = null;
            // Inventory was credited at harvest and only spent on planting. Returning must not add again.
            IsSpent = true;
            Discard();
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!flight.Flying || IsSpent || IsTransforming || IsReturning || IsHeld || IsMounted || !habitat || collision.collider != habitat.deck) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                // Speculative CCD can report a point several centimetres above a plank. Project
                // only this contact onto the first physical surface, within one capsule radius.
                float inset = Mathf.Max(hitVolume.contactOffset, collision.collider.contactOffset) + .003f;
                var origin = contact.point + contact.normal * inset;
                if (!Physics.Raycast(origin, -contact.normal, out var hit, hitVolume.radius + inset,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore) || hit.collider != collision.collider ||
                    Vector3.Dot(hit.normal, contact.normal) < .85f ||
                    !habitat.TryPlantCapsule(Species, hit.collider, hit.point, hit.normal)) continue;
                IsSpent = true;
                flight.StopMotion();
                hitVolume.enabled = false;
                StartCoroutine(OpenShell());
                return;
            }
        }

        IEnumerator OpenShell()
        {
            yield return shell.Open();
            Destroy(gameObject);
        }

        internal void Discard()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        protected override void OnDestroy()
        {
            if (intake) intake.EndIntake();
            DetachHook();
            if (!ReferenceEquals(habitat, null))
            {
                habitat.SaveReloading -= Discard;
                if (issued.TryGetValue(habitat, out var item) && ReferenceEquals(item, this)) issued.Remove(habitat);
            }
            base.OnDestroy();
        }
    }
}
