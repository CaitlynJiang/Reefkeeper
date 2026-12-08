using Reefkeeper.Hands;
using UnityEngine;

namespace Reefkeeper.Creatures
{
    /// <summary>
    /// A harbor seal pup that lives in the kelp forest. It only exists while the player is in or near the
    /// forest (<see cref="zone"/>): outside it the model is switched off and nothing but a distance check runs.
    ///
    /// It reads the player's body language:
    /// - rushing at it, waving, or reaching for it: a flick of the tail and it is gone, back after a while;
    /// - stopping, lowering both hands and looking at it: it comes closer and swims a circle round the player;
    /// - staying still: it comes face to face with the mask, looks in, then rolls away.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class SealPup : MonoBehaviour
    {
        public enum Phase { Hidden, Wander, Startled, Wary, Curious, Circle, Face, Leaving }

        [Header("Where it lives 活动范围")]
        [Tooltip("The kelp forest, in world space. It swims only in here.")] public Bounds zone = new Bounds(Vector3.zero, Vector3.one * 20f);
        [Tooltip("It appears when the player is this close to the forest (m), and goes when twice as far.\n玩家离海藻区多近时才出现")]
        public float appearMargin = 3f;
        [Tooltip("Swims this high over the seabed (m).")] public Vector2 swimHeight = new Vector2(0.6f, 3.5f);

        [Header("Reading the player 判断玩家动作")]
        [Tooltip("Swimming toward it faster than this scares it (m/s).\n朝它冲过去的速度阈值")] public float rushSpeed = 0.55f;
        [Tooltip("A hand moving faster than this near it is waving (m/s).\n挥手速度阈值")] public float waveSpeed = 1.3f;
        [Tooltip("A hand this close to its body is reaching for it (m).\n伸手距离")] public float reachDistance = 0.3f;
        [Tooltip("Hands this far under the eyes count as lowered (m).\n手放低的高度")] public float handsLow = 0.3f;
        [Tooltip("Still means the head moves slower than this (m/s).")] public float stillSpeed = 0.2f;
        [Tooltip("Looking at it: within this angle of the view (degrees).")] public float lookAngle = 30f;
        [Tooltip("Seconds of calm before it comes closer.\n保持安静多久它才靠近")] public float calmToApproach = 1.5f;
        [Tooltip("It notices calm players this close (m).")] public float noticeDistance = 10f;
        [Tooltip("How often a wander goal is near the player: it is curious about divers.\n游荡时靠近玩家附近的概率")]
        [Range(0f, 1f)] public float curiosity = 0.5f;

        [Header("Coming close 靠近")]
        public float circleRadius = 1.7f;
        [Tooltip("Speed round the player (m/s): one circle takes about 2π × radius ÷ this.\n绕圈速度")] public float circleSpeed = 0.95f;
        [Tooltip("Its nose stops this far from the mask (m).\n对视时离面罩的距离")] public float faceDistance = 0.45f;
        [Tooltip("Seconds face to face before it rolls away.")] public float faceSeconds = 9f;
        [Tooltip("Seconds it stays shy after a scare.\n受惊后多久回来")] public Vector2 waryAfterScare = new Vector2(8f, 14f);

        [Header("Swimming 游动")]
        public float cruiseSpeed = 0.7f, fleeSpeed = 2.4f;
        [Tooltip("Degrees per second.")] public float turnSpeed = 90f;

        [Header("Parts (set by SealPupBuilder) 部件")]
        public GameObject model;
        public Animator animator;
        public Transform head, body;

        /// <summary>Its id in the photo album and on the animal board (ReefSpecies).</summary>
        public const string Species = "SealPup";
        /// <summary>It moves about like the fish, so a photo counts from a little further than a coral (m).</summary>
        public const float PhotoReach = 2.5f;
        public static readonly System.Collections.Generic.List<SealPup> All = new System.Collections.Generic.List<SealPup>();
        /// <summary>Only while it is out in the forest (its model is switched off away from it).</summary>
        public bool Photographable => State != Phase.Hidden && model && model.activeInHierarchy;

        public Phase State { get; private set; } = Phase.Hidden;
        /// <summary>0 to 1: how long the player has kept calm, as it sees it.</summary>
        public float Calm { get; private set; }
        public string LastScare { get; private set; } = "";
        public Transform Body => model ? model.transform : transform;

        Transform eye;
        Vector3 lastEye, eyeVelocity, goal, headForward;
        readonly Vector3[] lastHand = new Vector3[2], handVelocity = new Vector3[2];
        readonly bool[] hadHand = new bool[2];
        float clock, speed, turn, nextCheck, waryUntil, circled, nextIdle, nextRoll, shy;
        bool hovering;
        static readonly int TurnId = Animator.StringToHash("Turn"), HoverId = Animator.StringToHash("Hover"), RollId = Animator.StringToHash("Roll");
        readonly RaycastHit[] hits = new RaycastHit[8];

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        void Start()
        {
            if (head && model) headForward = head.InverseTransformDirection(model.transform.forward);
            model.SetActive(false);
        }

        void Update()
        {
            var view = Camera.main;
            if (!view) return;
            eye = view.transform;
            if (State == Phase.Hidden)
            {
                if (Time.time < nextCheck) return;
                nextCheck = Time.time + 0.25f;
                if (Near(appearMargin)) Appear();
                return;
            }
            if (!Near(appearMargin * 2f)) { Hide(); return; }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            clock += dt;
            Sense(dt);
            Decide(dt);
            Move(dt);
            Animate(dt);
        }

        bool Near(float margin)
        {
            var b = zone;
            b.Expand(margin * 2f);
            return b.Contains(eye.position);
        }

        // ------------------------------------------------------------------ appearing

        void Appear()
        {
            // Somewhere in the forest it can't be seen popping in: away from the player, behind them if possible.
            Vector3 best = zone.center; float score = float.NegativeInfinity;
            bool hinted = appearHint.HasValue;
            if (hinted) { best = appearHint.Value; appearHint = null; }
            else for (int i = 0; i < 24; i++)
            {
                var p = RandomPoint();
                var to = p - eye.position;
                // 6-10 m off (near enough to find, far enough not to be in the player's face), out of view.
                float s = -Mathf.Abs(to.magnitude - 8f) - Vector3.Dot(eye.forward, to.normalized) * 4f;
                if (to.magnitude < 5f) s -= 100f;   // never right beside the player, even behind them
                if (s > score) { score = s; best = p; }
            }
            Body.SetPositionAndRotation(best, Quaternion.LookRotation(Flat(zone.center - best)));
            model.SetActive(true);
            lastEye = eye.position; eyeVelocity = Vector3.zero;
            for (int i = 0; i < 2; i++) hadHand[i] = false;
            Calm = 0f; speed = cruiseSpeed;
            goal = hinted ? best + Random.insideUnitSphere * 1.5f : RandomPoint();
            Enter(Phase.Wander);
        }

        Vector3? appearHint;

        /// <summary>
        /// Reef tour: the next time it appears, it comes in around <paramref name="spot"/> (its tour stop)
        /// instead of somewhere random out of view. Then it goes on living as usual.
        /// </summary>
        public void SpawnNear(Vector3 spot)
        {
            appearHint = spot;
            if (State != Phase.Hidden) Hide();   // comes back at the spot once the player is near its forest
        }

        void Hide()
        {
            model.SetActive(false);
            State = Phase.Hidden;
            nextCheck = Time.time + 0.25f;
        }

        Vector3 RandomPoint()
        {
            var p = new Vector3(Random.Range(zone.min.x, zone.max.x), zone.center.y, Random.Range(zone.min.z, zone.max.z));
            p.y = Ground(p) + Random.Range(swimHeight.x, swimHeight.y);
            return p;
        }

        // A spot a few metres from the player, on their side of the forest.
        Vector3 PointNearPlayer()
        {
            var p = eye.position + Quaternion.AngleAxis(Random.Range(-70f, 70f), Vector3.up) * Flat(eye.forward).normalized * Random.Range(3.5f, 6f);
            p.x = Mathf.Clamp(p.x, zone.min.x, zone.max.x); p.z = Mathf.Clamp(p.z, zone.min.z, zone.max.z);
            p.y = Mathf.Clamp(eye.position.y + Random.Range(-1f, 0.5f), Ground(p) + swimHeight.x, Ground(p) + swimHeight.y);
            return p;
        }

        float Ground(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(new Ray(new Vector3(p.x, zone.max.y + 5f, p.z), Vector3.down), hits, zone.size.y + 40f, ~0, QueryTriggerInteraction.Ignore);
            float best = zone.min.y;
            for (int i = 0; i < n; i++)
                if (!hits[i].rigidbody && !hits[i].collider.GetComponentInParent<CharacterController>()) best = Mathf.Max(best, hits[i].point.y);
            return n > 0 ? best : zone.min.y;
        }

        // ------------------------------------------------------------------ what the player is doing

        bool rushing, waving, reaching, still, handsDown, looking;
        /// <summary>What it reads from the player this frame, for checks and debugging.</summary>
        public string Reading => $"still {still}, hands down {handsDown}, looking {looking}, calm {Calm:F2}";

        void Sense(float dt)
        {
            float k = 1f - Mathf.Exp(-dt * 8f);
            eyeVelocity = Vector3.Lerp(eyeVelocity, (eye.position - lastEye) / Mathf.Max(dt, 1e-4f), k);
            lastEye = eye.position;
            var centre = body ? body.position : Body.position;
            var toPup = centre - eye.position;
            float distance = toPup.magnitude;
            rushing = distance < 4.5f && Vector3.Dot(eyeVelocity, toPup / Mathf.Max(distance, 1e-3f)) > rushSpeed;
            still = eyeVelocity.magnitude < stillSpeed;
            // Once it is coming over, a glance slightly aside doesn't break the spell.
            looking = Vector3.Angle(eye.forward, toPup) < lookAngle * (State == Phase.Curious ? 1.8f : 1f) && distance < noticeDistance;
            waving = reaching = false;
            handsDown = true;
            for (int i = 0; i < 2; i++)
            {
                if (!ReefInput.TryGetPosition(i, out var hand)) { hadHand[i] = false; continue; }
                // Relative to the head, so swimming along doesn't count as moving the hands.
                var relative = hand - eye.position;
                handVelocity[i] = hadHand[i] ? Vector3.Lerp(handVelocity[i], (relative - lastHand[i]) / Mathf.Max(dt, 1e-4f), k) : Vector3.zero;
                lastHand[i] = relative; hadHand[i] = true;
                float fromPup = DistanceToBody(hand);
                if (handVelocity[i].magnitude > waveSpeed && Vector3.Distance(hand, centre) < 3f) waving = true;
                bool grabbing = ReefInput.HandsMode && ReefHands.Get(i).Grab;
                if (fromPup < reachDistance || grabbing && fromPup < reachDistance + 0.15f) reaching = true;
                if (relative.y > -handsLow || handVelocity[i].magnitude > 0.5f) handsDown = false;
            }
            // Once it is circling or face to face it no longer needs watching: it is round the side or behind.
            bool close = State == Phase.Circle || State == Phase.Face;
            bool calm = still && handsDown && (looking || close);
            Calm = Mathf.Clamp01(Calm + (calm ? dt / calmToApproach : -dt / (calmToApproach * 0.5f)));
        }

        // Distance from a point to the seal's body, as a capsule from tail to nose.
        float DistanceToBody(Vector3 p)
        {
            var t = Body;
            var from = t.position + t.up * 0.15f - t.forward * 0.35f;
            var to = head ? head.position : t.position + t.forward * 0.4f;
            var line = to - from;
            float along = Mathf.Clamp01(Vector3.Dot(p - from, line) / Mathf.Max(line.sqrMagnitude, 1e-4f));
            return Mathf.Max(0f, Vector3.Distance(p, from + line * along) - 0.14f);
        }

        // ------------------------------------------------------------------ what it does

        void Decide(float dt)
        {
            bool shyNow = State == Phase.Startled || State == Phase.Wary;
            if (!shyNow && (rushing || waving || reaching)) { Scare(rushing ? "rush" : waving ? "wave" : "reach"); return; }
            var centre = eye.position;
            float distance = Vector3.Distance(Body.position, centre);
            switch (State)
            {
                case Phase.Wander:
                    // A quiet player draws it over; otherwise it only now and then drifts their way.
                    bool quiet = still && handsDown && Vector3.Distance(Body.position, eye.position) < noticeDistance * 1.8f;
                    if (Vector3.Distance(Body.position, goal) < 0.8f || clock > 14f || quiet && clock > 2f && Vector3.Distance(goal, eye.position) > 7f)
                    { goal = quiet || Random.value < curiosity ? PointNearPlayer() : RandomPoint(); clock = 0f; }
                    if (Time.time > nextIdle) { hovering = true; if (Time.time > nextIdle + Random.Range(2.5f, 4f)) { hovering = false; nextIdle = Time.time + Random.Range(8f, 16f); } }
                    if (Time.time > nextRoll && !hovering) { animator.SetTrigger(RollId); nextRoll = Time.time + Random.Range(18f, 30f); }
                    if (Calm >= 1f && Time.time > shy) Enter(Phase.Curious);
                    break;
                case Phase.Startled:
                    if (clock > 2.2f) Enter(Phase.Wary);
                    break;
                case Phase.Wary:
                    if (Time.time > waryUntil) { goal = RandomPoint(); Enter(Phase.Wander); }
                    break;
                case Phase.Curious:
                    if (Calm <= 0f) { Enter(Phase.Wander); break; }
                    if (distance < circleRadius + 0.5f && Calm >= 1f) { circled = 0f; Enter(Phase.Circle); }
                    break;
                case Phase.Circle:
                    if (Calm <= 0f && clock > 1f) { Enter(Phase.Wander); break; }
                    if (circled >= 340f && Calm >= 1f) Enter(Phase.Face);
                    break;
                case Phase.Face:
                    if (Calm <= 0.3f || clock > faceSeconds) { animator.SetTrigger(RollId); shy = Time.time + 20f; goal = AwayPoint(4f); Enter(Phase.Leaving); }
                    break;
                case Phase.Leaving:
                    if (clock > 4f || Vector3.Distance(Body.position, goal) < 1f) { goal = RandomPoint(); Enter(Phase.Wander); }
                    break;
            }
        }

        void Scare(string why)
        {
            LastScare = why;
            Calm = 0f;
            goal = AwayPoint(5f);
            speed = Mathf.Max(speed, fleeSpeed * 0.8f);   // a flick of the tail: gone at once, not a slow start
            waryUntil = Time.time + Random.Range(waryAfterScare.x, waryAfterScare.y);
            shy = waryUntil + 4f;
            hovering = false;
            Enter(Phase.Startled);
        }

        Vector3 AwayPoint(float far)
        {
            var away = Flat(Body.position - eye.position);
            if (away.sqrMagnitude < 0.01f) away = Flat(eye.forward);
            var p = Body.position + away.normalized * far + Vector3.up * 0.4f;
            p.x = Mathf.Clamp(p.x, zone.min.x, zone.max.x); p.z = Mathf.Clamp(p.z, zone.min.z, zone.max.z);
            p.y = Mathf.Max(p.y, Ground(p) + swimHeight.x);
            return p;
        }

        void Enter(Phase next) { State = next; clock = 0f; if (next != Phase.Wander) hovering = false; }

        // ------------------------------------------------------------------ moving

        void Move(float dt)
        {
            var t = Body;
            var eyeAt = eye.position;
            Vector3 target = goal; float want = cruiseSpeed; Vector3? face = null; float agility = 1f;
            switch (State)
            {
                case Phase.Wander: want = hovering ? 0f : cruiseSpeed; break;
                case Phase.Startled: want = fleeSpeed; agility = 5f; break;   // whips round
                case Phase.Wary:
                    // Keeps its distance and an eye on the player.
                    var off = t.position - eyeAt;
                    target = off.magnitude < 4.5f ? t.position + off.normalized * 2f : t.position;
                    want = off.magnitude < 4.5f ? cruiseSpeed : 0f;
                    face = eyeAt - t.position;
                    break;
                case Phase.Curious:
                    target = eyeAt + Flat(t.position - eyeAt).normalized * (circleRadius + 0.2f) + Vector3.down * 0.15f;
                    want = Mathf.Lerp(0.5f, 0.95f, Mathf.InverseLerp(3f, 8f, Vector3.Distance(t.position, eyeAt)));   // slows as it nears
                    break;
                case Phase.Circle:
                {
                    var around = Flat(t.position - eyeAt);
                    var ahead = Quaternion.AngleAxis(35f, Vector3.up) * around.normalized;
                    target = eyeAt + ahead * circleRadius + Vector3.down * 0.15f;
                    float before = Mathf.Atan2(around.z, around.x);
                    want = Calm > 0.5f ? circleSpeed : 0.15f;   // hesitates while the player fidgets
                    var nextAround = Flat(t.position + t.forward * want * dt - eyeAt);
                    circled += Mathf.Abs(Mathf.DeltaAngle(before * Mathf.Rad2Deg, Mathf.Atan2(nextAround.z, nextAround.x) * Mathf.Rad2Deg));
                    agility = 1.4f;
                    break;
                }
                case Phase.Face:
                {
                    // Its nose a hand's width from the mask, eye to eye.
                    var noseOffset = head ? Vector3.Dot(head.position - t.position, t.forward) + 0.12f : 0.5f;
                    var rise = head ? Vector3.Dot(head.position - t.position, t.up) : 0.2f;
                    target = eyeAt + Flat(eye.forward).normalized * (faceDistance + noseOffset) + Vector3.down * rise;
                    float far = Vector3.Distance(t.position, target);
                    want = Mathf.Clamp(far * 1.2f, 0f, 0.45f);
                    if (far < 0.35f) face = eyeAt - (t.position + t.up * rise);
                    agility = 1.6f;
                    break;
                }
                case Phase.Leaving: want = cruiseSpeed * 1.3f; break;
            }
            speed = Mathf.MoveTowards(speed, want, dt * (State == Phase.Startled ? 6f : 0.9f));

            var to = target - t.position;
            // Never through the player's head except when meeting them eye to eye.
            if (State != Phase.Face)
            {
                var off = t.position + t.forward * 0.4f - eyeAt;
                if (off.magnitude < 1f) to += off.normalized * (1f - off.magnitude) * 4f;
            }
            if (Physics.SphereCast(t.position + t.up * 0.15f, 0.2f, t.forward, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.rigidbody && !hit.collider.GetComponentInParent<CharacterController>())
                to += (hit.normal + Vector3.up * 0.6f) * 2f;
            var aim = face ?? (to.sqrMagnitude > 1e-4f ? to : t.forward);
            var flatBefore = Flat(t.forward);
            var dir = aim.normalized;
            dir.y = Mathf.Clamp(dir.y, -0.5f, 0.5f);
            var rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(dir), turnSpeed * agility * dt);
            float yawRate = Vector3.SignedAngle(flatBefore, Flat(rotation * Vector3.forward), Vector3.up) / Mathf.Max(dt, 1e-4f);
            turn = Mathf.Lerp(turn, Mathf.Clamp(yawRate / 70f, -1f, 1f), 1f - Mathf.Exp(-dt * 5f));
            var heading = rotation * Vector3.forward;
            // The first moment of a scare is a sideways shove away from the player while it turns.
            if (State == Phase.Startled && clock < 0.6f && to.sqrMagnitude > 1e-4f) heading = Vector3.Slerp(heading, to.normalized, 0.7f);
            var position = t.position + heading * speed * dt;
            if (State == Phase.Face && face.HasValue) position = Vector3.Lerp(position, target, 1f - Mathf.Exp(-dt * 2f));
            // Stays in the forest and off the sand.
            position.x = Mathf.Clamp(position.x, zone.min.x - 1f, zone.max.x + 1f);
            position.z = Mathf.Clamp(position.z, zone.min.z - 1f, zone.max.z + 1f);
            if (Time.frameCount % 4 == 0) groundBelow = Ground(position);
            position.y = Mathf.Max(position.y, groundBelow + 0.25f);
            t.SetPositionAndRotation(position, rotation);
        }

        float groundBelow = float.NegativeInfinity;

        void Animate(float dt)
        {
            if (!animator) return;
            animator.SetFloat(TurnId, turn);
            animator.SetBool(HoverId, speed < 0.15f);
            animator.speed = speed < 0.15f ? 1f : Mathf.Clamp(speed / cruiseSpeed, 0.6f, 2.6f);
        }

        // Turns its head to the player when it is close, after the animation has posed it.
        void LateUpdate()
        {
            if (State == Phase.Hidden || !head || !eye) return;
            float weight = State == Phase.Face ? 0.85f : State == Phase.Circle || State == Phase.Curious || State == Phase.Wary ? 0.55f : 0f;
            if (weight <= 0f) return;
            var current = head.rotation * headForward;
            var delta = Quaternion.FromToRotation(current, eye.position - head.position);
            delta.ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            head.rotation = Quaternion.AngleAxis(Mathf.Clamp(angle, -55f, 55f) * weight, axis) * head.rotation;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v : Vector3.forward; }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireCube(zone.center, zone.size);
        }
    }
}
