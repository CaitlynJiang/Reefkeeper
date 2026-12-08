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
    /// <summary>Pinch the rear-facing tab to open the basket's coral selection prototype.</summary>
    public sealed class ReefScooterBasketLid : XRSimpleInteractable
    {
        public Transform hinge;
        public ReefScooterPrototype scooter;
        public Collider tab;
        public float pinchReach = .11f, animationSeconds = .4f;
        [Range(0f, 120f), Tooltip("How far the lid swings open (degrees). 45-60 keeps it clear of corals taken out.\n开盖角度")] public float openAngle = 55;
        public UnityEvent onOpened = new UnityEvent(), onClosed = new UnityEvent();
        public bool IsOpen { get; private set; }
        public bool IsClosed => !IsOpen && !receiving && progress <= .001f;
        [Min(.05f)] public float intakeReach = .22f;
        public Vector3 intakeLocalOffset = new Vector3(0, .12f, 0);
        public Vector3 IntakePosition => transform.TransformPoint(intakeLocalOffset);
        bool receiving;
        Quaternion closed;
        float progress, nextToggle;
        bool focused = true;
        ReefBasketCoralMenu menu;
        bool Available => !receiving && focused && (!ReefToolMenu.BlocksWorldInput || menu && menu.IsOpen) && !Photos.ReefPhotoMode.OwnsHands && !(scooter && scooter.Powered);
        public bool RearAccessible => Camera.main && Vector3.Dot(Camera.main.transform.position-transform.position,-transform.forward)>.02f;

        protected override void Awake()
        {
            base.Awake();
            closed = hinge ? hinge.localRotation : Quaternion.identity;
            menu=GetComponent<ReefBasketCoralMenu>() ?? gameObject.AddComponent<ReefBasketCoralMenu>();menu.lid=this;
            // Contact filtering is owned by the parent scooter, including inactive player rigs.
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor)
        {
            if (!Available || (!IsOpen && !RearAccessible) || !base.IsSelectableBy(interactor)) return false;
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
            if(!IsOpen && (!RearAccessible || !menu.Open()))return false;
            nextToggle = Time.unscaledTime + .25f;
            if(IsOpen)menu.Close();else {IsOpen=true;onOpened.Invoke();}
            return true;
        }

        public void Close()
        {
            if(!IsOpen)return;
            IsOpen=false;onClosed.Invoke();
        }

        // Visual-only lid opening: no inventory menu and no player movement lock.
        public bool TryBeginIntake(Vector3 position)
        {
            if (!isActiveAndEnabled || !hinge || !Available || IsOpen ||
                Vector3.Distance(position, IntakePosition) > intakeReach) return false;
            receiving = true;
            return true;
        }

        public void EndIntake() => receiving = false;

        protected override void OnDisable(){receiving=false;if(menu)menu.Close();base.OnDisable();}

        void Update()
        {
            progress = Mathf.MoveTowards(progress, IsOpen || receiving ? 1 : 0, Time.deltaTime / Mathf.Max(.01f, animationSeconds));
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
