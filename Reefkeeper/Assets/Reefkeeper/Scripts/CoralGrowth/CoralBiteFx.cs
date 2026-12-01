using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// What a coral bite looks and sounds like (see <see cref="CoralGrowth.Bite"/>): a small puff of
    /// coral chips in the coral's own colour and pale skeleton bits that drift slowly apart and sink,
    /// a few soft motes, and a short crunch. One shared instance serves every coral; the systems
    /// simulate in world space so overlapping bites don't cut each other off.
    /// Built by SeaTurtleBuilder into Resources/CoralBite/CoralBiteFx.prefab.
    /// </summary>
    public sealed class CoralBiteFx : MonoBehaviour
    {
        public const string ResourcePath = "CoralBite/CoralBiteFx";

        [Tooltip("Mesh chips (Coral Debris shader).")] public ParticleSystem chips;
        [Tooltip("Soft motes (UnderWater Particle shader).")] public ParticleSystem motes;
        public AudioSource source;
        public AudioClip crunch;
        [Range(0, 1)] public float volume = 0.8f;
        [Tooltip("Chips per bite.")] public int chipCount = 22;
        [Tooltip("Motes per bite.")] public int moteCount = 10;
        [Tooltip("Pale skeleton colour mixed into the chips.")] public Color skeleton = new Color(0.96f, 0.92f, 0.82f);

        static CoralBiteFx shared;
        static bool loaded;

        /// <summary>The scene's bite effect, spawned from Resources the first time it is needed.</summary>
        public static CoralBiteFx Shared
        {
            get
            {
                if (shared) return shared;
                shared = FindAnyObjectByType<CoralBiteFx>();
                if (shared || loaded) return shared;
                loaded = true;
                var prefab = Resources.Load<CoralBiteFx>(ResourcePath);
                if (prefab) { shared = Instantiate(prefab); shared.name = "Coral bite FX (shared)"; }
                return shared;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shared = null; loaded = false; }

        /// <summary>Puff + crunch at point; outward is roughly away from the coral, tint its colour (gamma).</summary>
        public void Play(Vector3 point, Vector3 outward, Color tint)
        {
            transform.position = point;
            var away = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
            if (chips)
            {
                var p = new ParticleSystem.EmitParams();
                for (int i = 0; i < chipCount; i++)
                {
                    var dir = (away * 0.8f + Random.insideUnitSphere + Vector3.up * 0.3f).normalized;
                    p.position = point + Random.insideUnitSphere * 0.02f;
                    p.velocity = dir * Random.Range(0.05f, 0.2f);
                    p.startSize3D = Vector3.one * Random.Range(0.01f, 0.02f) + Random.insideUnitSphere * 0.003f;
                    p.rotation3D = Random.insideUnitSphere * 180f;
                    p.startLifetime = Random.Range(2.2f, 3.6f);
                    var c = Color.Lerp(tint, skeleton, Random.value < 0.4f ? Random.Range(0.6f, 1f) : Random.Range(0f, 0.25f));
                    c.a = 1f;
                    p.startColor = c;
                    chips.Emit(p, 1);
                }
            }
            if (motes)
            {
                var p = new ParticleSystem.EmitParams();
                for (int i = 0; i < moteCount; i++)
                {
                    p.position = point + Random.insideUnitSphere * 0.04f;
                    p.velocity = (away * 0.5f + Random.insideUnitSphere).normalized * Random.Range(0.02f, 0.08f);
                    p.startSize = Random.Range(0.012f, 0.03f);
                    p.startLifetime = Random.Range(1.6f, 2.8f);
                    p.startColor = Color.Lerp(skeleton, tint, 0.3f);
                    motes.Emit(p, 1);
                }
            }
            if (source && crunch)
            {
                source.transform.position = point;
                source.pitch = Random.Range(0.92f, 1.08f);
                source.PlayOneShot(crunch, volume);
            }
        }
    }
}
