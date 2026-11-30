using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The sea turtle's life in the main scene. It sleeps under the shipwreck; whenever a planted coral
    /// that does not hang is fully grown, it comes and takes one bite of it (once per coral), then
    /// potters about near the racks. When nothing has ripened for <see cref="sleepAfterSeconds"/> it
    /// finds a clear patch of sand nearby and sleeps there, until the next coral is ripe.
    /// Swimming is steered with a few sphere casts, so it goes around the wreck, rocks and racks.
    /// </summary>
    [RequireComponent(typeof(SeaTurtle))]
    public sealed class SeaTurtleVisitor : MonoBehaviour
    {
        [Tooltip("Where it sleeps at first (its pose: belly on the sand).")] public Transform lair;
        [Tooltip("Open water in front of the lair.")] public Transform lairExit;

        [Header("Wandering 晃悠")]
        [Tooltip("Centre of the area it potters about in (empty = the middle of the non-hanging sockets).")] public Transform area;
        public float wanderRadius = 4.5f;
        [Tooltip("Height range above the seabed (m).")] public Vector2 wanderHeight = new Vector2(0.9f, 2.6f);
        [Tooltip("Goes to sleep when no coral has ripened for this long (s).")] public float sleepAfterSeconds = 300f;

        [Header("Swimming 游动")]
        public float swimSpeed = 0.6f;
        [Tooltip("Degrees per second.")] public float turnSpeed = 55f;
        [Tooltip("Keeps this far from the player's head (m).")] public float playerDistance = 1.1f;
        [Tooltip("How close it hovers before a bite, and how long it looks at the coral (s).")] public float hoverSeconds = 1.6f;

        public enum Phase { Sleeping, GoingToEat, Eating, Wandering, GoingToBed }
        public Phase State { get; private set; }
        /// <summary>The coral it is on its way to, or eating.</summary>
        public CoralNurture Meal { get; private set; }
        /// <summary>Seconds since a coral last ripened (or since the start).</summary>
        public float QuietSeconds => Time.time - lastRipe;

        SeaTurtle turtle;
        CoralPlanting planting;
        readonly HashSet<CoralNurture> known = new HashSet<CoralNurture>();
        readonly Queue<CoralNurture> ripe = new Queue<CoralNurture>();
        readonly Collider[] overlaps = new Collider[16];
        Vector3 centre, heading;
        float lastRipe, nextScan, speed, bank, strokeUntil;
        bool stroking;

        static readonly (float yaw, float pitch)[] Detours =
        {
            (0, -35), (35, 0), (-35, 0), (30, -35), (-30, -35), (70, 0), (-70, 0), (0, -75), (70, -40), (-70, -40), (110, -10), (-110, -10), (0, 40),
        };

        void Awake() => turtle = GetComponent<SeaTurtle>();

        IEnumerator Start()
        {
            planting = FindAnyObjectByType<CoralPlanting>();
            centre = area ? area.position : DefaultCentre();
            lastRipe = Time.time;
            if (lair) transform.SetPositionAndRotation(lair.position, lair.rotation);
            turtle.Rest = true;
            State = Phase.Sleeping;
            yield return null;
            // the first swim leaves the wreck through its open side
            while (ripe.Count == 0) yield return null;
            yield return WakeUp();
            if (lairExit) { State = Phase.GoingToEat; yield return SwimTo(lairExit.position, false); }
            while (true)
            {
                if (ripe.Count > 0) yield return Eat(ripe.Dequeue());
                else if (QuietSeconds > sleepAfterSeconds) yield return SleepNearby();
                else yield return Wander();
            }
        }

        Vector3 DefaultCentre()
        {
            var sockets = FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s => s.kind != RackSocket.Kind.Hang).ToArray();
            return sockets.Length == 0 ? transform.position : sockets.Aggregate(Vector3.zero, (sum, s) => sum + s.transform.position) / sockets.Length;
        }

        void Update()
        {
            if (Time.time < nextScan || !planting) return;
            nextScan = Time.time + 0.5f;
            known.RemoveWhere(n => !n);
            foreach (var n in planting.Planted)
                if (n && n.FullyGrown && !Hanging(n) && known.Add(n))
                {
                    ripe.Enqueue(n);
                    lastRipe = Time.time;
                }
        }

        static bool Hanging(CoralNurture n) => n.species == CoralRules.Finger || n.socket && n.socket.kind == RackSocket.Kind.Hang;

        // ------------------------------------------------------------------ what it does

        IEnumerator WakeUp()
        {
            turtle.Hover = true;
            turtle.Rest = false;
            var from = transform.position;
            var level = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up));
            var rotation = transform.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.2f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(from + Vector3.up * (0.35f * e), Quaternion.Slerp(rotation, level, e));
                yield return null;
            }
            heading = transform.forward;
            speed = 0f;
        }

        IEnumerator Eat(CoralNurture nurture)
        {
            State = Phase.GoingToEat;
            Meal = nurture;
            var coral = nurture ? nurture.coral : null;
            if (!coral || !coral.isActiveAndEnabled) { Meal = null; yield break; }
            turtle.Hover = false;
            yield return SwimTo(coral.transform.position, false, 3.5f, () => !coral);

            if (coral)
            {
                // pick the side now: the player may have moved
                var (point, rotation) = BestSide(coral);
                var eat = turtle.PositionToEat(point, rotation);
                var ahead = rotation * Vector3.forward;
                yield return SwimTo(eat - ahead * 1.3f + Vector3.up * 0.35f, false, 0.5f, () => !coral);
                if (coral) turtle.LookAt(point);
                yield return Arrive(eat, rotation);
                turtle.Hover = true;
                yield return Wait(hoverSeconds);
            }
            if (coral)
            {
                State = Phase.Eating;
                turtle.Bite(coral);
                yield return null;
                while (turtle.Biting) yield return null;
                if (Player(out var eyes)) turtle.LookAt(eyes);   // pleased
                yield return Wait(1.5f);
            }
            Meal = null;
            yield return BackOff();
        }

        // After a bite: up and away from the coral before turning.
        IEnumerator BackOff()
        {
            turtle.LookAt(null);
            turtle.Hover = false;
            State = Phase.Wandering;
            heading = (transform.forward * 0.4f + Vector3.up).normalized;
            speed = 0.1f;
            var from = transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.6f)
            {
                transform.position = from + Vector3.up * (0.5f * Mathf.SmoothStep(0f, 1f, t)) - Vector3.ProjectOnPlane(transform.forward, Vector3.up) * (0.35f * Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            heading = transform.forward;
        }

        IEnumerator Wander()
        {
            State = Phase.Wandering;
            if (!RandomSpot(out var spot)) { yield return Wait(1f); yield break; }
            turtle.Hover = false;
            yield return SwimTo(spot, false, 0.6f, () => ripe.Count > 0 || QuietSeconds > sleepAfterSeconds);
            if (ripe.Count > 0 || Random.value > 0.4f) yield break;
            turtle.Hover = true;
            float until = Time.time + Random.Range(3f, 6f);
            while (Time.time < until && ripe.Count == 0)
            {
                turtle.LookAt(Player(out var eyes) && Vector3.Distance(eyes, transform.position) < 4.5f ? eyes : (Vector3?)null);
                yield return null;
            }
            turtle.LookAt(null);
            turtle.Hover = false;
            heading = transform.forward;
            speed = 0f;
        }

        IEnumerator SleepNearby()
        {
            State = Phase.GoingToBed;
            if (!FindBed(out var bed, out var bedRotation)) { yield return Wander(); yield break; }
            turtle.Hover = false;
            yield return SwimTo(bed + Vector3.up * 0.9f, false, 0.4f, () => ripe.Count > 0);
            if (ripe.Count > 0) yield break;
            turtle.Hover = true;
            yield return Arrive(bed + Vector3.up * 0.25f, bedRotation);
            turtle.Rest = true;
            turtle.Hover = false;
            var from = transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.5f)
            {
                transform.position = Vector3.Lerp(from, bed, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            State = Phase.Sleeping;
            while (ripe.Count == 0) yield return null;
            yield return WakeUp();
        }

        static IEnumerator Wait(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

        // ------------------------------------------------------------------ swimming

        /// <summary>Steers to a point, around whatever is in the way; stops early when cancelled.</summary>
        IEnumerator SwimTo(Vector3 goal, bool exact, float near = 0.35f, System.Func<bool> cancel = null)
        {
            float started = Time.time, patience = Vector3.Distance(transform.position, goal) / swimSpeed * 2.5f + 15f;
            if (heading.sqrMagnitude < 0.5f) heading = transform.forward;
            while ((goal - transform.position).magnitude > near && !(cancel != null && cancel()))
            {
                var to = goal - transform.position;
                float elapsed = Time.time - started;
                if (elapsed > patience * 2f) break;                              // never get stuck for good
                var wanted = to.normalized;
                if (elapsed < patience) wanted = Avoid(wanted, Mathf.Min(1.9f, to.magnitude));
                float align = Vector3.Dot(heading, wanted);
                heading = Vector3.RotateTowards(heading, wanted, turnSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f).normalized;
                float target = Mathf.Min(swimSpeed, 0.12f + to.magnitude * 0.7f) * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(align));
                speed = Mathf.MoveTowards(speed, target, 0.35f * Time.deltaTime);
                transform.position += heading * (speed * Time.deltaTime);
                Face(heading);
                Strokes();
                yield return null;
            }
        }

        // Ease into an exact pose, facing the coral (or the bed).
        IEnumerator Arrive(Vector3 position, Quaternion rotation)
        {
            var from = transform.position;
            var fromRotation = transform.rotation;
            float seconds = Mathf.Max(1.5f, Vector3.Distance(from, position) / 0.4f);
            var carry = heading * Mathf.Min(0.5f, speed * 0.6f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                var p = Vector3.Lerp(from + carry * t, position, e);
                transform.SetPositionAndRotation(p, Quaternion.Slerp(fromRotation, rotation, Mathf.SmoothStep(0f, 1f, t / 0.85f)));
                turtle.Speed = Mathf.MoveTowards(turtle.Speed, 0.1f, Time.deltaTime);
                yield return null;
            }
            transform.SetPositionAndRotation(position, rotation);
            heading = transform.forward;
            speed = bank = 0f;
        }

        void Face(Vector3 direction)
        {
            var flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            float pitch = Mathf.Clamp(-Mathf.Atan2(direction.y, flat.magnitude) * Mathf.Rad2Deg, -40f, 40f);
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), flat, Vector3.up);
            bank = Mathf.Lerp(bank, Mathf.Clamp(-turn / Mathf.Max(Time.deltaTime, 1e-3f) * 0.4f, -22f, 22f), 1f - Mathf.Exp(-3f * Time.deltaTime));
            var wanted = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(pitch, 0f, bank);
            transform.rotation = Quaternion.Slerp(transform.rotation, wanted, 1f - Mathf.Exp(-5f * Time.deltaTime));
        }

        // A few strokes, then a glide; always strokes while climbing.
        void Strokes()
        {
            if (Time.time > strokeUntil)
            {
                stroking = !stroking;
                strokeUntil = Time.time + (stroking ? Random.Range(4f, 7f) : Random.Range(1.5f, 3.5f));
            }
            bool swim = stroking || heading.y > 0.25f || speed < swimSpeed * 0.4f;
            turtle.Speed = Mathf.MoveTowards(turtle.Speed, swim ? 1f : 0f, 0.8f * Time.deltaTime);
        }

        Vector3 Avoid(Vector3 direction, float reach)
        {
            if (Clear(direction, reach)) return direction;
            var frame = Quaternion.LookRotation(direction);
            foreach (var (yaw, pitch) in Detours)
            {
                var d = frame * Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
                if (Clear(d, reach)) return d;
            }
            return Vector3.up;
        }

        bool Clear(Vector3 direction, float reach)
        {
            var from = transform.position + transform.up * 0.15f;
            if (Player(out var eyes))
            {
                var to = eyes - from;
                float along = Vector3.Dot(to, direction);
                if (along > 0f && along < reach + playerDistance && (to - direction * along).magnitude < playerDistance) return false;
            }
            return !Physics.SphereCast(from, 0.45f, direction, out _, reach, ~0, QueryTriggerInteraction.Ignore);
        }

        static bool Player(out Vector3 eyes)
        {
            var camera = Camera.main;
            eyes = camera ? camera.transform.position : default;
            return camera;
        }

        // ------------------------------------------------------------------ places

        /// <summary>The side of a coral with the most room for the turtle, seen from the side by the player if possible.</summary>
        (Vector3 point, Quaternion rotation) BestSide(CoralGrowth coral)
        {
            var best = (coral.transform.position, Quaternion.identity);
            float bestScore = float.MaxValue;
            bool player = Player(out var eyes);
            for (int i = 0; i < 16; i++)
            {
                var rotation = Quaternion.Euler(0f, i * 22.5f, 0f);
                var ahead = rotation * Vector3.forward;
                var point = coral.BitePoint(coral.transform.position - ahead * 2f);
                var at = turtle.PositionToEat(point, rotation);
                float score = Crowding(at + Vector3.up * 0.18f, rotation) * 2f + Crowding(at - ahead * 0.9f + Vector3.up * 0.4f, rotation);
                if (player)
                {
                    score += 0.6f * Mathf.Abs(Vector3.Dot(ahead, Vector3.ProjectOnPlane(eyes - point, Vector3.up).normalized));
                    if (Vector3.Distance(eyes, at) < playerDistance + 0.5f) score += 4f;
                }
                score += Vector3.Distance(at, transform.position) * 0.08f;
                if (score < bestScore) { bestScore = score; best = (point, rotation); }
            }
            return best;
        }

        int Crowding(Vector3 at, Quaternion rotation) =>
            Physics.OverlapBoxNonAlloc(at, new Vector3(0.4f, 0.17f, 0.42f), overlaps, rotation, ~0, QueryTriggerInteraction.Ignore);

        bool RandomSpot(out Vector3 spot)
        {
            for (int i = 0; i < 20; i++)
            {
                var c = Random.insideUnitCircle * wanderRadius;
                spot = centre + new Vector3(c.x, 0f, c.y);
                if (!Seabed(spot, out var ground)) continue;
                spot.y = ground.point.y + Random.Range(wanderHeight.x, wanderHeight.y);
                if (Player(out var eyes) && Vector3.Distance(eyes, spot) < playerDistance + 0.6f) continue;
                if (!Physics.CheckSphere(spot, 0.75f, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            spot = default;
            return false;
        }

        // A flat, clear patch of sand just outside the rack area, not under the player's feet.
        bool FindBed(out Vector3 bed, out Quaternion rotation)
        {
            bed = default;
            rotation = Quaternion.identity;
            float bestScore = float.MaxValue;
            for (int i = 0; i < 60; i++)
            {
                var c = Random.insideUnitCircle.normalized * Random.Range(1.5f, wanderRadius + 1.5f);
                var at = centre + new Vector3(c.x, 0f, c.y);
                if (!Seabed(at, out var ground)) continue;
                float slope = Vector3.Angle(ground.normal, Vector3.up);
                if (slope > 14f || Player(out var eyes) && Vector3.Distance(eyes, ground.point) < 2f) continue;
                var yaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                var lying = Quaternion.FromToRotation(Vector3.up, ground.normal) * yaw;
                if (Physics.CheckBox(ground.point + ground.normal * 0.45f, new Vector3(0.65f, 0.25f, 0.7f), lying, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (slope >= bestScore) continue;
                bestScore = slope;
                bed = ground.point;
                rotation = lying;
            }
            return bestScore < float.MaxValue;
        }

        static bool Seabed(Vector3 at, out RaycastHit ground)
        {
            var hits = Physics.RaycastAll(new Vector3(at.x, 30f, at.z), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore);
            ground = hits.FirstOrDefault(h => h.collider.GetComponent<ReefSeabed>());
            return ground.collider;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 0.8f, 0.5f);
            Gizmos.DrawWireSphere(Application.isPlaying ? centre : area ? area.position : DefaultCentre(), wanderRadius);
            if (lair) Gizmos.DrawWireCube(lair.position + Vector3.up * 0.15f, new Vector3(1f, 0.3f, 1f));
            if (lairExit) Gizmos.DrawWireSphere(lairExit.position, 0.2f);
        }
#endif
    }
}
