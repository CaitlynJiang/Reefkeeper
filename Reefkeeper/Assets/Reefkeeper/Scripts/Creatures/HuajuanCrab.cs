using System.Collections;
using System.Collections.Generic;
using Reefkeeper.Photos;
using UnityEngine;

namespace Reefkeeper.Creatures
{
    /// <summary>
    /// 花卷寄居蟹 (Paguroides huajuanus), a shy hermit crab that lives behind a few reef rocks (<see cref="spots"/>).
    /// It sits with its back to a rock, on the side away from where divers usually come from, so from the
    /// open reef only the rock is to be seen.
    ///
    /// - Hidden: crouched (Hide loop). When the player has come round behind the rock (on its side, near, and
    ///   with nothing between the mask and the crab) it may peek: <see cref="peekChance"/>, tried again every
    ///   <see cref="retrySeconds"/> while the player stays there.
    /// - Peeking / Looking: eye stalks up (Peek), then it looks around (LookAround loop) and turns a little toward
    ///   the player. This is when it can be photographed (<see cref="Photographable"/>).
    /// - Startled: coming too close, a camera flash, or simply watching it for too long: it jumps (Startle) and
    ///   scurries sideways (Scurry, in place; the script moves it along its local +X) to another rock.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class HuajuanCrab : MonoBehaviour
    {
        public const string Species = "HuajuanCrab";
        /// <summary>How near (m, eye to its surface) a photo counts: further than its startle distance, since it is shy.</summary>
        public const float PhotoReach = 3f;
        public enum Phase { Hidden, Peeking, Looking, Startled, Scurrying, Settling }

        [Header("Where it hides 藏身点")]
        [Tooltip("Hiding spots: at the foot of a rock, facing away from it (blue Z = the way the crab looks).\n藏身点（蓝色 Z 轴 = 蟹朝向，背对石头）")]
        public Transform[] spots = new Transform[0];
        public int startSpot;

        [Header("Finding it 发现它")]
        [Tooltip("The player must come this close (m, flat) on its side of the rock.\n玩家要绕到石头后、多近才算发现")]
        public float noticeDistance = 5f;
        [Tooltip("How far round the rock the player must be: within this angle of the way the crab faces.\n绕到石头后面的角度范围")]
        [Range(10f, 180f)] public float behindAngle = 75f;
        [Tooltip("Chance it peeks when found.\n被发现时探头的概率")]
        [Range(0f, 1f)] public float peekChance = 0.6f;
        [Tooltip("While the player stays behind the rock it tries again this often (s).\n没探头的话，隔多久再掷一次")]
        public float retrySeconds = 4f;

        [Header("Peeking 探头张望")]
        [Tooltip("Seconds it looks around before it bolts anyway (if the player is still near).\n张望多久后还是会跑")]
        public Vector2 lookSeconds = new Vector2(6f, 10f);
        [Tooltip("Coming closer than this scares it (m, flat from its centre).\n靠太近会吓跑它")]
        public float startleDistance = 1.5f;
        [Tooltip("Turns toward the player at most this much (degrees).")]
        public float turnToPlayer = 60f;
        [Tooltip("A photo of it scares it off.\n拍照闪光会吓跑它")]
        public bool flashStartles = true;
        [Tooltip("Seconds after a scare before it will peek again.\n受惊后多久才会再探头")]
        public float calmDown = 6f;

        [Header("Running 逃跑")]
        [Tooltip("Scurry speed (m/s).\n横着跑的速度")] public float scurrySpeed = 2.4f;
        [Tooltip("Furthest hop to another rock (m).")] public float maxHop = 14f;
        [Tooltip("Turn speed while running (degrees/s).")] public float runTurnSpeed = 360f;
        [Tooltip("It runs round anything higher than this above the seabed it starts from (m).\n跑动时能爬过的最大高度")]
        public float maxClimb = 0.6f;
        [Tooltip("The way the Scurry clip runs, in the crab's own space: toward its big (left) claw, Blender's +X.\n跑动方向（蟹自身坐标）")]
        public Vector3 runAxis = Vector3.left;

        [Header("Parts (set by HuajuanCrabBuilder) 部件")]
        public Animator animator;

        public Phase State { get; private set; } = Phase.Hidden;
        public int SpotIndex { get; private set; }
        public Transform Spot => spots.Length > 0 ? spots[Mathf.Clamp(SpotIndex, 0, spots.Length - 1)] : transform;
        /// <summary>Out of its hiding crouch, so there is a crab to photograph.</summary>
        public bool Photographable => State != Phase.Hidden && State != Phase.Settling;
        /// <summary>Why it last ran: "close", "flash", "watched", or "forced".</summary>
        public string LastScare { get; private set; } = "";
        /// <summary>The player is on its side of the rock right now (debug and checks).</summary>
        public bool PlayerBehind { get; private set; }
        public int Peeks { get; private set; }
        public int Hops { get; private set; }

        Transform eye;
        float nextRoll, calmUntil, lookUntil, nextCheck;
        bool wasBehind;
        Coroutine run;
        readonly RaycastHit[] hits = new RaycastHit[8];
        public static readonly List<HuajuanCrab> All = new List<HuajuanCrab>();

        void OnEnable() { All.Add(this); ReefPhotoMode.PhotoTaken += OnPhoto; }
        void OnDisable() { All.Remove(this); ReefPhotoMode.PhotoTaken -= OnPhoto; }

        void Start()
        {
            if (!animator) animator = GetComponentInChildren<Animator>();
            SpotIndex = Mathf.Clamp(startSpot, 0, Mathf.Max(0, spots.Length - 1));
            if (spots.Length > 0) transform.SetPositionAndRotation(Ground(Spot.position), Flat(Spot.rotation));
            Play("Hide", 0f, Random.value);
        }

        void Update()
        {
            var view = Camera.main;
            if (!view) return;
            eye = view.transform;
            switch (State)
            {
                case Phase.Hidden:
                    if (Time.time < nextCheck) return;
                    nextCheck = Time.time + 0.2f;
                    PlayerBehind = Behind();
                    if (!PlayerBehind) { wasBehind = false; return; }
                    if (Time.time < calmUntil) return;
                    // Just came round: roll now. Stayed there: roll again every retrySeconds.
                    if (!wasBehind || Time.time >= nextRoll)
                    {
                        wasBehind = true;
                        nextRoll = Time.time + retrySeconds;
                        if (Random.value < peekChance) Peek();
                    }
                    break;
                case Phase.Peeking:
                case Phase.Looking:
                    float d = FlatDistance();
                    if (d < startleDistance) { Startle("close"); break; }
                    if (State == Phase.Looking) FacePlayer();
                    if (Time.time > lookUntil)
                    {
                        if (d < noticeDistance * 1.5f) Startle("watched");
                        else Duck();   // nobody about any more: back down where it is
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ public controls (checks, debug)

        /// <summary>Peek now, as if found.</summary>
        public void Peek()
        {
            if (State != Phase.Hidden) return;
            StopRun();
            State = Phase.Peeking;
            Peeks++;
            lookUntil = Time.time + Random.Range(lookSeconds.x, lookSeconds.y);
            run = StartCoroutine(PeekRoutine());
        }

        /// <summary>Bolt to another rock now.</summary>
        public void Startle(string why = "forced")
        {
            if (State == Phase.Startled || State == Phase.Scurrying) return;
            StopRun();
            LastScare = why;
            run = StartCoroutine(Flee());
        }

        void OnPhoto(string species)
        {
            if (!flashStartles || species != Species || !Photographable) return;
            // Let the shutter sound finish first.
            Invoke(nameof(FlashScare), 0.35f);
        }
        void FlashScare() => Startle("flash");

        // ------------------------------------------------------------------ states

        IEnumerator PeekRoutine()
        {
            Play("Peek", 0.2f);
            yield return new WaitForSeconds(Length("Peek") * 0.97f);
            State = Phase.Looking;
            Play("LookAround", 0.1f);
        }

        void Duck()
        {
            StopRun();
            State = Phase.Settling;
            run = StartCoroutine(Settle(Spot, 0.4f));
        }

        /// <summary>The way it took on its last run (for the gizmo and checks).</summary>
        public List<Vector3> LastPath { get; private set; } = new List<Vector3>();

        IEnumerator Flee()
        {
            State = Phase.Startled;
            var to = NextSpot();
            var path = LastPath = PathTo(to);
            // Face sideways along the first leg during the jump, so the run starts straight.
            if (path.Count > 1) yield return TurnSide(path[1] - transform.position, 0.25f, "Startle");
            else Play("Startle", 0.1f);
            yield return new WaitForSeconds(Mathf.Max(0f, Length("Startle") - 0.25f));
            State = Phase.Scurrying;
            Play("Scurry", 0.08f);
            for (int i = 1; i < path.Count; i++)
            {
                var target = path[i];
                while (true)
                {
                    var pos = transform.position;
                    var step = target - pos; step.y = 0f;
                    float left = step.magnitude;
                    if (left < 0.05f) break;
                    var dir = step / left;
                    // Sideways: its local +X along the way it runs.
                    var want = SideOn(dir);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, want, runTurnSpeed * Time.deltaTime);
                    float ease = Mathf.Clamp01(left / 0.6f) * 0.6f + 0.4f;   // slows into the last stride
                    pos += dir * Mathf.Min(left, scurrySpeed * ease * Time.deltaTime);
                    transform.position = Ground(pos);
                    yield return null;
                }
            }
            SpotIndex = to;
            Hops++;
            State = Phase.Settling;
            yield return Settle(Spot, 0.35f);
        }

        IEnumerator Settle(Transform spot, float seconds)
        {
            Play("Hide", 0.25f);
            var from = transform.rotation;
            var want = Flat(spot.rotation);
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.rotation = Quaternion.Slerp(from, want, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            transform.rotation = want;
            State = Phase.Hidden;
            calmUntil = Time.time + calmDown;
            wasBehind = false;
            run = null;
        }

        IEnumerator TurnSide(Vector3 dir, float seconds, string clip)
        {
            Play(clip, 0.1f);
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) yield break;
            var from = transform.rotation;
            var want = SideOn(dir);
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                transform.rotation = Quaternion.Slerp(from, want, t);
                yield return null;
            }
        }

        void StopRun() { if (run != null) StopCoroutine(run); run = null; CancelInvoke(nameof(FlashScare)); }

        // ------------------------------------------------------------------ senses

        float FlatDistance()
        {
            var to = eye.position - transform.position; to.y = 0f;
            return to.magnitude;
        }

        /// <summary>The player is on the crab's side of the rock, near, and can see it.</summary>
        bool Behind()
        {
            var to = eye.position - transform.position; to.y = 0f;
            if (to.magnitude > noticeDistance) return false;
            var facing = Spot.forward; facing.y = 0f;
            if (Vector3.Angle(facing, to) > behindAngle) return false;
            // Nothing (the rock) between the mask and the crab's shell.
            var target = transform.position + Vector3.up * 0.6f;
            var ray = target - eye.position;
            int n = Physics.RaycastNonAlloc(eye.position, ray.normalized, hits, ray.magnitude - 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!IsPlayer(hits[i].collider)) return false;
            return true;
        }

        void FacePlayer()
        {
            var to = eye.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            var facing = Spot.forward; facing.y = 0f;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(facing, to, Vector3.up), -turnToPlayer, turnToPlayer);
            var want = Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * facing, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 70f * Time.deltaTime);
        }

