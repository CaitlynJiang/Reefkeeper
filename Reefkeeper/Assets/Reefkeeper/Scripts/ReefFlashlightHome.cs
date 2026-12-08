using UnityEngine;

namespace Reefkeeper
{
    /// <summary>
    /// Where the dive torch lies at the start, and where the tool recall button sends it: this object's pose,
    /// with +Z pointing the way the beam shines. Add it with Reefkeeper > Dive torch > Add editable torch home,
    /// move it in the scene and save. Without one, the torch uses <see cref="ReefFlashlight.TablePosition"/>.
    /// 手电筒的初始摆放位置（+Z 为光照方向），可在场景里拖动调整。
    /// </summary>
    public sealed class ReefFlashlightHome : MonoBehaviour
    {
        [Tooltip("Turn the model end for end, for when the light comes out of the tail.\n光从尾巴出来就勾上（翻转模型前后）")]
        public bool flipModel = true;
        [Tooltip("Start switched on.\n开局就亮")]
        public bool startOn;

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(.6f, .65f, .7f, .8f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(.06f, .06f, ReefFlashlight.Length));
            Gizmos.color = new Color(1f, .9f, .3f, .9f);
            Gizmos.DrawLine(new Vector3(0, 0, ReefFlashlight.Length * .5f), new Vector3(0, 0, ReefFlashlight.Length * .5f + .25f));
            Gizmos.DrawWireSphere(new Vector3(0, 0, ReefFlashlight.Length * .5f + .25f), .015f);
        }
    }
}
