using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>A scene-authored physical button. Recalls tools only; never resets cleaning, currency or coral progress.</summary>
    [DisallowMultipleComponent]
    public sealed class ReefToolResetButton : XRSimpleInteractable
    {
        public ReefWorkshop workshop;
        [Tooltip("Optional practice samples restored by this button, alongside the tools.")]
        public RackDirtPatch[] resetSamples = new RackDirtPatch[0];
        public Transform cap;
        public Renderer capRenderer;
        public Collider pressSurface;
        public float pressRadius = .075f;
        public float surfaceHeight = .081f;
        public float pressTravel = .012f;
        public float gazeReach = 3f;
        public Color highlightColor = new Color(1f, .93f, .65f);
        public int RecallCount { get; private set; }

        readonly bool[] seeded = new bool[4], armed = new bool[4];
        readonly Vector3[] previous = new Vector3[4];
        readonly RaycastHit[] rayHits = new RaycastHit[32];
        MaterialPropertyBlock properties;
        Vector3 capRest;
        Color restColor;
        float nextPress, pressedUntil, depression;
        bool focused = true;

        protected override void Awake()
        {
            base.Awake();
            if (cap) capRest = cap.localPosition;
            properties = new MaterialPropertyBlock();
            restColor = capRenderer && capRenderer.sharedMaterial ? capRenderer.sharedMaterial.GetColor("_BaseColor") : Color.yellow;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            Available && (!ReefInput.TryGetBareHand(interactor, out int hand) || ReefHands.Get(hand).Pinch) && base.IsSelectableBy(interactor);
        public override bool IsHoverableBy(IXRHoverInteractor interactor) => Available && base.IsHoverableBy(interactor);
        bool Available => isActiveAndEnabled && focused && workshop && !ReefToolMenu.BlocksWorldInput && !Photos.ReefPhotoMode.OwnsHands;

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            Press();
        }

        /// <summary>Explicit recall only. Public for normal XRI wiring and Editor smoke checks.</summary>
        public bool Press()
        {
            if (!Available || Time.unscaledTime < nextPress) return false;
            nextPress = Time.unscaledTime + .25f;
            pressedUntil = Time.unscaledTime + .18f;
            for (int i = 0; i < armed.Length; i++) armed[i] = false;
            workshop.ReturnBrush();
            ReefFlashlight.ReturnAllHome();
            foreach (var sample in resetSamples) if (sample) sample.ResetDirt();
            RecallCount++;
            return true;
        }

        void Update()
        {
            float contactDepth = 0;
            bool gaze = false;
            if (Available)
            {
                var space = ReefInput.HandTrackingSpace;
                if (ReefInput.HandsMode && space)
                    for (int hand = 0; hand < 2; hand++)
                    {
                        var state = ReefHands.Get(hand);
                        if (!state.Tracked || ReefInput.HandBusy(hand)) { ClearProbe(hand * 2); ClearProbe(hand * 2 + 1); continue; }
                        contactDepth = Mathf.Max(contactDepth, Probe(hand * 2, space.TransformPoint(state.IndexTip.position), .011f));
                        contactDepth = Mathf.Max(contactDepth, Probe(hand * 2 + 1, space.TransformPoint(state.Palm.position), .022f));
                    }
                else ClearProbes();
                if (ReefEyeGaze.TryGetRay(space, out var eye)) gaze = RayHitsButton(eye);
                if (!XRSettings.isDeviceActive && workshop.desktopPlayer && workshop.desktopPlayer.activeInHierarchy && Camera.main && Mouse.current != null)
                {
                    var camera = Camera.main;
                    var ray = Cursor.lockState == CursorLockMode.Locked
                        ? new Ray(camera.transform.position, camera.transform.forward)
                        : camera.ScreenPointToRay(Mouse.current.position.ReadValue());
                    bool aimed = RayHitsButton(ray);
                    gaze |= aimed;
                    if (aimed && Mouse.current.leftButton.wasPressedThisFrame) Press();
                }
            }
            else ClearProbes();
            float target = Time.unscaledTime < pressedUntil ? pressTravel : contactDepth;
            depression = Mathf.MoveTowards(depression, target, Time.unscaledDeltaTime * .12f);
            if (cap) cap.localPosition = capRest + Vector3.down * depression;
            if (capRenderer)
            {
                capRenderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", Available && (gaze || isHovered) ? highlightColor : restColor);
                capRenderer.SetPropertyBlock(properties);
            }
        }

        float Probe(int index, Vector3 point, float radius)
        {
            var local = transform.InverseTransformPoint(point);
            float horizontal = new Vector2(local.x, local.z).magnitude;
            // A missing/new/jumping sample must never count as pressing down from above.
            bool continuous = seeded[index] && Vector3.Distance(point, previous[index]) < .20f;
            bool downward = !seeded[index] || local.y <= transform.InverseTransformPoint(previous[index]).y;
            seeded[index] = true;
            previous[index] = point;
            if (!continuous) { armed[index] = false; return 0; }
            if (local.y > surfaceHeight + radius + .025f || horizontal > pressRadius + .045f)
            {
                armed[index] = local.y > surfaceHeight + radius;
                return 0;
            }
            if (local.y < surfaceHeight - .06f) { armed[index] = false; return 0; }
            if (horizontal > pressRadius) return 0;
            float depth = Mathf.Clamp(surfaceHeight + radius - local.y, 0, pressTravel);
            if (armed[index] && downward && depth >= pressTravel * .8f)
            {
                armed[index] = false;
                Press();
            }
            return depth;
        }

        bool RayHitsButton(Ray ray)
        {
            if (!pressSurface || !pressSurface.Raycast(ray, out var hit, gazeReach)) return false;
            int count = Physics.RaycastNonAlloc(ray, rayHits, hit.distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == rayHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var other = rayHits[i].collider;
                if (!other || other.transform.IsChildOf(transform)) continue;
                if (workshop.desktopPlayer && other.transform.IsChildOf(workshop.desktopPlayer.transform) ||
                    workshop.xrGroup && other.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                return false;
            }
            return true;
        }

        void ClearProbe(int index) { seeded[index] = armed[index] = false; }
        void ClearProbes() { for (int i = 0; i < seeded.Length; i++) ClearProbe(i); }
        void OnApplicationFocus(bool value) { focused = value; if (!value) ClearProbes(); }
        protected override void OnDisable()
        {
            ClearProbes();
            if (cap) cap.localPosition = capRest;
            base.OnDisable();
        }
    }
}
