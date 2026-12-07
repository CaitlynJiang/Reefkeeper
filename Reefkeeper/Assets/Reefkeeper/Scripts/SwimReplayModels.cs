using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    // References the XR Hands sample meshes directly, without the live tracking drivers.
    internal sealed class SwimReplayModels : ScriptableObject
    {
        [SerializeField] GameObject left, right;
        [SerializeField] Material playbackMaterial;

        public Rig Create(int side, Transform parent)
        {
            var root = new GameObject(side == 0 ? "Left replay hand" : "Right replay hand").transform;
            root.SetParent(parent, false);
            var model = Instantiate(side == 0 ? left : right, root, false);
            var bones = new Dictionary<string, Transform>();
            foreach (var bone in model.GetComponentsInChildren<Transform>(true)) bones[bone.name] = bone;
            string prefix = side == 0 ? "L_" : "R_";
            var joints = new Transform[17];
            // The sample driver uses the model root when the importer collapses the wrist.
            joints[0] = bones.TryGetValue(prefix + "Wrist", out var wristBone) ? wristBone : model.transform;
            int i = 1;
            foreach (string finger in new[] { "Index", "Middle", "Ring", "Little" })
                foreach (string part in new[] { "Proximal", "Intermediate", "Distal", "Tip" })
                    joints[i++] = bones[prefix + finger + part];
            var palmForward = (joints[5].position - joints[0].position).normalized;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.sharedMaterial = playbackMaterial;
                skin.shadowCastingMode = ShadowCastingMode.Off;
                skin.receiveShadows = false;
                skin.updateWhenOffscreen = true;
                var axis = skin.transform.localToWorldMatrix.transpose.MultiplyVector(palmForward);
                var wrist = skin.transform.InverseTransformPoint(joints[0].position);
                var block = new MaterialPropertyBlock();
                block.SetVector("_CuffPlane", new Vector4(axis.x, axis.y, axis.z, -Vector3.Dot(axis, wrist) - .022f));
                skin.SetPropertyBlock(block);
            }
            return new Rig(root, joints, side);
        }

        internal sealed class Rig
        {
            readonly Transform root;
            readonly Transform[] joints;
            readonly Quaternion[] rest = new Quaternion[17];
            readonly Vector3[] axis = new Vector3[17];
            readonly Quaternion bindFacing;
            readonly float sizeRelativeToGlove;

            public Rig(Transform root, Transform[] joints, int side)
            {
                this.root = root;
                this.joints = joints;
                var local = new Vector3[joints.Length];
                for (int i = 0; i < joints.Length; i++)
                {
                    local[i] = root.InverseTransformPoint(joints[i].position);
                    rest[i] = joints[i].localRotation;
                    if (i > 0 && i % 4 != 0)
                        axis[i] = joints[i].InverseTransformDirection(joints[i+1].position - joints[i].position).normalized;
                }
                bindFacing = SwimHandTake.Facing(local, side);
                // Both FUZE open palms extend 0.15565 m from wrist origin to middle fingertip.
                // Measure the XR rig along the finger to account for its authored rest pose.
                float middleLength = Vector3.Distance(local[0], local[5]);
                for (int joint = 5; joint < 8; joint++)
                    middleLength += Vector3.Distance(local[joint], local[joint + 1]);
                sizeRelativeToGlove = middleLength > .0001f ? .15565f / middleLength : 1f;
            }

            public void Show(bool visible) => root.gameObject.SetActive(visible);

            public void Pose(Transform glove, Vector3[] a, Vector3[] b, float t)
            {
                root.localScale = glove.localScale * sizeRelativeToGlove;
                root.localRotation = glove.localRotation * Quaternion.Inverse(bindFacing);
                root.position += glove.position - joints[0].position;
                // Work from knuckle to tip. Each segment keeps the twist of its bind pose.
                for (int i = 1; i < joints.Length; i++)
                {
                    if (i % 4 == 0) continue;
                    Vector3 direction = Vector3.Lerp(a[i+1]-a[i], b[i+1]-b[i], t);
                    var bone = joints[i];
                    var neutral = bone.parent.rotation * rest[i];
                    bone.rotation = direction.sqrMagnitude < 1e-10f ? neutral :
                        Quaternion.FromToRotation(neutral * axis[i], root.parent.TransformDirection(direction)) * neutral;
                }
            }
        }
    }
}
