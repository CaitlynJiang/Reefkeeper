using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper
{
    /// <summary>Release-only storage for cleaning tools. A dock never selects or activates a tool.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class ReefToolDock : MonoBehaviour
    {
        [Min(.02f)] public float snapRadius = .14f;
        public ReefBrushInteractable Occupant { get; private set; }
        static readonly List<ReefToolDock> docks = new List<ReefToolDock>();
        Rigidbody body;
        Vector3 attachOffset;
        Quaternion attachRotation;
        readonly ReefScooterContacts contacts = new ReefScooterContacts();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => docks.Clear();
        void OnEnable() { if (!docks.Contains(this)) docks.Add(this); }
        void OnDisable() { Release(); docks.Remove(this); }

        public static ReefToolDock FindAvailable(ReefBrushInteractable tool)
        {
            if (!tool || !tool.isActiveAndEnabled || ReefToolMenu.BlocksWorldInput) return null;
            var point = tool.attachTransform ? tool.attachTransform.position : tool.transform.position;
            ReefToolDock nearest = null;
            float best = float.PositiveInfinity;
            foreach (var dock in docks)
            {
                if (!dock || !dock.isActiveAndEnabled || dock.Occupant) continue;
                float distance = (dock.transform.position - point).sqrMagnitude;
                if (distance <= dock.snapRadius * dock.snapRadius && distance < best)
                { best = distance; nearest = dock; }
            }
            return nearest;
        }

        public static bool TryStoreReleased(ReefBrushInteractable tool)
        {
            if (!tool || tool.isSelected || tool.Dock) return false;
            var dock = FindAvailable(tool);
            if (!dock) return false;
            dock.Store(tool);
            return true;
        }

        void Store(ReefBrushInteractable tool)
        {
            tool.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            body = tool.GetComponent<Rigidbody>();
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = true;
            contacts.Capture(tool.transform);
            var attach = tool.attachTransform ? tool.attachTransform : tool.transform;
            attachOffset = tool.transform.InverseTransformPoint(attach.position);
            attachRotation = Quaternion.Inverse(tool.transform.rotation) * attach.rotation;
            Occupant = tool;
            tool.Dock = this;
            Follow();
        }

        public void Release()
        {
            contacts.Restore();
            if (Occupant) Occupant.Dock = null;
            Occupant = null;
            body = null;
        }

        void LateUpdate()
        {
            if (!Occupant) return;
            if (!Occupant.isActiveAndEnabled || Occupant.isSelected) { Release(); return; }
            Follow();
        }

        void Follow()
        {
            // Keep the original world parent: XRI can then grab/drop or recall without reparent races.
            var rotation = transform.rotation * Quaternion.Inverse(attachRotation);
            var position = transform.position - rotation * Vector3.Scale(attachOffset, Occupant.transform.lossyScale);
            Occupant.transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1, .8f, .15f, .8f);
            Gizmos.DrawWireSphere(transform.position, snapRadius);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward * .2f);
        }
#endif
    }
}
