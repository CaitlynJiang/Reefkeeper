using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Where the Reef Rush flyer is pinned: this object is the pin at its top edge; the flyer hangs down
    /// (-Y) with its printed side facing -Z, toward the player. Add it with Reefkeeper > Reef Rush > Add
    /// editable flyer pin, move it in the scene and save. Without one, the flyer goes under the turntable.
    /// 传单图钉位置：传单从这里往下挂（-Y），印刷面朝 -Z（朝玩家）。
    /// </summary>
    public sealed class ReefRushFlyerPin : MonoBehaviour
    {
        [Tooltip("Flyer width and height (m).\n传单宽高（米）")] public Vector2 size = new Vector2(.21f, .29f);
        [Range(0f, 20f), Tooltip("How far the bottom edge drifts out (degrees).\n下端摆动角度")] public float swayDegrees = 6f;
        [Min(0f), Tooltip("Sway speed.\n摆动速度")] public float swaySpeed = .8f;

        /// <summary>A pin still on the first default size (16 x 22 cm) gets the 30 % larger one.</summary>
        public static Vector2 Upgrade(Vector2 s) => Vector2.Distance(s, new Vector2(.16f, .22f)) < .001f ? new Vector2(.21f, .29f) : s;

#if UNITY_EDITOR
        void OnValidate()
        {
            var upgraded = Upgrade(size);
            if (upgraded != size) { size = upgraded; UnityEditor.EditorUtility.SetDirty(this); }
        }
#endif

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(.95f, .45f, .40f, .9f);
            Gizmos.DrawWireCube(new Vector3(0, -size.y * .5f, 0), new Vector3(size.x, size.y, .004f));
            Gizmos.DrawSphere(Vector3.zero, .008f);
            Gizmos.color = new Color(1f, 1f, 1f, .6f);
            Gizmos.DrawLine(new Vector3(0, -size.y * .5f, 0), new Vector3(0, -size.y * .5f, -.08f));   // printed side
        }
    }
}
