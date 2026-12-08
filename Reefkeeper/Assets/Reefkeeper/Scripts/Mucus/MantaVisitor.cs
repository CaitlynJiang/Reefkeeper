using Reefkeeper.UnderWater;
using UnityEngine;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// The manta ray comes only at night: it glides in out of the dark at nightfall, cruises its school's
    /// loop, and leaves at daybreak. A glow mucus ball within <see cref="noticeRadius"/> calls it down: its
    /// white markings brighten (mantas do this before meals), it circles once to look, then feeds the way
    /// mantas feed alone on thick plankton: slow backward somersaults, belly out, drinking the light as it
    /// sweeps past. It keeps clear of the player's head and of solid things.
    /// </summary>
    [DefaultExecutionOrder(50), RequireComponent(typeof(ReefFishSchool))]
    public sealed class MantaVisitor : MonoBehaviour
    {
        public enum Phase { Away, Arriving, Cruising, Approaching, Circling, Feeding, Departing }

        [Header("Night 夜间")]
        [Tooltip("Arrives when the night glow passes this, leaves when it falls under half of it.")] [Range(0.1f, 1f)] public float nightThreshold = 0.5f;
        [Tooltip("Comes from and leaves to this far off, beyond what the water lets you see (m).")] public float offstage = 26f;

        [Header("Drawn by glow balls 被发光黏液吸引")]
        [Tooltip("How far it sees the light (m).\n能看到发光黏液的距离")] public float noticeRadius = 18f;
        [Tooltip("Closest its body comes to the player's head (m).")] public float keepFromHead = 2.9f;
        public float circleRadius = 2.4f;
        public float loopRadius = 1.3f;
        [Tooltip("Part of the ball one somersault drinks.")] [Range(0.1f, 1f)] public float drinkPerLoop = 0.36f;

        [Header("Swimming 游动")]
        public float cruiseSpeed = 1.1f, hurrySpeed = 2f, feedSpeed = 1.25f;
        [Tooltip("Degrees per second.")] public float turnSpeed = 38f;
        [Tooltip("How much brighter the white markings get.")] public float excitedWhite = 2.6f;

        public Phase State { get; private set; } = Phase.Away;
        public MucusBall Meal { get; private set; }
        public int Somersaults { get; private set; }
        public Transform Body => manta;

        ReefFishSchool school;
        Transform manta, mouth;
        Animator animator;
        SkinnedMeshRenderer skin;
        Color[] baseColors;
        int[] whiteSlots;
        MaterialPropertyBlock block;
        float clock, speed, excitement, turned, theta, loopSpeed, drunk, baseAnimation = 1f;
        Vector3 entry, heading, exit, ring;
        bool pathWas;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            school = GetComponent<ReefFishSchool>();
            manta = school.fish.Length > 0 ? school.fish[0] : null;
            if (!manta) { enabled = false; return; }
            animator = manta.GetComponentInChildren<Animator>();
            skin = manta.GetComponentInChildren<SkinnedMeshRenderer>();
            block = new MaterialPropertyBlock();
            foreach (var t in manta.GetComponentsInChildren<Transform>()) if (t.name == "Head_end") mouth = t;
            if (!mouth) mouth = manta;
            var materials = skin.sharedMaterials;
            baseColors = new Color[materials.Length];
            for (int i = 0; i < materials.Length; i++) baseColors[i] = materials[i] && materials[i].HasProperty(BaseColor) ? materials[i].GetColor(BaseColor) : Color.clear;
            whiteSlots = System.Array.FindAll(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Range(0, materials.Length)), i => baseColors[i].grayscale > 0.35f);
        }

        void Start()
        {
            if (animator) baseAnimation = animator.speed;
            manta.gameObject.SetActive(false);
        }

        void OnEnable() { if (school) { pathWas = school.animatePath; school.Borrow(0, true); } }
        void OnDisable() { if (school) { school.Borrow(0, false); school.animatePath = pathWas; } }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f), night = UnderwaterTimeOfDay.NightGlow;
            clock += dt;
            if (State == Phase.Away)
            {
                if (night < nightThreshold) return;
                var to = school.PathAt(0);
                var off = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                // Out of the player's sight, wherever they are.
                var eye = Camera.main;
                var from = (eye ? eye.transform.position : to) + off * offstage;
                from.y = Mathf.Max(to.y, from.y);
                manta.SetPositionAndRotation(from, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up) + Vector3.forward * 1e-3f));
                manta.gameObject.SetActive(true);
                if (animator) { animator.speed = baseAnimation; animator.Play("Swim", 0, 0f); }
                speed = cruiseSpeed;
                Enter(Phase.Arriving);
            }
            if (night < nightThreshold * 0.5f && State != Phase.Departing) { Meal = null; Depart(); }
            if (State == Phase.Arriving || State == Phase.Cruising) Look();
            if (Meal && !Meal.Bait) { Meal = null; if (State != Phase.Feeding && State != Phase.Departing) Enter(Phase.Cruising); }

            switch (State)
            {
                case Phase.Arriving:
                    Steer(school.PathAt(0), hurrySpeed, dt);
                    if (Vector3.Distance(manta.position, school.PathAt(0)) < 3f) Enter(Phase.Cruising);
                    break;
                case Phase.Cruising: Steer(school.PathAt(0, 2.5f), Mathf.Lerp(cruiseSpeed, hurrySpeed, (Vector3.Distance(manta.position, school.PathAt(0)) - 3f) / 8f), dt); break;
                case Phase.Approaching:
                    PlanFeed();
                    var ring = RingPoint(0f);
                    Steer(ring, hurrySpeed, dt);
                    if (Vector3.Distance(manta.position, ring) < circleRadius + 1.5f) { turned = 0f; Enter(Phase.Circling); }
                    break;
                case Phase.Circling: Circle(dt); break;
                case Phase.Feeding: Feed(dt); break;
                case Phase.Departing:
                    Steer(exit, hurrySpeed, dt);
                    var view = Camera.main;
                    if (Vector3.Distance(manta.position, exit) < 3f || view && Vector3.Distance(manta.position, view.transform.position) > offstage || clock > 40f)
                    { manta.gameObject.SetActive(false); Enter(Phase.Away); }
                    break;
            }
            Excite(dt);
        }

        void Enter(Phase next) { State = next; clock = 0f; }

        void Depart()
        {
            var view = Camera.main;
            var off = Vector3.ProjectOnPlane(manta.position - (view ? view.transform.position : transform.position), Vector3.up);
            if (off.sqrMagnitude < 0.01f) off = manta.forward;
            exit = manta.position + off.normalized * (offstage + 8f) + Vector3.up * 3f;
            Enter(Phase.Departing);
        }

        void Look()
        {
            float nearest = noticeRadius;
            foreach (var ball in MucusBall.All)
            {
                if (!ball || ball.Lure != MucusKind.Glow || !ball.Bait || Time.time - ball.PickedAt < 1.5f) continue;   // taken at night only
                float d = Vector3.Distance(manta.position, ball.Position);
                if (d < nearest) { nearest = d; Meal = ball; }
            }
            if (Meal) { PlanFeed(); Enter(Phase.Approaching); }
        }

        // Where the somersaults start and which way they go: beside the ball, or if the player is close to
        // it, in front of them and moving across their view; lifted until there is room.
        void PlanFeed()
        {
            if (!Meal) return;
            var at = Meal.Position + Vector3.up * 0.35f;
            var view = Camera.main;
            var across = Vector3.ProjectOnPlane(manta.forward, Vector3.up).normalized;
            if (view)
            {
                var head = view.transform.position;
                var ahead = Vector3.ProjectOnPlane(Meal.Position - head, Vector3.up);
                if (ahead.sqrMagnitude < 0.01f) ahead = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
                ahead = ahead.normalized;
                if (Vector3.Distance(at, head) < keepFromHead) { at = head + ahead * keepFromHead; at.y = Mathf.Max(Meal.Position.y + 0.2f, head.y - 0.3f); }
                var sideways = Vector3.Cross(Vector3.up, ahead);
                across = Vector3.Dot(sideways, manta.forward) < 0f ? -sideways : sideways;
            }
            if (school.seabed && school.seabed.Raycast(new Ray(at + Vector3.up * 30f, Vector3.down), out var ground, 80f)) at.y = Mathf.Max(at.y, ground.point.y + 1.2f);
            // Not through racks or the wreck: rise until the whole loop is clear (player and triggers don't count).
            for (int i = 0; i < 8 && Blocked(at + Vector3.up * loopRadius); i++) at += Vector3.up * 0.5f;
            entry = at;
            heading = across;
            // The look-around circle lies wholly beyond the player, never around them.
            ring = entry + Vector3.up * 0.9f;
            if (view)
            {
                var out_ = Vector3.ProjectOnPlane(entry - view.transform.position, Vector3.up);
                float need = circleRadius + keepFromHead;
                if (out_.magnitude < need) ring += (out_.sqrMagnitude > 0.01f ? out_.normalized : Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized) * (need - out_.magnitude);
            }
        }

        static readonly Collider[] touching = new Collider[12];
        bool Blocked(Vector3 centre)
        {
            int n = Physics.OverlapSphereNonAlloc(centre, loopRadius + 0.5f, touching, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (touching[i] != school.seabed && !touching[i].GetComponentInParent<CharacterController>() && !touching[i].attachedRigidbody) return true;
            return false;
        }

        Vector3 RingPoint(float aheadDegrees)
        {
            var out_ = Vector3.ProjectOnPlane(manta.position - ring, Vector3.up);
            if (out_.sqrMagnitude < 0.01f) out_ = -heading;
            return ring + Quaternion.AngleAxis(aheadDegrees, Vector3.up) * out_.normalized * circleRadius;
        }

        void Circle(float dt)
        {
            PlanFeed();
            var before = Vector3.ProjectOnPlane(manta.position - ring, Vector3.up);
            Steer(RingPoint(40f), feedSpeed * 1.2f, dt, 1.6f);
            turned += Mathf.Max(0f, Vector3.SignedAngle(before, Vector3.ProjectOnPlane(manta.position - ring, Vector3.up), Vector3.up));
            // One look around, then in, as soon as it happens to swim the way the somersaults go.
            var flat = Vector3.ProjectOnPlane(manta.forward, Vector3.up).normalized;
            if (turned > 300f && Vector3.Dot(flat, heading) > 0.5f || clock > 24f) { theta = -1f; drunk = 0f; Enter(Phase.Feeding); }
        }

        void Feed(float dt)
        {
            if (theta < 0f)
            {
                // The run-in: level out on the line through the entry point.
                if (!Meal) { Enter(Phase.Cruising); return; }
                PlanFeed();
                var from = entry - heading * 2.2f;
                float along = Vector3.Dot(manta.position - entry, heading);
                var aim = along < -2.4f ? from : entry + heading * 1.2f;
                Steer(aim, feedSpeed, dt, 2.2f);
                // Across the player's view, on the planned line: not whichever way it happened to point.
                if (Vector3.Distance(manta.position, entry) < 0.8f && Vector3.Dot(manta.forward, heading) > 0.8f || clock > 14f)
                {
                    theta = 0f; loopSpeed = speed; drunk = 0f;
                }
                return;
            }
            // A backward somersault: a circle in the vertical plane, belly always outward.
            loopSpeed = Mathf.Lerp(loopSpeed, feedSpeed, 1f - Mathf.Exp(-dt));
            theta += loopSpeed / loopRadius * dt;
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            var at = entry + heading * (loopRadius * s) + Vector3.up * (loopRadius * (1f - c));
            var rotation = Quaternion.LookRotation(heading * c + Vector3.up * s, Vector3.up * c - heading * s);
            float follow = 1f - Mathf.Exp(-dt * Mathf.Lerp(2.5f, 8f, theta));   // eases onto the circle
            manta.position = Vector3.Lerp(manta.position, at, follow);
            manta.rotation = Quaternion.Slerp(manta.rotation, rotation, follow);
            speed = loopSpeed;
            // It drinks on the lower half of each loop.
            if (Meal && c > 0f && drunk < drinkPerLoop)
            {
                float sip = Mathf.Min(drinkPerLoop * dt * loopSpeed / (loopRadius * Mathf.PI * 0.7f), drinkPerLoop - drunk);
                drunk += sip;
                Meal.Drink(mouth, sip, Random.value < dt * 26f ? 1 : 0);
            }
            if (theta < Mathf.PI * 2f) return;
            theta -= Mathf.PI * 2f; drunk = 0f;
            Somersaults++;
            if (!Meal || !Meal.Bait) { Meal = null; Enter(Phase.Cruising); }
            else if ((Meal.Position - entry).magnitude > 3.5f) Enter(Phase.Approaching);   // carried off: follow it
        }

        void Steer(Vector3 goal, float targetSpeed, float dt, float agility = 1f)
        {
            var to = goal - manta.position;
            var view = Camera.main;
            if (view)
            {
                // Never through the player.
                var off = manta.position + manta.forward * 1.2f - view.transform.position;
                if (off.magnitude < keepFromHead) to += off.normalized * (keepFromHead - off.magnitude) * 7f;
            }
            if (Physics.SphereCast(manta.position, 0.5f, manta.forward, out var hit, 2.2f, ~0, QueryTriggerInteraction.Ignore) && !hit.rigidbody && !hit.collider.GetComponentInParent<CharacterController>())
                to += (hit.normal + Vector3.up) * 3f;
            if (to.sqrMagnitude < 1e-4f) to = manta.forward;
            var flatNow = Vector3.ProjectOnPlane(manta.forward, Vector3.up);
            float bend = flatNow.sqrMagnitude > 0.01f ? Vector3.SignedAngle(flatNow, Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up) : 0f;
            var dir = to.normalized;
            dir.y = Mathf.Clamp(dir.y, -0.55f, 0.55f);
            var want = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Mathf.Clamp(-bend * 0.6f, -38f, 38f));
            manta.rotation = Quaternion.RotateTowards(manta.rotation, want, turnSpeed * agility * dt);
            speed = Mathf.MoveTowards(speed, Mathf.Max(0.5f, targetSpeed), dt * 0.8f);
            manta.position += manta.forward * speed * dt;
        }

        void Excite(float dt)
        {
            bool keen = State == Phase.Approaching || State == Phase.Circling || State == Phase.Feeding;
            float before = excitement;
            excitement = Mathf.MoveTowards(excitement, keen ? 1f : 0f, dt * 0.7f);
            if (animator) animator.speed = baseAnimation * Mathf.Lerp(1f, State == Phase.Feeding ? 1.25f : 1.5f, excitement);
            if (excitement <= 0f && before <= 0f) return;
            float gain = Mathf.Lerp(1f, excitedWhite * (0.85f + 0.15f * Mathf.Sin(Time.time * 2.4f)), excitement);
            foreach (int i in whiteSlots)
            {
                if (excitement <= 0f) { skin.SetPropertyBlock(null, i); continue; }
                block.SetColor(BaseColor, baseColors[i] * gain);
                skin.SetPropertyBlock(block, i);
            }
        }
    }
}
