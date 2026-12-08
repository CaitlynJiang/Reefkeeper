#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Reefkeeper.Hands;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Reefkeeper.Creatures
{
    /// <summary>
    /// Editor check of the seal pup in the main scene, with XRI's simulated hand tracking (the same joints and
    /// gestures as a headset's hands). Add it in Play mode; results are logged as [SealCheck] and written to
    /// Temp/SealCheck.log.
    /// </summary>
    public sealed class SealSmokeCheck : MonoBehaviour
    {
        public string recordFolder = "";
        int failures;
        XROrigin origin;
        ReefXRSwim swim;
        SealPup pup;
        object hands;
        MethodInfo setPose, setExpression;
        Pose hand;
        bool driving, lookAtPup;
        Vector3? watch;
        public bool Finished { get; private set; }

        void Say(string text)
        {
            var line = $"[SealCheck] {Time.time:F1}s {text}";
            Debug.Log(line);
            File.AppendAllText("Temp/SealCheck.log", line + Environment.NewLine);
        }
        void Require(bool ok, string what) { Say((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }

        Transform Eye => Camera.main.transform;
        Vector3 Nose => pup.head ? pup.head.position : pup.Body.position;
        float Distance => Vector3.Distance(pup.Body.position, Eye.position);

        IEnumerator Start()
        {
            var opening = FindFirstObjectByType<OpeningDiveSequence>();
            origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            swim = origin.GetComponentInChildren<ReefXRSwim>(true);
            pup = FindFirstObjectByType<SealPup>();
            while (opening && opening.State < OpeningDiveSequence.Phase.Seated) yield return null;
            if (opening && !opening.IsXR)
                yield return (IEnumerator)typeof(OpeningDiveSequence).GetMethod("SwitchSurfacePreview", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(opening, null);
            if (opening)
            {
                opening.showSwimLesson = false;
                // The EA build starts from its welcome panel's button, like the other checks.
                for (int i = 0; i < 300 && opening.State == OpeningDiveSequence.Phase.Seated; i++)
                {
                    if (opening.earlyAccessOpening ? ReefEAWelcome.Active && ReefEAWelcome.Active.Confirm() : opening.TryBeginDive()) break;
                    yield return null;
                }
            }
            while (opening && opening.State != OpeningDiveSequence.Phase.Swimming) yield return null;
            yield return UseHands();
            if (recordFolder.Length > 0) StartCoroutine(Record());

            yield return new WaitForSeconds(1f);
            Require(pup.State == SealPup.Phase.Hidden && !pup.model.activeSelf, $"outside the forest the pup is not there ({Vector3.Distance(Eye.position, pup.zone.ClosestPoint(Eye.position)):F0} m away)");

            // Into the forest.
            // An open spot just inside the forest (not in the wreck, which borders it).
            var edge = new Vector3(pup.zone.center.x, 0f, pup.zone.min.z + 2f);
            for (int i = 0; i < 40; i++)
            {
                var p = new Vector3(Mathf.Lerp(pup.zone.min.x + 2f, pup.zone.max.x - 2f, (i * 0.618f) % 1f), 0f, pup.zone.min.z + 2f + (i / 8) * 1.5f);
                p.y = Ground(p) + 1.6f;
                if (p.y > pup.zone.max.y) continue;   // on top of something, not in the forest
                if (!Physics.CheckSphere(p, 1.1f, ~0, QueryTriggerInteraction.Ignore) && !Physics.CheckSphere(p + Vector3.forward * 3f, 1.1f, ~0, QueryTriggerInteraction.Ignore)) { edge = p; break; }
            }
            Say($"player stands at {edge}");
            Teleport(new Vector3(edge.x, Ground(edge) + 1.6f, edge.z), 0f);
            float t0 = Time.time;
            while (!pup.model.activeSelf && Time.time - t0 < 2f) yield return null;
            Require(pup.model.activeSelf, $"it appears when the player reaches the forest ({Time.time - t0:F2}s)");
            Require(Distance > 4f, $"it appears away from the player ({Distance:F1} m)");
            Require(Vector3.Angle(Eye.forward, pup.Body.position - Eye.position) > 30f || Distance > 7f, "and not popping in right in front");

            // Stay calm: still, hands down, looking at it.
            HandsDown();
            lookAtPup = true;
            watch = null;
            var seen = pup.State;
            float start = Time.time, faceAt = -1f, nearest = 99f;
            while (Time.time - start < 75f)
            {
                if (pup.State != seen) { seen = pup.State; Say($"pup {seen} after {Time.time - start:F1}s, {Distance:F1} m"); }
                if (Time.frameCount % 150 == 0) Say($"  {Distance:F1} m, {pup.State}, {pup.Reading}, view angle {Vector3.Angle(Eye.forward, pup.Body.position - Eye.position):F0}, eye fwd {Eye.forward:F2}, origin yaw {origin.transform.eulerAngles.y:F0}, cam {Eye.name}");
                if (pup.State == SealPup.Phase.Face) { nearest = Mathf.Min(nearest, Vector3.Distance(Nose, Eye.position)); if (faceAt < 0f) faceAt = Time.time; }
                if (faceAt > 0f && Time.time - faceAt > 3f) break;
                yield return null;
            }
            Require(faceAt > 0f, $"stillness brings it face to face ({(faceAt > 0 ? faceAt - start : -1):F0}s)");
            Require(nearest > 0.2f && nearest < 0.8f, $"its nose stops at the mask ({nearest:F2} m)");
            yield return CheckPhoto();

            // Reach for it.
            if (pup.State == SealPup.Phase.Face)
            {
                yield return MoveHand(() => ReefInput.HandTrackingSpace.InverseTransformPoint(Nose), 1.4f, () => pup.State == SealPup.Phase.Startled);
                Require(pup.State == SealPup.Phase.Startled && pup.LastScare == "reach", $"reaching for it scares it ({pup.State}, {pup.LastScare})");
                float before = Distance;
                yield return new WaitForSeconds(2f);
                Require(Distance > before + 2f, $"it shoots away ({before:F1} to {Distance:F1} m)");
                HandsDown();
            }

            // It comes back after a while.
            start = Time.time;
            while (pup.State != SealPup.Phase.Wander && Time.time - start < 25f) yield return null;
            Require(pup.State == SealPup.Phase.Wander, $"it calms down and comes back ({Time.time - start:F0}s)");
            start = Time.time;
            while (pup.State != SealPup.Phase.Curious && pup.State != SealPup.Phase.Circle && Time.time - start < 30f) yield return null;
            Require(pup.State == SealPup.Phase.Curious || pup.State == SealPup.Phase.Circle, $"and comes closer again when the player is calm ({Time.time - start:F0}s)");

            // Wave at it.
            start = Time.time;
            while (Distance > 3f && Time.time - start < 10f) yield return null;
            var low = hand.position;
            Say($"before waving: {Distance:F1} m, {pup.State}");
            for (float t = 0f; t < 1.5f && pup.State != SealPup.Phase.Startled; t += Time.deltaTime)
            {
                hand.position = new Vector3(0.15f + Mathf.Sin(t * 14f) * 0.25f, -0.05f, 0.35f);
                yield return null;
            }
            Require(pup.State == SealPup.Phase.Startled && pup.LastScare == "wave", $"waving scares it ({pup.State}, {pup.LastScare})");
            hand.position = low;

            // Rush at it.
            start = Time.time;
            while (pup.State != SealPup.Phase.Wander && Time.time - start < 25f) yield return null;
            lookAtPup = true;
            var body = swim.GetComponent<CharacterController>();
            for (float t = 0f; t < 10f && pup.State != SealPup.Phase.Startled; t += Time.deltaTime)
            {
                var to = pup.Body.position - Eye.position;
                if (to.magnitude > 2f) body.Move(to.normalized * 0.9f * Time.deltaTime);
                yield return null;
            }
            Require(pup.State == SealPup.Phase.Startled && pup.LastScare == "rush", $"swimming straight at it scares it ({pup.State}, {pup.LastScare})");

            // Out of the forest.
            lookAtPup = false;
            Teleport(new Vector3(pup.zone.center.x, 0f, pup.zone.min.z - 12f) + Vector3.up * 2f, 0f);
            yield return new WaitForSeconds(1f);
            Require(pup.State == SealPup.Phase.Hidden && !pup.model.activeSelf, "leaving the forest switches it off");
            Say(failures == 0 ? "ALL PASSED" : $"FAILED: {failures}");
            Finished = true;
            if (recordFolder.Length > 0) File.WriteAllText(Path.Combine(recordFolder, "done.txt"), "END");
        }

        // The camera finds it and a shot of it comes out. Not printed or pinned: that would save to the album for good.
        IEnumerator CheckPhoto()
        {
            if (Photos.ReefPhotoAlbum.Has(SealPup.Species)) { Say("(the album already has a seal pup photo: the camera skips known species, so no photo check)"); yield break; }
            bool found = Photos.ReefPhotoTargets.TryFind(Eye.position, Eye.forward, out var subject);
            Require(found && subject.species == SealPup.Species, $"the camera finds the seal pup ({(found ? subject.species : "nothing")}, {subject.distance:F2} m, {subject.angle:F0} deg)");
            var mode = FindFirstObjectByType<Photos.ReefPhotoMode>();
            if (mode)
            {
                yield return null;
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Instance;
                // The camera it shoots through, as when the viewfinder is open.
                typeof(Photos.ReefPhotoMode).GetField("view", any).SetValue(mode, Camera.main);
                object target = subject;
                bool inFrame = (bool)typeof(Photos.ReefPhotoMode).GetMethod("InFrame", any).Invoke(mode, new[] { target });
                Require(inFrame, "it is inside the viewfinder");
                var photo = (Texture2D)typeof(Photos.ReefPhotoMode).GetMethod("Capture", any).Invoke(mode, null);
                Require(photo, "the photo camera takes a picture of it");
                if (photo) File.WriteAllBytes("Temp/SealPup_photo.png", photo.EncodeToPNG());
            }
            var wall = Photos.ReefPhotoWall.For(SealPup.Species);
            Require(wall && wall.shows == Photos.ReefSpecies.Kind.Animal, "the animal photo board has a card for it");
        }

        float Ground(Vector3 p) => Physics.Raycast(new Vector3(p.x, pup.zone.max.y, p.z), Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : pup.zone.min.y;

        void Teleport(Vector3 eye, float yaw)
        {
            var body = swim.GetComponent<CharacterController>();
            body.enabled = false;
            origin.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Inverse(Quaternion.Euler(0f, Eye.eulerAngles.y - origin.transform.eulerAngles.y, 0f));
            origin.transform.position += eye - Eye.position;
            body.enabled = true;
            swim.Tick(Vector3.zero, false, true, 0f);
        }

        // Relaxed: both hands hang low at the sides, fingers down.
        void HandsDown() { hand.position = new Vector3(0.2f, -0.6f, 0.1f); hand.rotation = Quaternion.Euler(80f, 0f, 0f); }

        void LateUpdate()
        {
            // The player turns to keep the pup in view, like someone watching it.
            if (!lookAtPup || !pup || pup.State == SealPup.Phase.Hidden) return;
            var to = pup.Body.position - Eye.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(Eye.forward, Vector3.up), to, Vector3.up) * (1f - Mathf.Exp(-Time.deltaTime * 4f));
            origin.transform.RotateAround(Eye.position, Vector3.up, turn);
        }

        // ------------------------------------------------------------------ simulated hands

        IEnumerator UseHands()
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            var devices = SimulatedDeviceLifecycleManager.instance;
            var simulator = swim.simulator;
            simulator.targetedDeviceInput = TargetedDevices.RightDevice;   // not FPS: the game's own hand swimming runs
            if (devices.deviceMode != SimulatedDeviceLifecycleManager.DeviceMode.Hand)
                typeof(SimulatedDeviceLifecycleManager).GetMethod("SwitchDeviceMode", any).Invoke(devices, null);
            for (int i = 0; i < 5; i++) yield return null;
            // The rig's jitter filter edits joints in place; the simulator only rewrites them when they change.
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true)) if (b && b.GetType().Name == "HandsOneEuroFilterPostProcessor") b.enabled = false;
            hands = typeof(SimulatedDeviceLifecycleManager).GetProperty("simHandSubsystem", any).GetValue(devices);
            setPose = hands.GetType().GetMethod("SetRootHandPose", any);
            setExpression = hands.GetType().GetMethod("SetHandExpression", any);
            simulator.enabled = false;
            var setTracked = hands.GetType().GetMethod("SetIsTracked", any);
            setTracked.Invoke(hands, new object[] { Handedness.Left, false });
            setTracked.Invoke(hands, new object[] { Handedness.Right, true });
            setExpression.Invoke(hands, new[] { Handedness.Right, Activator.CreateInstance(setExpression.GetParameters()[1].ParameterType, "Default") });
            HandsDown();
            driving = true;
            for (float t = 0; t < 3f && !(ReefInput.HandsMode && ReefHands.Get(1).Tracked); t += Time.deltaTime) yield return null;
            Say($"hands mode {ReefInput.HandsMode}, right hand tracked {ReefHands.Get(1).Tracked}");
        }

        void Update() { if (driving) setPose.Invoke(hands, new object[] { Handedness.Right, hand }); }

        IEnumerator MoveHand(Func<Vector3> to, float seconds, Func<bool> stop)
        {
            var from = hand.position;
            hand.rotation = Quaternion.Euler(10f, 0f, 0f);
            for (float t = 0f; t < 1f && !stop(); t += Time.deltaTime / seconds)
            {
                hand.position = Vector3.Lerp(from, to(), Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
        }

        IEnumerator Record()
        {
            Directory.CreateDirectory(recordFolder);
            Time.captureFramerate = 30;
            var cam = new GameObject("Seal check camera").AddComponent<Camera>();
            cam.CopyFrom(Camera.main);
            cam.fieldOfView = 70f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.depth = -50;
            var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var end = new WaitForEndOfFrame();
            for (int n = 0; !Finished; n++)
            {
                cam.transform.SetPositionAndRotation(Eye.position, Eye.rotation * Quaternion.Euler(6f, 0f, 0f));
                yield return end;
                RenderTexture.active = rt;
                shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(recordFolder, $"f{n:D5}.jpg"), shot.EncodeToJPG(90));
            }
            Time.captureFramerate = 0;
        }
    }
}
#endif
