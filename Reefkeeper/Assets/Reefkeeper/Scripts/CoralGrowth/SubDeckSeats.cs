using System.Collections;
using System.Collections.Generic;
using Reefkeeper.Hands;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The sub's seats. Point at one (or reach it) and it lights up with "Pinch to sit"; pinch (desktop: G) and the
    /// view dips to dark, the player is seated looking out of the windows, and the view slowly drifts along the glass
    /// for a while (gentle: a few degrees a second). Then it dips again and the player stands beside the seat with
    /// control back. Pinching or moving a stick ends the view early.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SubDeckSeats : MonoBehaviour
    {
        [Tooltip("Seconds of the slow viewing shot.")] [Min(3)] public float viewSeconds = 14f;
        [Tooltip("How far the view turns either side while seated (degrees).")] [Range(0, 60)] public float sweep = 28f;
        [Tooltip("How far the view glides along the sub (m).")] [Range(0, 2)] public float glide = .7f;
        [Tooltip("Eye height above the seat (m).")] public float eyeHeight = .75f;
        [Tooltip("Seconds for each dip to dark.")] public float fadeSeconds = .35f;
        [Tooltip("The first time the player sits here (per save), close the eyes and roll the credits before the view.")]
        public bool firstSitCredits;

        public static bool Seated { get; private set; }

        readonly List<XRSimpleInteractable> seats = new List<XRSimpleInteractable>();
        TextMesh hint;
        XRSimpleInteractable aimed;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        void Start()
        {
            var manager = FindFirstObjectByType<XRInteractionManager>();
            int n = 0;
            foreach (var b in SubDeckParts.Find(gameObject, "seat", .12f))
            {
                if (b.size.x * b.size.z < .08f) continue;          // a trim strip, not a seat
                var go = new GameObject("Seat " + ++n);
                go.transform.SetParent(transform, false);
                go.transform.position = b.center;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = transform.InverseTransformVector(b.size + Vector3.one * .06f);
                box.size = new Vector3(Mathf.Abs(box.size.x), Mathf.Abs(box.size.y), Mathf.Abs(box.size.z));
                go.transform.rotation = transform.rotation;
                var seat = go.AddComponent<XRSimpleInteractable>();
                if (manager) seat.interactionManager = manager;
                seat.colliders.Add(box);
                seat.selectEntered.AddListener(_ => Sit(seat));
                seats.Add(seat);
            }
            var label = new GameObject("Seat hint");
            label.transform.SetParent(transform, false);
            hint = label.AddComponent<TextMesh>();
            var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
            hint.font = hud && hud.boldFont ? hud.boldFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint.GetComponent<MeshRenderer>().sharedMaterial = hint.font.material;
            hint.fontSize = 64; hint.characterSize = .006f; hint.anchor = TextAnchor.MiddleCenter;
            hint.color = new Color(1f, .95f, .8f);
            label.SetActive(false);
        }

        void Update()
        {
            if (Seated || seats.Count == 0) { if (hint) hint.gameObject.SetActive(false); return; }
            var view = Camera.main;
            if (!view) return;
            // what the player points at: a hand/controller hover, or the centre of the view up to 3 m
            XRSimpleInteractable target = null;
            foreach (var s in seats) if (s && s.isHovered) { target = s; break; }
            if (!target)
            {
                int k = Physics.RaycastNonAlloc(new Ray(view.transform.position, view.transform.forward), hits, 3f, ~0, QueryTriggerInteraction.Collide);
                float best = float.MaxValue;
                for (int i = 0; i < k; i++)
                {
                    var s = hits[i].collider.GetComponent<XRSimpleInteractable>();
                    if (s && seats.Contains(s) && hits[i].distance < best) { best = hits[i].distance; target = s; }
                }
            }
            aimed = target;
            hint.gameObject.SetActive(target);
            if (target)
            {
                var b = target.colliders[0].bounds;
                hint.text = ReefInput.HandsMode ? "Pinch to sit" : Keyboard.current != null && !UnityEngine.XR.XRSettings.isDeviceActive ? "G: sit" : "Trigger to sit";
                hint.transform.position = new Vector3(b.center.x, b.max.y + .25f, b.center.z);
                hint.transform.rotation = Quaternion.LookRotation(hint.transform.position - view.transform.position, Vector3.up);
                // headset pinch at the seat while looking at it (no ray needed), or G on the desktop
                bool pinch = ReefInput.HandsMode && (ReefHands.Get(0).PinchDown || ReefHands.Get(1).PinchDown) && Vector3.Distance(view.transform.position, b.center) < 2.2f;
                bool key = Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
                if (pinch || key) Sit(target);
            }
        }

        public void Sit(XRSimpleInteractable seat)
        {
            if (Seated || !seat) return;
            StartCoroutine(Seating(seat));
        }

        IEnumerator Seating(XRSimpleInteractable seat)
        {
            Seated = true;
            hint.gameObject.SetActive(false);
            if (seat.isSelected && seat.interactionManager) seat.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)seat);
            var view = Camera.main;
            var rig = view.GetComponentInParent<XROrigin>();
            var motor = view.GetComponentInParent<DiveMotor>();
            var swims = rig ? rig.GetComponentsInChildren<ReefXRSwim>() : new ReefXRSwim[0];
            var body = (rig ? rig.transform : motor ? motor.transform : null)?.GetComponent<CharacterController>();
            foreach (var s in swims) { s.Automated = true; s.ClearPropulsionVelocity(); }
            bool motorWas = motor && motor.Automated;
            if (motor) motor.Automated = true;
            if (body) body.enabled = false;

            var b = seat.colliders[0].bounds;
            var eye = new Vector3(b.center.x, b.min.y + .12f + eyeHeight, b.center.z);
            var outward = BestView(eye, b);
            var along = Vector3.Cross(Vector3.up, outward).normalized;   // the glide runs along the glass in front
            // sit on the half of the seat that faces that way (a long sofa has its backrest down the middle)
            var reach = transform.InverseTransformVector(b.extents); var dirLocal = transform.InverseTransformDirection(outward);
            eye += outward * (.5f * Mathf.Abs(Vector3.Dot(new Vector3(Mathf.Abs(reach.x), 0, Mathf.Abs(reach.z)), new Vector3(Mathf.Abs(dirLocal.x), 0, Mathf.Abs(dirLocal.z)))) - .1f);

            Vector3 Look(float u)
            {
                var l = Quaternion.AngleAxis(Mathf.Lerp(-sweep, sweep, u), Vector3.up) * outward;
                return Quaternion.AngleAxis(-6f * Mathf.Sin(u * Mathf.PI), Vector3.Cross(Vector3.up, l)) * l;   // a little upward look in the middle
            }
            Vector3 Eye(float u) => eye + along * Mathf.Lerp(-glide * .5f, glide * .5f, u);

            // first time in the grand sub: the eyes close slowly, the credits roll, and they open on the view
            bool credits = firstSitCredits && !SubDeckCredits.Seen;
            yield return Fade(view, 0, 1, credits ? 1.2f : fadeSeconds);
            Place(view, rig, motor, Eye(0), Look(0));
            if (credits) yield return SubDeckCredits.Roll(view, Eye(0), Look(0));
            yield return Fade(view, 1, 0, credits ? 1.8f : fadeSeconds);

            // the slow look out of the windows: a gentle turn from one side to the other and a short glide along the glass
            for (float t = 0; t < viewSeconds; t += Time.deltaTime)
            {
                if (t > 1f && Interrupted()) break;
                float u = Mathf.SmoothStep(0, 1, t / viewSeconds);
                Place(view, rig, motor, Eye(u), Look(u), rig != null);
                yield return null;
            }

            yield return Fade(view, 0, 1);
            Place(view, rig, motor, new Vector3(b.center.x, b.max.y + 1.1f, b.center.z) - outward * .55f, outward);
            yield return Fade(view, 1, 0);
            if (body) body.enabled = true;
            Physics.SyncTransforms();
            foreach (var s in swims) if (s) s.Automated = false;
            if (motor) motor.Automated = motorWas;
            Seated = false;
        }

        List<(Vector3 centre, float area)> glass;

        /// <summary>The way to look from a seat: the direction with the most window in front of it (big panes near
        /// the middle of the view count most).</summary>
        Vector3 BestView(Vector3 eye, Bounds seat)
        {
            // a long bench faces across its length, never along it
            var size = transform.InverseTransformVector(seat.size);
            float sx = Mathf.Abs(size.x), sz = Mathf.Abs(size.z);
            bool acrossX = sz > sx * 1.5f, acrossZ = sx > sz * 1.5f;
            if (glass == null)
            {
                glass = new List<(Vector3, float)>();
                foreach (var g in SubDeckParts.Find(gameObject, "Glass"))
                {
                    var s = g.size; glass.Add((g.center, Mathf.Max(s.x * s.y, s.z * s.y, s.x * s.z)));
                }
            }
            Vector3 best = -transform.right; float top = -1;
            for (int i = 0; i < 24; i++)
            {
                var dir = Quaternion.AngleAxis(i * 15f, Vector3.up) * transform.forward;
                var dl = transform.InverseTransformDirection(dir);
                if ((acrossX && Mathf.Abs(dl.z) > .5f) || (acrossZ && Mathf.Abs(dl.x) > .5f)) continue;
                float score = 0;
                foreach (var (c, area) in glass)
                {
                    var to = c - eye; float d = to.magnitude;
                    if (d < .3f) continue;
                    float cos = Vector3.Dot(dir, Vector3.ProjectOnPlane(to, Vector3.up).normalized);
                    if (cos > .3f) score += area * cos * cos / Mathf.Max(1f, d);
                }
                if (score > top) { top = score; best = dir; }
            }
            return best;
        }

        static bool Interrupted()
        {
            if (ReefInput.HandsMode) return ReefHands.Get(0).PinchDown || ReefHands.Get(1).PinchDown;
            var k = Keyboard.current;
            if (k != null && (k.gKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame || k.wKey.isPressed || k.sKey.isPressed)) return true;
            var pad = Gamepad.current;
            return pad != null && (pad.leftStick.ReadValue().magnitude > .5f || pad.rightStick.ReadValue().magnitude > .5f);
        }

        /// <summary>Puts the eye at <paramref name="eye"/>, facing <paramref name="look"/>. In a headset only the turn
        /// about the head is applied (the player's own head pitch stays theirs); on desktop the view looks exactly there.</summary>
        static void Place(Camera view, XROrigin rig, DiveMotor motor, Vector3 eye, Vector3 look, bool yawOnly = true)
        {
            if (rig)
            {
                var flat = Vector3.ProjectOnPlane(look, Vector3.up);
                var current = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
                if (flat.sqrMagnitude > .0001f && current.sqrMagnitude > .0001f)
                    rig.transform.RotateAround(view.transform.position, Vector3.up, Vector3.SignedAngle(current, flat, Vector3.up));
                rig.transform.position += eye - view.transform.position;
            }
            else if (motor)
            {
                motor.transform.position += eye - view.transform.position;
                var e = Quaternion.LookRotation(look, Vector3.up).eulerAngles;
                motor.SetViewAngles(e.y, Mathf.DeltaAngle(0, e.x));
            }
        }

        IEnumerator Fade(Camera view, float from, float to, float seconds = -1)
        {
            if (seconds <= 0) seconds = fadeSeconds;
            var opening = FindFirstObjectByType<OpeningDiveSequence>(FindObjectsInactive.Include);
            if (!opening || !opening.fadeTemplate) yield break;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            var m = new Material(opening.fadeTemplate);
            var r = quad.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float d = view.nearClipPlane + .02f;
            quad.transform.SetParent(view.transform, false);
            quad.transform.localPosition = Vector3.forward * d;
            quad.transform.localScale = Vector3.one * Mathf.Max(2, d * 12);
            for (float t = 0; t < 1; t += Time.deltaTime / seconds)
            {
                m.SetColor("_Color", new Color(.015f, .035f, .045f, Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t))));
                yield return null;
            }
            m.SetColor("_Color", new Color(.015f, .035f, .045f, to));
            if (to > .5f) yield return null;   // hold black for the move
            Destroy(quad); Destroy(m);
        }
    }
}
