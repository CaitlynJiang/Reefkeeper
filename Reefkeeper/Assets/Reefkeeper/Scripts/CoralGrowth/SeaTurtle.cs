using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The hawksbill sea turtle (ArtSource/SeaTurtle/Turtle.glb, prefab from SeaTurtleBuilder).
    /// This is only the body: animation parameters, a head that can look at things, and the bite.
    /// Where it swims and what it eats is decided by whoever drives it (for now the
    /// <see cref="SeaTurtleBiteDemo"/> test loop; later the visitor AI / director).
    ///
    /// Animator: Locomotion blend (Speed 0 = Glide, 1 = Swim), Hover and Rest (bools), Bite and Flee (triggers).
    /// The clips never move the root; move this transform from script. It faces +Z, belly at y = 0.
    /// Head look is added to the neck and head bones in LateUpdate, on top of the animation, and fades
    /// out during a bite (there the beak is locked onto the coral).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SeaTurtle : MonoBehaviour
    {
        public const string Species = "SeaTurtle";

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int HoverId = Animator.StringToHash("Hover");
        static readonly int RestId = Animator.StringToHash("Rest");
        static readonly int BiteId = Animator.StringToHash("Bite");
        static readonly int FleeId = Animator.StringToHash("Flee");
        static readonly int BiteState = Animator.StringToHash("Bite");

        public Animator animator;
        public Transform neck, head;

        [Header("Look 看向")]
        [Tooltip("Thing to look at (empty = straight ahead).")] public Transform lookTarget;
        [Tooltip("Largest turn left/right (degrees).")] public float maxYaw = 50f;
        [Tooltip("Largest turn up/down (degrees).")] public float maxPitch = 30f;
        [Tooltip("How fast the head follows (higher = snappier).")] public float lookSharpness = 4f;

        [Header("Bite 啃食")]
        [Tooltip("Where the beak holds the coral in the Bite clip (local; eat_target in the .glb).")]
        public Vector3 eatTarget = new Vector3(0f, -0.188f, 0.635f);
        [Tooltip("Bite radius (m) passed to CoralGrowth.Bite.")] public float biteRadius = 0.05f;

        [Tooltip("How strongly a held coral follows the beak (1 = exactly; a little more reads better).")] public float tugGain = 2.2f;

        /// <summary>The coral the next bite lands on.</summary>
        public CoralGrowth BiteTarget { get; set; }
        /// <summary>Raised when the piece tears off (Animation Event OnBiteContact).</summary>
        public event System.Action<SeaTurtle> BiteContact;
        /// <summary>True from <see cref="Bite"/> until the bite clip has finished.</summary>
        public bool Biting { get; private set; }
        // TODO (photo journal stages): report "Biting" as a behaviour tag, so a photo of the turtle eating
        // coral can be its own journal entry (ReefPhotoTargets / ReefSpecies).

        struct Added { public Quaternion clip, written; }
        Added neckAdded, headAdded;
        float yaw, pitch, biteStarted;
        bool gripping;
        Vector3 gripLocal, gripStart;   // the beak, in head space; where it took hold
        Vector3? lookPoint;

        /// <summary>0 = glide, 1 = swim (blends the two).</summary>
        public float Speed { get => animator.GetFloat(SpeedId); set => animator.SetFloat(SpeedId, value); }
        /// <summary>Hold station (fore flippers sculling in turn).</summary>
        public bool Hover { get => animator.GetBool(HoverId); set => animator.SetBool(HoverId, value); }

        /// <summary>Asleep on the sand (opens its eyes now and then).</summary>
        public bool Rest { get => animator.GetBool(RestId); set => animator.SetBool(RestId, value); }

        /// <summary>World position where the beak holds the coral during a bite.</summary>
        public Vector3 EatPoint => transform.TransformPoint(eatTarget);

        /// <summary>Where to put the turtle so that a bite facing <paramref name="rotation"/> lands on a point.</summary>
        public Vector3 PositionToEat(Vector3 point, Quaternion rotation) => point - rotation * Vector3.Scale(transform.lossyScale, eatTarget);

        /// <summary>Nibble, grab and tear; <paramref name="coral"/> loses a piece when it tears off.</summary>
        public void Bite(CoralGrowth coral)
        {
            BiteTarget = coral;
            Biting = true;
            biteStarted = Time.time;
            animator.SetTrigger(BiteId);
        }

        /// <summary>Startled: fast strokes, body low.</summary>
        public void Flee() => animator.SetTrigger(FleeId);

        /// <summary>Look at a point (overrides <see cref="lookTarget"/>); null = back to lookTarget / ahead.</summary>
        public void LookAt(Vector3? point) => lookPoint = point;

        // Corals that come with their own shake clip (TurtleCoral) are moved by that instead.
        bool Tugs => BiteTarget && !BiteTarget.GetComponentInChildren<Animator>();

        internal void OnNibble()
        {
            if (!BiteTarget) return;
            if (!Tugs) BiteTarget.Poke(0.5f);
            else BiteTarget.TugKick(EatPoint, (Vector3.up * 0.25f - transform.forward).normalized * 0.45f);
        }

        // The big bite: from here until the piece tears off the coral follows the beak.
        internal void OnGrip()
        {
            if (!Tugs || !head) return;
            gripping = true;
            gripStart = EatPoint;
            gripLocal = head.InverseTransformPoint(gripStart);
        }

        internal void OnBiteContact()
        {
            if (Tugs) BiteTarget.ReleaseTug((transform.forward - Vector3.up * 0.2f).normalized * 0.9f);
            gripping = false;
            if (BiteTarget) BiteTarget.Bite(EatPoint, biteRadius);
            BiteContact?.Invoke(this);
        }

        void OnDisable() => EndBite();

        void EndBite()
        {
            Biting = false;
            if (gripping && BiteTarget) BiteTarget.ReleaseTug(Vector3.zero);
            gripping = false;
        }

        void Update()
        {
            // done once the Animator has left the Bite state (and isn't about to enter it)
            if (Biting && Time.time - biteStarted > 0.25f && !animator.GetBool(BiteId)
                && animator.GetCurrentAnimatorStateInfo(0).shortNameHash != BiteState
                && animator.GetNextAnimatorStateInfo(0).shortNameHash != BiteState)
                EndBite();
        }

        void LateUpdate()
        {
            if (!head || !neck) return;
            float wantYaw = 0f, wantPitch = 0f;
            var target = lookPoint ?? (lookTarget ? lookTarget.position : (Vector3?)null);
            if (target.HasValue && !Biting)
            {
                var d = transform.InverseTransformDirection(target.Value - head.position);
                wantYaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -maxYaw, maxYaw);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -maxPitch, maxPitch);
            }
            float k = 1f - Mathf.Exp(-lookSharpness * (Biting ? 2f : 1f) * Time.deltaTime);
            yaw = Mathf.Lerp(yaw, wantYaw, k);
            pitch = Mathf.Lerp(pitch, wantPitch, k);
            Add(neck, ref neckAdded, 0.4f);
            Add(head, ref headAdded, 0.6f);
            if (gripping && BiteTarget) BiteTarget.Tug(gripStart, (head.TransformPoint(gripLocal) - gripStart) * tugGain);
        }

        // Turns a bone about the turtle's own axes, on top of what the Animator wrote this frame. If the
        // Animator wrote nothing (culled), starts again from its last pose so the turn never piles up.
        void Add(Transform bone, ref Added added, float share)
        {
            if (bone.localRotation != added.written) added.clip = bone.localRotation;
            bone.localRotation = added.clip;
            var turn = transform.rotation * Quaternion.Euler(pitch * share, yaw * share, 0f) * Quaternion.Inverse(transform.rotation);
            bone.rotation = turn * bone.rotation;
            added.written = bone.localRotation;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.4f, 0.6f);
            Gizmos.DrawWireSphere(EatPoint, biteRadius);
        }
#endif
    }
}
