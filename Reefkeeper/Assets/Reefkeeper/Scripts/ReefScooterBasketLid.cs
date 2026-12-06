using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>Pinch the authored lid tab to toggle. No inventory or UI is created.</summary>
    public sealed class ReefScooterBasketLid : XRSimpleInteractable
    {
        public Transform hinge;
        public ReefScooterPrototype scooter;
        public Collider tab;
        public float pinchReach = .11f, openAngle = 105, animationSeconds = .4f;
        public UnityEvent onOpened = new UnityEvent(), onClosed = new UnityEvent();
        public bool IsOpen { get; private set; }
        Quaternion closed;
        float progress, nextToggle;
        bool focused = true;
        bool Available => focused && !ReefToolMenu.BlocksWorldInput && !Photos.ReefPhotoMode.OwnsHands && !(scooter && scooter.Powered);

        protected override void Awake()
        {
            base.Awake();
            closed = hinge ? hinge.localRotation : Quaternion.identity;
            // Contact filtering is owned by the parent scooter, including inactive player rigs.
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            if (!Available || !base.IsSelectableBy(interactor)) return false;
            int hand = interactor.handedness == InteractorHandedness.Left ? 0 : interactor.handedness == InteractorHandedness.Right ? 1 : -1;
            if (hand < 0 || !ReefScooterGrip.TryPose(hand, out var pose)) return false;
            if (ReefInput.HandsMode && !ReefHands.Get(hand).Pinch) return false;
            if (!IsSelected(interactor) && interactor.hasSelection) return false;
            return tab && Vector3.Distance(pose.position, tab.ClosestPoint(pose.position)) < pinchReach;
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        { base.OnSelectEntered(args); Toggle(); }

        public bool Toggle()
        {
            if (!isActiveAndEnabled || !Available || Time.unscaledTime < nextToggle) return false;
            nextToggle = Time.unscaledTime + .25f;
            IsOpen = !IsOpen;
            if (IsOpen) onOpened.Invoke(); else onClosed.Invoke();
            return true;
        }

        void Update()
        {
            progress = Mathf.MoveTowards(progress, IsOpen ? 1 : 0, Time.deltaTime / Mathf.Max(.01f, animationSeconds));
            if (hinge) hinge.localRotation = closed * Quaternion.Euler(openAngle * Mathf.SmoothStep(0, 1, progress), 0, 0);
            // Same click-to-interact convention as the workshop reset button, while the scooter is parked.
            if (!Available || XRSettings.isDeviceActive || !scooter || scooter.DesktopHeld || Mouse.current == null ||
                !Mouse.current.leftButton.wasPressedThisFrame || !Camera.main || !tab) return;
            var camera = Camera.main;
            var ray = Cursor.lockState == CursorLockMode.Locked ? new Ray(camera.transform.position, camera.transform.forward)
                : camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, 2.5f, ~0, QueryTriggerInteraction.Ignore) && hit.collider == tab) Toggle();
        }
        void OnApplicationFocus(bool value) => focused = value;
    }
}
