using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Reefkeeper;
using Object = UnityEngine.Object;

// Run in desktop Play mode after diving. Changes are restored; no scene or save writes.
public static class CheckScooterVariants
{
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Tick(DiveMotor motor) => typeof(DiveMotor).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(motor, null);

    public static string Main()
    {
        var variants = Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None).Where(s => s.isActiveAndEnabled).ToArray();
        Check(Application.isPlaying && variants.Length >= 2, "Need two enabled variants in Play mode");
        var first = variants[0]; var second = variants[1]; var motor = first.desktopSwimmer;
        Check(motor && motor.isActiveAndEnabled && !motor.Automated && second.desktopSwimmer == motor, "Dive with shared desktop motor first");
        var positions = variants.Select(s => s.transform.position).ToArray();
        var rotations = variants.Select(s => s.transform.rotation).ToArray();
        var focuses = variants.Select(s => (bool)Focus.GetValue(s)).ToArray();
        var oldPosition = motor.transform.position; var oldRotation = motor.transform.rotation; var oldView = motor.view.transform.localRotation;
        var oldReference = motor.scooter; var xr = first.swimmer; var oldXRReference = xr ? xr.scooter : null;
        var cursor = Cursor.lockState; bool cursorVisible = Cursor.visible;
        var keys = InputSystem.AddDevice<Keyboard>(); var mouse = InputSystem.AddDevice<Mouse>();
        var background = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Action<bool, bool> input = (g, thrust) =>
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(g ? new[] { Key.G } : Array.Empty<Key>()));
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(thrust ? 1 : 0) });
            InputSystem.Update();
        };
        try
        {
            foreach (var s in variants) { s.StopImmediately(); Focus.SetValue(s, true); }
            var cc = motor.GetComponent<CharacterController>(); cc.enabled = false; motor.transform.position = new Vector3(0, 8, -12); cc.enabled = true;
            motor.SetViewAngles(0, 0); motor.SetControl(true); motor.ClearPropulsionVelocity();
            foreach (var s in variants) s.transform.position = motor.view.transform.position + Vector3.right * 8;
            first.transform.SetPositionAndRotation(motor.view.transform.position + Vector3.forward * 1.2f, Quaternion.identity);
            second.transform.SetPositionAndRotation(motor.view.transform.position + Vector3.forward * 1.9f, Quaternion.identity);
            motor.scooter = second; Physics.SyncTransforms();
            input(false, false); Tick(motor); input(true, false); Tick(motor);
            Check(first.DesktopHeld && !second.DesktopHeld && motor.scooter == first && ReefScooterPrototype.Active == first, "G did not route to nearest aimed variant");
            Check(!second.CanGrab && !second.ClaimDriver(), "Other variant can steal occupied swimmer");
            input(false, true);
            for (int i = 0; i < Mathf.CeilToInt(1 / Mathf.Max(.0001f, Time.deltaTime)); i++) Tick(motor);
            Check(first.Powered && first.Speed > .1f && !second.Powered, "First variant did not drive exclusively");
            input(true, false); Tick(motor); Check(!first.DesktopHeld, "G did not release first variant");
            input(false, false); Tick(motor);
            first.transform.position = motor.view.transform.position + Vector3.right * 8;
            second.transform.SetPositionAndRotation(motor.view.transform.position + Vector3.forward * 1.2f, Quaternion.identity);
            Physics.SyncTransforms(); input(true, false); Tick(motor);
            Check(second.DesktopHeld && !first.DesktopHeld && motor.scooter == second && (!xr || xr.scooter == second), "G did not transfer routing to second variant");
            input(false, true);
            for (int i = 0; i < Mathf.CeilToInt(1 / Mathf.Max(.0001f, Time.deltaTime)); i++) Tick(motor);
            Check(second.Powered && !first.Powered, "Second variant did not drive exclusively");
            second.enabled = false;
            Check(!ReefScooterPrototype.Active && !second.DesktopHeld && motor.Velocity == Vector3.zero, "Disabling active variant did not clean up");
            second.enabled = true; Focus.SetValue(second, true);
            Check(first.CanGrab, "Other variant remained locked after disable");
            return "PASS: real G/LMB inputs select nearest aimed variant despite old motor reference; both variants drive, exclude mixed ownership, transfer while released, and clean up on disable.";
        }
        finally
        {
            second.enabled = true;
            for (int i = 0; i < variants.Length; i++)
            {
                variants[i].StopImmediately(); variants[i].transform.SetPositionAndRotation(positions[i], rotations[i]); Focus.SetValue(variants[i], focuses[i]);
            }
            motor.ClearPropulsionVelocity(); motor.scooter = oldReference; if (xr) xr.scooter = oldXRReference;
            var cc = motor.GetComponent<CharacterController>(); cc.enabled = false;
            motor.transform.SetPositionAndRotation(oldPosition, oldRotation); motor.view.transform.localRotation = oldView; cc.enabled = true;
            Physics.SyncTransforms(); Cursor.lockState = cursor; Cursor.visible = cursorVisible;
            InputSystem.RemoveDevice(keys); InputSystem.RemoveDevice(mouse); InputSystem.settings.backgroundBehavior = background;
        }
    }
    static readonly FieldInfo Focus = typeof(ReefScooterPrototype).GetField("focused", BindingFlags.NonPublic | BindingFlags.Instance);
}
