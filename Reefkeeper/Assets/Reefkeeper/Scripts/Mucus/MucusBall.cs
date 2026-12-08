using System.Collections.Generic;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// Warm (branch coral): small fish. Glow (tendril coral): animals of the night that follow light; taken by day
    /// it is just mucus to the small fish (<see cref="MucusBall.Lure"/>).
    /// </summary>
    public enum MucusKind { Warm, Glow }

    /// <summary>
    /// The ball of mucus a mature coral grows, picked like a fruit. It is an ordinary XRI grabbable, so a
    /// bare hand's pinch, a controller's grip and everything that already makes way for grabbables
    /// (surface hold, swimming, the busy hand) work as for the tools. Let go and it hangs in the water
    /// where it is. Only a hand that has reached it can take it; there is no far grab.
    /// </summary>
    [DefaultExecutionOrder(130)]
    public sealed class MucusBall : XRGrabInteractable
    {
        public enum Phase { Growing, Ripe, Held, Floating, Gone }

        public const float FullRadius = 0.03f;
        /// <summary>Strand length at which it comes off the coral with a pop (m).</summary>
        const float PopLength = 0.2f;
        const float HandReach = 0.075f, ControllerReach = 0.16f, FloatSeconds = 150f, FadeSeconds = 12f;

        public static readonly List<MucusBall> All = new List<MucusBall>();

        public MucusKind Kind { get; private set; }

        /// <summary>Night glow from which a glow ball counts as night mucus (UnderwaterTimeOfDay.NightGlow).</summary>
        public const float NightLine = 0.5f;
        bool takenAtNight;

        /// <summary>
        /// Who it draws. A glow ball only draws the night's light-followers if it was picked at night; picked by day
        /// (or still hanging on its coral by day) it draws the small fish like any other ball.
        /// </summary>
        public MucusKind Lure => Kind == MucusKind.Glow && !(PickedAt < 0f ? UnderWater.UnderwaterTimeOfDay.NightGlow >= NightLine : takenAtNight)
            ? MucusKind.Warm : Kind;
        public Phase State { get; private set; }
        /// <summary>Off the coral and edible: animals may come.</summary>
        public bool Bait => State == Phase.Held || State == Phase.Floating;
        public Vector3 Position => visual ? visual.position : transform.position;
        public float Radius => FullRadius * (State == Phase.Growing ? Mathf.Lerp(0.12f, 1f, grown) : Mathf.Pow(Mathf.Max(food, 0.015f), 1f / 3f));
        /// <summary>1 fresh, 0 eaten.</summary>
        public float Food => food;
        /// <summary>When it came off the coral (Time.time), or -1.</summary>
        public float PickedAt { get; private set; } = -1f;
        /// <summary>How fast it is being carried through the water (m/s).</summary>
        public float CarrySpeed { get; private set; }
        public bool Attached => State == Phase.Growing || State == Phase.Ripe;

        // Bookkeeping for MucusAttraction.
        internal float NextRecruit = -1f;
        internal int Visitors;
        internal bool Scouted;

        MucusProducer source;
        Transform visual;
        Material material;
        MucusTube strand;
        Vector3 velocity, anchor, snapEnd, lastRoot;
        float grown, growSeconds, food = 1f, jiggle, recoil = 1f, floatedAt, goneAt;
        bool joined = true;
        struct Crumb { public Vector3 at, velocity; public Transform mouth; public float age; }
        readonly List<Crumb> crumbs = new List<Crumb>();
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<float> radii = new List<float>();

        internal static MucusBall Grow(MucusProducer source, MucusKind kind, float seconds)
        {
            var go = new GameObject("Mucus ball 黏液球 - " + kind);
            go.SetActive(false);   // everything is in place before the grabbable wakes up
            go.transform.position = source.Root;
            var sphere = go.AddComponent<SphereCollider>();
            sphere.radius = 0.045f;
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
            var ball = go.AddComponent<MucusBall>();
            ball.source = source; ball.Kind = kind; ball.growSeconds = Mathf.Max(0.01f, seconds);
            ball.colliders.Add(sphere);
            ball.movementType = MovementType.Instantaneous;
            ball.throwOnDetach = false;
            ball.useDynamicAttach = true;
            ball.retainTransformParent = false;
            ball.trackRotation = false;
            ball.material = MucusVisuals.NewMaterial();
            ball.material.SetFloat("_Wobble", 0.0013f);
            ball.material.SetColor("_Color", kind == MucusKind.Warm ? new Color(1f, 0.72f, 0.34f, 0.6f) : new Color(0.42f, 0.8f, 1f, 0.5f));
            ball.material.SetColor("_Rim", kind == MucusKind.Warm ? new Color(1f, 0.93f, 0.7f, 1f) : new Color(0.75f, 0.85f, 1f, 1f));
            ball.visual = MucusVisuals.Blob("Visual", null, ball.material);
            ball.visual.position = go.transform.position;
            ball.strand = new MucusTube("Mucus strand", ball.material);
            go.SetActive(true);
            ball.AddSingleGrabTransformer(go.AddComponent<MucusHandPose>());
            return ball;
        }

        protected override void OnEnable() { base.OnEnable(); All.Add(this); lastRoot = transform.position; }
        protected override void OnDisable() { base.OnDisable(); All.Remove(this); }
        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (visual) Destroy(visual.gameObject);
            strand?.Dispose();
            if (material) Destroy(material);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        // ------------------------------------------------------------------ hands

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && (isSelected && interactor.IsSelecting(this)
                || (State == Phase.Ripe || State == Phase.Floating) && !ReefToolMenu.BlocksWorldInput && InReach(interactor));

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            base.IsHoverableBy(interactor) && State != Phase.Growing && State != Phase.Gone && !ReefToolMenu.BlocksWorldInput
            && (isSelected || InReach(interactor));

        bool InReach(IXRInteractor interactor)
        {
            if (interactor is ReefPickupInteractor) return true;   // asked for by name
            if (interactor is IXRSelectInteractor select && ReefInput.TryGetBareHand(select, out int hand))
                return TryPinchPoint(hand, out var pinch) && Vector3.Distance(pinch, Position) < Radius + HandReach;
            return Vector3.Distance(interactor.transform.position, Position) < Radius + ControllerReach;
        }

        internal static bool TryPinchPoint(int hand, out Vector3 point)
        {
            var state = ReefHands.Get(hand);
            var space = ReefInput.HandTrackingSpace;
            point = state.Tracked && space ? space.TransformPoint(state.PinchPoint) : default;
            return state.Tracked && space;
        }

        /// <summary>
        /// This hand is holding a ball or is right at one: its pinch or trigger means the ball, not the
        /// coral behind it (which could otherwise be harvested or fertilized by the same press).
        /// </summary>
        public static bool OwnsHand(int hand)
        {
            foreach (var ball in All)
            {
                if (!ball || ball.State == Phase.Gone) continue;
                if (ball.holder == hand) return true;
                if (ball.State == Phase.Growing) continue;
                if (ReefInput.HandsMode)
                {
                    if (TryPinchPoint(hand, out var pinch) && Vector3.Distance(pinch, ball.Position) < ball.Radius + HandReach + 0.05f) return true;
                }
                else if (ReefInput.TryGetPosition(hand, out var at) && Vector3.Distance(at, ball.Position) < ball.Radius + ControllerReach + 0.05f) return true;
            }
            return false;
        }

        int holder = -1;

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            holder = HandOf(args.interactorObject);
            if (State == Phase.Ripe)
            {
                takenAtNight = UnderWater.UnderwaterTimeOfDay.NightGlow >= NightLine;   // decides what it draws from now on
                PickedAt = Time.time;
                NextRecruit = -1f;
                source?.Picked(this);
            }
            State = Phase.Held;
            // XRI casts find solid colliders; a carried ball must not push the swimmer.
            foreach (var c in colliders) c.isTrigger = true;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            holder = -1;
            if (State != Phase.Held) return;
            foreach (var c in colliders) c.isTrigger = false;
            State = Phase.Floating;
            floatedAt = Time.time;
            anchor = transform.position;
            if (joined) Snap(false);
        }

        static int HandOf(IXRInteractor interactor)
        {
            if (interactor is IXRSelectInteractor select && ReefInput.TryGetBareHand(select, out int hand)) return hand;
            for (int i = 0; i < 2; i++)
            {
                var root = ReefInput.DeviceRoot(i);
                if (root && interactor.transform.IsChildOf(root)) return i;
            }
            return -1;
        }

        // ------------------------------------------------------------------ being eaten

        public void Nudge(float strength) => jiggle = Mathf.Max(jiggle, strength);

        /// <summary>A small fish takes a mouthful.</summary>
        public bool Bite(Vector3 from, float amount)
        {
            if (!Bait) return false;
            var side = (from - Position).normalized;
            Nudge(0.7f);
            velocity -= side * 0.05f;
            for (int i = 0; i < 4; i++) crumbs.Add(new Crumb { at = Position + side * Radius, velocity = (side + Random.insideUnitSphere) * 0.06f });
            MucusSounds.Nibble(Position);
            return Take(amount);
        }

        /// <summary>A filter feeder drinks from it as it goes by: light streams off toward its mouth.</summary>
        public bool Drink(Transform mouth, float amount, int sparks)
        {
            if (!Bait) return false;
            Nudge(0.35f);
            for (int i = 0; i < sparks; i++)
                crumbs.Add(new Crumb { at = Position + Random.onUnitSphere * Radius, velocity = Random.insideUnitSphere * 0.25f, mouth = mouth });
            return Take(amount);
        }

        bool Take(float amount)
        {
            food -= amount;
            if (food > 0.03f) return true;
            for (int i = 0; i < 12; i++) crumbs.Add(new Crumb { at = Position, velocity = Random.insideUnitSphere * 0.15f });
            Vanish();
            return true;
        }

        internal void Vanish()
        {
            if (State == Phase.Gone) return;
            State = Phase.Gone;
            goneAt = Time.time;
            if (visual) visual.gameObject.SetActive(false);
            strand.Hide();
            // Dropping it from the hand ends the XRI selection by itself.
            foreach (var c in colliders) if (c) c.enabled = false;
            if (isSelected && interactionManager) interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
        }

        // ------------------------------------------------------------------ every frame

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f), time = Time.time;
            if (State == Phase.Gone) { if (time - goneAt > 2.5f) Destroy(gameObject); return; }
            if (Attached && !source) { Vanish(); return; }   // its coral was taken away
            if (State == Phase.Growing)
            {
                grown = Mathf.Min(1f, grown + dt / growSeconds);
                if (grown >= 1f) { State = Phase.Ripe; Nudge(1f); }
            }
            if (State == Phase.Floating && time - floatedAt > FloatSeconds)
            {
                food -= dt / FadeSeconds;
                if (food < 0.03f) { Vanish(); return; }
            }
            if (Attached)
            {
                transform.position = source.Root + Vector3.up * (Radius * 0.95f) + new Vector3(Mathf.Sin(time * 1.3f), 0, Mathf.Sin(time * 1.7f)) * 0.003f;
                if (isHovered) Nudge(0.25f);   // it notices the fingers
            }
            else if (State == Phase.Floating) transform.position = anchor + new Vector3(Mathf.Sin(time * 0.7f), Mathf.Sin(time * 1.1f), 0) * 0.008f;

            var root = transform.position;
            CarrySpeed = Mathf.Lerp(CarrySpeed, State == Phase.Held ? Mathf.Min((root - lastRoot).magnitude / dt, 6f) : 0f, 1f - Mathf.Exp(-dt * 10f));
            lastRoot = root;

            // The jelly trails its grab point a little: the only weight a bare hand gets.
            float stiff = State == Phase.Held ? 420f : 120f;
            var step = Mathf.Min(dt, 1f / 45f);
            velocity += ((root - visual.position) * stiff - velocity * 2f * Mathf.Sqrt(stiff) * 0.62f) * step;
            visual.position += velocity * step;
            if ((visual.position - root).sqrMagnitude > 0.09f) { visual.position = root; velocity = Vector3.zero; }   // teleports, recentring

            jiggle = Mathf.MoveTowards(jiggle, 0f, dt * 1.1f);
            float pulse = State == Phase.Ripe ? 1f + 0.06f * Mathf.Sin(time * 3.2f) : 1f;
            float squash = 1f + 0.2f * jiggle * Mathf.Sin(time * 24f);
            visual.localScale = new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)) * (2f * Radius * pulse);
            DrawStrand(dt);
        }

        internal Color Tint(float time) => Kind == MucusKind.Warm ? new Color(1f, 0.75f, 0.35f)
            : Color.Lerp(new Color(0.35f, 0.9f, 1f), new Color(0.62f, 0.45f, 1f), 0.5f + 0.5f * Mathf.Sin(time * 0.6f));

        internal void DrawHalos(MucusHalos halos, float night)
        {
            float time = Time.time, dt = Time.deltaTime;
            var color = Tint(time);
            float shine = Mathf.Lerp(0.35f, 1f, night) * (Kind == MucusKind.Glow ? 1f : 0.55f);
            if (State != Phase.Gone)
            {
                float bright = State == Phase.Growing ? 0.35f * grown : State == Phase.Ripe ? 0.75f + 0.25f * Mathf.Sin(time * 3.2f) : 0.7f;
                halos.Add(visual.position, Radius * 4.2f, color, bright * shine * 0.8f);
                halos.Add(visual.position, Radius * 1.3f, Color.white, bright * shine * 0.4f);
            }
            for (int i = crumbs.Count - 1; i >= 0; i--)
            {
                var c = crumbs[i];
                c.age += dt;
                if (c.mouth)
                {
                    var to = c.mouth.position - c.at;
                    c.velocity = Vector3.Lerp(c.velocity, to.normalized * Mathf.Clamp(to.magnitude * 2.2f, 1.2f, 4f), 1f - Mathf.Exp(-dt * 4f));
                    if (to.magnitude < 0.12f) c.age = 99f;
                }
                else c.velocity *= Mathf.Exp(-dt * 2f);
                c.at += c.velocity * dt;
                float life = c.mouth ? 2.4f : 1.4f;
                if (c.age > life) { crumbs.RemoveAt(i); continue; }
                crumbs[i] = c;
                halos.Add(c.at, c.mouth ? 0.016f : 0.009f, color, 1.3f * (1f - c.age / life));
            }
        }

        void Snap(bool pop)
        {
            joined = false; recoil = 0f;
            snapEnd = Vector3.Lerp(source ? source.Root : Position, Position, 0.8f);
            Nudge(1f);
            for (int i = 0; i < 10; i++) crumbs.Add(new Crumb { at = snapEnd, velocity = Random.insideUnitSphere * 0.12f });
            if (!pop) return;
            MucusSounds.Pop(Position);
            foreach (var i in interactorsSelecting)
                if (i is XRBaseInputInteractor device) device.SendHapticImpulse(0.5f, 0.06f);
        }

        void DrawStrand(float dt)
        {
            if (!source) { strand.Hide(); return; }
            var root = source.Root;
            if (joined)
            {
                var end = visual.position;
                float length = Vector3.Distance(root, end);
                if (State == Phase.Held && length > PopLength) { Snap(true); return; }
                float full = Mathf.Clamp01(length / PopLength);
                points.Clear(); radii.Clear();
                for (int i = 0; i < 14; i++)
                {
                    float t = i / 13f;
                    points.Add(Vector3.Lerp(root, end, t));
                    // Thick at both ends, thin in the middle: it looks about to give.
                    radii.Add(Mathf.Lerp(0.009f, 0.002f, full * Mathf.Sin(Mathf.PI * t)) * (State == Phase.Growing ? 0.3f + 0.5f * grown : 1f));
                }
                strand.Draw(points, radii);
                return;
            }
            if (recoil >= 1f) { strand.Hide(); return; }
            recoil = Mathf.Min(1f, recoil + dt / 0.55f);
            var tip = Vector3.Lerp(snapEnd, root + Vector3.up * 0.004f, 1f - Mathf.Pow(1f - recoil, 3f));
            var side = Vector3.Cross(snapEnd - root, Vector3.forward).normalized;
            points.Clear(); radii.Clear();
            for (int i = 0; i < 14; i++)
            {
                float t = i / 13f;
                points.Add(Vector3.Lerp(root, tip, t) + side * (Mathf.Sin(t * 12f + recoil * 24f) * 0.016f * (1f - recoil) * t));
                radii.Add(0.0065f * (1f - 0.6f * t));
            }
            strand.Draw(points, radii);
        }
    }

    /// <summary>In a bare hand the ball sits between the fingertips (controllers keep XRI's own pose).</summary>
    public sealed class MucusHandPose : XRBaseGrabTransformer
    {
        protected override RegistrationMode registrationMode => RegistrationMode.None;

        public override void Process(XRGrabInteractable grab, XRInteractionUpdateOrder.UpdatePhase phase, ref Pose targetPose, ref Vector3 localScale)
        {
            if (grab.interactorsSelecting.Count != 1 || !ReefInput.TryGetBareHand(grab.interactorsSelecting[0], out int hand)) return;
            if (MucusBall.TryPinchPoint(hand, out var point)) targetPose.position = point;
        }
    }
}
