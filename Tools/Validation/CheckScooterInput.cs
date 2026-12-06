using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using Reefkeeper;
using Reefkeeper.Hands;
using Object = UnityEngine.Object;

// After diving, run CheckScooterPrototype.Prepare, then this script's Begin entry.
// Wait for artifacts/check-scooter-input.txt. This drives normal XRI input over real frames;
// it never calls SelectEnter and does not change scene assets or player saves.
public static class CheckScooterInput
{
    static readonly string Output = Path.GetFullPath("../artifacts/check-scooter-input.txt");
    static ReefScooterPrototype scooter;
    static readonly NearFarInteractor[] interactors = new NearFarInteractor[2];
    static readonly SphereInteractionCaster[] casters = new SphereInteractionCaster[2];
    static readonly Transform[] devices = new Transform[2], oldOrigins = new Transform[2], origins = new Transform[2];
    static readonly Vector3[] devicePositions = new Vector3[2];
    static readonly Quaternion[] deviceRotations = new Quaternion[2];
    static readonly bool[] stabilization = new bool[2];
    static readonly XRInputButtonReader.InputSourceMode[] inputModes = new XRInputButtonReader.InputSourceMode[2];
    static readonly List<Behaviour> disabledDrivers = new List<Behaviour>();
    static readonly List<Collider> hits = new List<Collider>();
    static readonly List<IXRInteractable> targets = new List<IXRInteractable>();
    static Vector3 wheelPosition, rigPosition;
    static Quaternion wheelRotation, rigRotation;
    static float cruise;
    static double deadline;
    static int lastFrame, phase, phaseFrame, configured;
    static bool running, snapshot;

    static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static string Begin()
        => BeginNamed(null);

    public static string BeginTwin()
        => BeginNamed("Twin");

