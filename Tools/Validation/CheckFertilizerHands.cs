using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using Reefkeeper;
using Reefkeeper.Hands;

public static class CheckFertilizerHands
{
    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
    static void Need(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, F).Invoke(o, args);
    public static string Main()
    {
        var feed = UnityEngine.Object.FindFirstObjectByType<ReefFeedDispenser>();
        Need(Application.isPlaying && feed && feed.refill.GiftAvailable, "Play after gift required.");
        var w = feed.workshop;
        var modality = w.xrGroup.GetComponentInChildren<XRInputModalityManager>(true);
        var sim = w.xrGroup.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>(true);
        var mode = typeof(XRInputModalityManager).GetField("s_CurrentInputMode", S).GetValue(null);
        var modeValue = mode.GetType().GetProperty("Value"); var oldMode = modeValue.GetValue(mode);
        var states = (ReefHands.State[])typeof(ReefHands).GetField("states", S).GetValue(null);
        var frame = typeof(ReefHands).GetField("frame", S); int previousFrame = (int)frame.GetValue(null);
        var oldStates = (ReefHands.State[])states.Clone();
        bool xr = w.xrGroup.activeSelf, desktop = w.desktopPlayer.activeSelf, simEnabled = sim && sim.enabled;
        bool oldFocus = (bool)typeof(ReefFeedDispenser).GetField("focused", F).GetValue(feed);
        int remaining = feed.PelletsRemaining; float rate = feed.pelletsPerSecond;
        var handRoots = new[] { modality.leftHand, modality.rightHand };
        var handActive = handRoots.Select(g => g.activeSelf).ToArray();
        var temporary = new GameObject("Temporary fertilizer hand sample");
        try
        {
            feed.ReleaseForOtherActivity(); if (sim) sim.enabled = false;
            w.xrGroup.SetActive(true); w.desktopPlayer.SetActive(false);
            modeValue.SetValue(mode, XRInputModalityManager.InputMode.TrackedHand);
            foreach (var root in handRoots) root.SetActive(true);
            frame.SetValue(null, Time.frameCount); Call(feed, "OnApplicationFocus", true);
            Need(ReefInput.HandsMode && !w.GetComponent<ReefCoralPickup>().CenterAimMode, "Hand mode is blocked by desktop mode.");
            Need(feed.interactionManager.TryGetInteractableForCollider(feed.GetComponent<Collider>(), out var registered)
                && ReferenceEquals(registered, feed), "Visible box collider not registered with XRI.");
            feed.pelletsPerSecond = 2f / Mathf.Max(Time.deltaTime, .000001f);
            for (int index = 0; index < 2; index++)
            {
                feed.refill.SeatInitially(); Physics.SyncTransforms();
                var hand = ReefInput.BareHandInteractor(index); Need(hand && hand.isActiveAndEnabled, "Hand interactor unavailable.");
                var caster = (InteractionCasterBase)hand.nearInteractionCaster;
                var origin = caster.castOrigin; bool stabilized = caster.enableStabilization;
                var center = feed.attachTransform.position;
                temporary.transform.position = center; caster.castOrigin = temporary.transform; caster.enableStabilization = false;
                var space = ReefInput.HandTrackingSpace;
                void Sample(bool pinch, Quaternion rotation, bool tracked = true)
                {
                    states[index] = new ReefHands.State {
                        Tracked = tracked, Pinch = pinch, PinchDown = pinch, Grab = pinch, GrabDown = pinch,
                        Palm = new Pose(space.InverseTransformPoint(center) - rotation * Vector3.forward * .08f, rotation),
                        PinchPoint = space.InverseTransformPoint(center)
                    };
                }
                try
                {
                    var pickupRotation = feed.transform.rotation;
                    var initialPalmRotation = Quaternion.Inverse(space.rotation) * pickupRotation;
                    Sample(false, initialPalmRotation);
                    Need(!feed.IsSelectableBy((IXRSelectInteractor)hand), "Open hand can select feed.");
                    Sample(true, initialPalmRotation);
                    hand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                    var targets = new List<IXRInteractable>(); hand.GetValidTargets(targets);
                    Need(targets.Contains(feed), "Bare hand near-cast does not detect the handle on the smaller box.");
                    Need(hand.selectInput.ReadIsPerformed(), "Actual hand select reader did not accept pinch.");
                    Need(feed.IsSelectableBy((IXRSelectInteractor)hand), "Pinch rejected after gift.");
                    feed.interactionManager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)feed);
                    Need(feed.Held && hand.IsSelecting(feed) && !feed.DesktopHeld, "Bare hand did not grab the box.");
                    var toolPose = feed.GetComponent<ReefFeedHandPose>(); Need(toolPose, "Handle hand pose transformer missing.");
                    toolPose.OnGrab(feed);
                    void ApplyHandPose(Quaternion rotation)
                    {
                        Sample(true, rotation);
                        var pose = new Pose(feed.transform.position, feed.transform.rotation); var scale = feed.transform.localScale;
                        toolPose.Process(feed, XRInteractionUpdateOrder.UpdatePhase.Dynamic, ref pose, ref scale);
                        feed.transform.SetPositionAndRotation(pose.position, pose.rotation);
                        Need(Vector3.Distance(feed.attachTransform.position, space.TransformPoint(states[index].PinchPoint)) < .001f,
                            "Handle does not stay at the pinch point.");
                        Need(Quaternion.Angle(feed.transform.rotation, space.rotation * rotation) < .01f,
                            "Box did not follow the full wrist rotation one-for-one.");
                        Need(Vector3.Distance(feed.transform.localScale, Vector3.one * .6f) < .001f, "Grab changed the 60 percent size.");
                    }
                    ApplyHandPose(initialPalmRotation);
                    Need(Quaternion.Angle(feed.transform.rotation, pickupRotation) < .01f, "Box snapped to another rotation on pickup.");
                    // Hand-local rotations are converted back through the actual tracking space.
                    ApplyHandPose(Quaternion.Inverse(space.rotation));
                    int before = feed.PelletsRemaining; Call(feed, "Update");
                    Need(feed.PelletsRemaining == before && !feed.Pouring, "Upright hand leaks fertilizer.");
                    ApplyHandPose(Quaternion.Inverse(space.rotation) * Quaternion.Euler(45, 0, 0));
                    Call(feed, "Update"); Need(feed.PelletsRemaining == before, "Ordinary carrying tilt starts pouring.");
                    ApplyHandPose(Quaternion.Inverse(space.rotation) * Quaternion.Euler(70, 0, 0));
                    Call(feed, "Update");
                    Need(feed.PelletsRemaining < before && feed.Pouring, "Gentle 70-degree wrist tilt does not pour.");
                    ApplyHandPose(Quaternion.Inverse(space.rotation) * Quaternion.Euler(60, 0, 0));
                    Call(feed, "Update"); Need(feed.Pouring, "Stream flickers off near the start threshold.");
                    ApplyHandPose(Quaternion.Inverse(space.rotation) * Quaternion.Euler(50, 0, 0));
                    before = feed.PelletsRemaining; Call(feed, "Update");
                    Need(!feed.Pouring && feed.PelletsRemaining == before, "Returning upright did not stop pouring.");
                    ApplyHandPose(Quaternion.Inverse(space.rotation) * Quaternion.Euler(0, 125, -70));
                    Call(feed, "Update"); Need(feed.Pouring, "Sideways wrist rotation does not pour.");
                    before = feed.PelletsRemaining; var lost = states[index]; lost.Tracked = false; states[index] = lost;
                    Call(feed, "Update"); Need(feed.PelletsRemaining == before && !feed.Pouring, "Lost hand tracking still pours.");
                    feed.interactionManager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)feed);
                    Need(!feed.Held && !feed.Pouring, "Hand release left the box selected or pouring.");
                }
                finally
                {
                    feed.ReleaseForOtherActivity(); caster.castOrigin = origin; caster.enableStabilization = stabilized;
                }
            }
            return "PASS: left/right near-cast grabs the 60-percent handle; handle stays at pinch; pickup orientation retained; wrist pitch/yaw/roll follow one-for-one; 45-degree carry does not leak, 70-degree tilt pours, 60-degree continuation and 50-degree stop work; tracking loss/release stop pouring. Synthetic samples, not headset testing.";
        }
        finally
        {
            feed.ReleaseForOtherActivity();
            typeof(ReefFeedDispenser).GetField("remaining", F).SetValue(feed, remaining); feed.pelletsPerSecond = rate;
            feed.refill.SeatInitially(); Call(feed, "OnApplicationFocus", oldFocus);
            for (int i = 0; i < 2; i++) { states[i] = oldStates[i]; handRoots[i].SetActive(handActive[i]); }
            frame.SetValue(null, previousFrame); modeValue.SetValue(mode, oldMode);
            w.xrGroup.SetActive(xr); w.desktopPlayer.SetActive(desktop); if (sim) sim.enabled = simEnabled;
            UnityEngine.Object.Destroy(temporary);
        }
    }
}
