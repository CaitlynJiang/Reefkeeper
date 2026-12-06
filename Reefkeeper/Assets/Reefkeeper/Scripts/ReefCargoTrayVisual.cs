using UnityEngine;

namespace Reefkeeper
{
    /// <summary>Retracts only the tray meshes; the cargo anchor remains available for snapping.</summary>
    [DefaultExecutionOrder(1150)]
    public sealed class ReefCargoTrayVisual : MonoBehaviour
    {
        public ReefCargoDock dock;
        public Transform visuals;
        public Vector3 deployedLocalPosition;
        public Vector3 stowedLocalPosition = new Vector3(-.10f, 0, 0);
        [Min(0)] public float transitionSeconds = .18f;
        public float Deployment { get; private set; }
        public bool IsVisible => visuals && visuals.gameObject.activeSelf;

        Vector3 authoredScale;
        bool capturedScale;

        bool HasCoral => dock && dock.isActiveAndEnabled && dock.Occupant is ReefCoralFragment coral && coral.isActiveAndEnabled;

        void Awake() => InitializeVisuals();
        void OnEnable() => InitializeVisuals();

        void InitializeVisuals()
        {
            // The mesh group must be a child, never the anchor or this component's object.
            if (!visuals || visuals == transform || transform.IsChildOf(visuals)) return;
            if (!capturedScale) { authoredScale = visuals.localScale; capturedScale = true; }
            Deployment = HasCoral ? 1 : 0;
            ApplyPose();
        }

        void LateUpdate()
        {
            if (!capturedScale || !visuals) return;
            float target = HasCoral ? 1 : 0;
            if (Mathf.Approximately(Deployment, target)) return;
            Deployment = transitionSeconds <= 0 ? target : Mathf.MoveTowards(Deployment, target, Time.unscaledDeltaTime / transitionSeconds);
            ApplyPose();
        }

        void ApplyPose()
        {
            float eased = Mathf.SmoothStep(0, 1, Deployment);
            visuals.localPosition = Vector3.Lerp(stowedLocalPosition, deployedLocalPosition, eased);
            visuals.localScale = authoredScale * Mathf.Lerp(.05f, 1, eased);
            // Only hide after retracting fully. The dock's active state and pose never change.
            bool show = Deployment > 0;
            if (visuals.gameObject.activeSelf != show) visuals.gameObject.SetActive(show);
        }
    }
}
