using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Something that lights its surroundings at night (glowing corals, glow kelp seeds).
    /// <see cref="CoralGlowRenderer"/> gives the few nearest to the eye a light; the underwater shaders
    /// read them as globals, plain URP materials get small point lights. Strength follows the time of day.
    /// </summary>
    public abstract class GlowLightSource : MonoBehaviour
    {
        internal static readonly List<GlowLightSource> Active = new List<GlowLightSource>();

        /// <summary>Where the light is now, how far it reaches (m) and its linear colour x strength.
        /// False when it has nothing to light with right now.</summary>
        internal abstract bool TryGetLight(float time, out Vector3 position, out float reach, out Color color);

        protected virtual void OnEnable()
        {
            if (!Application.isPlaying) return;
            Active.Add(this);
            CoralGlowRenderer.Ensure();
        }

        protected virtual void OnDisable() => Active.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();
    }
}
