using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    /// <summary>A place to hang the dive torch: its home beside the worktable, or the scooter's front mount.
    /// The hook's forward axis is where the beam points while the torch hangs here.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class ReefFlashlightHook : MonoBehaviour
    {
        [Min(.02f)] public float snapRadius = .16f;
        [Tooltip("Keep the torch lit while it hangs here (the scooter mount). The worktable home switches it off.")]
        public bool lightWhileHung = true;
        public ReefFlashlight Occupant { get; internal set; }

        static readonly List<ReefFlashlightHook> hooks = new List<ReefFlashlightHook>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => hooks.Clear();
        void OnEnable() { if (!hooks.Contains(this)) hooks.Add(this); }
        void OnDisable() { if (Occupant) Occupant.Unhook(); hooks.Remove(this); }

        public static ReefFlashlightHook FindNear(Vector3 point)
        {
            ReefFlashlightHook nearest = null;
            float best = float.PositiveInfinity;
            foreach (var hook in hooks)
            {
                if (!hook || !hook.isActiveAndEnabled || hook.Occupant) continue;
                float d = (hook.transform.position - point).sqrMagnitude;
                if (d <= hook.snapRadius * hook.snapRadius && d < best) { best = d; nearest = hook; }
            }
            return nearest;
        }

        /// <summary>A gray pad with two safety-yellow clips, matching the scooter's tool docks.</summary>
        public static ReefFlashlightHook Create(Transform parent, string name, Vector3 localPosition, Quaternion localRotation, bool lit)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            var hook = go.AddComponent<ReefFlashlightHook>();
            hook.lightWhileHung = lit;
            // The visual keeps world size even under a scaled parent.
            var visual = new GameObject("Clip").transform;
            visual.SetParent(go.transform, false);
            var s = parent.lossyScale;
            visual.localScale = new Vector3(1 / Mathf.Max(1e-3f, s.x), 1 / Mathf.Max(1e-3f, s.y), 1 / Mathf.Max(1e-3f, s.z));
            Cube(visual, "Gray pad", new Vector3(0, -.034f, -.03f), new Vector3(.05f, .01f, .06f), ReefFlashlight.Paint(new Color(.42f, .45f, .47f), false));
            var yellow = ReefFlashlight.Paint(new Color(1f, .78f, .18f), false);
            Cube(visual, "Yellow clip left", new Vector3(-.03f, -.012f, -.03f), new Vector3(.01f, .04f, .04f), yellow);
            Cube(visual, "Yellow clip right", new Vector3(.03f, -.012f, -.03f), new Vector3(.01f, .04f, .04f), yellow);
            return hook;
        }

        static void Cube(Transform parent, string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1, .8f, .15f, .8f);
            Gizmos.DrawWireSphere(transform.position, snapRadius);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * .3f);
        }
#endif
    }
}