        // ------------------------------------------------------------------ moving

        int NextSpot()
        {
            int best = SpotIndex; float score = float.NegativeInfinity;
            for (int i = 0; i < spots.Length; i++)
            {
                if (i == SpotIndex || !spots[i]) continue;
                float hop = Vector3.Distance(spots[i].position, transform.position);
                if (hop > maxHop) continue;
                // Away from the player, and not too far to run.
                float s = (eye ? Vector3.Distance(spots[i].position, eye.position) : 0f) - hop * 0.3f + Random.value * 2f;
                if (s > score) { score = s; best = i; }
            }
            return best;
        }

        /// <summary>From here to that spot round the rocks: out from this rock, in to the other one from its open side.</summary>
        List<Vector3> PathTo(int index)
        {
            var path = new List<Vector3> { transform.position };
            var end = spots[index];
            if (index == SpotIndex) return path;
            var outHere = Ground(transform.position + Flat(Spot.forward) * 1.2f);
            var inThere = Ground(end.position + Flat(end.forward) * 1.2f);
            if (Clear(transform.position, outHere)) path.Add(outHere); else outHere = transform.position;
            if (!Clear(inThere, end.position)) inThere = Ground(end.position);
            if (!Clear(outHere, inThere))
            {
                // Round the obstacle: the shortest clear detour on a circle about the middle of the hop.
                var mid = (outHere + inThere) * 0.5f;
                Vector3 bestVia = mid; float bestLength = float.MaxValue;
                foreach (float extra in new[] { 1.5f, 3f, 5f })
                {
                    float r = Vector3.Distance(outHere, inThere) * 0.5f + extra;
                    for (int k = 0; k < 24; k++)
                    {
                        var via = Ground(mid + Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward * r);
                        if (!Clear(outHere, via) || !Clear(via, inThere)) continue;
                        float length = Vector3.Distance(outHere, via) + Vector3.Distance(via, inThere);
                        if (length < bestLength) { bestLength = length; bestVia = via; }
                    }
                    if (bestLength < float.MaxValue) break;
                }
                if (bestLength < float.MaxValue) path.Add(bestVia);
            }
            path.Add(inThere);
            path.Add(Ground(end.position));
            return path;
        }

