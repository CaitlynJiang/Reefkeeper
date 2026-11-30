using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Sits next to the turtle's Animator (Animation Events only reach components on that object) and
    /// forwards them to <see cref="SeaTurtle"/>.
    /// </summary>
    public sealed class SeaTurtleAnimEvents : MonoBehaviour
    {
        public SeaTurtle turtle;

        void Awake() { if (!turtle) turtle = GetComponentInParent<SeaTurtle>(); }

        /// <summary>Bite clip: a small bite that doesn't break anything off yet.</summary>
        public void OnNibble() { if (turtle) turtle.OnNibble(); }

        /// <summary>Bite clip: the big bite takes hold.</summary>
        public void OnGrip() { if (turtle) turtle.OnGrip(); }

        /// <summary>Bite clip: the piece tears off (it appears in the beak on this frame).</summary>
        public void OnBiteContact() { if (turtle) turtle.OnBiteContact(); }
    }
}
