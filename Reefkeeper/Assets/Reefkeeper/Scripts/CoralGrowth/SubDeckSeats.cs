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
    /// view dips to dark and the player is seated facing the windows. The seat never moves or turns the view (that made
    /// people sick); the player looks around with their own head. "Pinch again to leave" (desktop: G) dips again and
    /// they stand beside the seat with control back.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SubDeckSeats : MonoBehaviour
    {
        [Tooltip("Eye height above the seat (m).")] public float eyeHeight = .75f;
        [Tooltip("Seconds for each dip to dark.")] public float fadeSeconds = .35f;
        [Tooltip("The first time the player sits here (per save), close the eyes and roll the credits before the view.")]
        public bool firstSitCredits;

        public static bool Seated { get; private set; }
        bool leaveAsked;
        /// <summary>Stand up from the seat (same as pinching again).</summary>
        public void Leave() { leaveAsked = true; }

        readonly List<XRSimpleInteractable> seats = new List<XRSimpleInteractable>();
        TextMesh hint;
        XRSimpleInteractable aimed;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        void Start()
        {
            var manager = FindFirstObjectByType<XRInteractionManager>();
            int n = 0;
            // read the seats with the sub at the origin, so their boxes are the sub's own (a turned sub would give
            // world boxes swollen by the turn)
            var pose = (transform.position, transform.rotation);
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var found = SubDeckParts.Find(gameObject, "seat", .12f);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            foreach (var b in found)
            {
                if (b.size.x * b.size.z < .08f) continue;          // a trim strip, not a seat
                var go = new GameObject("Seat " + ++n);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = b.center;
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = b.size + Vector3.one * .06f;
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
            var lb = new Bounds(seat.transform.localPosition, ((BoxCollider)seat.colliders[0]).size - Vector3.one * .06f);   // in the sub's space
            var eye = transform.TransformPoint(new Vector3(lb.center.x, lb.min.y + .12f + eyeHeight, lb.center.z));
            var outward = BestView(eye, lb.size);
            // sit on the half of the seat that faces that way (a long sofa has its backrest down the middle)
            var dirLocal = transform.InverseTransformDirection(outward);
            // a long bench faces straight across, square to its length
            if (lb.size.z > lb.size.x * 1.5f) { dirLocal = new Vector3(Mathf.Sign(dirLocal.x), 0, 0); outward = transform.TransformDirection(dirLocal); }
            else if (lb.size.x > lb.size.z * 1.5f) { dirLocal = new Vector3(0, 0, Mathf.Sign(dirLocal.z)); outward = transform.TransformDirection(dirLocal); }
            float depth = Mathf.Abs(dirLocal.x) * lb.extents.x + Mathf.Abs(dirLocal.z) * lb.extents.z;
            eye += outward * (.8f * depth - .05f);   // over the front of the cushion, clear of the backrest

            // first time in the grand sub: the eyes close slowly, the credits roll, and they open on the view
            bool credits = firstSitCredits && !SubDeckCredits.Seen;
            yield return Fade(view, 0, 1, credits ? 1.2f : fadeSeconds);
            Place(view, rig, motor, eye, outward);
            if (credits) yield return SubDeckCredits.Roll(view, eye, outward);
            yield return Fade(view, 1, 0, credits ? 1.8f : fadeSeconds);

            // seated: a fixed view out of the window until the player asks to leave
            var leave = LeaveHint(eye, outward);
            leaveAsked = false;
            for (float t = 0; ; t += Time.deltaTime)
            {
                if (leave) leave.color = new Color(1f, .95f, .8f, Mathf.Clamp01(t / .6f) * Mathf.Lerp(.95f, .55f, Mathf.Clamp01((t - 5f) / 2f)));
                if (leaveAsked || (t > .6f && Interrupted())) break;
                yield return null;
            }
            if (leave) Destroy(leave.gameObject);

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
        Vector3 BestView(Vector3 eye, Vector3 size)
        {
            // a long bench faces across its length, never along it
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

        /// <summary>"Pinch again to leave", low in front of the seated eye, under the window view.</summary>
        TextMesh LeaveHint(Vector3 eye, Vector3 forward)
        {
            if (!hint) return null;
            var t = Instantiate(hint.gameObject, transform).GetComponent<TextMesh>();
            t.name = "Leave hint";
            t.text = ReefInput.HandsMode ? "Pinch again to leave" : UnityEngine.XR.XRSettings.isDeviceActive ? "Pull the trigger to leave" : "G: leave";
            t.characterSize = .007f;
            t.transform.position = eye + forward * 1.1f + Vector3.down * .42f;
            t.transform.rotation = Quaternion.LookRotation(t.transform.position - eye, Vector3.up);
            t.color = new Color(1, 1, 1, 0);
            t.gameObject.SetActive(true);
            return t;
        }

        static bool Interrupted()
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive) return ReefInput.UseDown(0) || ReefInput.UseDown(1);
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
