using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Reefkeeper
{
    [DefaultExecutionOrder(100)]
    public sealed class ReefCoralPickup : MonoBehaviour
    {
        public ReefWorkshop workshop;
        public ReefPickupInteractor hand;
        public ReefCoralFragment[] fragments;
        public float reach = 3;
        public bool Automated { get; set; }
        public ReefCoralFragment Held { get; private set; }
        public ReefCoralFragment Aimed { get; private set; }
        public Camera View => Camera.main;
        public bool HasPrompt => Aimed && Aimed != Held;
        public bool CenterAimMode => !workshop.xrGroup.activeSelf || (simulator && simulator.isActiveAndEnabled && simulator.manipulatingFPS && !Hands.ReefInput.HandsMode);
        readonly RaycastHit[] hits = new RaycastHit[64];
        readonly List<Home> homes = new List<Home>();
        XRInteractionSimulator simulator;
        Transform holdParent;
        /// <summary>The controller or hand the held coral follows; null when it rides in front of the view.</summary>
        public Transform HoldParent => holdParent;
        Camera previousView;
        bool clearing, pendingHold;
        public bool ReleasingForOtherAction => clearing;
        public void ForgetStored(ReefCoralFragment fragment)
        {
            if(Held!=fragment)return;
            Held=null;pendingHold=false;holdParent=null;
            if(hand.Requested==fragment)hand.Requested=null;
        }
        public void DropHeld()
        {
            var fragment=TakeHeld();if(!fragment)return;
            if(fragment.BasketOwner && fragment.BasketOwner.TryReturnReleased(fragment) || ReefCargoDock.TryStoreReleased(fragment))return;
            foreach(var c in fragment.colliders)if(c)c.isTrigger=false;
        }
        struct Home
        {
            public ReefCoralFragment template;
            public Transform parent;
            public Vector3 position, scale;
            public Quaternion rotation;
        }

        void Start()
        {
            simulator = workshop.xrGroup.GetComponentInChildren<XRInteractionSimulator>(true);
            var templates = new GameObject("Coral reset templates");
            templates.transform.SetParent(transform, false); templates.SetActive(false);
            // Fragments deleted in the editor leave empty slots; skip them.
            fragments = System.Array.FindAll(fragments, f => f);
            foreach (var fragment in fragments)
                homes.Add(new Home { template = Instantiate(fragment, templates.transform), parent = fragment.transform.parent,
                    position = fragment.transform.localPosition, rotation = fragment.transform.localRotation, scale = fragment.transform.localScale });
            workshop.brush.GetComponent<XRGrabInteractable>().selectEntered.AddListener(OnBrushGrabbed);
        }
        void OnBrushGrabbed(SelectEnterEventArgs args) { ClearHeld(); }

        void Update()
        {
            var view = View;
            if (!view) return;
            if (view != previousView)
            {
                holdParent = null; previousView = view;
            }
            UpdateHand(view);
            if (ReefToolMenu.BlocksWorldInput) { SetAim(null); return; }
            bool centerAim = CenterAimMode;
            if(centerAim && Held && Keyboard.current?.hKey.wasPressedThisFrame==true){DropHeld();return;}
            bool canAim = Automated || workshop.xrGroup.activeSelf || Cursor.lockState == CursorLockMode.Locked;
            ReefCoralFragment target = null;
            if (centerAim && canAim) target = FindTarget(new Ray(view.transform.position, view.transform.forward));
            else if (workshop.xrGroup.activeSelf)
                foreach (var fragment in fragments)
                    if (fragment && fragment != Held && fragment.isHovered) { target = fragment; break; }
            SetAim(target);
            if (centerAim && canAim && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                TryGrabAimed();
        }
        void LateUpdate()
        {
            if (View) UpdateHand(View);
            if (pendingHold && Held && !Held.isSelected)
            {
                pendingHold = false;
                hand.Requested = Held;
                hand.StartManualInteraction((IXRSelectInteractable)Held);
            }
        }
        void UpdateHand(Camera view)
        {
            var parent = holdParent && holdParent.gameObject.activeInHierarchy ? holdParent : null;
            // Bare hands: a coral not yet held by either hand (one from the shop) rides on the right hand.
            if (!parent && Hands.ReefInput.HandsMode) parent = Hands.ReefInput.RayOrigin(1);
            bool controller = parent;
            if (!parent) parent = view.transform;
            if (hand.transform.parent != parent) hand.transform.SetParent(parent, false);
            hand.transform.localPosition = controller ? new Vector3(0.02f, -0.02f, 0.08f) : new Vector3(0.28f, -0.20f, 0.48f);
            hand.transform.localRotation = Quaternion.Euler(0, 0, -12);
        }
        public ReefCoralFragment FindTarget(Ray ray)
        {
            int count = Physics.RaycastNonAlloc(ray, hits, reach, ~0, QueryTriggerInteraction.Collide);
            float nearest = float.PositiveInfinity;
            ReefCoralFragment target = null;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (collider.transform.IsChildOf(workshop.desktopPlayer.transform) || collider.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                var fragment = collider.GetComponentInParent<ReefCoralFragment>();
                if (fragment && fragment == Held) continue;
                if (collider.isTrigger && !fragment) continue;
                if (hits[i].distance >= nearest) continue;
                nearest = hits[i].distance;
                target = fragment && !fragment.isSelected ? fragment : null;
            }
            return target;
        }
        void SetAim(ReefCoralFragment target)
        {
            if (Aimed == target) return;
            if (Aimed) Aimed.SetAim(false);
            Aimed = target;
            if (Aimed) Aimed.SetAim(true);
        }
        public void TryGrabAimed()
        {
            if (!Aimed || Aimed == Held || Aimed.isSelected) return;
            if (!Aimed.PurchaseAllowed) { Aimed.purchaseRefused?.Invoke(); return; }
            var target = Aimed;
            ClearHeld();
            holdParent = null;
            UpdateHand(View);
            hand.Requested = target;
            hand.StartManualInteraction((IXRSelectInteractable)target);
            SetAim(null);
        }
        public void Claim(ReefCoralFragment fragment)
        {
            if (Held == fragment) return;
            if (Held) ClearHeld();
            workshop.ReleaseHeldTools();
            Held = fragment;
            pendingHold = false;
        }
        /// <summary>Called when a held coral is let go; return true if it was planted instead of kept.</summary>
        public System.Func<ReefCoralFragment, bool> PlantOnRelease { get; set; }
        /// <summary>Called after PlantOnRelease declines; return true if the coral was put back somewhere instead of kept.</summary>
        public System.Func<ReefCoralFragment, bool> ReturnOnRelease { get; set; }

        /// <summary>Puts a coral straight into the player's hand (e.g. one bought from the shop).</summary>
        public void Give(ReefCoralFragment fragment)
        {
            SetAim(null);
            ClearHeld();
            holdParent = null;
            if (View) UpdateHand(View);
            hand.Requested = fragment;
            hand.StartManualInteraction((IXRSelectInteractable)fragment);
        }

        /// <summary>Lets go of the held coral without destroying it (used when it gets planted).</summary>
        public ReefCoralFragment TakeHeld()
        {
            var fragment = Held;
            if (!fragment) return null;
            clearing = true; pendingHold = false;
            if (hand.isPerformingManualInteraction) hand.EndManualInteraction();
            hand.Requested = null;
            if (fragment.isSelected) fragment.interactionManager.CancelInteractableSelection((IXRSelectInteractable)fragment);
            Held = null; clearing = false;
            return fragment;
        }

        public void KeepInHand(ReefCoralFragment fragment, Transform controller)
        {
            if (clearing || Held != fragment) return;
            if (PlantOnRelease != null && PlantOnRelease(fragment)) return;
            if (ReturnOnRelease != null && ReturnOnRelease(fragment)) { Held = null; return; }
            if (fragment.TryGetComponent<ReefUnderwaterThrow>(out var throwing) && throwing.ReleasedFromTrackedInput)
            {
                foreach (var collider in fragment.colliders) if (collider) collider.isTrigger = false;
                Held = null; pendingHold = false;
                return;
            }
            holdParent = controller == hand.transform ? null : controller;
            pendingHold = true;
        }
        public void ClearHeld()
        {
            clearing = true; pendingHold = false;
            if (hand.isPerformingManualInteraction) hand.EndManualInteraction();
            hand.Requested = null;
            if (Held)
            {
                if (Held.isSelected) Held.interactionManager.CancelInteractableSelection((IXRSelectInteractable)Held);
                Held.gameObject.SetActive(false);
                Destroy(Held.gameObject);
            }
            Held = null; clearing = false;
        }
        public void ResetCorals()
        {
            SetAim(null); ClearHeld();
            foreach (var fragment in fragments)
                if (fragment) { fragment.gameObject.SetActive(false); Destroy(fragment.gameObject); }
            fragments = new ReefCoralFragment[homes.Count];
            for (int i = 0; i < homes.Count; i++)
            {
                var home = homes[i];
                var fragment = Instantiate(home.template, home.parent);
                fragment.name = "Hanging staghorn fragment";
                fragment.transform.SetLocalPositionAndRotation(home.position, home.rotation);
                fragment.transform.localScale = home.scale;
                if (fragment.suspensionLine) fragment.suspensionLine.SetActive(true);
                fragments[i] = fragment;
            }
        }
    }
}