        /// <summary>A straight run along the seabed: nothing in the way at shell height, and nothing more than
        /// <see cref="maxClimb"/> above the straight line between the ends (it scrambles over a pebble, not up a rock).</summary>
        bool Clear(Vector3 a, Vector3 b)
        {
            var up = Vector3.up * 0.5f;
            if (Physics.Linecast(a + up, b + up, out var hit, ~0, QueryTriggerInteraction.Ignore) && !IsPlayer(hit.collider)) return false;
            float length = Vector3.Distance(Flat3(a), Flat3(b));
            for (float d = 0.5f; d < length; d += 0.5f)
            {
                var p = Vector3.Lerp(a, b, d / length);
                if (Ground(p).y > p.y + maxClimb) return false;
            }
            return true;
        }

        static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

        /// <summary>The seabed under a point (rocks and sand; not the diver).</summary>
        Vector3 Ground(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.5f, Vector3.down, hits, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
                if (!IsPlayer(hits[i].collider) && hits[i].point.y > best) best = hits[i].point.y;
            if (best > float.NegativeInfinity) p.y = best;
            return p;
        }

        static bool IsPlayer(Collider c) => c is CharacterController || c.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();

        /// <summary>Turned so that it runs (<see cref="runAxis"/>) along this direction.</summary>
        Quaternion SideOn(Vector3 dir) => Quaternion.LookRotation(Flat(dir), Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(Flat(runAxis), Vector3.up));

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
        static Quaternion Flat(Quaternion q) => Quaternion.LookRotation(Flat(q * Vector3.forward), Vector3.up);

        // ------------------------------------------------------------------ animation

        void Play(string state, float fade, float offset = 0f)
        {
            if (!animator) return;
            if (fade <= 0f) animator.Play(state, 0, offset);
            else animator.CrossFadeInFixedTime(state, fade, 0, offset * Length(state));
        }

        float Length(string clip)
        {
            if (animator && animator.runtimeAnimatorController)
                foreach (var c in animator.runtimeAnimatorController.animationClips)
                    if (c.name == clip) return c.length;
            return 1f;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            for (int i = 1; i < LastPath.Count; i++) Gizmos.DrawLine(LastPath[i - 1] + Vector3.up * 0.2f, LastPath[i] + Vector3.up * 0.2f);
            Gizmos.color = new Color(1f, 0.55f, 0.65f);
            foreach (var s in spots)
            {
                if (!s) continue;
                Gizmos.DrawWireSphere(s.position + Vector3.up * 0.4f, 0.5f);
                Gizmos.DrawLine(s.position + Vector3.up * 0.4f, s.position + Vector3.up * 0.4f + s.forward * noticeDistance);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
