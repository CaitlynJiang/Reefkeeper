using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace Reefkeeper
{
    // Swimming for the XR rig.
    // Headset: left stick swims where you look, left stick click boosts,
    // right stick left/right snap-turns, right stick up/down rises/sinks.
    // Bare hands: sweep an open palm back to stroke forward (breaststroke; it overrides every
    // other hand gesture while it lasts, see ReefHands.State.Stroking), or hold an open
    // hand out at arm's length to glide where the fingers point.
    // Editor simulator (FPS mode): WASD + Q/E, Shift boosts, B brakes.
    // Run before the simulator; it still owns head/hand tracking and grip input.
    [DefaultExecutionOrder(-32000)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class ReefXRSwim : MonoBehaviour
    {
        public Camera view;
        public XRInteractionSimulator simulator;
        public bool Automated;
        public ReefScooterPrototype scooter;
        [Tooltip("Degrees per snap turn.\n每次转身的角度")]
        public float snapTurnAngle = 45;
        [Header("Bare hands")]
        [Tooltip("Body acceleration per m/s of palm speed during a stroke.\n划水推力")]
        public float strokeGain = 2.5f;
        [Tooltip("Slower palm motion is reaching, not swimming (m/s).")]
        public float strokeMinSpeed = 0.35f;
        public float strokeMaxSpeed = 3f;
        [Tooltip("Palm this far from the head counts as an outstretched arm (m).")]
        public float glideReach = 0.42f;
        [Tooltip("A hand further than this under the head hangs at the side: resting, not gliding (m).\n手垂到头部以下这么多时不算滑行")]
        public float restingHandDrop = 0.4f;
        public float glideHoldSeconds = 0.35f;
        [Tooltip("Glide speed as a fraction of cruise speed.\n滑行速度")]
        public float glideSpeed = 0.55f;

        // Debug A/B, toggled from the dive card ("Glide: OLD/NEW"). OLD: the 0.4 m drop test above.
        // NEW: open hand, in front of the head and above an angle below the head's level horizon.
        public static bool AngleGlide;
        [Tooltip("NEW glide: lowest palm angle below the head's level horizon (degrees).\n新滑行：手掌低于头部水平线的最大角度")]
        public float glideMinElevation = -40f;
        [Tooltip("NEW glide: palm at least this far in front of the head, along the level view (m).\n新滑行：手掌至少在头前方多远")]
        public float glideMinFront = 0.25f;
        public struct GlideProbe { public bool tracked, busy, open, armOut; public float distance, drop, elevation, front, speed, held; }
        /// <summary>Per-hand numbers behind the glide test (0 = left, 1 = right), for the debug readout.</summary>
        public static readonly GlideProbe[] Probes = new GlideProbe[2];
        public Vector3 Velocity { get; private set; }
        /// <summary>True while an outstretched hand is gliding.</summary>
        public bool Gliding { get; private set; }
        public bool GlidingTogether { get; private set; }
        public bool Braking { get; private set; }
        const float HandsTogetherDistance = .16f;
        readonly Vector3[] lastPalm = new Vector3[2], palmVelocity = new Vector3[2];
        readonly bool[] hadPalm = new bool[2];
        readonly float[] glideHeld = new float[2];
        CharacterController body;
        ReefCollisionAudio collisionAudio;
        ReefSurfaceHold surfaceHold;
        InputAction moveAction, lookAction, boostAction;
        bool turnArmed = true;

        const float StickDeadzone = 0.15f, TurnPress = 0.75f, TurnRelease = 0.3f, RiseDeadzone = 0.4f;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            collisionAudio = GetComponent<ReefCollisionAudio>() ?? gameObject.AddComponent<ReefCollisionAudio>();
            surfaceHold = GetComponent<ReefSurfaceHold>() ?? gameObject.AddComponent<ReefSurfaceHold>();
            // The starter rig's 1 mm cutoff discards slow movement at high frame rates.
            body.minMoveDistance = 0;
            moveAction = new InputAction("Swim", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            lookAction = new InputAction("Turn and rise", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            boostAction = new InputAction("Boost", InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}");
        }
        void OnEnable() { moveAction.Enable(); lookAction.Enable(); boostAction.Enable(); }
        void OnDisable() { moveAction.Disable(); lookAction.Disable(); boostAction.Disable(); surfaceHold.ReleaseAll(); if (scooter) scooter.StopImmediately(); Velocity = Vector3.zero; }
        void OnDestroy() { moveAction.Dispose(); lookAction.Dispose(); boostAction.Dispose(); }

        void Update()
        {
            if(ReefBasketCoralMenu.BlocksInput || SwimLesson.UsingHandAuthoring)
            {
                Velocity=Vector3.zero;Gliding=GlidingTogether=Braking=false;
                surfaceHold.ReleaseAll();surfaceHold.RequireNewStroke();
                for(int i=0;i<2;i++){hadPalm[i]=false;palmVelocity[i]=Vector3.zero;glideHeld[i]=0;}
                if(scooter)scooter.StopImmediately();if(simulator)simulator.bodyTranslateMultiplier=0;
                return;
            }
            if (!Hands.ReefInput.HandsMode || Automated || simulator && simulator.manipulatingFPS)
                surfaceHold.ReleaseAll();
            if (!view) return;
            if (!Automated && scooter && scooter.Drive(Time.deltaTime))
            {
                surfaceHold.ReleaseAll();
                surfaceHold.RequireNewStroke();
                Gliding = GlidingTogether = false;
                for (int i = 0; i < 2; i++) { hadPalm[i] = false; palmVelocity[i] = Vector3.zero; glideHeld[i] = 0; }
                return;
            }
            // The simulator is EditorOnly, so it is missing on the headset.
            if (simulator)
            {
                bool swimming = simulator.manipulatingFPS;
                simulator.bodyTranslateMultiplier = swimming ? 0 : 0.65f;
                if (Automated) return;
                if (swimming) { KeyboardSwim(); return; }
            }
            if (Automated) return;
            if (Hands.ReefInput.HandsMode) HandSwim();
            else ControllerSwim();
        }

        void HandSwim()
        {
            float dt = Time.deltaTime;
            Gliding = false;
            GlidingTogether = false;
            Braking = false;
            if (dt <= 0) return;
            // Hand joints and the camera's local pose share the camera offset's space.
            var space = view.transform.parent;
            if (surfaceHold.Step(space))
            {
                Velocity = Vector3.zero;
                for (int i = 0; i < 2; i++) { hadPalm[i] = false; palmVelocity[i] = Vector3.zero; glideHeld[i] = 0; }
                return;
            }
            var left = Hands.ReefHands.Get(0);
            var right = Hands.ReefHands.Get(1);
            bool together = left.Tracked && right.Tracked &&
                Vector3.Distance(left.Palm.position, right.Palm.position) <= HandsTogetherDistance;
            bool braking = together && left.Fist && right.Fist && !Hands.ReefInput.HandBusy(0)
                && !Hands.ReefInput.HandBusy(1) && !Photos.ReefPhotoMode.OwnsHands
                && !ReefToolMenu.BlocksWorldInput;
            Vector3 head = view.transform.localPosition, thrust = Vector3.zero, glide = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                var hand = Hands.ReefHands.Get(i);
                Probes[i] = new GlideProbe { tracked = hand.Tracked, busy = hand.Tracked };
                // A breaststroke beats every other gesture: photo framing, the dive card, the journal
                // pinch and reaching near grabbables all yield to it. Only a hand that already holds
                // something (or a surface) stays out of the swim.
                bool stroking = hand.Stroking;
                // A hand that pinches, grips or holds something is working, not swimming.
                if (!hand.Tracked || Hands.ReefInput.HandBusy(i) || !stroking && (hand.Grab || i == 0 && hand.MiddlePinch || Photos.ReefPhotoMode.OwnsHands || DiveCardMock.Instance && DiveCardMock.Instance.OwnsHand(i))) { hadPalm[i] = false; glideHeld[i] = 0; continue; }
                // A hand reaching for something it can grab is not swimming: an open palm pushed
                // toward a coral would otherwise count as a stroke and shove the body backwards.
                if (!stroking && ReachingForGrabbable(space.TransformPoint(hand.Palm.position)))
                { hadPalm[i] = false; palmVelocity[i] = Vector3.zero; glideHeld[i] = 0; continue; }
                Vector3 relative = hand.Palm.position - head;
                palmVelocity[i] = hadPalm[i] ? Vector3.Lerp(palmVelocity[i], (relative - lastPalm[i]) / dt, 0.5f) : Vector3.zero;
                lastPalm[i] = relative; hadPalm[i] = true;

                if (!surfaceHold.CanSwim(i, hand))
                { hadPalm[i] = false; palmVelocity[i] = Vector3.zero; glideHeld[i] = 0; continue; }

                Vector3 palmFacing = space.TransformDirection(hand.Palm.rotation * Vector3.down);
                thrust += StrokeThrust(space.TransformVector(palmVelocity[i]), palmFacing, strokeMinSpeed) * strokeGain;

                float palmSpeed = palmVelocity[i].magnitude;
                // Head frame without pitch/roll: looking down at the lap must not put the lap "in front".
                Vector3 level = Vector3.ProjectOnPlane(view.transform.localRotation * Vector3.forward, Vector3.up);
                float front = level.sqrMagnitude > 1e-4f ? Vector3.Dot(relative, level.normalized) : relative.z;
                float elevation = relative.sqrMagnitude > 1e-6f ? Mathf.Asin(Mathf.Clamp(relative.normalized.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
                bool armOut = AngleGlide
                    ? relative.magnitude > glideReach && hand.Open && front > glideMinFront && elevation > glideMinElevation && palmSpeed < 0.25f
                    : relative.magnitude > glideReach && relative.y > -restingHandDrop && palmSpeed < 0.25f;
                glideHeld[i] = armOut ? glideHeld[i] + dt : 0;
                if (glideHeld[i] >= glideHoldSeconds) glide += space.TransformDirection(hand.Palm.rotation * Vector3.forward);
                Probes[i] = new GlideProbe { tracked = true, open = hand.Open, armOut = armOut, distance = relative.magnitude,
                    drop = relative.y, elevation = elevation, front = front, speed = palmSpeed, held = glideHeld[i] };
            }
            if (thrust.sqrMagnitude > 0) Velocity = Vector3.ClampMagnitude(Velocity + thrust * Mathf.Min(dt, 0.05f), strokeMaxSpeed);
            Gliding = glide.sqrMagnitude > 0.01f;
            GlidingTogether = together && Gliding && glideHeld[0] >= glideHoldSeconds && glideHeld[1] >= glideHoldSeconds;
            Tick(Gliding ? glide.normalized * glideSpeed : Vector3.zero, false, braking, dt);
        }

        /// <summary>How close (m) a palm must be to something grabbable to count as reaching for it.</summary>
        public float reachForGrab = 0.3f;
        readonly Collider[] nearby = new Collider[24];

        bool ReachingForGrabbable(Vector3 palm)
        {
            int n = Physics.OverlapSphereNonAlloc(palm, reachForGrab, nearby, ~0, QueryTriggerInteraction.Collide);
            for (int k = 0; k < n; k++)
            {
                var grip = nearby[k].GetComponentInParent<ReefScooterGrip>();
                if (grip && grip.isActiveAndEnabled && !grip.Held) return true;
                var grab = nearby[k].GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
                if (grab && grab.isActiveAndEnabled && !grab.isSelected) return true;
            }
            return false;
        }

        /// <summary>
        /// Push from one palm moving through the water: opposite the hand's motion, scaled by how
        /// far it beats <paramref name="minSpeed"/> and by how squarely the palm faces that motion
        /// (an edge-on recovery stroke pushes nothing).
        /// </summary>
        public static Vector3 StrokeThrust(Vector3 handVelocity, Vector3 palmFacing, float minSpeed)
        {
            float speed = handVelocity.magnitude;
            if (speed <= minSpeed) return Vector3.zero;
            float facing = Vector3.Dot(palmFacing, handVelocity / speed);
            if (facing < 0.3f) return Vector3.zero;
            return -handVelocity / speed * (speed - minSpeed) * facing;
        }

        void KeyboardSwim()
        {
            var k = Keyboard.current;
            if (k == null) return;
            var axes = new Vector3((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0),
                (k.eKey.isPressed ? 1 : 0) - (k.qKey.isPressed ? 1 : 0),
                (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0));
            var direction = view.transform.right * axes.x + Vector3.up * axes.y + view.transform.forward * axes.z;
            Tick(direction, k.leftShiftKey.isPressed, k.bKey.isPressed, Time.deltaTime);
        }

        void ControllerSwim()
        {
            Vector2 move = moveAction.ReadValue<Vector2>();
            if (move.magnitude < StickDeadzone) move = Vector2.zero;
            Vector2 look = lookAction.ReadValue<Vector2>();

            // Right stick: sideways snap-turns, up/down rises/sinks; whichever axis dominates wins.
            bool sideways = Mathf.Abs(look.x) > Mathf.Abs(look.y);
            if (turnArmed && sideways && Mathf.Abs(look.x) > TurnPress)
            {
                transform.RotateAround(view.transform.position, Vector3.up, Mathf.Sign(look.x) * snapTurnAngle);
                Physics.SyncTransforms(); // so the CharacterController doesn't snap back
                Velocity = Quaternion.Euler(0, Mathf.Sign(look.x) * snapTurnAngle, 0) * Velocity;
                turnArmed = false;
            }
            else if (Mathf.Abs(look.x) < TurnRelease) turnArmed = true;
            float rise = !sideways && Mathf.Abs(look.y) > RiseDeadzone
                ? Mathf.Sign(look.y) * Mathf.InverseLerp(RiseDeadzone, 1, Mathf.Abs(look.y)) : 0;

            var direction = view.transform.right * move.x + view.transform.forward * move.y + Vector3.up * rise;
            Tick(Vector3.ClampMagnitude(direction, 1), boostAction.IsPressed(), false, Time.deltaTime);
        }

        public void Tick(Vector3 worldDirection, bool boost, bool brake, float dt)
        {
            Braking = brake;
            dt = Mathf.Clamp(dt, 0, 0.05f);
            body.center = transform.InverseTransformPoint(view.transform.position);
            Velocity = DiveMotor.IntegrateVelocity(Velocity, worldDirection, boost, brake, dt, 2.1f, 4, 3.5f, 1.1f, 12);
            MoveVelocity(dt);
        }

        public void MovePropelled(Vector3 velocity, float dt)
        {
            if(ReefBasketCoralMenu.BlocksInput || SwimLesson.UsingHandAuthoring){ClearPropulsionVelocity();return;}
            Braking = false;
            Velocity = velocity;
            body.center = transform.InverseTransformPoint(view.transform.position);
            MoveVelocity(Mathf.Clamp(dt, 0, .05f));
        }

        public void ClearPropulsionVelocity() => Velocity = Vector3.zero;

        void MoveVelocity(float dt)
        {
            // Only collide while actually moving. The capsule follows the head, so a Move every frame
            // shoved the player backwards whenever they leaned or reached over the cart or a rack.
            if (Velocity.sqrMagnitude < 1e-8f) Velocity = Vector3.zero;
            else collisionAudio.Move(body, Velocity * dt);
            if (view.transform.position.y > 14.2f)
            {
                body.Move(Vector3.down * (view.transform.position.y - 14.2f));
                Velocity = Vector3.zero;
            }
            var p = view.transform.position;
            var radial = new Vector3(p.x, 0, p.z);
            if (radial.magnitude > 44) { body.Move(radial.normalized * (44 - radial.magnitude)); Velocity = Vector3.zero; }
        }
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            collisionAudio.Contact(Velocity, hit.normal);
            float into = Vector3.Dot(Velocity, hit.normal);
            if (into < 0) Velocity -= hit.normal * into;
        }
    }
}
