using Reefkeeper.Corals;
using Reefkeeper.UnderWater;
using UnityEngine;

namespace Reefkeeper.Mucus
{
    /// <summary>
    /// Grows mucus balls on a fully grown branch coral or tendril coral, day and night. A tendril coral's ball
    /// draws the manta only if it is picked at night; by day it draws small fish (<see cref="MucusBall.Lure"/>).
    /// Added to planted corals by <see cref="MucusAttraction"/>.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CoralGrowth))]
    public sealed class MucusProducer : MonoBehaviour
    {
        public const string BranchCoral = "BranchCoral", TendrilCoral = "TendrilCoral";
        /// <summary>After picking, the bare coral can't be harvested by the same eager hand for this long (s).</summary>
        const float HarvestGuardSeconds = 3f;

        public string species = "";
        [Tooltip("Seconds a ball takes to swell once it starts.")] public float growSeconds = 8f;
        [Tooltip("Seconds after one is picked before the next starts.")] public float restSeconds = 60f;
        [Tooltip("Test corals without care state count as fully grown.")] public bool alwaysMature;

        public MucusBall Ball { get; private set; }

        CoralGrowth coral;
        CoralNurture nurture;
        Transform stage;
        Vector3 top;
        float nextAt, pickedAt = -100f;

        public static bool Makes(string species) => species == BranchCoral || species == TendrilCoral;
        public MucusKind Kind => species == TendrilCoral ? MucusKind.Glow : MucusKind.Warm;
        bool Mature => alwaysMature || nurture && nurture.FullyGrown;

        void Awake() { coral = GetComponent<CoralGrowth>(); nurture = GetComponent<CoralNurture>(); }

        /// <summary>Where the ball hangs: the highest point of the coral, following its sway.</summary>
        public Vector3 Root
        {
            get
            {
                var current = coral ? coral.Current : null;
                if (!current) return transform.position;
                if (current != stage) FindTop(current);
                return current.TransformPoint(top);
            }
        }

        void FindTop(Transform current)
        {
            stage = current;
            top = Vector3.zero;
            float best = float.NegativeInfinity;
            foreach (var filter in current.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || filter.GetComponentInParent<CoralGrowth>(true) != coral) continue;
                var toStage = current.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                if (CoralBitePoints.TryGet(filter.sharedMesh, out var surface))
                    foreach (var p in surface.points) Consider(toStage.MultiplyPoint3x4(p));
                else Consider(toStage.MultiplyPoint3x4(filter.sharedMesh.bounds.center + Vector3.up * filter.sharedMesh.bounds.extents.y));
            }
            void Consider(Vector3 p)
            {
                float height = current.TransformPoint(p).y;
                if (height <= best) return;
                best = height; top = p;
            }
        }

        void Update()
        {
            if (!nurture) nurture = GetComponent<CoralNurture>();
            if (Ball || !Mature || Time.time < nextAt) return;
            Ball = MucusBall.Grow(this, Kind, growSeconds);
        }

        internal void Picked(MucusBall ball)
        {
            if (ball != Ball) return;
            Ball = null;
            pickedAt = Time.time;
            nextAt = Time.time + restSeconds;
        }

        /// <summary>True while a ball hangs on this coral, or was just taken: a press means the ball, not the whole coral.</summary>
        public static bool BlocksHarvest(CoralNurture coral) =>
            coral && coral.TryGetComponent<MucusProducer>(out var p) && (p.Ball || Time.time - p.pickedAt < HarvestGuardSeconds);

        void OnDisable() { if (Ball && Ball.Attached) Ball.Vanish(); }
    }
}
