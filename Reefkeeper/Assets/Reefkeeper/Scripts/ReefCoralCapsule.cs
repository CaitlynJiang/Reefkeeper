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
        public ReefCargoDock MountedDock => isActiveAndEnabled ? dock : null;
        public bool IsSpent { get; private set; }
        public bool DesktopHeld { get; private set; }
        public bool IsHeld => isSelected || DesktopHeld;
        public bool IsFlying => flight && flight.Flying;

        static readonly Dictionary<ShipwreckHabitat, ReefCoralCapsule> issued = new Dictionary<ShipwreckHabitat, ReefCoralCapsule>();
        readonly RaycastHit[] aimHits = new RaycastHit[32];
        ShipwreckHabitat habitat;
        ReefCargoDock dock;
        ReefCoralCapsuleShell shell;
        ReefUnderwaterThrow flight;
        SphereCollider hitVolume;
        Rigidbody body;
        int releaseFrame = -1;
        readonly ReefScooterContacts mountedContacts = new ReefScooterContacts();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => issued.Clear();

        public static bool CanIssue(ShipwreckHabitat habitat) => habitat &&
            (!issued.TryGetValue(habitat, out var previous) || !previous || !previous.isActiveAndEnabled ||
             previous.IsSpent || (!previous.IsHeld && !previous.IsFlying && previous.releaseFrame != Time.frameCount));

        internal ShipwreckHabitat Owner => habitat;

        public static ReefCoralCapsule Create(ShipwreckHabitat habitat, int species, ReefCargoDock displayDock, Pose? spawn = null)
        {
            if (!CanIssue(habitat) || habitat.Count(species) < 1 || habitat.species == null || species < 0 || species >= habitat.species.Length ||
                !habitat.species[species] || (!displayDock && spawn == null && !Camera.main)) return null;
            if (issued.TryGetValue(habitat, out var previous) && previous && previous.isActiveAndEnabled && !previous.IsSpent)
            {
                if (displayDock && previous.dock == displayDock && previous.Species == species) return previous;
                previous.Discard();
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
            capsule.dock = displayDock;
            capsule.body = body;
            capsule.hitVolume = volume;
            capsule.colliders.Add(volume);
            capsule.movementType = MovementType.Instantaneous;
            capsule.throwOnDetach = false;
            capsule.attachEaseInTime = 0f;
            capsule.shell = ReefCoralCapsuleShell.Create(item.transform, habitat.Icon(species));
            if (displayDock)
            {
                capsule.mountedContacts.Capture(item.transform);
                capsule.FollowHook();
            }
            else if (spawn is Pose pose)
                item.transform.SetPositionAndRotation(pose.position, pose.rotation);
            else
            {
                var view = Camera.main.transform;
                item.transform.SetPositionAndRotation(view.TransformPoint(new Vector3(.12f, -.13f, .42f)), view.rotation);
            }
            item.SetActive(true);
            capsule.IgnoreSwimmer();
            issued[habitat] = capsule;
            habitat.SaveReloading += capsule.Discard;
            // Only one capsule exists per habitat, so a hand-issued one also empties the scooter.
            habitat.SetScooterCapsule(displayDock ? species : -1);
            return capsule;
        }

        protected override void Awake()
        {
            base.Awake();
            flight = ReefUnderwaterThrow.Install(this);
            flight.maximumSpeed = 3f;
            flight.waterDamping = .85f;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !IsSpent && !DesktopHeld && (!ReefToolMenu.BlocksWorldInput || isSelected) &&
            (!ReefInput.TryGetBareHand(interactor, out int hand) || ReefHands.Get(hand).Pinch) &&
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
            if (!args.isCanceled && !isSelected) ReefScooterCargo.TryDeposit(this);
        }

        void IgnoreSwimmer()
        {
            foreach (var player in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Physics.IgnoreCollision(hitVolume, player);
        }

        void DetachHook()
        {
            mountedContacts.Restore();
            dock = null;
        }

        void FollowHook()
        {
            var hook = dock.snapTarget ? dock.snapTarget : dock.transform;
            SetPose(hook.position - dock.transform.up * ReefCoralCapsuleShell.Radius, dock.transform.rotation);
        }

        void SetPose(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

        void LateUpdate()
        {
            if (dock && dock.isActiveAndEnabled) FollowHook();
            else if (dock) DetachHook();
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
            if (IsSpent || IsHeld || ReefToolMenu.BlocksWorldInput) return;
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
            if (ReefScooterCargo.TryDeposit(this)) return;
            flight.Launch(direction.normalized * flight.maximumSpeed);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!flight.Flying || IsSpent || IsHeld || IsMounted || !habitat || collision.collider != habitat.deck) return;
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
            mountedContacts.Restore();
            if (!ReferenceEquals(habitat, null))
            {
                habitat.SaveReloading -= Discard;
                if (issued.TryGetValue(habitat, out var item) && ReferenceEquals(item, this)) issued.Remove(habitat);
            }
            base.OnDestroy();
        }
    }
}
