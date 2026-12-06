using System;
using System.Collections;
using UnityEngine;

namespace Reefkeeper
{
    // Each display owns its retrieval target, including displays restored from old saves.
    public sealed class HabitatSpot : MonoBehaviour
    {
        [NonSerialized] public ShipwreckHabitat.DeckPlant plant;

        public IEnumerator Bloom()
        {
            var size = transform.localScale;
            float elapsed = 0;
            while (elapsed < .36f)
            {
                float t = Mathf.InverseLerp(.08f, .36f, elapsed);
                transform.localScale = size * Mathf.Lerp(.02f, 1, Mathf.SmoothStep(0, 1, t));
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            transform.localScale = size;
        }
    }
}
