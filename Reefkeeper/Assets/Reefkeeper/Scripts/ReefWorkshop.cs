using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper
{
    public sealed class ReefWorkshop : MonoBehaviour
    {
        public GameObject desktopPlayer, xrGroup;
        public ReefBrush brush;
        public ReefBrush scraper;
        public RackDirtPatch[] patches;
        public Transform brushHome;
        public Transform scraperHome;
        public float Progress
        {
            get
            {
                float total = 0; int count = 0;
                if (patches != null) foreach (var patch in patches)
                    if (patch) { total += patch.Cleaned; count++; }
                return count > 0 ? total / count : 0;
            }
        }
        void Awake()
        {
            // Existing desktop checks can still run on the same scene.
            var args = System.Environment.GetCommandLineArgs();
            bool desktopSmoke = System.Array.IndexOf(args, "-reef-smoke") >= 0 || System.Array.IndexOf(args, "-reef-pickup-smoke") >= 0 || System.Array.IndexOf(args, "-reef-cleaning-smoke") >= 0 || System.Array.IndexOf(args, "-reef-v3-smoke") >= 0;
            xrGroup.SetActive(!desktopSmoke); desktopPlayer.SetActive(desktopSmoke);
            if (scraper && !GetComponent<ReefToolMenu>()) gameObject.AddComponent<ReefToolMenu>();
            if (scraper && !GetComponent<DiveCardMock>()) gameObject.AddComponent<DiveCardMock>();
            if (!GetComponent<ReefScallopReward>()) gameObject.AddComponent<ReefScallopReward>();
        }
        void Update()
        {
            if (DiveCardMock.BlocksControls) return;
            var k = Keyboard.current;
            if (k == null) return;
            if (k.f2Key.wasPressedThisFrame)
            {
                ReturnBrush();
                bool xr = !xrGroup.activeSelf;
                xrGroup.SetActive(xr); desktopPlayer.SetActive(!xr);
                Cursor.lockState = xr ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = xr;
            }
            if (k.f5Key.wasPressedThisFrame) ResetWorkshop();
        }
        public void ResetWorkshop()
        {
            GetComponent<ReefScallopReward>()?.ResetSession();
            if (scraper && scraper.scrapeDebris) scraper.scrapeDebris.Clear();
            if (patches != null) foreach (var patch in patches) if (patch) patch.ResetDirt();
            ReturnBrush();
            var corals = GetComponent<ReefCoralPickup>();
            if (corals) corals.ResetCorals();
            var planting = GetComponent<Corals.CoralPlanting>();
            if (planting) planting.ResetAll();
            FindFirstObjectByType<ReefFeedDispenser>()?.ResetDispenser();
        }
        public void ReturnBrush()
        {
            var pickup = GetComponent<ReefBrushPickup>();
            if (pickup) pickup.Release();
            ReturnTool(brush);
            if (scraper) ReturnTool(scraper);
        }
        /// <summary>Changing activities releases held tools where they are; only an explicit recall returns them home.</summary>
        public void ReleaseHeldTools(ReefFeedDispenser keepFeed = null)
        {
            foreach (var feed in FindObjectsByType<ReefFeedDispenser>(FindObjectsSortMode.None))
                if (feed != keepFeed && feed.Held) feed.ReleaseForOtherActivity();
            bool brushHeld = brush && brush.Held;
            bool scraperHeld = scraper && scraper.Held;
            var pickup = GetComponent<ReefBrushPickup>();
            if (pickup) pickup.Release();
            if (brushHeld) ReleaseTool(brush);
            if (scraperHeld) ReleaseTool(scraper);
        }
        public void ReleaseTool(ReefBrush tool)
        {
            if (!tool) return;
            var grab = tool.GetComponent<XRGrabInteractable>();
            if (grab && grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            tool.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
        }
        public void ReturnTool(ReefBrush tool)
        {
            if (!tool) return;
            tool.GetComponent<ReefBrushInteractable>()?.Undock();
            var home = tool == scraper ? scraperHome : brushHome;
            var grab = tool.GetComponent<XRGrabInteractable>();
            if (grab.isSelected) grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            tool.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            var body = tool.GetComponent<Rigidbody>();
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            tool.transform.SetPositionAndRotation(home.position, home.rotation);
            body.position = home.position; body.rotation = home.rotation;
            Physics.SyncTransforms();
        }
    }
}
