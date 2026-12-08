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
        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !Turning && !Blocked && !ReefToolMenu.BlocksWorldInput &&
            (!Hands.ReefInput.TryGetBareHand(interactor, out int hand) || Hands.ReefHands.Get(hand).Pinch) && base.IsSelectableBy(interactor);
        protected override void OnSelectEntered(SelectEnterEventArgs args) { base.OnSelectEntered(args); Turn(); }
        public void Turn() { if (!Turning && !Blocked && !ReefToolMenu.BlocksWorldInput) Turned = !Turned; }
        bool Blocked { get { foreach (var other in blockedBy) if (other && other != this && (other.Turned || other.Turning)) return true; return false; } }
        void Update()
        {
            angle = Mathf.MoveTowards(angle, Turned ? turnAngle : 0, Mathf.Abs(turnAngle) / Mathf.Max(.1f, turnSeconds) * Time.deltaTime);
            if (hinge) hinge.localRotation = Quaternion.Euler(0, angle, 0);
            if (UnityEngine.XR.XRSettings.isDeviceActive || !Camera.main || Mouse.current == null) return;
            if (!Mouse.current.leftButton.wasPressedThisFrame) return;
            var cam = Camera.main;
            var ray = Cursor.lockState == CursorLockMode.Locked ? new Ray(cam.transform.position,cam.transform.forward) : cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray,out var hit,desktopReach) && hit.collider.GetComponentInParent<ReefDeskPage>() == this) Turn();
        }
    }
}
