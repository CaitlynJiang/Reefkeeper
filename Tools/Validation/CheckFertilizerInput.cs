using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Reefkeeper;
public static class CheckFertilizerInput
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static void Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, F).Invoke(obj, args);
    public static async Task<string> Main()
    {
        var feed = UnityEngine.Object.FindFirstObjectByType<ReefFeedDispenser>(); Need(feed && Application.isPlaying, "Play after diving required");
        var pickup = feed.workshop.GetComponent<ReefCoralPickup>(); Need(pickup.CenterAimMode, "Desktop mode required");
        var view = pickup.View; var at = view.transform.position; var rot = view.transform.rotation;
        var motor = view.GetComponentInParent<DiveMotor>(); bool motorEnabled = motor && motor.enabled;
        var cursor = Cursor.lockState; var automated = feed.Automated;
        var settings = InputSystem.settings; var background = settings.backgroundBehavior; var editorInput = settings.editorInputBehaviorInPlayMode;
        var keyboard = InputSystem.AddDevice<Keyboard>(); var mouse = InputSystem.AddDevice<Mouse>();
        var update = typeof(InputSystem).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(InputUpdateType) }, null);
        Action<Key[], bool> input = (keys, pour) =>
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            var state = new MouseState(); if (pour) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, state); update.Invoke(null, new object[] { InputUpdateType.Dynamic });
        };
        int remaining = feed.PelletsRemaining;
        try
        {
            if (motor) motor.enabled = false;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.EnableDevice(keyboard); InputSystem.EnableDevice(mouse); keyboard.MakeCurrent(); mouse.MakeCurrent();
            feed.Automated = false; Cursor.lockState = CursorLockMode.Locked; Call(feed, "OnApplicationFocus", true);
            // Aim at the artwork, never at the collider: these were separated in the reported bug.
            var model = feed.visual.GetComponentsInChildren<MeshFilter>().Single(m => m.name == "Feed_Box_Tilt_Static");
            var bodyCenter = model.transform.TransformPoint(model.sharedMesh.bounds.center);
            var eye = bodyCenter - feed.transform.forward * .7f + Vector3.up * .1f;
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(bodyCenter - eye));
            Physics.SyncTransforms(); input(Array.Empty<Key>(), false); Call(feed, "Update");
            input(new[] { Key.G }, false); Call(feed, "Update"); Need(feed.DesktopHeld, "Actual G pickup aimed at visible artwork missed");
            input(Array.Empty<Key>(), false);
            view.transform.position = new Vector3(70, 10, 70); view.transform.rotation = Quaternion.Euler(20, 0, 0);
            await Task.Delay(150); int before = feed.PelletsRemaining;
            Need(before == remaining, "Upright box leaked");
            input(Array.Empty<Key>(), true); await Task.Delay(450);
            Need(feed.PelletsRemaining < before && feed.Pouring, "Actual held LMB did not pour");
            var expectedNozzle = view.transform.position + view.transform.forward * 1.05f + Vector3.up * .2f;
            Need(Vector3.Distance(feed.nozzle.position, expectedNozzle) < .03f, "Desktop pour ignores the smaller handle-to-nozzle offset.");
            Call(feed, "OnApplicationFocus", false); before = feed.PelletsRemaining; await Task.Delay(180);
            Need(feed.PelletsRemaining == before && !feed.Pouring, "Focus loss still pours");
            Call(feed, "OnApplicationFocus", true); input(Array.Empty<Key>(), false); await Task.Delay(150);
            Need(!feed.Pouring, "Released LMB still pours");
            // Test native tilt using a separate XRI interactor; desktop assistance is not involved.
            feed.ReleaseForOtherActivity();
            bool xr = feed.workshop.xrGroup.activeSelf, desktop = feed.workshop.desktopPlayer.activeSelf;
            var simulator = feed.workshop.xrGroup.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>(true);
            bool simEnabled = simulator && simulator.enabled;
            float originalRate = feed.pelletsPerSecond;
            var handObject = new GameObject("Temporary feed controller");
            var hand = handObject.AddComponent<ReefFeedDesktopInteractor>(); hand.interactionManager = feed.interactionManager;
            try
            {
                if (simulator) simulator.enabled = false;
                feed.workshop.xrGroup.SetActive(true); feed.workshop.desktopPlayer.SetActive(false);
                hand.Begin(feed); Need(feed.Held && !feed.DesktopHeld, "Native XRI pickup failed");
                // A reflected Update does not advance Unity time. Ensure one deterministic
                // emission opportunity instead of relying on the editor's variable frame rate.
                feed.pelletsPerSecond = 2f / Mathf.Max(Time.deltaTime, .000001f);
                feed.transform.SetPositionAndRotation(new Vector3(70, 12, 70), Quaternion.identity);
                before = feed.PelletsRemaining; for (int i = 0; i < 20; i++) Call(feed, "Update");
                Need(feed.PelletsRemaining == before, "Native upright box leaked");
                feed.transform.rotation = Quaternion.Euler(140, 0, 0);
                Call(feed, "Update");
                Need(feed.PelletsRemaining < before, "Native tilt did not pour without buttons");
                before = feed.PelletsRemaining;
                ReefToolMenu.Instance.SetOpen(true); for (int i = 0; i < 20; i++) Call(feed, "Update");
                Need(feed.PelletsRemaining == before, "Menu ownership still pours");
                ReefToolMenu.Instance.SetOpen(false);
                hand.End();
            }
            finally
            {
                hand.End(); UnityEngine.Object.Destroy(handObject);
                feed.pelletsPerSecond = originalRate;
                feed.workshop.xrGroup.SetActive(xr); feed.workshop.desktopPlayer.SetActive(desktop);
                if (simulator) simulator.enabled = simEnabled;
            }
            return "PASS: actual desktop G pickup, LMB pouring/release, focus-loss guard, native XRI selection plus physical tilt without buttons, upright leak guard, menu ownership. Headset grip/readability still needs device testing.";
        }
        finally
        {
            feed.ReleaseForOtherActivity(); typeof(ReefFeedDispenser).GetField("remaining", F).SetValue(feed, remaining);
            feed.refill.SeatInitially(); feed.Automated = automated;
            view.transform.SetPositionAndRotation(at, rot); if (motor) motor.enabled = motorEnabled;
            Cursor.lockState = cursor; InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(mouse);
            settings.backgroundBehavior = background; settings.editorInputBehaviorInPlayMode = editorInput;
        }
    }
}
