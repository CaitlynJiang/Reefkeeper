using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    public sealed class ReefBrushInteractable : XRGrabInteractable, IReefToolDockable
    {
        public ReefBrushPickup owner;
        public Material outlineMaterial;
        readonly List<Renderer> outlines = new List<Renderer>();
        bool aimed;
        public bool Highlighted { get; private set; }
        public ReefToolDock Dock { get; internal set; }
        ReefToolDock IReefToolDockable.Dock { get => Dock; set => Dock = value; }
        public void Undock() { if (Dock) Dock.Release(); }
        protected override void Awake()
        {
            base.Awake();
            ReefUnderwaterThrow.Install(this);
            foreach (var mesh in GetComponentsInChildren<MeshFilter>())
            {
                var shell = new GameObject("Brush pickup outline");
                shell.transform.SetParent(mesh.transform, false);
                shell.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var renderer = shell.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = outlineMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false; outlines.Add(renderer);
            }
        }
        protected override void AddDefaultSingleGrabTransformer()
        {
            base.AddDefaultSingleGrabTransformer();
            var pose = GetComponent<Hands.ReefToolHandPose>();
            if (!pose) pose = gameObject.AddComponent<Hands.ReefToolHandPose>();
            AddSingleGrabTransformer(pose);
        }
        public void SetAim(bool value) { aimed = value; Refresh(); }
        void Refresh()
        {
            Highlighted = !isSelected && (aimed || isHovered);
            foreach (var shell in outlines) shell.enabled = Highlighted;
        }
        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            // Pinch to pick up; checked while held too, so opening the pinch releases the tool.
            (!Hands.ReefInput.TryGetBareHand(interactor, out int handIndex) || Hands.ReefHands.Get(handIndex).Pinch) &&
            (!ReefToolMenu.BlocksWorldInput || isSelected || owner && owner.MenuEquipping &&
                (ReferenceEquals(interactor, owner.hand) || Hands.ReefInput.TryGetBareHand(interactor, out _))) &&
            (isSelected || !owner || !owner.CenterMode || ReferenceEquals(interactor, owner.hand)) && base.IsSelectableBy(interactor);
        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            !ReefToolMenu.BlocksWorldInput &&
            (!owner || !owner.CenterMode || ReferenceEquals(interactor, owner.hand)) && base.IsHoverableBy(interactor);
        protected override void OnHoverEntered(HoverEnterEventArgs args) { base.OnHoverEntered(args); Refresh(); }
        protected override void OnHoverExited(HoverExitEventArgs args) { base.OnHoverExited(args); Refresh(); }
        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (owner) owner.OnToolSelected(this);
            foreach (var c in colliders) c.isTrigger = true;
            aimed = false; Refresh();
        }
        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            Undock();
            base.OnSelectEntering(args);
        }
        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            foreach (var c in colliders) c.isTrigger = false;
            if (!args.isCanceled && !isSelected) ReefToolDock.TryStoreReleased(this);
            Refresh();
        }
        protected override void OnDisable() { Undock(); base.OnDisable(); }
    }
}
