using UnityEngine;

namespace Reefkeeper
{
    /// <summary>One bounded, world-space emitter shared by the cleaning tools' accepted contact strokes:
    /// pale-gold chips for filed fire coral, soft sage flecks for brushed algae.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ParticleSystem))]
    public sealed class ReefScrapeDebris : MonoBehaviour
    {
        [Min(0)] public float particlesPerMetre = 110;
        [Min(0)] public float algaeParticlesPerMetre = 70;
        public ParticleSystem Particles { get; private set; }
        public int EmittedCount { get; private set; } // fire coral chips only
        public int AlgaeEmittedCount { get; private set; }
        public int AliveCount => Particles ? Particles.particleCount : 0;
        float remainder;
        float lastStroke = float.NegativeInfinity;
        RackDirtPatch lastPatch;

        void Awake() { Particles = GetComponent<ParticleSystem>(); Particles.Play(); }

        public void EmitScrape(RackDirtPatch patch, Vector3 contact, Vector3 stroke, float removedTravel)
        {
            if (!isActiveAndEnabled || !Particles || !patch
                || removedTravel <= 0 || float.IsNaN(removedTravel) || float.IsInfinity(removedTravel)) return;
            Vector3 normal = patch.transform.up;
            Vector3 direction = Vector3.ProjectOnPlane(stroke, normal).normalized;
            if (direction.sqrMagnitude < 0.01f) return;
            if (lastPatch != patch || Time.time - lastStroke > 0.15f) remainder = 0;
            lastPatch = patch; lastStroke = Time.time;
            bool algae = patch.surfaceKind == ReefSurfaceKind.Algae;
            remainder += removedTravel * (algae ? algaeParticlesPerMetre : particlesPerMetre);
            int count = Mathf.Min(Mathf.FloorToInt(remainder), algae ? 5 : 8);
            remainder = Mathf.Repeat(remainder, 1);
            Vector3 sideways = Vector3.Cross(normal, direction);
            for (int i = 0; i < count; i++)
            {
                if (algae) { EmitAlgaeFleck(contact, normal, direction, sideways); continue; }
                float size = Random.Range(0.008f, 0.017f);
                var particle = new ParticleSystem.EmitParams
                {
                    position = contact + normal * 0.004f + sideways * Random.Range(-0.009f, 0.009f)
                        + direction * Random.Range(-0.007f, 0.007f),
                    velocity = normal * Random.Range(0.09f, 0.17f) + direction * Random.Range(0.13f, 0.29f)
                        + sideways * Random.Range(-0.09f, 0.09f) + Vector3.up * 0.025f,
                    startSize3D = new Vector3(size, size * Random.Range(0.45f, 0.8f), size * Random.Range(0.8f, 1.5f)),
                    rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f)),
                    startLifetime = Random.Range(0.65f, 1.05f),
                    startColor = Color.Lerp(new Color(1, 0.73f, 0.34f), new Color(1, 0.95f, 0.76f), Random.value)
                };
                Particles.Emit(particle, 1);
                EmittedCount++;
            }
        }

        // Brushed algae lifts off as small, slow, flat flecks that drift up and fade in the water.
        void EmitAlgaeFleck(Vector3 contact, Vector3 normal, Vector3 direction, Vector3 sideways)
        {
            float size = Random.Range(0.006f, 0.013f);
            var particle = new ParticleSystem.EmitParams
            {
                position = contact + normal * 0.006f + sideways * Random.Range(-0.014f, 0.014f)
                    + direction * Random.Range(-0.01f, 0.01f),
                velocity = normal * Random.Range(0.035f, 0.08f) + direction * Random.Range(0.04f, 0.1f)
                    + sideways * Random.Range(-0.05f, 0.05f) + Vector3.up * 0.04f,
                startSize3D = new Vector3(size, size * Random.Range(0.18f, 0.32f), size * Random.Range(0.9f, 1.6f)),
                rotation3D = new Vector3(Random.Range(0, 360f), Random.Range(0, 360f), Random.Range(0, 360f)),
                startLifetime = Random.Range(1.1f, 1.7f),
                startColor = Color.Lerp(new Color(0.42f, 0.6f, 0.38f), new Color(0.66f, 0.76f, 0.5f), Random.value)
            };
            Particles.Emit(particle, 1);
            AlgaeEmittedCount++;
        }

        public void Clear()
        {
            remainder = 0; lastPatch = null; lastStroke = float.NegativeInfinity;
            if (Particles) Particles.Clear(true);
        }
        void OnDisable() => Clear();
    }
}
