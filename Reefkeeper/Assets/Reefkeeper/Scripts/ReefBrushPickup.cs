using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper
{
    [DefaultExecutionOrder(110)]
    public sealed class ReefBrushPickup : MonoBehaviour
    {
        public ReefWorkshop workshop;
        public ReefCoralPickup corals;
        public ReefBrushInteractable brush;
        public ReefBrushInteractable scraper;
        public ReefPickupInteractor hand;
        public RackDirtPatch practiceSpot;
        public float grabReach = 3, scrubReach = 1.35f;
        public bool Automated { get; set; }
        public ReefBrushInteractable ActiveInteractable => brush.isSelected ? brush
            : scraper && scraper.isSelected ? scraper : aimedTool ? aimedTool
            : scraper && scraper.isHovered ? scraper : brush;
        public ReefBrush ActiveTool => ActiveInteractable.GetComponent<ReefBrush>();
        public bool ToolHeld => ActiveInteractable.isSelected;
        public bool Carrying => hand && hand.isPerformingManualInteraction && ToolHeld;
        public bool AssistedMotion => Carrying && CenterMode;
        public bool MenuEquipping { get; private set; }
        public bool CorrectTool => Target && Target.Accepts(ActiveTool.toolKind);
        public bool CenterMode => corals.CenterAimMode;
        public bool AimingBrush { get; private set; }
        public string AimedToolName => aimedTool ? aimedTool.GetComponent<ReefBrush>().ToolName : "tool";
        public bool IsScrubbing { get; private set; }
        public bool SpotInReach { get; private set; }
        /// <summary>The moss / algae patch in scrub reach right now, if any.</summary>
        public RackDirtPatch Target { get; private set; }
        /// <summary>The patch the HUD should report on: the one in reach, else the last one scrubbed.</summary>
        public RackDirtPatch ActivePatch => Target ? Target : lastTarget ? lastTarget : practiceSpot;
        public float Progress => ActivePatch ? ActivePatch.Cleaned : 0;
        RackDirtPatch lastTarget;
        ReefBrushInteractable aimedTool;
        public Camera View => corals.View;
        readonly RaycastHit[] hits = new RaycastHit[64];
        Vector3 tipLocal;
        float strokePhase;
        bool posed, quitting, equippedFromMenu;

        void Update()
        {
            if (!View) return;
            // Native controller mode retains real tracked brush motion.
            if (Carrying && !CenterMode && !equippedFromMenu) workshop.ReleaseHeldTools();
            if (ReefToolMenu.BlocksWorldInput)
            {
                AimingBrush = false; aimedTool = null; IsScrubbing = false; SpotInReach = false; Target = null;
                brush.SetAim(false); if (scraper) scraper.SetAim(false);
                if (Carrying) Pose(); return;
            }
            bool canAct = CenterMode && (Automated || workshop.xrGroup.activeSelf || Cursor.lockState == CursorLockMode.Locked);
            var hit = FindVisible(grabReach);
            var aimed = hit.collider ? hit.collider.GetComponentInParent<ReefBrushInteractable>() : null;
            aimedTool = canAct && aimed && !aimed.isSelected && (aimed == brush || aimed == scraper) ? aimed : null;
            AimingBrush = aimedTool;
            brush.SetAim(aimedTool == brush);
            if (scraper) scraper.SetAim(aimedTool == scraper);
            if (AimingBrush && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) Grab();
            var patch = hit.collider ? PatchOf(hit.collider) : null;
            if (!CenterMode) patch = ToolHeld ? ActiveTool.ContactPatch : null;
            SpotInReach = patch && !patch.Complete && (CenterMode ? canAct && hit.distance <= scrubReach : ToolHeld);
            Target = SpotInReach ? patch : null;
            if (Target) lastTarget = Target;
            bool heldButton = Mouse.current != null && Mouse.current.leftButton.isPressed;
            IsScrubbing = Carrying && canAct && SpotInReach && CorrectTool && heldButton;
            if (Carrying) Pose(); else posed = false;
            if (Carrying && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
            {
                if (ReefToolDock.FindAvailable(ActiveInteractable)) Release();
                else workshop.ReturnBrush();
            }
        }
        // A patch hit directly, or the moss on the socket of a planted coral.
        static RackDirtPatch PatchOf(Collider c)
        {
            var patch = c.GetComponent<RackDirtPatch>();
            if (patch) return patch;
            var socket = c.GetComponentInParent<Corals.RackSocket>();
            return socket ? socket.moss : null;
        }
        RaycastHit FindVisible(float distance)
        {
            int count = Physics.RaycastNonAlloc(new Ray(View.transform.position, View.transform.forward), hits, distance, ~0, QueryTriggerInteraction.Collide);
            var nearest = new RaycastHit(); float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform)) continue;
                if (ToolHeld && c.transform.IsChildOf(ActiveInteractable.transform)) continue;
                if (corals.Held && c.transform.IsChildOf(corals.Held.transform)) continue;
                if (c.isTrigger && !c.GetComponent<RackDirtPatch>()) continue;
                if (hits[i].distance < best) { best = hits[i].distance; nearest = hits[i]; }
            }
            return nearest;
        }
        public bool AimingAtDockedTool()
        {
            if (!View || !CenterMode) return false;
            var hit = FindVisible(grabReach);
            var tool = hit.collider ? hit.collider.GetComponentInParent<ReefBrushInteractable>() : null;
            return tool && tool.Dock && (tool == brush || tool == scraper);
        }
        public void Grab()
        {
            if (!AimingBrush || !aimedTool || aimedTool.isSelected) return;
            var selected = aimedTool;
            BeginHold(selected, false);
        }
        public bool EquipFromMenu(ReefBrushInteractable selected)
        {
            if (!selected || (selected != brush && selected != scraper) || !View) return false;
            if (!ReefToolMenu.Instance || !ReefToolMenu.Instance.Owns(selected.GetComponent<ReefBrush>().toolKind)) return false;
            BeginHold(selected, true);
            return selected.isSelected;
        }
        void BeginHold(ReefBrushInteractable selected, bool fromMenu)
        {
            workshop.ReleaseHeldTools();
            corals.ClearHeld();
            if (Hands.ReefInput.HandsMode && !CenterMode)
            {
                // Menu selection must use the real hand too, not the persistent desktop slot.
                var tracked = Hands.ReefInput.BareHandInteractor(1);
                if (!tracked || !Hands.ReefHands.Get(1).Pinch) return;
                MenuEquipping = fromMenu;
                try { tracked.interactionManager.SelectEnter((UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)tracked, (IXRSelectInteractable)selected); }
                finally { MenuEquipping = false; }
                return;
            }
            equippedFromMenu = fromMenu;
            var tool = selected.GetComponent<ReefBrush>();
            tipLocal = selected.transform.InverseTransformPoint(tool.bristles.position);
            hand.transform.SetParent(transform, true);
            SetIdlePose(); posed = true;
            hand.Requested = selected;
            MenuEquipping = fromMenu;
            try { hand.StartManualInteraction((IXRSelectInteractable)selected); }
            finally { MenuEquipping = false; }
            AimingBrush = false; selected.SetAim(false); aimedTool = null;
        }
        public void OnToolSelected(ReefBrushInteractable selected)
        {
            if (ReefToolMenu.Instance) ReefToolMenu.Instance.RecordPickup(selected.GetComponent<ReefBrush>().toolKind);
            corals.ClearHeld();
            var other = selected == brush ? scraper : brush;
            if (other && other.isSelected) workshop.ReleaseTool(other.GetComponent<ReefBrush>());
        }
        public void Release()
        {
            IsScrubbing = false; posed = false; equippedFromMenu = false;
            if (hand && hand.isPerformingManualInteraction) hand.EndManualInteraction();
            if (hand) hand.Requested = null;
        }
        void SetIdlePose()
        {
            hand.transform.SetPositionAndRotation(View.transform.TransformPoint(new Vector3(0.22f, -0.2f, 0.4f)),
                View.transform.rotation * Quaternion.Euler(-12, -18, -14));
        }
        void Pose()
        {
            if (equippedFromMenu && !CenterMode && ReefToolMenu.Instance && ReefToolMenu.Instance.RightHand)
            {
                var tracked = ReefToolMenu.Instance.RightHand;
                hand.transform.SetPositionAndRotation(tracked.TransformPoint(new Vector3(0, -.03f, .10f)), tracked.rotation);
                posed = true; return;
            }
            Vector3 targetPosition;
            Quaternion targetRotation;
            if (IsScrubbing)
            {
                strokePhase += Time.deltaTime * 2 * Mathf.PI * 2.2f;
                var surface = (Target ? Target : practiceSpot).transform;
                var forward = Vector3.ProjectOnPlane(View.transform.forward, surface.up).normalized;
                if (forward.sqrMagnitude < 0.01f) forward = surface.forward;
                targetRotation = Quaternion.LookRotation(forward, surface.up);
                // Two short tangent strokes move the actual bristles across the contact collider.
                Vector3 stroke = ActiveTool.toolKind == CleaningToolKind.Scraper
                    ? forward * (Mathf.Sin(strokePhase) * 0.085f)
                    : surface.right * (Mathf.Sin(strokePhase) * 0.075f)
                        + surface.forward * (Mathf.Sin(strokePhase * 1.6f) * 0.025f);
                Vector3 tip = surface.position + surface.up * 0.025f + stroke;
                targetPosition = tip - targetRotation * tipLocal;
            }
            else
            {
                strokePhase = 0;
                targetPosition = View.transform.TransformPoint(new Vector3(0.22f, -0.2f, 0.4f));
                targetRotation = View.transform.rotation * Quaternion.Euler(-12, -18, -14);
            }
            float blend = posed ? 1 - Mathf.Exp(-18 * Time.deltaTime) : 1;
            hand.transform.position = Vector3.Lerp(hand.transform.position, targetPosition, blend);
            hand.transform.rotation = Quaternion.Slerp(hand.transform.rotation, targetRotation, blend);
            posed = true;
        }
        void OnApplicationQuit() { quitting = true; }
        void OnDisable() { if (quitting) return; Release(); if (brush) brush.SetAim(false); if (scraper) scraper.SetAim(false); }
    }
}
