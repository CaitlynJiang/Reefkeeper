using System.Collections;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Test-corner loop for the sea turtle (not the real visitor AI): swim in -> hover in front of a
    /// coral -> bite it (the clip's OnBiteContact calls <see cref="CoralGrowth.Bite"/>) -> glide away,
    /// then the next coral in the list. Keys (desktop): P = pause / resume the loop.
    /// </summary>
    public sealed class SeaTurtleBiteDemo : MonoBehaviour
    {
        [System.Serializable]
        public struct Target
        {
            public CoralGrowth coral;
            [Tooltip("Optional: where the beak goes; its forward is the way the turtle faces. Empty = a high tip on its side.")]
            public Transform bitePoint;
        }

        public SeaTurtle turtle;
        public Target[] targets = new Target[0];
        [Tooltip("Where it swims in from (local to this object).")] public Vector3 entry = new Vector3(-3.5f, 1.6f, 2.5f);
        [Tooltip("Where it glides off to (local to this object).")] public Vector3 exit = new Vector3(4f, 2f, 3f);
        [Tooltip("Swimming speed (m/s).")] public float swimSpeed = 0.5f;
        public float hoverSeconds = 2f;
        public float restSeconds = 3f;

        public enum Phase { Resting, SwimmingIn, Hovering, Biting, Leaving }
        public Phase State { get; private set; }
        public bool Paused { get; set; }
        public Target Current { get; private set; }

        IEnumerator Start()
        {
            for (int i = 0; turtle && targets.Length > 0; i++)
            {
                Current = targets[i % targets.Length];
                yield return Visit(Current);
            }
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.pKey.wasPressedThisFrame) Paused = !Paused;
        }

        IEnumerator Wait(float seconds)
        {
            for (float t = 0; t < seconds; t += Paused ? 0f : Time.deltaTime) yield return null;
        }

        IEnumerator Visit(Target target)
        {
            State = Phase.Resting;
            turtle.gameObject.SetActive(false);
            yield return Wait(restSeconds);

            var start = transform.TransformPoint(entry);
            var point = target.bitePoint ? target.bitePoint.position : target.coral.BitePoint(start);
            var facing = target.bitePoint ? target.bitePoint.forward : target.coral.transform.position - start;
            facing = Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
            var eatRotation = Quaternion.LookRotation(facing);
            var eatPosition = turtle.PositionToEat(point, eatRotation);
            var tr = turtle.transform;
            tr.SetPositionAndRotation(start, Quaternion.LookRotation(eatPosition - start));
            turtle.gameObject.SetActive(true);
            turtle.Hover = false;
            turtle.Speed = 1f;
            turtle.LookAt(null);

            // swim in along a curve that arrives facing the coral; strokes ease into a glide
            State = Phase.SwimmingIn;
            yield return Swim(start, eatPosition - facing * 1.4f + Vector3.up * 0.4f, eatPosition, eatRotation, t =>
            {
                turtle.Speed = 1f - Mathf.SmoothStep(0f, 0.8f, (t - 0.55f) / 0.3f);
                if (t > 0.5f) turtle.LookAt(point);
            });

            State = Phase.Hovering;
            turtle.Hover = true;
            yield return Wait(hoverSeconds);

            State = Phase.Biting;
            turtle.Bite(target.coral);
            foreach (var a in target.coral.GetComponentsInChildren<Animator>()) a.Play("Coral_Shake", 0, 0f);   // made for the Bite clip
            while (turtle.Biting) yield return null;
            turtle.LookAt(Camera.main ? Camera.main.transform.position : (Vector3?)null);   // a glance at the diver
            yield return Wait(1.2f);

            State = Phase.Leaving;
            turtle.LookAt(null);
            turtle.Hover = false;
            var end = transform.TransformPoint(exit);
            var side = Vector3.Cross(Vector3.up, facing) * Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, facing), end - tr.position));
            yield return Swim(tr.position, tr.position + Vector3.up * 0.9f + side * 0.9f, end, null,
                t => turtle.Speed = t < 0.35f ? 0.8f : Mathf.Lerp(0.8f, 0f, (t - 0.35f) / 0.25f));
        }

        IEnumerator Swim(Vector3 a, Vector3 b, Vector3 c, Quaternion? arrive, System.Action<float> step)
        {
            var tr = turtle.transform;
            var from = tr.rotation;
            float seconds = (Vector3.Distance(a, b) + Vector3.Distance(b, c)) / swimSpeed;
            for (float t = 0f; t < 1f; t += Paused ? 0f : Time.deltaTime / seconds)
            {
                float e = arrive.HasValue ? 1f - (1f - t) * (1f - t) : t * t * (2f - t);   // slow down to arrive / speed up to leave
                var tangent = Vector3.Lerp(b - a, c - b, e);
                var rotation = tangent.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(tangent) : tr.rotation;
                rotation = Quaternion.Slerp(from, rotation, Mathf.SmoothStep(0f, 1f, t / 0.25f));
                if (arrive.HasValue) rotation = Quaternion.Slerp(rotation, arrive.Value, Mathf.SmoothStep(0f, 1f, (t - 0.6f) / 0.4f));
                tr.SetPositionAndRotation(Vector3.Lerp(Vector3.Lerp(a, b, e), Vector3.Lerp(b, c, e), e), rotation);
                step(t);
                yield return null;
            }
            tr.SetPositionAndRotation(c, arrive ?? tr.rotation);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.TransformPoint(entry), 0.15f);
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.TransformPoint(exit), 0.15f);
        }
    }
}