    static string BeginNamed(string name)
    {
        Check(!running, "Input regression is already running.");
        Check(Application.isPlaying, "Play mode required.");
        Check(!ReefInput.HandsMode, "Use the editor controller simulator for this input regression.");
        scooter = null;
        foreach (var candidate in Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None))
            if (name == null || candidate.name.Contains(name)) { scooter = candidate; break; }
        Check(scooter && scooter.CanGrab, "Enter the water and enable the XR rig before this check.");
        File.WriteAllText(Output, "RUNNING: checking physical target discovery and normal XRI input selection.\n");
        configured = 0; snapshot = false; disabledDrivers.Clear();
        try
        {
            var rig = scooter.swimmer.transform;
            wheelPosition = scooter.transform.position; wheelRotation = scooter.transform.rotation;
            rigPosition = rig.position; rigRotation = rig.rotation; cruise = scooter.cruiseSpeed; snapshot = true;
            scooter.StopImmediately(); scooter.cruiseSpeed = 0;
            var cc = rig.GetComponent<CharacterController>();
            cc.enabled = false;
            rig.position += new Vector3(0, 8, -12) - scooter.swimmer.view.transform.position;
            cc.enabled = true;
            scooter.transform.SetPositionAndRotation(scooter.swimmer.view.transform.position + Vector3.forward * .6f, Quaternion.identity);
            for (int i = 0; i < 2; i++)
            {
                devices[i] = ReefInput.DeviceRoot(i);
                Check(devices[i] && devices[i].gameObject.activeInHierarchy, "Controller " + i + " is not active.");
                interactors[i] = devices[i].GetComponentInChildren<NearFarInteractor>(true);
                Check(interactors[i] && !interactors[i].hasSelection, "Controller must be free before regression.");
                casters[i] = interactors[i].nearInteractionCaster as SphereInteractionCaster;
                Check(casters[i], "Expected the real SphereInteractionCaster.");
                devicePositions[i] = devices[i].localPosition; deviceRotations[i] = devices[i].localRotation;
                oldOrigins[i] = casters[i].castOrigin; stabilization[i] = casters[i].enableStabilization;
                inputModes[i] = interactors[i].selectInput.inputSourceMode;
                configured++;
                // Stop pose drivers from overwriting synthetic controller poses between frames.
                foreach (var driver in devices[i].GetComponentsInChildren<Behaviour>(true))
                    if (driver.enabled && driver.GetType().Name == "TrackedPoseDriver")
                    { disabledDrivers.Add(driver); driver.enabled = false; }
                var origin = new GameObject("Scooter input check cast origin").transform;
                origin.SetParent(devices[i], false); origins[i] = origin;
                casters[i].castOrigin = origin; casters[i].enableStabilization = false;
                interactors[i].selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                interactors[i].selectInput.QueueManualState(false, 0, false, true);
            }
            PinControllers();
            running = true; phase = 0; lastFrame = -1; phaseFrame = Time.frameCount;
            deadline = EditorApplication.timeSinceStartup + 15;
            EditorApplication.update += Tick;
            return "Started normal XRI input regression; read " + Output + " after a few seconds.";
        }
        catch (Exception e)
        {
            Cleanup(); File.WriteAllText(Output, "FAIL: " + e + "\n"); throw;
        }
    }

    static ReefScooterGrip Grip(int i) => i == 0 ? scooter.leftGrip : scooter.rightGrip;

    static void PinControllers()
    {
        for (int i = 0; i < configured; i++)
            devices[i].SetPositionAndRotation(Grip(i).transform.position, Quaternion.identity);
        Physics.SyncTransforms();
    }

    static void Tick()
    {
        if (!running) return;
        try
        {
            Check(Application.isPlaying && scooter, "Play mode or scooter ended during regression.");
            Check(EditorApplication.timeSinceStartup < deadline, "Timed out at phase " + phase + ". Ensure Game view is running, not paused.");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            PinControllers();
            if (phase == 0)
            {
                if (Time.frameCount - phaseFrame < 3) return;
                for (int i = 0; i < 2; i++)
                {
                    var collider = Grip(i).colliders[0];
                    Check(casters[i].physicsTriggerInteraction == QueryTriggerInteraction.Ignore, "Regression requires unchanged trigger-ignore caster configuration.");
                    collider.isTrigger = true;
                    try
                    {
                        Physics.SyncTransforms();
                        casters[i].TryGetColliderTargets(Grip(i).interactionManager, hits);
                        casters[i].TryGetColliderTargets(Grip(i).interactionManager, hits);
                        Check(!hits.Contains(collider), "Original trigger grip unexpectedly discovered.");
                    }
                    finally { collider.isTrigger = false; Physics.SyncTransforms(); }
                    casters[i].TryGetColliderTargets(Grip(i).interactionManager, hits);
                    casters[i].TryGetColliderTargets(Grip(i).interactionManager, hits);
                    Check(hits.Contains(collider), "Fixed solid grip missing from real caster results for hand " + i);
                    interactors[i].PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                    interactors[i].GetValidTargets(targets);
                    Check(targets.Contains(Grip(i)), "Grip missing from real NearFar valid target list for hand " + i);
                    Check(Grip(i).IsSelectableBy((IXRSelectInteractor)interactors[i]), "Grip rejected normal controller selector.");
                }
                foreach (var interactor in interactors) interactor.selectInput.QueueManualState(true, 1);
                phase = 1; phaseFrame = Time.frameCount;
            }
            else if (phase == 1)
            {
                if (Time.frameCount - phaseFrame < 3) return;
                Check(scooter.leftGrip.Held && scooter.rightGrip.Held,
                    "Normal input did not select both grips: left=" + scooter.leftGrip.Held + " right=" + scooter.rightGrip.Held);
                Check(scooter.swimmer.scooter == scooter && ReefScooterPrototype.Active == scooter, "Normal XR selection did not route shared swimmer to selected variant.");
                Check(Grip(0).IsSelected((IXRSelectInteractor)interactors[0]) && Grip(1).IsSelected((IXRSelectInteractor)interactors[1]), "Unexpected selector owns grip.");
                Check(Grip(0).colliders[0].isTrigger && Grip(1).colliders[0].isTrigger, "Selected grips did not become non-blocking triggers.");
                foreach (var interactor in interactors) interactor.selectInput.QueueManualState(false, 0);
                phase = 2; phaseFrame = Time.frameCount;
            }
            else
            {
                if (Time.frameCount - phaseFrame < 3) return;
                Check(!scooter.leftGrip.Held && !scooter.rightGrip.Held, "Normal input release retained a selected grip.");
                Check(!Grip(0).colliders[0].isTrigger && !Grip(1).colliders[0].isTrigger, "Released grips did not become discoverable solids.");
                Cleanup();
                File.WriteAllText(Output, "PASS: reproduced ignored-trigger discovery failure; solid left/right grips found by real SphereInteractionCasters and NearFar target lists; normal queued input selected both grips and released them across frames, restoring solid colliders. No forced SelectEnter.\n");
            }
        }
        catch (Exception e)
        {
            Cleanup(); File.WriteAllText(Output, "FAIL: " + e + "\n");
        }
    }

    static void Cleanup()
    {
        EditorApplication.update -= Tick; running = false;
        if (scooter) scooter.StopImmediately();
        for (int i = 0; i < configured; i++)
        {
            if (interactors[i])
            {
                interactors[i].selectInput.QueueManualState(false, 0, false, true);
                interactors[i].selectInput.manualPerformed = false;
                interactors[i].selectInput.inputSourceMode = inputModes[i];
            }
            if (casters[i]) { casters[i].castOrigin = oldOrigins[i]; casters[i].enableStabilization = stabilization[i]; }
            if (devices[i]) { devices[i].localPosition = devicePositions[i]; devices[i].localRotation = deviceRotations[i]; }
            if (origins[i]) Object.DestroyImmediate(origins[i].gameObject);
        }
        foreach (var driver in disabledDrivers) if (driver) driver.enabled = true;
        if (snapshot && scooter)
        {
            var rig = scooter.swimmer.transform; var cc = rig.GetComponent<CharacterController>();
            cc.enabled = false; rig.SetPositionAndRotation(rigPosition, rigRotation); cc.enabled = true;
            scooter.transform.SetPositionAndRotation(wheelPosition, wheelRotation); scooter.cruiseSpeed = cruise;
            scooter.swimmer.ClearPropulsionVelocity();
        }
        Physics.SyncTransforms(); configured = 0; snapshot = false;
    }
}
