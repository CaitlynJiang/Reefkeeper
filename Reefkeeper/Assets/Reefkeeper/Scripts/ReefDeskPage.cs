using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    // Whitebox only: a fixed, ring-bound leaf, using ordinary near selection.
    public sealed class ReefDeskPage : XRSimpleInteractable
    {
        public Transform hinge;
        public float turnSeconds = .6f;
        public float turnAngle = 165f;
        public float desktopReach = 2.5f;
        [Tooltip("Leaves stacked against this one; it stays put while any of them is turned or turning.")]
        public ReefDeskPage[] blockedBy = new ReefDeskPage[0];
        public bool Turned { get; private set; }
        public bool Turning => Mathf.Abs(angle - (Turned ? turnAngle : 0)) > .1f;
        float angle;
        readonly HashSet<IXRSelectInteractor> consumedPresses = new HashSet<IXRSelectInteractor>();
        protected override void Awake()
        {
            // Existing scene leaves register both their sheet and tab. Only the tab is
            // an input target; touching/pinching the printed instructions must do nothing.
            var tabs = colliders.FindAll(c => c && c.name.IndexOf("page tab", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (tabs.Count > 0) { colliders.Clear(); colliders.AddRange(tabs); }
            base.Awake();
        }
        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            !Blocked && !ReefToolMenu.BlocksWorldInput && base.IsHoverableBy(interactor);
        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            // Keep an existing selection valid during its turn. Cancelling it mid-pinch lets
            // XRI select again as soon as the animation ends and flips the leaf back.
            (interactorsSelecting.Contains(interactor) || (!Turning && !Blocked && !consumedPresses.Contains(interactor))) && !ReefToolMenu.BlocksWorldInput &&
            (!Hands.ReefInput.TryGetBareHand(interactor, out int hand) || Hands.ReefHands.Get(hand).Pinch) && base.IsSelectableBy(interactor);
        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (consumedPresses.Add(args.interactorObject)) Turn();
        }
        public void Turn() { if (!Turning && !Blocked && !ReefToolMenu.BlocksWorldInput) Turned = !Turned; }
        bool Blocked { get { foreach (var other in blockedBy) if (other && other != this && (other.Turned || other.Turning)) return true; return false; } }
        void Update()
        {
            // A moving leaf can leave the near-interactor's reach. Re-entering while still
            // holding the same pinch must not count as a second page turn.
            consumedPresses.RemoveWhere(Released);
            angle = Mathf.MoveTowards(angle, Turned ? turnAngle : 0, Mathf.Abs(turnAngle) / Mathf.Max(.1f, turnSeconds) * Time.deltaTime);
            if (hinge) hinge.localRotation = Quaternion.Euler(0, angle, 0);
            if (UnityEngine.XR.XRSettings.isDeviceActive || !Camera.main || Mouse.current == null) return;
            if (!Mouse.current.leftButton.wasPressedThisFrame) return;
            var cam = Camera.main;
            var ray = Cursor.lockState == CursorLockMode.Locked ? new Ray(cam.transform.position,cam.transform.forward) : cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray,out var hit,desktopReach) && colliders.Contains(hit.collider)) Turn();
        }
        static bool Released(IXRSelectInteractor interactor)
        {
            if (interactor is Object obj && !obj) return true;
            return Hands.ReefInput.TryGetBareHand(interactor, out int hand)
                ? !Hands.ReefHands.Get(hand).Pinch
                : !interactor.isSelectActive;
        }
    }
}
