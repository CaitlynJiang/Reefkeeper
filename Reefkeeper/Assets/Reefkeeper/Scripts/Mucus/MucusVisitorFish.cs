using UnityEngine;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// One small fish drawn out of its school by a warm mucus ball: it stops and turns to look, hurries
    /// over, hangs around its own side of the ball and darts in for mouthfuls (it has to reach it),
    /// shies back when the ball is jerked, and swims home to its place in the school once it is full,
    /// the ball is gone, or it was carried too far. A scout only noses a ball still on the coral.
    /// </summary>
    public sealed class MucusVisitorFish : MonoBehaviour
    {
        public enum Phase { Notice, Approach, Feed, Startled, Home }
        public Phase State { get; private set; }
        public int Mouthfuls { get; private set; }

        const float ScareSpeed = 1.4f, HurrySpeed = 1.5f, DartSpeed = 0.9f, HeadRoom = 0.45f;

        ReefFishSchool school;
        MucusBall ball;
        MucusAttraction rules;
        Animator animator;
        bool scout, darting, counted;
        int index, limit;
        float clock, side, height, half, biteEvery, baseAnimation;
        Vector3 velocity;
        static int sequence;

        internal void Begin(ReefFishSchool from, int at, MucusBall target, bool asScout, MucusAttraction settings)
        {
            school = from; index = at; ball = target; scout = asScout; rules = settings;
            school.Borrow(index, true);
            if (!scout) { ball.Visitors++; counted = true; }
            limit = scout ? 3 : Mathf.Max(1, rules.mouthfulsPerFish);
            // Spread over the far side of the ball, away from the player's face.
            int n = sequence++ % 5;
            side = n == 0 ? 0f : (n % 2 == 1 ? 1 : -1) * (n < 3 ? 34f : 68f);
            height = new[] { 0.15f, 0.4f, -0.15f, 0.25f, 0f }[n];
            half = 0.5f * transform.lossyScale.z;
            biteEvery = Random.Range(1.1f, 2f);
            velocity = transform.forward * 0.4f;
            animator = GetComponentInChildren<Animator>();
            if (animator) baseAnimation = animator.speed;
            State = Phase.Notice;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            clock += dt;
            bool wanted = ball && (scout ? ball.State == MucusBall.Phase.Ripe : ball.Bait) && Mouthfuls < limit
                && Vector3.Distance(transform.position, ball.Position) < rules.fishRadius * 1.6f;
            if (!wanted && State != Phase.Home) GoHome();

            Vector3 goal; float top; Vector3? look = null;
            switch (State)
            {
                case Phase.Notice:
                    goal = transform.position + transform.forward * 0.05f; top = 0.12f;
                    look = ball.Position - transform.position;
                    if (clock > 0.55f) Enter(Phase.Approach);
                    break;
                case Phase.Startled:
                    goal = transform.position + (transform.position - ball.Position).normalized; top = 1.3f;
                    look = ball.Position - transform.position;
                    if (clock > 0.8f) Enter(Phase.Approach);
                    break;
                case Phase.Home:
                    goal = school.PathAt(index); top = 0.9f;
                    if (!school.isActiveAndEnabled || (goal - transform.position).sqrMagnitude < 0.09f || clock > 25f) { Destroy(this); return; }
                    break;
                default:
                    var dir = Side();
                    float away = Vector3.Distance(transform.position, ball.Position);
                    goal = ball.Position + dir * (ball.Radius + half + 0.1f);
                    top = HurrySpeed;
                    if (State == Phase.Approach && away < half + 0.35f) Enter(Phase.Feed);
                    if (State == Phase.Feed) { Feed(ref goal, ref top, dir, away); look = ball ? ball.Position - transform.position : look; }
                    else if (away < 1.2f) look = ball.Position - transform.position;
                    if (!scout && ball.CarrySpeed > ScareSpeed && away < 1f) Enter(Phase.Startled);
                    break;
            }
            Swim(goal, top, look, dt);
            if (animator) animator.speed = Mathf.Lerp(animator.speed, baseAnimation * (0.8f + Mathf.Clamp01(velocity.magnitude / 1.2f) * 1.6f), 1f - Mathf.Exp(-dt * 4f));
        }

        void Feed(ref Vector3 goal, ref float top, Vector3 dir, float away)
        {
            top = 0.6f;
            if (away > half + 0.8f) { darting = false; Enter(Phase.Approach); return; }
            if (!darting) { if (clock > biteEvery) { darting = true; clock = 0f; } return; }
            goal = ball.Position + dir * (half + ball.Radius * 0.5f);
            top = DartSpeed;
            bool touching = away < half + ball.Radius + 0.015f;
            if (!touching && clock < 1.3f) return;
            darting = false; clock = 0f; biteEvery = Random.Range(0.9f, 1.8f);
            if (!touching) return;   // it only eats what it reaches
            Mouthfuls++;
            if (scout) ball.Nudge(0.9f); else ball.Bite(transform.position, rules.biteSize);
        }

        Vector3 Side()
        {
            var view = Camera.main;
            var ahead = view ? Vector3.ProjectOnPlane(ball.Position - view.transform.position, Vector3.up) : Vector3.forward;
            if (ahead.sqrMagnitude < 1e-4f) ahead = Vector3.forward;
            float sway = 14f * Mathf.Sin(Time.time * 0.9f + index);
            return (Quaternion.AngleAxis(side + sway, Vector3.up) * ahead.normalized + Vector3.up * (height + 0.08f * Mathf.Sin(Time.time * 1.3f + index))).normalized;
        }

        void Swim(Vector3 goal, float top, Vector3? look, float dt)
        {
            var want = Vector3.ClampMagnitude((goal - transform.position) * (darting ? 9f : 3f), top);
            // A rack or rock in the way: rise over it.
            if (want.sqrMagnitude > 0.04f && State != Phase.Feed && Physics.Raycast(transform.position, want, out var hit, half + 0.5f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.rigidbody && !hit.collider.GetComponentInParent<CharacterController>())
                want = (Vector3.ProjectOnPlane(want, hit.normal) + Vector3.up * 0.7f).normalized * top;
            // Half a metre of fish in front of the mask is too much: its body stays off the player's head.
            var view = Camera.main;
            if (view)
            {
                var off = transform.position - view.transform.position;
                float room = half + HeadRoom;
                if (off.magnitude < room) want += off.normalized * ((room - off.magnitude) * 5f);
            }
            velocity = Vector3.Lerp(velocity, want, 1f - Mathf.Exp(-dt * (State == Phase.Startled ? 9f : 4.5f)));
            transform.position += velocity * dt;
            var face = look ?? velocity;
            face.y *= 0.5f;
            if (face.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), 1f - Mathf.Exp(-dt * 6f));
        }

        void Enter(Phase next) { State = next; clock = 0f; darting = false; }

        void GoHome() { Leave(); Enter(Phase.Home); }

        void Leave() { if (counted && ball) ball.Visitors--; counted = false; }

        void OnDestroy()
        {
            Leave();
            if (animator) animator.speed = baseAnimation;
            if (school) school.Borrow(index, false);
        }
    }
}
