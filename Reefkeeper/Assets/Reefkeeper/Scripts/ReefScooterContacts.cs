using UnityEngine;

namespace Reefkeeper
{
    /// <summary>Temporarily disables physical contacts, preserving colliders for XRI queries.
    /// Unlike pairwise IgnoreCollision, overrides also cover players enabled after the scooter.
    /// Stored props recover their authored contact settings when removed.</summary>
    public sealed class ReefScooterContacts
    {
        struct Saved
        {
            public Collider collider;
            public LayerMask include, exclude;
            public int priority;
        }
        Saved[] saved;

        public void Capture(Transform root)
        {
            Restore();
            var colliders = root.GetComponentsInChildren<Collider>(true);
            saved = new Saved[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
            {
                var c = colliders[i];
                saved[i] = new Saved { collider = c, include = c.includeLayers, exclude = c.excludeLayers, priority = c.layerOverridePriority };
                c.includeLayers = 0;
                c.excludeLayers = ~0;
                c.layerOverridePriority = 64; // Unity's maximum contact override priority.
            }
        }

        public void Restore()
        {
            if (saved == null) return;
            foreach (var s in saved)
            {
                if (!s.collider) continue;
                s.collider.includeLayers = s.include;
                s.collider.excludeLayers = s.exclude;
                s.collider.layerOverridePriority = s.priority;
            }
            saved = null;
        }
    }
}
