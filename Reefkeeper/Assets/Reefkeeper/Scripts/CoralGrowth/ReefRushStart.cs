using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Where Lucky's Reef Rush puts the player after the fade: this object's position is the eyes, its forward
    /// is the way they face (on a headset only the turn is used; the player's own head sets the pitch).
    /// Add it with Reefkeeper > Reef Rush > Add editable start point, move it and save the scene.
    /// Without one, the start is above and behind the first scallop.
    /// Reef Rush 黑屏后的出生点：位置 = 眼睛，朝向 = 面对方向。
    /// </summary>
    public sealed class ReefRushStart : MonoBehaviour
    {
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, .45f, .72f, .9f);
            Gizmos.DrawWireSphere(transform.position, .15f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * .8f);
            var tour = FindFirstObjectByType<SwimTour>(FindObjectsInactive.Include);
            var first = tour ? tour.GetComponentInChildren<SwimTourPoint>(true) : null;
            if (!first) return;
            Gizmos.color = new Color(1f, .45f, .72f, .35f);
            Gizmos.DrawLine(transform.position, first.Centre);
        }
    }
}
