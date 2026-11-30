using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// One coral with a few growth stages (child objects, one shown at a time).
    /// Stage changes and pokes are animated with a springy squash and stretch on the
    /// stage transform; an idle sway keeps it alive.
    /// <see cref="Bite"/> (a sea turtle grazing) leaves a notch with pale skeleton in the "Lit Coral"
    /// shader, which grows back over <see cref="biteRegrowSeconds"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoralGrowth : MonoBehaviour
    {
        [Tooltip("Stage objects, youngest first. Only the current one is active.")]
        public Transform[] stages = new Transform[0];

        [Min(0)] public int stage;

        [Header("Spring 弹性")]
        [Tooltip("Higher = snappier.")] public float stiffness = 170f;
        [Tooltip("Lower = more wobble.")] public float damping = 9f;
        [Tooltip("Squash a new stage starts from (x/z widen, y shortens).")]
        public Vector3 popFrom = new Vector3(1.18f, 0.55f, 1.18f);
        [Tooltip("How hard a poke squashes the coral.")] public float pokeStrength = 0.22f;

        [Header("Idle sway 摇摆")]
        public float swayDegrees = 1.6f;
        public float swaySpeed = 0.7f;

        [Header("Bite 被啃")]
        [Tooltip("Seconds for a bite notch to grow back completely.")]
        [Min(0.1f)] public float biteRegrowSeconds = 60f;
        [Tooltip("Debris puff + crunch played at a bite. Empty = the shared Resources/CoralBite/CoralBiteFx.")]
        public CoralBiteFx biteFx;

        /// <summary>Most bites shown at once (matches the shader's arrays); a new one replaces the oldest.</summary>
        public const int MaxBites = 4;

        /// <summary>Raised after any coral is bitten: (coral, world point).
        /// For later systems (visitor AI, director, photo behaviour tags).</summary>
        public static event System.Action<CoralGrowth, Vector3> AnyBitten;

        // Per renderer, in its own object space: a part that moves by itself keeps its notch.
        struct BiteMark { public Vector4[] sphere, inward; public float age; }
        readonly BiteMark[] bites = new BiteMark[MaxBites];
        int biteCount;
        Transform bitStage;            // the stage the bites were made on
        Renderer[] bitRenderers;
        // Being tugged: the held point per renderer (object space) and a springy world-space pull.
        Vector3[] tugPoints;
        Transform tugStage;
        Vector3 tug, tugVelocity, tugHeld;
        bool tugging, held;
        static readonly int TugPointId = Shader.PropertyToID("_CoralTugPoint");
        static readonly int TugOffsetId = Shader.PropertyToID("_CoralTugOffset");
        Transform pointStage;
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        MaterialPropertyBlock biteBlock;
        readonly Vector4[] biteData = new Vector4[MaxBites], biteDirData = new Vector4[MaxBites];
        static readonly HashSet<CoralGrowth> bitten = new HashSet<CoralGrowth>();
        static readonly int BiteId = Shader.PropertyToID("_CoralBite");
        static readonly int BiteDirId = Shader.PropertyToID("_CoralBiteDir");
        static readonly int ColonyBaseId = Shader.PropertyToID("_ColonyBase");

        Vector3 scale = Vector3.one, velocity;
        float phase;

        public int StageCount => stages.Length;
        public Transform Current => stage >= 0 && stage < stages.Length ? stages[stage] : null;
        /// <summary>How far along the coral is, 0 (first stage) to 1 (last stage).</summary>
        public float Maturity => stages.Length > 1 ? (float)stage / (stages.Length - 1) : 1f;
        /// <summary>Bite notches currently showing (still growing back).</summary>
        public int BiteCount => biteCount;

        /// <summary>Every enabled coral, so neighbours can find each other (see <see cref="CoralColony"/>).</summary>
        public static readonly System.Collections.Generic.List<CoralGrowth> Active = new System.Collections.Generic.List<CoralGrowth>();
        /// <summary>Raised when any coral is enabled, disabled or changes stage.</summary>
        public static event System.Action<CoralGrowth> AnyChanged;

        void OnEnable() { Active.Add(this); AnyChanged?.Invoke(this); }
        void OnDisable() { Active.Remove(this); AnyChanged?.Invoke(this); ClearBites(); }

        void Awake()
        {
            // Stable per-instance phase so neighbours don't sway in lockstep.
            phase = Mathf.Repeat(transform.position.x * 1.7f + transform.position.z * 2.3f, Mathf.PI * 2f);
            ShowOnly(Mathf.Clamp(stage, 0, Mathf.Max(0, stages.Length - 1)));
        }

        /// <summary>Show a stage. With animate, the new stage pops in with a springy squash.</summary>
        public void SetStage(int index, bool animate = true)
        {
            if (stages.Length == 0) return;
            index = Mathf.Clamp(index, 0, stages.Length - 1);
            bool changed = index != stage;
            if (changed) ClearBites();   // a new stage starts whole
            ShowOnly(index);
            if (changed) AnyChanged?.Invoke(this);
            if (!animate) { scale = Vector3.one; velocity = Vector3.zero; Apply(0f); return; }
            if (changed) { scale = popFrom; velocity = new Vector3(-0.6f, 2.5f, -0.6f); }
            else Poke();
        }

        /// <summary>Advance one stage (wraps to the first when loop is true). Returns false at the last stage.</summary>
        public bool Grow(bool loop = false)
        {
            if (stage < stages.Length - 1) { SetStage(stage + 1); return true; }
            if (loop) SetStage(0);
            return false;
        }

        /// <summary>A touch: squash down and jiggle back.</summary>
        public void Poke(float strength = 1f)
        {
            float s = pokeStrength * strength;
            velocity += new Vector3(s * 6f, -s * 12f, s * 6f);
        }

        /// <summary>
        /// Something (a sea turtle) bites the coral at worldPoint. The surface within radius (m) sinks
        /// into a notch showing pale skeleton that grows back over <see cref="biteRegrowSeconds"/>;
        /// the coral jiggles and a puff of debris drifts off with a crunch.
        /// At most <see cref="MaxBites"/> notches show; a new one replaces the oldest.
        /// </summary>
        public void Bite(Vector3 worldPoint, float radius)
        {
            var current = Current;
            if (!current || radius <= 0f) return;
            if (bitStage != current) BindRenderers(current);

            // Stage space, so the notch rides along with the squash and sway; snapped onto the surface,
            // since a mouth between two branches would otherwise bite empty water.
            if (NearestSurface(worldPoint, out var hit)) worldPoint = hit;
            var centre = current.InverseTransformPoint(worldPoint);
            float r = radius / Mathf.Max(1e-4f, transform.lossyScale.x);
            var inward = Inward(centre, r);

            int slot = biteCount < MaxBites ? biteCount++ : Oldest();
            var mark = new BiteMark { sphere = new Vector4[bitRenderers.Length], inward = new Vector4[bitRenderers.Length] };
            for (int i = 0; i < bitRenderers.Length; i++)
            {
                var toObject = bitRenderers[i].transform.worldToLocalMatrix * current.localToWorldMatrix;
                var c = toObject.MultiplyPoint3x4(centre);
                mark.sphere[i] = new Vector4(c.x, c.y, c.z, toObject.MultiplyVector(Vector3.right * r).magnitude);
                mark.inward[i] = toObject.MultiplyVector(inward).normalized;
            }
            bites[slot] = mark;
            Register();

            if (!tugging) Poke(1.3f);   // a tugged coral springs back by itself
            var outward = -current.TransformDirection(inward);
            var fx = biteFx ? biteFx : CoralBiteFx.Shared;
            if (fx) fx.Play(worldPoint, outward, CoralTint.Of(this));
            AnyBitten?.Invoke(this, worldPoint);
        }

        // Only this coral's own renderers: a grown mushroom coral also carries other planted corals.
        void BindRenderers(Transform current)
        {
            ClearBites();
            bitStage = current;
            bitRenderers = System.Array.FindAll(current.GetComponentsInChildren<Renderer>(true), r => r.GetComponentInParent<CoralGrowth>(true) == this);
        }

        void Register()
        {
            if (bitten.Add(this) && bitten.Count == 1) RenderPipelineManager.beginContextRendering += WriteAllBites;
        }

        /// <summary>
        /// A beak holds the coral at a point (world) and has pulled it by an offset (m): the coral bends
        /// with it until <see cref="ReleaseTug"/>. Call every frame while it holds.
        /// </summary>
        public void Tug(Vector3 point, Vector3 offset)
        {
            StartTug(point);
            held = true;
            tugHeld = Vector3.ClampMagnitude(offset, 0.12f);
        }

        /// <summary>A short pull that springs back (a nibble).</summary>
        public void TugKick(Vector3 point, Vector3 impulse)
        {
            StartTug(point);
            tugVelocity += impulse;
        }

        /// <summary>Let go (or tear off): the coral whips back with this velocity (m/s) and settles.</summary>
        public void ReleaseTug(Vector3 recoil)
        {
            held = false;
            tugVelocity = recoil;
        }

        void StartTug(Vector3 point)
        {
            var current = Current;
            if (!current || tugging && tugStage == current) return;
            if (bitStage != current) BindRenderers(current);
            tugging = true;
            tugStage = current;
            tug = tugVelocity = Vector3.zero;
            if (NearestSurface(point, out var hit)) point = hit;
            tugPoints = System.Array.ConvertAll(bitRenderers, r => r.transform.InverseTransformPoint(point));
            Register();
        }

        void UpdateTug(float dt)
        {
            if (!tugging) return;
            if (held) { tug = Vector3.Lerp(tug, tugHeld, 1f - Mathf.Exp(-25f * dt)); tugVelocity = Vector3.zero; return; }
            tugVelocity += (-260f * tug - 7f * tugVelocity) * dt;
            tug += tugVelocity * dt;
            if (tug.sqrMagnitude > 1e-7f || tugVelocity.sqrMagnitude > 1e-5f) return;
            tugging = false;
            if (biteCount == 0) ClearBites();
        }

        int Oldest()
        {
            int best = 0;
            for (int i = 1; i < biteCount; i++) if (bites[i].age > bites[best].age) best = i;
            return best;
        }

        // The surface points of the current stage, in stage space (see CoralBitePoints).
        List<Vector3> SurfacePoints()
        {
            var current = Current;
            if (pointStage == current) return points;
            pointStage = current;
            points.Clear();
            normals.Clear();
            if (!current) return points;
            foreach (var mf in current.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.GetComponentInParent<CoralGrowth>(true) != this) continue;
                if (!CoralBitePoints.TryGet(mf.sharedMesh, out var local)) continue;
                var toStage = current.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                foreach (var p in local.points) points.Add(toStage.MultiplyPoint3x4(p));
                foreach (var n in local.normals) normals.Add(toStage.MultiplyVector(n).normalized);
            }
            return points;
        }

        /// <summary>The point of the coral's surface nearest to a world point. False if unknown.</summary>
        public bool NearestSurface(Vector3 world, out Vector3 point)
        {
            var list = SurfacePoints();
            point = world;
            if (list.Count == 0) return false;
            var at = Current.InverseTransformPoint(world);
            float best = float.MaxValue;
            foreach (var p in list)
            {
                float d = (p - at).sqrMagnitude;
                if (d < best) { best = d; point = p; }
            }
            point = Current.TransformPoint(point);
            return true;
        }

        /// <summary>A good place to bite for something coming from a world position: a high tip on its side.</summary>
        public Vector3 BitePoint(Vector3 from)
        {
            var list = SurfacePoints();
            var toward = Vector3.ProjectOnPlane(from - transform.position, Vector3.up).normalized;
            var result = transform.position;
            float best = float.MinValue;
            foreach (var p in list)
            {
                var w = Current.TransformPoint(p);
                float score = w.y - transform.position.y + 0.6f * Vector3.Dot(w - transform.position, toward);
                if (score > best) { best = score; result = w; }
            }
            return result;
        }

        // Into the coral at a bite: against the surface around it. At a branch tip the sides cancel out,
        // leaving the direction down the branch.
        Vector3 Inward(Vector3 centre, float r)
        {
            var list = SurfacePoints();
            var d = Vector3.zero;
            for (int i = 0; i < list.Count; i++)
                d -= normals[i] * Mathf.Clamp01(1f - (list[i] - centre).magnitude / r);
            if (d.sqrMagnitude < 1e-6f) d = new Vector3(0f, centre.y * 0.55f, 0f) - centre;
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down;
        }

        /// <summary>Remove every notch at once (a stage change does this too).</summary>
        public void ClearBites()
        {
            if (bitRenderers != null)
            {
                biteBlock ??= new MaterialPropertyBlock();
                for (int i = 0; i < MaxBites; i++) { biteData[i] = Vector4.zero; biteDirData[i] = Vector4.zero; }
                foreach (var r in bitRenderers)
                {
                    if (!r) continue;
                    r.GetPropertyBlock(biteBlock);
                    if (biteBlock.isEmpty) continue;
                    // Keep the colony's values; drop the block entirely if only bites were in it.
                    if (biteBlock.HasVector(ColonyBaseId))
                    {
                        biteBlock.SetVectorArray(BiteId, biteData);
                        biteBlock.SetVectorArray(BiteDirId, biteDirData);
                        biteBlock.SetVector(TugPointId, Vector4.zero);
                        r.SetPropertyBlock(biteBlock);
                    }
                    else r.SetPropertyBlock(null);
                }
            }
            biteCount = 0;
            tugging = held = false;
            bitStage = null;
            bitRenderers = null;
            if (bitten.Remove(this) && bitten.Count == 0) RenderPipelineManager.beginContextRendering -= WriteAllBites;
        }

        void AgeBites(float dt)
        {
            if (biteCount == 0) return;
            for (int i = biteCount - 1; i >= 0; i--)
            {
                bites[i].age += dt;
                if (bites[i].age < biteRegrowSeconds) continue;
                bites[i] = bites[--biteCount];   // fully grown back
            }
            if (biteCount == 0 && !tugging) ClearBites();
        }

        // Runs just before rendering, after CoralColony has (re)written its own values into the same
        // per-renderer block in LateUpdate: read the block back and add the bites, so neither erases the other.
        static void WriteAllBites(ScriptableRenderContext _, List<Camera> cameras)
        {
            foreach (var c in bitten) if (c) c.WriteBites();
        }

        void WriteBites()
        {
            if (biteCount == 0 && !tugging || !bitStage || bitRenderers == null) return;
            biteBlock ??= new MaterialPropertyBlock();
            for (int k = 0; k < bitRenderers.Length; k++)
            {
                var r = bitRenderers[k];
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                for (int i = 0; i < MaxBites; i++)
                {
                    biteData[i] = biteDirData[i] = Vector4.zero;
                    if (i >= biteCount) continue;
                    biteData[i] = bites[i].sphere[k];
                    biteData[i].w *= 1f - Mathf.SmoothStep(0f, 1f, bites[i].age / biteRegrowSeconds);
                    biteDirData[i] = bites[i].inward[k];
                }
                r.GetPropertyBlock(biteBlock);
                biteBlock.SetVectorArray(BiteId, biteData);
                biteBlock.SetVectorArray(BiteDirId, biteDirData);
                biteBlock.SetVector(TugPointId, tugging ? (Vector4)tugPoints[k] + new Vector4(0f, 0f, 0f, 1f) : Vector4.zero);
                biteBlock.SetVector(TugOffsetId, tugging ? r.transform.InverseTransformVector(tug) : Vector3.zero);
                r.SetPropertyBlock(biteBlock);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBiteStatics()
        {
            bitten.Clear();
            RenderPipelineManager.beginContextRendering -= WriteAllBites;
            AnyBitten = null;
        }

        void ShowOnly(int index)
        {
            stage = index;
            for (int i = 0; i < stages.Length; i++)
                if (stages[i]) stages[i].gameObject.SetActive(i == index);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            // Damped spring toward rest scale; slightly under-damped so it overshoots once or twice.
            Vector3 accel = stiffness * (Vector3.one - scale) - damping * velocity;
            velocity += accel * dt;
            scale += velocity * dt;
            Apply(Time.time);
            UpdateTug(dt);
            AgeBites(Time.deltaTime);
        }

        void Apply(float t)
        {
            var current = Current;
            if (!current) return;
            current.localScale = scale;
            float sx = Mathf.Sin(t * swaySpeed * 2.1f + phase) * swayDegrees;
            float sz = Mathf.Sin(t * swaySpeed * 1.6f + phase * 1.3f) * swayDegrees;
            current.localRotation = Quaternion.Euler(sx, 0f, sz);
        }

#if UNITY_EDITOR
        // Preview the chosen stage in edit mode (deferred: SetActive is not allowed inside OnValidate).
        void OnValidate()
        {
            if (Application.isPlaying || stages.Length == 0) return;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this && !UnityEditor.EditorUtility.IsPersistent(this)) ShowOnly(Mathf.Clamp(stage, 0, stages.Length - 1));
            };
        }

        [ContextMenu("Grow 生长一级")] void GrowMenu() => Grow(true);
        [ContextMenu("Poke 戳一下")] void PokeMenu() => Poke();
        [ContextMenu("Bite top 咬顶部 (play mode)")]
        void BiteMenu()
        {
            if (!Application.isPlaying || !Current) return;
            var b = new Bounds(Current.position, Vector3.zero);
            foreach (var r in Current.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Bite(new Vector3(b.center.x, b.max.y, b.center.z), 0.06f);
        }
#endif
    }
}
