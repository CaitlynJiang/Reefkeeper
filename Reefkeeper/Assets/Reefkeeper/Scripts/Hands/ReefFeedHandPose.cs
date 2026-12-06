using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Reefkeeper.Hands
{
    /// <summary>Keep the feed handle at the pinch point and turn the box with the wrist.</summary>
    public sealed class ReefFeedHandPose : XRBaseGrabTransformer
    {
        Quaternion palmToBox;
        bool initialized;
        protected override RegistrationMode registrationMode => RegistrationMode.None;

        public override void OnGrab(XRGrabInteractable tool) => initialized = false;

        public override void Process(XRGrabInteractable tool, XRInteractionUpdateOrder.UpdatePhase phase,
            ref Pose targetPose, ref Vector3 localScale)
        {
            if (tool.interactorsSelecting.Count != 1 ||
                !ReefInput.TryGetBareHand(tool.interactorsSelecting[0], out int hand)) return;
            var state = ReefHands.Get(hand);
            var space = ReefInput.HandTrackingSpace;
            if (!state.Tracked || !space) return;
            if (!initialized)
            {
                // Preserve the pickup orientation; subsequent wrist turns apply one-for-one.
                palmToBox = Quaternion.Inverse(space.rotation * state.Palm.rotation) * tool.transform.rotation;
                initialized = true;
            }
            var attach = tool.attachTransform ? tool.attachTransform : tool.transform;
            var offset = tool.transform.InverseTransformPoint(attach.position);
            targetPose.rotation = space.rotation * state.Palm.rotation * palmToBox;
            targetPose.position = space.TransformPoint(state.PinchPoint)
                - targetPose.rotation * Vector3.Scale(offset, tool.transform.lossyScale);
        }
    }
}
