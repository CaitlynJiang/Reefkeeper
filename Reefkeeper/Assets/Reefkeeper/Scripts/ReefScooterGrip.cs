using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    // Two independent, near-only grips let either hand carry the scooter without powering it.
    public sealed class ReefScooterGrip : XRSimpleInteractable
    {
        public ReefScooterPrototype scooter;
        [Range(0, 1)] public int hand;
        public bool Held => isSelected;

        protected override void Awake()
        {
            base.Awake();
            SetTrigger(false);
            // Solid colliders are discoverable by the existing near/far casters (which ignore triggers).
            // Ignore only the player capsules so holding the wheel never pushes the player around.
            foreach (var player in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var c in colliders) Physics.IgnoreCollision(player, c);
        }

        void SetTrigger(bool value) { foreach (var c in colliders) if (c) c.isTrigger = value; }
        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (!scooter || !scooter.ClaimDriver()) { Release(); return; }
            SetTrigger(true);
        }
        protected override void OnSelectExited(SelectExitEventArgs args)
        { base.OnSelectExited(args); SetTrigger(false); }

        public static bool TryPose(int index, out Pose pose)
        {
            pose = default;
            if (!ReefInput.TryGetPosition(index, out var position)) return false;
            if (ReefInput.HandsMode)
            {
                var state = ReefHands.Get(index);
                var space = ReefInput.HandTrackingSpace;
                if (!state.Tracked || !space) return false;
                pose = new Pose(position, space.rotation * state.Palm.rotation);
            }
            else
            {
                var device = ReefInput.DeviceRoot(index);
                if (!device) return false;
                pose = new Pose(position, device.rotation);
            }
            return true;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            if (!scooter || !scooter.CanGrab || !base.IsSelectableBy(interactor)) return false;
            var expected = hand == 0 ? InteractorHandedness.Left : InteractorHandedness.Right;
            if (interactor.handedness != expected || !TryPose(hand, out var pose)) return false;
            bool holding = IsSelected(interactor);
            if (!holding && interactor.hasSelection) return false;
            if (ReefInput.HandsMode)
            {
                var state = ReefHands.Get(hand);
                if (!state.Grab) return false;
            }
            return Vector3.Distance(pose.position, transform.position) <= (holding ? scooter.breakDistance : scooter.grabReach);
        }

        public bool Read(out Pose pose)
        {
            pose = default;
            bool valid = Held && scooter && scooter.CanGrab && TryPose(hand, out pose)
                && (!ReefInput.HandsMode || ReefHands.Get(hand).Grab)
                && Vector3.Distance(pose.position, transform.position) <= scooter.breakDistance;
            if (!valid && Held) Release();
            return valid;
        }

        public void Release()
        {
            if (isSelected && interactionManager)
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
        }

        // Pinch wins ambiguous samples: carrying must never accidentally start the propeller.
        public bool PowerGrip => Held && (!ReefInput.HandsMode || IsPowerGesture(ReefHands.Get(hand)));
        public static bool IsPowerGesture(ReefHands.State state) => state.Tracked && state.Fist && !state.Pinch;
    }
}
