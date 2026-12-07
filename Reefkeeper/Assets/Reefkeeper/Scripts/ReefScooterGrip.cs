using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    // Two independent, near-only grips let either hand carry the scooter without powering it.
    // Bare hands take a grip with a fist (as before, instantly) or with a pinch at the handle. A pinch must
    // be held briefly first, so a passing pinch near the scooter doesn't pick it up. Two pinched grips carry
    // and turn it with both hands; only two fists run the propeller.
    public sealed class ReefScooterGrip : XRSimpleInteractable
    {
        public ReefScooterPrototype scooter;
        [Range(0, 1)] public int hand;
        public bool Held => isSelected;
        const float PinchHoldSeconds = .15f;
        float pinchSince = float.PositiveInfinity;
        bool pinchHold;   // taken with a pinch: follow the pinch point, not the palm

        protected override void Awake()
        {
            base.Awake();
            SetTrigger(false);
            // The scooter owns contact filtering; solid idle shapes remain visible to XRI casters.
        }

        void SetTrigger(bool value) { foreach (var c in colliders) if (c) c.isTrigger = value; }
        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (!scooter || !scooter.ClaimDriver()) { Release(); return; }
            pinchHold = ReefInput.HandsMode && IsPinchOnly(ReefHands.Get(hand));
            SetTrigger(true);
        }

        static bool IsPinchOnly(ReefHands.State state) => state.Tracked && state.Pinch && !state.Fist;

        static bool TryPinchPoint(int index, out Vector3 point)
        {
            point = default;
            var state = ReefHands.Get(index);
            var space = ReefInput.HandTrackingSpace;
            if (!ReefInput.HandsMode || !state.Tracked || !space) return false;
            point = space.TransformPoint(state.PinchPoint);
            return true;
        }

        // Nearest of palm and pinch point, so a pinch at the handle counts without wrapping the fingers round it.
        float HandDistance(Pose palm)
        {
            float d = Vector3.Distance(palm.position, transform.position);
            if (TryPinchPoint(hand, out var pinch)) d = Mathf.Min(d, Vector3.Distance(pinch, transform.position));
            return d;
        }

        void Update()
        {
            if (!ReefInput.HandsMode) { pinchSince = float.PositiveInfinity; return; }
            var state = ReefHands.Get(hand);
            if (!IsPinchOnly(state)) { pinchSince = float.PositiveInfinity; return; }
            if (float.IsPositiveInfinity(pinchSince)) pinchSince = Time.unscaledTime;
            // XRI selects on the pinch's first frame, before the hold time; take the grip here once it is reached.
            if (isSelected || Time.unscaledTime - pinchSince < PinchHoldSeconds || !interactionManager) return;
            var root = ReefInput.DeviceRoot(hand);
            var interactor = root ? root.GetComponentInChildren<NearFarInteractor>() : null;
            if (interactor && !interactor.hasSelection && IsSelectableBy((IXRSelectInteractor)interactor))
                interactionManager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)this);
        }
        protected override void OnSelectExited(SelectExitEventArgs args)
        { base.OnSelectExited(args); SetTrigger(false); pinchHold = false; }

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
                // A fresh pinch must be held briefly (see Update); a fist still takes the grip at once.
                if (!holding && IsPinchOnly(state) && Time.unscaledTime - pinchSince < PinchHoldSeconds) return false;
            }
            return HandDistance(pose) <= (holding ? scooter.breakDistance : scooter.grabReach);
        }

        public bool Read(out Pose pose)
        {
            pose = default;
            bool valid = Held && scooter && scooter.CanGrab && TryPose(hand, out pose)
                && (!ReefInput.HandsMode || ReefHands.Get(hand).Grab)
                && HandDistance(pose) <= scooter.breakDistance;
            if (!valid && Held) Release();
            // A pinch hold carries the handle between the fingers, not at the palm.
            if (valid && pinchHold && TryPinchPoint(hand, out var pinch)) pose.position = pinch;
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
