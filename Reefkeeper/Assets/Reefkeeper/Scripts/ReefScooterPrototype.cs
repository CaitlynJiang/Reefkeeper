using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Reefkeeper
{
    /// <summary>Two-hand propulsion. Moves the existing swimmer through its CharacterController;
    /// never parents, rotates, or overrides tracking on the camera or hands.</summary>
    public sealed class ReefScooterPrototype : MonoBehaviour
    {
        public ReefXRSwim swimmer;
        public DiveMotor desktopSwimmer;
        public ReefScooterGrip leftGrip, rightGrip;
        [Header("Metres / seconds")]
        [Min(.1f)] public float cruiseSpeed = 1.6f;
        [Min(.05f)] public float acceleration = .65f;
        [Min(.1f)] public float releaseDeceleration = 3f;
        [Min(0)] public float twoHandHoldSeconds = .18f;
        [Header("Steering")]
        [Min(1)] public float headingFollowDegrees = 65f;
        [Range(0, 60)] public float wheelSteeringDegrees = 30f;
        [Range(5, 80)] public float fullWheelTurn = 45f;
        [Range(0, 15)] public float wheelDeadzone = 5f;
        [Range(0, 70)] public float maxPitch = 40f;
        [Min(1)] public float poseFollow = 14f;
        [Header("Grips / released drift")]
        [Min(.02f)] public float grabReach = .14f;
        [Min(.15f)] public float breakDistance = .45f;
        [Min(0)] public float releaseNudge = .3f;
        [Min(.1f)] public float driftDeceleration = 2.5f;
        [Min(.01f)] public float maxDriftDistance = .85f;
        [Min(.01f)] public float collisionRadius = .25f;
        public LayerMask obstacleMask = ~((1 << 2) | (1 << 4) | (1 << 5));
        [Header("Desktop testing")]
        [Min(.3f)] public float desktopGrabReach = 2.5f;
        public bool DesktopHeld { get; private set; }
        public bool Powered { get; private set; }
        public float Speed => driveVelocity.magnitude;
        public Vector3 Heading { get; private set; }
        public bool OwnsHand(int hand) => hand == 0 ? heldLeft || leftGrip && leftGrip.Held : heldRight || rightGrip && rightGrip.Held;
        public static ReefScooterPrototype Active { get; private set; }
        static readonly List<ReefScooterPrototype> instances = new List<ReefScooterPrototype>();
        bool HasGrips => DesktopHeld || heldLeft || heldRight || leftGrip && leftGrip.Held || rightGrip && rightGrip.Held;
        bool DesktopMode => desktopSwimmer && desktopSwimmer.isActiveAndEnabled;
        bool DriverReady => DesktopMode ? !desktopSwimmer.Automated : swimmer && swimmer.isActiveAndEnabled && !swimmer.Automated;
        Transform Driver => DesktopMode ? desktopSwimmer.transform : swimmer.transform;
        Vector3 DriverVelocity => DesktopMode ? desktopSwimmer.Velocity : swimmer.Velocity;
        public bool CanGrab => isActiveAndEnabled && focused && DriverReady
            && (!Active || Active == this || !Active.HasGrips)
            && !ReefToolMenu.BlocksWorldInput && !Photos.ReefPhotoMode.OwnsHands;

#if UNITY_EDITOR
        [Header("Editor hand preview (not included in builds)")]
        public bool previewHands;
        public Transform previewLeft, previewRight;
        public bool previewLeftHeld, previewRightHeld;
        public bool previewFists;
#endif
        bool heldLeft, heldRight, focused = true, driving, coasting;
        float bothAge, driftRemaining;
        float desktopRoll;
        Vector3 driveVelocity, driftVelocity;
        Quaternion leftOffset, rightOffset;
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly ReefScooterContacts contacts = new ReefScooterContacts();
        ReefToolDock[] toolDocks;
        ReefCargoDock[] cargoDocks;
        Photos.ReefScooterPhotoClip[] photoClips;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() { instances.Clear(); Active = null; }
        void OnEnable()
        {
            Heading = transform.forward;
            contacts.Capture(transform);
            toolDocks = GetComponentsInChildren<ReefToolDock>(true);
            cargoDocks = GetComponentsInChildren<ReefCargoDock>(true);
            photoClips = GetComponentsInChildren<Photos.ReefScooterPhotoClip>(true);
            if (!instances.Contains(this)) instances.Add(this);
        }
        void OnDisable() { StopImmediately(); contacts.Restore(); instances.Remove(this); }
        void OnApplicationFocus(bool value) { focused = value; if (!value) StopImmediately(); }

        // One shared swimmer may have several physical scooter variants in the scene.
        // Claim on actual selection, before the next motor tick, so hands cannot split across variants.
        public bool ClaimDriver()
        {
            if (!CanGrab) return false;
            if (Active && Active != this)
            {
                // The previous scooter is released. Preserve its independent drift and the
                // player's current velocity; the new scooter catches that velocity smoothly.
                Active.driving = false;
                Active.driveVelocity = Vector3.zero;
                Active.Powered = false;
                Active.bothAge = 0;
            }
            Active = this;
            if (swimmer) swimmer.scooter = this;
            if (desktopSwimmer) desktopSwimmer.scooter = this;
            return true;
        }

        public static bool DriveForDesktop(DiveMotor motor, float deltaTime)
        {
            var selected = Active && Active.desktopSwimmer == motor ? Active : motor.scooter;
            var keys = Keyboard.current;
            if (keys != null && keys.gKey.wasPressedThisFrame && (!selected || !selected.DesktopHeld))
            {
                ReefScooterPrototype nearest = null;
                float distance = float.PositiveInfinity;
                foreach (var candidate in instances)
                {
                    if (!candidate || candidate.desktopSwimmer != motor || !candidate.CanGrab || !candidate.CanDesktopPickup(motor.view)) continue;
                    float d = (candidate.transform.position - motor.view.transform.position).sqrMagnitude;
                    if (d < distance) { nearest = candidate; distance = d; }
                }
                if (nearest) selected = nearest;
            }
            return selected && selected.isActiveAndEnabled && selected.DriveDesktop(deltaTime);
        }

        public void StopImmediately()
        {
            if (driving) ClearDriverVelocity();
            if (leftGrip) leftGrip.Release();
            if (rightGrip) rightGrip.Release();
            heldLeft = heldRight = Powered = driving = coasting = false;
            DesktopHeld = false; desktopRoll = 0;
            bothAge = driftRemaining = 0; driveVelocity = driftVelocity = Vector3.zero;
            Heading = transform.forward;
            if (Active == this) Active = null;
        }

        void ReadHands(out bool left, out Pose l, out bool right, out Pose r)
        {
            l = r = default;
            left = leftGrip && leftGrip.Read(out l);
            right = rightGrip && rightGrip.Read(out r);
#if UNITY_EDITOR
            if (previewHands)
            {
                left = CanGrab && previewLeftHeld && previewLeft;
                right = CanGrab && previewRightHeld && previewRight;
                if (left) l = new Pose(previewLeft.position, previewLeft.rotation);
                if (right) r = new Pose(previewRight.position, previewRight.rotation);
            }
#endif
        }

        // Called by the swim motor before its normal gestures, using the same movement/collision path.
        public bool Drive(float deltaTime)
        {
            float dt = Mathf.Clamp(deltaTime, 0, .05f);
            if (!swimmer || swimmer.Automated || !focused) { StopImmediately(); return false; }
            ReadHands(out bool left, out var l, out bool right, out var r);
            bool power = leftGrip && rightGrip && leftGrip.PowerGrip && rightGrip.PowerGrip;
#if UNITY_EDITOR
            if (previewHands) power = previewFists;
#endif
            return DriveCore(left, l, right, r, power, dt);
        }

        // G picks up / drops; LMB is two closed grips; A/D rolls the wheel, mouse aims it.
        public bool DriveDesktop(float deltaTime)
        {
            var keys = Keyboard.current; var mouse = Mouse.current;
            if (!DesktopMode || keys == null || mouse == null || !focused) { StopImmediately(); return false; }
            return DesktopCommand(keys.gKey.wasPressedThisFrame, mouse.leftButton.isPressed,
                (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0), deltaTime);
        }

        public bool DesktopCommand(bool toggle, bool thrust, float turn, float deltaTime)
        {
            if (!DesktopMode || !DriverReady) return false;
            float dt = Mathf.Clamp(deltaTime, 0, .05f);
            var camera = desktopSwimmer.view;
            if (!CanGrab || Cursor.lockState != CursorLockMode.Locked) DesktopHeld = false;
            else if (toggle)
            {
                if (DesktopHeld) DesktopHeld = false;
                else if (CanDesktopPickup(camera) && ClaimDriver())
                {
                    DesktopHeld = true; desktopRoll = 0;
                    // Match the initial virtual hand orientation before acquiring offsets.
                    transform.rotation = camera.transform.rotation;
                }
            }
            desktopRoll = Mathf.MoveTowards(desktopRoll, -turn * fullWheelTurn, 90 * dt);
            var rotation = camera.transform.rotation * Quaternion.Euler(0, 0, desktopRoll);
            var center = camera.transform.TransformPoint(new Vector3(0, -.20f, .65f));
            var l = new Pose(center + rotation * Vector3.Scale(leftGrip.transform.localPosition, transform.lossyScale), rotation);
            var r = new Pose(center + rotation * Vector3.Scale(rightGrip.transform.localPosition, transform.lossyScale), rotation);
            return DriveCore(DesktopHeld, l, DesktopHeld, r, DesktopHeld && thrust, dt);
        }

        bool CanDesktopPickup(Camera camera)
        {
            var offset = transform.position - camera.transform.position;
            float along = Vector3.Dot(offset, camera.transform.forward);
            if (along <= 0 || offset.magnitude > desktopGrabReach || Vector3.Cross(offset, camera.transform.forward).magnitude > .34f) return false;
            var tools = FindFirstObjectByType<ReefBrushPickup>();
            var corals = FindFirstObjectByType<ReefCoralPickup>();
            // On G, an aimed stored tool takes priority over the scooter beneath it.
            if (tools && (tools.Carrying || tools.AimingAtDockedTool()) || corals && corals.Held ||
                ReefFeedDispenser.AnyHeld || ReefCoralCapsule.OwnsDesktopAim(camera)) return false;
            foreach (var dock in cargoDocks)
                if (dock && dock.Occupant is ReefFeedDispenser feed && feed.Aimed(camera)) return false;
            int count = Physics.RaycastNonAlloc(camera.transform.position, offset.normalized, hits, offset.magnitude, obstacleMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i=0; i<count; i++)
                if (!IsAttachedCollider(hits[i].collider) && !hits[i].transform.IsChildOf(Driver)) return false;
            return true;
        }

        void ClearDriverVelocity()
        {
            if (DesktopMode) desktopSwimmer.ClearPropulsionVelocity();
            else if (swimmer) swimmer.ClearPropulsionVelocity();
        }

        bool DriveCore(bool left, Pose l, bool right, Pose r, bool powerGesture, float dt)
        {
            bool wasHeld = heldLeft || heldRight;
            if (left && !heldLeft) leftOffset = Quaternion.Inverse(l.rotation) * transform.rotation;
            if (right && !heldRight) rightOffset = Quaternion.Inverse(r.rotation) * transform.rotation;
            heldLeft = left; heldRight = right;
            if (left || right)
            {
                if (!wasHeld || !driving)
                {
                    // A fresh catch starts from the wheel's heading, never an old backwards heading.
                    // Retain only forward momentum, including when re-catching during coast-down.
                    Heading = DesiredHeading(transform.rotation, wheelSteeringDegrees, fullWheelTurn, wheelDeadzone, maxPitch);
                    driveVelocity = Heading * Mathf.Clamp(Vector3.Dot(DriverVelocity, Heading), 0, cruiseSpeed);
                    bothAge = driftRemaining = 0;
                }
                driving = true; coasting = false; driftVelocity = Vector3.zero; Active = this;
                FollowHands(left, l, right, r, dt);
            }
            if (!left && !right && wasHeld)
            {
                coasting = true;
                driftRemaining = maxDriftDistance;
                driftVelocity = driveVelocity + Heading * releaseNudge;
            }
            bool together = left && right && powerGesture && Vector3.Distance(l.position, r.position) > .16f;
            bothAge = together ? bothAge + dt : 0;
            Powered = together && bothAge >= twoHandHoldSeconds && CanGrab;
            if (!driving) return false;
            var desired = DesiredHeading(transform.rotation, wheelSteeringDegrees, fullWheelTurn, wheelDeadzone, maxPitch);
            Heading = Vector3.RotateTowards(Heading, desired, headingFollowDegrees * Mathf.Deg2Rad * dt, 0).normalized;
            driveVelocity = NextVelocity(driveVelocity, Heading, Powered, dt, cruiseSpeed, acceleration, releaseDeceleration);
            var before = Driver.position;
            if (DesktopMode) desktopSwimmer.MovePropelled(driveVelocity, dt);
            else swimmer.MovePropelled(driveVelocity, dt);
            driveVelocity = DriverVelocity; // retain collision response, not hidden speed into a wall
            // Several contact normals can turn a projected slide back against propulsion.
            // Never carry that response into another acceleration/re-grab cycle.
            if (Vector3.Dot(driveVelocity, Heading) < 0)
            {
                driveVelocity = Vector3.zero;
                ClearDriverVelocity();
            }
            if (left || right) transform.position += Driver.position - before;
            if (!left && !right && driveVelocity.sqrMagnitude < .0001f)
            {
                driveVelocity = Vector3.zero;
                ClearDriverVelocity();
                driving = false;
                if (Active == this) Active = null;
            }
            // This final zero-velocity frame still consumes input; swimming requires a new hand motion.
            return true;
        }

        void FollowHands(bool left, Pose l, bool right, Pose r, float dt)
        {
            Quaternion rotation;
            Vector3 position;
            if (left && right)
            {
                var across = r.position - l.position;
                var forward = (l.rotation * leftOffset * Vector3.forward + r.rotation * rightOffset * Vector3.forward) * .5f;
                rotation = TwoHandRotation(across, forward, transform.rotation);
                position = (l.position + r.position) * .5f - rotation * Vector3.Scale((leftGrip.transform.localPosition + rightGrip.transform.localPosition) * .5f, transform.lossyScale);
            }
            else
            {
                var pose = left ? l : r;
                rotation = pose.rotation * (left ? leftOffset : rightOffset);
                position = pose.position - rotation * Vector3.Scale(left ? leftGrip.transform.localPosition : rightGrip.transform.localPosition, transform.lossyScale);
            }
            float t = 1 - Mathf.Exp(-poseFollow * dt);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, t), Quaternion.Slerp(transform.rotation, rotation, t));
        }

        public static Quaternion TwoHandRotation(Vector3 across, Vector3 forward, Quaternion fallback)
        {
            if (across.sqrMagnitude < .0256f) return fallback;
            var right = across.normalized;
            forward = Vector3.ProjectOnPlane(forward, right);
            if (forward.sqrMagnitude < .01f) return fallback;
            return Quaternion.LookRotation(forward.normalized, Vector3.Cross(forward, right).normalized);
        }

        public static Vector3 DesiredHeading(Quaternion wheel, float steering, float fullTurn, float deadzone, float pitchLimit)
        {
            var forward = wheel * Vector3.forward;
            var levelRight = Vector3.Cross(Vector3.up, forward).normalized;
            if (levelRight.sqrMagnitude < .01f) levelRight = wheel * Vector3.right;
            float roll = Vector3.SignedAngle(levelRight, wheel * Vector3.right, forward);
            float amount = Mathf.Sign(roll) * Mathf.InverseLerp(deadzone, Mathf.Max(deadzone + 1, fullTurn), Mathf.Abs(roll));
            // Clockwise wheel turn (negative roll) steers right. Do not rotate the XR origin.
            var aimed = Quaternion.AngleAxis(-amount * steering, Vector3.up) * forward;
            float yaw = Mathf.Atan2(aimed.x, aimed.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aimed.y, -1, 1)) * Mathf.Rad2Deg, -pitchLimit, pitchLimit);
            return Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
        }

        public static Vector3 NextVelocity(Vector3 velocity, Vector3 heading, bool powered, float dt, float speed, float acceleration, float deceleration)
            => Vector3.MoveTowards(velocity, powered ? heading.normalized * speed : Vector3.zero, (powered ? acceleration : deceleration) * dt);

        bool IsAttachedCollider(Collider collider)
        {
            // Scene queries still see solid XRI grab targets even when contact overrides
            // exclude every layer. This includes cargo mounted on another scooter.
            if (collider.excludeLayers.value == -1 && collider.includeLayers.value == 0) return true;
            if (collider.transform.IsChildOf(transform)) return true;
            // Docked objects deliberately keep their original parent for XRI ownership.
            if (toolDocks != null) foreach (var dock in toolDocks)
                if (dock && dock.Occupant && collider.transform.IsChildOf(dock.Occupant.transform)) return true;
            if (cargoDocks != null) foreach (var dock in cargoDocks)
                if (dock && dock.Occupant && collider.transform.IsChildOf(dock.Occupant.transform)) return true;
            if (photoClips != null) foreach (var clip in photoClips)
                if (clip && clip.Occupant && collider.transform.IsChildOf(clip.Occupant.transform)) return true;
            return false;
        }

        void LateUpdate()
        {
            if (!DriverReady) { StopImmediately(); return; }
            if (!coasting || heldLeft || heldRight) return;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            var next = Vector3.MoveTowards(driftVelocity, Vector3.zero, driftDeceleration * dt);
            var travel = (driftVelocity + next) * (.5f * dt);
            driftVelocity = next;
            travel = Vector3.ClampMagnitude(travel, driftRemaining);
            float distance = travel.magnitude;
            if (distance > .00001f)
            {
                int count = Physics.SphereCastNonAlloc(transform.position, collisionRadius, travel.normalized, hits, distance + .01f, obstacleMask, QueryTriggerInteraction.Ignore);
                float allowed = distance;
                if (count == hits.Length) allowed = 0;
                else for (int i = 0; i < count; i++)
                {
                    var c = hits[i].collider;
                    if (IsAttachedCollider(c) || c.transform.IsChildOf(Driver)) continue;
                    allowed = Mathf.Min(allowed, Mathf.Max(0, hits[i].distance - .01f));
                }
                transform.position += travel.normalized * allowed;
                driftRemaining -= allowed;
                if (allowed < distance) driftVelocity = Vector3.zero;
            }
            if (driftVelocity.sqrMagnitude < .0001f || driftRemaining <= .0001f)
            { coasting = false; driftVelocity = Vector3.zero; }
        }
    }
}
