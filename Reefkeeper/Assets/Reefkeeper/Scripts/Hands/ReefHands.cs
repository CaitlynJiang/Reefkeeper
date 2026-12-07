using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

namespace Reefkeeper.Hands
{
    /// <summary>
    /// Hand gestures read straight from XR Hands joints, so they behave the same on PICO and Quest.
    /// State is worked out lazily once per frame on first access. Index 0 = left, 1 = right.
    /// Joint poses are in tracking space (relative to the XR Origin's camera offset).
    /// </summary>
    public static class ReefHands
    {
        // Thumb tip to index tip (m): closes below On, opens above Off.
        const float PinchOn = 0.02f, PinchOff = 0.035f;
        // Average of middle, ring and little fingertips to the palm (m).
        const float FistOn = 0.08f, FistOff = 0.1f;
        // Index tip to the palm (m). A fist curls the index too; pointing leaves it out.
        const float IndexFistOn = 0.1f, IndexFistOff = 0.12f;
        // Every fingertip at least this far from the palm (m): an open, flat hand.
        const float OpenCurl = 0.11f;
        // Camera frame corner: index tip to palm, thumb tip to index tip, thumb tip to index knuckle (m).
        const float FrameIndexReach = 0.08f, FrameGap = 0.05f, FrameThumbReach = 0.04f;
        // Breaststroke (m/s, s): an ungripped palm sweeping back faster than StrokeOn starts a stroke,
        // which lasts while it keeps pushing faster than StrokeKeep, plus StrokeGrace for the recovery.
        const float StrokeOn = 0.5f, StrokeKeep = 0.35f, StrokeGrace = 0.35f, StrokeFacing = 0.3f, StrokeBack = 0.25f;

        public struct State
        {
            public bool Tracked;
            public bool Pinch, PinchDown, PinchUp;
            public bool MiddlePinch;
            /// <summary>All fingers stretched out (not pinching, pointing or gripping).</summary>
            public bool Open;
            public bool Fist, FistDown, FistUp;
            /// <summary>Pinch or fist: what grabs a tool or coral.</summary>
            public bool Grab, GrabDown, GrabUp;
            public Pose Palm;
            public Pose IndexTip;
            public Vector3 PinchPoint;
            /// <summary>Thumb and index stretched out at roughly a right angle, not touching: one corner of the camera frame.</summary>
            public bool FrameCorner;
            /// <summary>Unit directions from the knuckle to the tip (tracking space), valid when Tracked.</summary>
            public Vector3 IndexDirection, ThumbDirection;
            public Vector3 ThumbTip;
            /// <summary>
            /// The swim stroke owns this hand: a breaststroke beats every other gesture, so while it lasts
            /// Pinch, MiddlePinch, Fist, Grab and FrameCorner read false (and fire no Down events).
            /// Never set for a hand that holds something or pinches a surface.
            /// </summary>
            public bool Stroking;
        }

        static readonly State[] states = new State[2];
        static readonly string[] frameDebug = { "", "" };
        /// <summary>The measurements behind FrameCorner, for diagnostics.</summary>
        public static string FrameDebug(int hand) { Refresh(); return frameDebug[hand]; }
        static readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();
        static int frame = -1;
        static XRHandSubsystem activeSubsystem;
        static readonly Vector3[] strokeLastPalm = new Vector3[2], strokeVelocity = new Vector3[2];
        static readonly bool[] strokeHadPalm = new bool[2];
        static readonly float[] strokeLeft = new float[2];
        /// <summary>True while that hand is mid breaststroke and every other gesture yields to it.</summary>
        public static bool Stroking(int hand) => Get(hand).Stroking;

        internal static XRHand TrackedHand(int hand)
        {
            Refresh();
            if (activeSubsystem == null) return default;
            return hand == 0 ? activeSubsystem.leftHand : activeSubsystem.rightHand;
        }

        public static State Get(int hand) { Refresh(); return states[hand]; }

