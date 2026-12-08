#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using Reefkeeper.UnderWater;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// Editor check of the mucus balls in the real scene. Drives XRI's simulated hand-tracking subsystem,
    /// so the pinch goes through the same joints, gestures and interactors as a headset's hands.
    /// Add it to any object in Play mode; results are logged as [MucusCheck].
    /// </summary>
    public sealed class MucusSmokeCheck : MonoBehaviour
    {
        public string recordFolder = "";
        public bool day = true, night = true;

        readonly List<string> failures = new List<string>();
        SimulatedDeviceLifecycleManager devices;
        Pose hand = new Pose(new Vector3(0.25f, 1.1f, 0.3f), Quaternion.identity);
        XROrigin origin;
        ReefXRSwim swim;
        CoralPlanting planting;
        ReefClock clock;
        public bool Finished { get; private set; }

        void Say(string text) { var line = $"[MucusCheck] {Time.time:F1}s {text}"; Debug.Log(line); File.AppendAllText("Temp/MucusCheck.log", line + System.Environment.NewLine); }
        void Require(bool ok, string what) { Say((ok ? "PASS " : "FAIL ") + what); if (!ok) failures.Add(what); }

        IEnumerator Start()
        {
            var opening = FindFirstObjectByType<OpeningDiveSequence>();
            origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            swim = origin.GetComponentInChildren<ReefXRSwim>(true);
            planting = FindFirstObjectByType<CoralPlanting>();
            clock = FindFirstObjectByType<ReefClock>(FindObjectsInactive.Include);
            var manta = FindFirstObjectByType<MantaVisitor>();
            clock.useRealTime = false; clock.testHour = 12f;
            while (opening && opening.State < OpeningDiveSequence.Phase.Seated) yield return null;
            if (opening && !opening.IsXR)   // the F2 switch: keyboard player to XR simulator
                yield return (IEnumerator)typeof(OpeningDiveSequence).GetMethod("SwitchSurfacePreview", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(opening, null);
            Say("XR player: " + (opening ? opening.IsXR : swim.isActiveAndEnabled));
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
            Require(ReefInput.HandsMode && ReefHands.Get(1).Tracked, "simulated hand tracking drives the game's hands");
            if (recordFolder.Length > 0) StartCoroutine(Record());
            yield return new WaitForSeconds(1f);
            Require(!manta.Body.gameObject.activeInHierarchy, "no manta by day");
            if (day) yield return Day();
            if (night) yield return Night(manta);
            Say(failures.Count == 0 ? "ALL PASSED" : "FAILED: " + string.Join("; ", failures));
            Finished = true;
            if (recordFolder.Length > 0) File.WriteAllText(Path.Combine(recordFolder, "done.txt"), "END");
        }

        // ------------------------------------------------------------------ day: branch coral, small fish

        IEnumerator Day()
        {
            var (nurture, producer) = Plant("BranchCoral");
            var barrel = Plant("BarrelSponge", 1).producer;
            yield return Ripe(producer);
            Require(producer.Ball && producer.Ball.State == MucusBall.Phase.Ripe, "branch coral grows a ball");
            Require(!barrel, "barrel sponge grows none");
            var ball = producer.Ball;
            Stand(ball.Position);
            yield return Reach(() => ball.Position, 1.2f);
            var habitat = ShipwreckHabitat.Instance;
            Require(MucusBall.OwnsHand(1), "hand at the ball belongs to the ball");
            Require(MucusProducer.BlocksHarvest(nurture), "coral can't be harvested while the ball hangs on it");
            float speed = swim.Velocity.magnitude;
            Express("Pinch");
            yield return null; yield return null;
            yield return new WaitForSeconds(0.4f);
            float after = swim.Velocity.magnitude;
            Require(ball.State == MucusBall.Phase.Held, "pinch takes the ball (state " + ball.State + ")");
            Require(!ReefSurfaceHold.Instance || !ReefSurfaceHold.Instance.Holding, "pinching it is not a surface hold");
            Require(planting.Planted.Contains(nurture), "coral is still planted");
            Require(nurture.TouchPauseRemaining <= 0f, "picking does not make the coral cry");
            yield return Reach(() => Camera.main.transform.TransformPoint(0.1f, -0.16f, 0.5f), 1.4f);
            MucusBall.TryPinchPoint(1, out var pinch);
            Require(Vector3.Distance(ball.Position, pinch) < 0.05f, $"ball stays between the fingers ({Vector3.Distance(ball.Position, pinch):F3} m)");
            Require(after <= speed + 0.02f, $"picking does not push the swimmer (speed {speed:F2} to {after:F2})");

            var seen = new HashSet<MucusVisitorFish>();
            int most = 0, sameFrame = 0; float start = Time.time, last = -1f, farthest = 0f, shortest = 99f, closest = 99f;
            var rules = MucusAttraction.Instance;
            while (Time.time - start < 14f && ball && ball.Bait)
            {
                var fish = FindObjectsByType<MucusVisitorFish>(FindObjectsSortMode.None).Where(f => f.State != MucusVisitorFish.Phase.Home).ToArray();
                int fresh = 0;
                foreach (var f in fish)
                    if (seen.Add(f))
                    {
                        fresh++;
                        float d = Vector3.Distance(f.transform.position, ball.Position);
                        farthest = Mathf.Max(farthest, d);
                        // Those already out when watching began were not seen to start.
                        if (last >= 0f) shortest = Mathf.Min(shortest, Time.time - last);
                        if (Time.time > start + 0.1f) last = Time.time;
                        Say($"fish {seen.Count} ({f.name}) notices from {d:F1} m, {Time.time - ball.PickedAt:F1}s after picking");
                    }
                if (fresh > 1 && Time.time > start + 0.1f) sameFrame++;
                most = Mathf.Max(most, fish.Length);
                foreach (var f in fish) closest = Mathf.Min(closest, Vector3.Distance(f.transform.position, Camera.main.transform.position) - 0.5f * f.transform.lossyScale.z);
                watch = ball.Position;
                yield return null;
            }
            int all = FindObjectsByType<ReefFishSchool>(FindObjectsSortMode.None).Sum(s => s.fish.Length);
            Say($"drawn {seen.Count} of {all} fish, at most {most} at once, closest together {shortest:F1}s, farthest {farthest:F1} m, food left {(ball ? ball.Food : 0):F2}");
            Require(closest > 0.15f, $"fish stay off the player's face (nearest {closest:F2} m)");
            Require(seen.Count > 0, "some fish come");
            Require(seen.Count < all / 2, "not all fish come");
            Require(sameFrame == 0 && (seen.Count < 2 || shortest >= rules.recruitGap.x - 0.1f), "never two at the same moment");
            Require(most <= rules.maxFish, "no more than the limit at once");
            Require(farthest <= rules.fishRadius + 0.2f, "only from within the radius");

            if (ball && ball.State == MucusBall.Phase.Held)
            {
                Express("Default");
                yield return new WaitForSeconds(0.4f);
                Require(ball.State == MucusBall.Phase.Floating, "opening the hand lets go");
                var at = ball.Position;
                yield return Reach(() => Camera.main.transform.TransformPoint(0.2f, -0.3f, 0.12f), 1f);
                Require(!ball || ball.State == MucusBall.Phase.Gone || Vector3.Distance(ball.Position, at) < 0.08f, "it stays where it was let go");
                float until = Time.time + 40f;
                while (ball && ball.State != MucusBall.Phase.Gone && Time.time < until) yield return null;
                Require(!ball || ball.State == MucusBall.Phase.Gone, $"fish finish it ({Time.time - start:F0}s)");
            }
            yield return new WaitForSeconds(8f);
            int left = FindObjectsByType<MucusVisitorFish>(FindObjectsSortMode.None).Length;
            Say("visitors still out after 8 s: " + left);
            Require(!MucusProducer.BlocksHarvest(nurture), "coral can be harvested again");
        }

        // ------------------------------------------------------------------ night: tendril coral, manta

        IEnumerator Night(MantaVisitor manta)
        {
            foreach (var n in planting.Planted.ToArray()) if (n) { n.socket.occupant = null; n.gameObject.SetActive(false); }
            var (_, producer) = Plant("TendrilCoral");
            watch = null;
            producer.restSeconds = 3f;   // the next ball soon after, for the night part
            // By day its ball is ordinary mucus: small fish come, it is no lure for the manta.
            yield return Ripe(producer);
            var dayBall = producer.Ball;
            Require(dayBall && dayBall.State == MucusBall.Phase.Ripe, "tendril coral grows a ball by day too");
            if (dayBall)
            {
                Require(dayBall.Lure == MucusKind.Warm, $"hanging by day it counts as ordinary mucus ({dayBall.Lure})");
                Stand(dayBall.Position);
                yield return Reach(() => dayBall.Position, 1.2f);
                Express("Pinch");
                yield return new WaitForSeconds(0.4f);
                Require(dayBall.State == MucusBall.Phase.Held, "pinch takes the tendril ball by day");
                yield return Reach(() => Camera.main.transform.TransformPoint(0.1f, -0.16f, 0.5f), 1.4f);
                Require(dayBall.Lure == MucusKind.Warm, "taken by day it stays ordinary mucus");
                float dayStart = Time.time;
                // Visitors counts only fish drawn to eat this ball (not a scout that only nosed it on the coral).
                while (Time.time - dayStart < 12f && dayBall.Visitors == 0) yield return null;
                Require(dayBall.Visitors > 0, $"small fish come to a tendril ball taken by day ({Time.time - dayBall.PickedAt:F1}s after picking)");
                Express("Default");
                yield return new WaitForSeconds(0.4f);
                dayBall.Vanish();   // done with it
                yield return new WaitForSeconds(4f);
            }
            clock.testHour = 22f;
            float start = Time.time;
            while (manta.State == MantaVisitor.Phase.Away && Time.time - start < 5f) yield return null;
            Require(manta.Body.gameObject.activeInHierarchy, "manta comes at night");
            Require(Vector3.Distance(manta.Body.position, Camera.main.transform.position) > 24f, $"manta appears out of sight ({Vector3.Distance(manta.Body.position, Camera.main.transform.position):F0} m)");
            yield return Ripe(producer);
            var ball = producer.Ball;
            Require(ball && ball.State == MucusBall.Phase.Ripe, "tendril coral grows a ball at night");
            while (manta.State == MantaVisitor.Phase.Arriving && Time.time - start < 40f) yield return null;
            Say($"manta cruising after {Time.time - start:F0}s");
            Stand(ball.Position);
            yield return Reach(() => ball.Position, 1.2f);
            Express("Pinch");
            yield return new WaitForSeconds(0.4f);
            Require(ball.State == MucusBall.Phase.Held, "pinch takes the glow ball");
            Require(ball.Lure == MucusKind.Glow, $"taken at night it is the manta's lure ({ball.Lure})");
            yield return Reach(() => Camera.main.transform.TransformPoint(0.1f, -0.16f, 0.5f), 1.4f);
            float picked = Time.time, nearest = 99f;
            var stood = Camera.main.transform.position;
            var state = manta.State;
            Say($"manta is {Vector3.Distance(manta.Body.position, ball.Position):F1} m away, {state}");
            bool letGo = false;
            while (Time.time - picked < 110f && ball && ball.State != MucusBall.Phase.Gone)
            {
                if (manta.State != state) { state = manta.State; Say($"manta {state}, {Time.time - picked:F1}s, {Vector3.Distance(manta.Body.position, ball.Position):F1} m from the ball, food {ball.Food:F2}"); }
                nearest = Mathf.Min(nearest, Vector3.Distance(manta.Body.position, Camera.main.transform.position));
                if (!letGo && Time.time - picked > 4f)
                {
                    letGo = true; Express("Default");
                    yield return new WaitForSeconds(0.3f);
                    Require(ball.State == MucusBall.Phase.Floating, "glow ball floats");
                    yield return Reach(() => Camera.main.transform.TransformPoint(0.2f, -0.3f, 0.12f), 1f);
                }
                Watch(manta.Body.position, ball.Position);
                yield return null;
            }
            Require(manta.Somersaults > 0, $"manta somersaults ({manta.Somersaults})");
            Require(!ball || ball.State == MucusBall.Phase.Gone, $"manta drinks the whole ball ({Time.time - picked:F0}s)");
            Require(Vector3.Distance(Camera.main.transform.position, stood) < 1.5f, $"swimmer stayed put ({Vector3.Distance(Camera.main.transform.position, stood):F1} m)");
            Require(nearest > 2f, $"manta keeps off the player (nearest body centre {nearest:F1} m)");
            yield return new WaitForSeconds(4f);
            Say("manta afterwards: " + manta.State);
            clock.testHour = 12f;
            start = Time.time;
            while (manta.State != MantaVisitor.Phase.Away && Time.time - start < 45f) yield return null;
            Require(!manta.Body.gameObject.activeInHierarchy && Time.time - start > 3f, $"manta swims off by day, not just vanishes ({Time.time - start:F0}s)");
        }

        // ------------------------------------------------------------------ scene

        (CoralNurture nurture, MucusProducer producer) Plant(string species, int skip = 0)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Reefkeeper/Prefabs/CoralGrowth/{species}.prefab");
            var socket = FindObjectsByType<RackSocket>(FindObjectsSortMode.InstanceID)
                .Where(s => s.IsFree && s.moss && CoralRules.CanPlant(species, s.grade) && s.kind == RackSocket.Kind.Table && s.transform.position.z < -6f)
                .OrderByDescending(s => s.transform.position.y).Skip(skip).First();
            socket.moss.ApplyStroke(1000f);
            var coral = Instantiate(prefab).GetComponent<CoralGrowth>();
            coral.name = species;
            foreach (var f in coral.GetComponents<ReefCoralFragment>()) Destroy(f);
            foreach (var c in coral.GetComponents<Collider>()) c.isTrigger = true;
            CoralSeating.Seat(coral, socket, null, null);
            socket.occupant = coral;
            var nurture = coral.gameObject.AddComponent<CoralNurture>();
            nurture.Begin(socket, coral, species);
            ((List<CoralNurture>)typeof(CoralPlanting).GetField("planted", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(planting)).Add(nurture);
            var raise = (Action<CoralNurture>)typeof(CoralPlanting).GetField("CoralPlanted", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            raise?.Invoke(nurture);
            coral.SetStage(CoralRules.StageCount - 1, false);
            typeof(CoralNurture).GetProperty("Progress").SetValue(nurture, 1f);
            var producer = coral.GetComponent<MucusProducer>();
            if (producer) producer.growSeconds = 2f;
            Say($"planted {species} at {socket.transform.position}, makes mucus: {(bool)producer}");
            return (nurture, producer);
        }

        IEnumerator Ripe(MucusProducer producer)
        {
            float until = Time.time + 8f;
            while (Time.time < until && (!producer.Ball || producer.Ball.State != MucusBall.Phase.Ripe)) yield return null;
        }

        // Stands the swimmer so the ball is at chest height, half an arm away.
        void Stand(Vector3 ball)
        {
            var body = swim.GetComponent<CharacterController>();
            body.enabled = false;
            var eye = ball + new Vector3(0f, 0.22f, 0.6f);
            var view = Camera.main.transform;
            origin.transform.rotation = Quaternion.Euler(0, 180, 0) * Quaternion.Inverse(Quaternion.Euler(0, view.eulerAngles.y - origin.transform.eulerAngles.y, 0));
            origin.transform.position += eye - view.position;
            body.enabled = true;
            hand.position = ReefInput.HandTrackingSpace.InverseTransformPoint(view.TransformPoint(0.12f, -0.3f, 0.35f));
            swim.Tick(Vector3.zero, false, true, 0f);
        }

        void Watch(Vector3 manta, Vector3 ball) => watch = Vector3.Lerp(ball, manta, 0.5f);
        Vector3? watch;

        // ------------------------------------------------------------------ simulated hands

        IEnumerator UseHands()
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            devices = SimulatedDeviceLifecycleManager.instance;
            simulator = swim.simulator;
            simulator.targetedDeviceInput = TargetedDevices.RightDevice;   // not FPS: the game's own hand swimming runs
            if (devices.deviceMode != SimulatedDeviceLifecycleManager.DeviceMode.Hand)
                typeof(SimulatedDeviceLifecycleManager).GetMethod("SwitchDeviceMode", any).Invoke(devices, null);
            for (int i = 0; i < 5; i++) yield return null;   // the switch takes a few frames
            // The rig's jitter filter edits the joints in place; a headset rewrites them every frame, the simulator
            // only when they change, so there the filter's corrections would pile up into a drift.
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true)) if (b && b.GetType().Name == "HandsOneEuroFilterPostProcessor") b.enabled = false;
            hands = typeof(SimulatedDeviceLifecycleManager).GetProperty("simHandSubsystem", any).GetValue(devices);
            setPose = hands.GetType().GetMethod("SetRootHandPose", any);
            setExpression = hands.GetType().GetMethod("SetHandExpression", any);
            simulator.enabled = false;   // it would keep putting its own pose on the hands
            var setTracked = hands.GetType().GetMethod("SetIsTracked", any);
            setTracked.Invoke(hands, new object[] { UnityEngine.XR.Hands.Handedness.Left, false });
            setTracked.Invoke(hands, new object[] { UnityEngine.XR.Hands.Handedness.Right, true });
            Express("Default");
            driving = true;
            for (float t = 0; t < 3f && !(ReefInput.HandsMode && ReefHands.Get(1).Tracked); t += Time.deltaTime) yield return null;
            Say($"device mode {devices.deviceMode}, hands mode {ReefInput.HandsMode}, right tracked {ReefHands.Get(1).Tracked}");
        }

        XRInteractionSimulator simulator;
        object hands;
        MethodInfo setPose, setExpression;
        bool driving;

        void Update()
        {
            if (driving) setPose.Invoke(hands, new object[] { UnityEngine.XR.Hands.Handedness.Right, hand });
        }

        void Express(string name) => setExpression.Invoke(hands, new[] { UnityEngine.XR.Hands.Handedness.Right, Activator.CreateInstance(setExpression.GetParameters()[1].ParameterType, name) });

        // Moves the hand until its pinch point is at the target.
        IEnumerator Reach(Func<Vector3> target, float seconds)
        {
            var space = ReefInput.HandTrackingSpace;
            hand.rotation = Quaternion.Inverse(space.rotation) * Camera.main.transform.rotation * Quaternion.Euler(0, -25f, 0);
            yield return null; yield return null;
            MucusBall.TryPinchPoint(1, out var from);
            swim.enabled = false;   // a puppet's jump to its start would count as a stroke
            for (int i = 0; i < 8; i++) yield return null;
            swim.enabled = true;
            for (float t = 0; t < 1.15f; t += Time.deltaTime / seconds)
            {
                var want = Vector3.Lerp(from, target(), Mathf.SmoothStep(0, 1, t));
                if (MucusBall.TryPinchPoint(1, out var pinch)) hand.position += Vector3.ClampMagnitude(space.InverseTransformVector(want - pinch) * 0.5f, 0.05f);
                yield return null;
            }
            Say($"swim speed {swim.Velocity.magnitude:F2}, gliding {swim.Gliding}");
            MucusBall.TryPinchPoint(1, out var ended);
            Say($"hand reached {ended}, wanted {target()}, root {hand.position}, eye {Camera.main.transform.position}, space {space.position} {space.name}, state pinch {ReefHands.Get(1).Pinch} palm {ReefHands.Get(1).Palm.position}");
        }

        // ------------------------------------------------------------------ recording

        IEnumerator Record()
        {
            Directory.CreateDirectory(recordFolder);
            Time.captureFramerate = 30;
            var cam = new GameObject("Mucus check camera").AddComponent<Camera>();
            cam.CopyFrom(Camera.main);
            cam.fieldOfView = 68f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.enabled = true; cam.depth = -50;
            var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var end = new WaitForEndOfFrame();
            var look = Camera.main.transform.rotation;
            for (int n = 0; !Finished; n++)
            {
                var view = Camera.main.transform;
                var aim = watch.HasValue ? Quaternion.LookRotation(watch.Value - view.position + view.up * -0.02f) : view.rotation * Quaternion.Euler(8, 0, 0);
                look = Quaternion.Slerp(look, aim, 0.06f);
                cam.transform.SetPositionAndRotation(view.position, look);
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