        static void Refresh()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            XRHandSubsystem subsystem = null;
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var s in subsystems) if (s.running) { subsystem = s; break; }
            activeSubsystem = subsystem;
            for (int i = 0; i < 2; i++)
                Update(ref states[i], i, subsystem == null ? default : i == 0 ? subsystem.leftHand : subsystem.rightHand, subsystem != null);
        }

        static void Update(ref State s, int handIndex, XRHand hand, bool available)
        {
            bool wasPinch = s.Pinch, wasFist = s.Fist, wasGrab = s.Grab;
            s.Tracked = available && hand.isTracked;
            if (s.Tracked && Pose(hand, XRHandJointID.Palm, out var palm) && Pose(hand, XRHandJointID.ThumbTip, out var thumb)
                && Pose(hand, XRHandJointID.IndexTip, out var index))
            {
                s.Palm = palm; s.IndexTip = index;
                s.PinchPoint = (thumb.position + index.position) * .5f;
                float pinch = Vector3.Distance(thumb.position, index.position);
                s.Pinch = wasPinch ? pinch < PinchOff : pinch < PinchOn;
                // Keep the journal gesture distinct from index pinch and a closed fist.
                s.MiddlePinch = Pose(hand, XRHandJointID.MiddleTip, out var middle)
                    && Vector3.Distance(thumb.position, middle.position) < (s.MiddlePinch ? PinchOff : PinchOn)
                    && !s.Pinch && Vector3.Distance(index.position, palm.position) > .06f;
                float curl = 0; int n = 0;
                foreach (var id in new[] { XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip })
                    if (Pose(hand, id, out var tip)) { curl += Vector3.Distance(tip.position, palm.position); n++; }
                curl = n > 0 ? curl / n : 1f;
                float indexCurl = Vector3.Distance(index.position, palm.position);
                s.Fist = !s.MiddlePinch && (wasFist ? curl < FistOff && indexCurl < IndexFistOff : curl < FistOn && indexCurl < IndexFistOn);
                s.Open = !s.Pinch && !s.MiddlePinch && curl > OpenCurl && indexCurl > OpenCurl;
                s.ThumbTip = thumb.position;
                s.FrameCorner = false;
                if (Pose(hand, XRHandJointID.IndexProximal, out var indexBase) && Pose(hand, XRHandJointID.ThumbProximal, out var thumbBase))
                {
                    s.IndexDirection = (index.position - indexBase.position).normalized;
                    s.ThumbDirection = (thumb.position - thumbBase.position).normalized;
                    // An "L": index straight out, thumb clear of it, the two at 40-140 degrees.
                    float angle = Vector3.Angle(s.IndexDirection, s.ThumbDirection);
                    frameDebug[hand.handedness == Handedness.Left ? 0 : 1] =
                        $"index {indexCurl * 100:F0}cm gap {Vector3.Distance(thumb.position, index.position) * 100:F0}cm thumb {Vector3.Distance(thumb.position, indexBase.position) * 100:F0}cm angle {angle:F0} pinch {s.Pinch}";
                    s.FrameCorner = !s.Pinch && !s.MiddlePinch && indexCurl > FrameIndexReach
                        && Vector3.Distance(thumb.position, index.position) > FrameGap
                        && Vector3.Distance(thumb.position, indexBase.position) > FrameThumbReach
                        && angle > 40f && angle < 140f;
                }
            }
            else { s.Pinch = s.Fist = s.MiddlePinch = s.Open = s.FrameCorner = false; s.Tracked = false; }
            s.Stroking = UpdateStroke(handIndex, s);
            if (s.Stroking)
            {
                s.Pinch = s.MiddlePinch = s.Fist = s.FrameCorner = false;
                s.Open = true;
            }
            s.Grab = s.Pinch || s.Fist;
            s.PinchDown = s.Pinch && !wasPinch; s.PinchUp = !s.Pinch && wasPinch;
            s.FistDown = s.Fist && !wasFist; s.FistUp = !s.Fist && wasFist;
            s.GrabDown = s.Grab && !wasGrab; s.GrabUp = !s.Grab && wasGrab;
        }

        /// <summary>
        /// Breaststroke detection, from the palm's motion in tracking space. Starts only on an
        /// ungripped, empty hand sweeping back with the palm leading (the stroke that swims forward),
        /// so reaching toward a coral or pulling along a surface never counts. Once started it holds
        /// through the whole sweep and a short recovery, whatever the fingers do.
        /// </summary>
        static bool UpdateStroke(int i, in State s)
        {
            float dt = Time.deltaTime;
            bool owned = ReefInput.HandBusy(i) || ReefSurfaceHold.Instance && ReefSurfaceHold.Instance.OwnsHand(i);
            if (!s.Tracked || owned || dt <= 0)
            {
                strokeHadPalm[i] = false; strokeVelocity[i] = Vector3.zero; strokeLeft[i] = 0;
                return false;
            }
            Vector3 palm = s.Palm.position;
            strokeVelocity[i] = strokeHadPalm[i] ? Vector3.Lerp(strokeVelocity[i], (palm - strokeLastPalm[i]) / dt, 0.5f) : Vector3.zero;
            strokeLastPalm[i] = palm; strokeHadPalm[i] = true;

            Vector3 v = strokeVelocity[i];
            float speed = v.magnitude;
            bool active = strokeLeft[i] > 0;
            bool pushing = false;
            if (speed > (active ? StrokeKeep : StrokeOn))
            {
                Vector3 dir = v / speed;
                float facing = Vector3.Dot(s.Palm.rotation * Vector3.down, dir);
                if (facing >= StrokeFacing)
                {
                    if (active) pushing = true;
                    else
                    {
                        // Back relative to where the head faces on the level: the stroke that moves you forward.
                        var cam = Camera.main;
                        Vector3 look = cam && cam.transform.parent ? cam.transform.localRotation * Vector3.forward : Vector3.forward;
                        look = Vector3.ProjectOnPlane(look, Vector3.up);
                        look = look.sqrMagnitude > 1e-4f ? look.normalized : Vector3.forward;
                        pushing = !s.Pinch && !s.Fist && Vector3.Dot(dir, look) < -StrokeBack;
                    }
                }
            }
            strokeLeft[i] = pushing ? StrokeGrace : Mathf.Max(0, strokeLeft[i] - dt);
            return strokeLeft[i] > 0;
        }

        static bool Pose(XRHand hand, XRHandJointID id, out Pose pose)
        {
            pose = default;
            return hand.GetJoint(id).TryGetPose(out pose);
        }

        /// <summary>An XRI button driven by a hand gesture, for interactor select inputs.</summary>
        public sealed class Button : IXRInputButtonReader
        {
            public enum Kind { Grab, Pinch }
            readonly int hand; readonly Kind kind;
            public Button(int hand, Kind kind) { this.hand = hand; this.kind = kind; }
            bool SurfaceOwnsInput => SwimLesson.UsingHandAuthoring || ReefSurfaceHold.Instance && ReefSurfaceHold.Instance.OwnsHand(hand) || Photos.ReefPhotoMode.OwnsHands;
            public bool ReadIsPerformed() { if (SurfaceOwnsInput) return false; var s = Get(hand); return kind == Kind.Grab ? s.Grab : s.Pinch; }
            public bool ReadWasPerformedThisFrame() { if (SurfaceOwnsInput) return false; var s = Get(hand); return kind == Kind.Grab ? s.GrabDown : s.PinchDown; }
            public bool ReadWasCompletedThisFrame() { var s = Get(hand); return kind == Kind.Grab ? s.GrabUp : s.PinchUp; }
            public float ReadValue() => ReadIsPerformed() ? 1f : 0f;
            public bool TryReadValue(out float value) { value = ReadValue(); return Get(hand).Tracked; }
        }
    }
}
