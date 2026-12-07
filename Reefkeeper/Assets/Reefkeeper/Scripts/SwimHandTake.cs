using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.XR.Hands;
using Reefkeeper.Hands;

namespace Reefkeeper
{
    // Joint positions are stored in metres in the tracking space at the start of the take.
    [Serializable]
    internal sealed class SwimHandTake
    {
        public const float Duration = 2f;
        const float LoopBlend = .18f;
        // Wrist, then proximal/intermediate/distal/tip for each long finger. The static glove
        // does not use thumb or metacarpal data, so their occlusion need not spoil a take.
        const int Count = 17;
        public int version = 1;
        public List<Frame> frames = new List<Frame>();
        [NonSerialized] Vector3 centre;
        [NonSerialized] float travelScale;

        [Serializable]
        public sealed class Frame
        {
            public float time;
            public Vector3[] left, right;
        }

        internal static string Folder => Path.Combine(Application.persistentDataPath, "SwimTakes");

        public bool Sample(float time, Quaternion toView, Vector3 head)
        {
            var left = ReadHand(0, toView, head);
            if (left == null) return false;
            var right = ReadHand(1, toView, head);
            if (right == null) return false;
            frames.Add(new Frame { time = time, left = left, right = right });
            return true;
        }

        static Vector3[] ReadHand(int side, Quaternion toView, Vector3 head)
        {
            var hand = ReefHands.TrackedHand(side);
            if (!hand.isTracked || !hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist)) return null;
            var result = new Vector3[Count];
            result[0] = toView * (wrist.position - head);
            int i = 1;
            for (var finger = XRHandFingerID.Index; finger <= XRHandFingerID.Little; finger++)
            {
                var tip = finger.GetBackJointID();
                for (var id = tip - 3; id <= tip; id++)
                {
                    if (!hand.GetJoint(id).TryGetPose(out var pose)) return null;
                    result[i++] = toView * (pose.position - head);
                }
            }
            return result;
        }

        public bool Prepare()
        {
            if (version != 1 || frames == null || frames.Count < 16 || frames.Count > 180) return false;
            float previous = -1;
            var bounds = new Bounds();
            foreach (var f in frames)
            {
                if (f == null || !(f.time >= 0 && f.time <= Duration + .01f && f.time > previous)
                    || (previous >= 0 && f.time - previous > .16f)) return false;
                previous = f.time;
                for (int side = 0; side < 2; side++)
                {
                    var joints = side == 0 ? f.left : f.right;
                    if (joints == null || joints.Length != Count) return false;
                    if (Vector3.Cross(joints[1] - joints[13], joints[5] - joints[0]).sqrMagnitude < 1e-8f)
                        return false;
                    for (int i = 0; i < Count; i++)
                    {
                        var p = joints[i];
                        if (!(p.sqrMagnitude < 9f)) return false;
                        if (f == frames[0] && side == 0 && i == 0) bounds = new Bounds(p, Vector3.zero);
                        else bounds.Encapsulate(p);
                    }
                }
            }
            if (frames[0].time > .16f || previous < Duration - .16f) return false;
            centre = bounds.center;
            var size = bounds.size;
            travelScale = Mathf.Min(1f, .60f / Mathf.Max(.01f, size.x), .28f / Mathf.Max(.01f, size.y),
                .36f / Mathf.Max(.01f, size.z));
            return true;
        }

        public void Play(float seconds, Transform[] hands, MaterialPropertyBlock properties, int curlId, Renderer[][] renderers,
            Transform[] fistModels = null, SwimReplayModels.Rig[] rigs = null)
        {
            var first = frames[0];
            var last = frames[frames.Count - 1];
            float time = first.time + Mathf.Repeat(seconds, last.time - first.time + LoopBlend);
            Frame a, b;
            float t;
            if (time >= last.time)
            {
                a = last; b = first;
                t = Mathf.SmoothStep(0, 1, (time - last.time) / LoopBlend);
            }
            else
            {
                int lo = 0, hi = frames.Count - 1;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (frames[mid].time <= time) lo = mid;
                    else hi = mid;
                }
                a = frames[lo]; b = frames[hi];
                t = Mathf.InverseLerp(a.time, b.time, time);
            }
            var wristCentre = Vector3.Lerp(a.left[0] + a.right[0], b.left[0] + b.right[0], t) * .5f;
            for (int side = 0; side < 2; side++)
            {
                var from = side == 0 ? a.left : a.right;
                var to = side == 0 ? b.left : b.right;
                var wrist = Vector3.Lerp(from[0], to[0], t);
                // Fit the motion to the card without shrinking the gloves on wider strokes.
                hands[side].localPosition = (wristCentre - centre + (wrist - wristCentre) * SwimLesson.ModelScale) * travelScale;
                hands[side].localScale = Vector3.one * SwimLesson.ModelScale;
                hands[side].localRotation = Quaternion.Slerp(Facing(from, side), Facing(to, side), t);
                if (rigs != null)
                {
                    rigs[side].Pose(hands[side], from, to, t);
                    continue;
                }
                float curl = Mathf.Lerp(Curl(from), Curl(to), t);
                properties.SetFloat(curlId, curl);
                foreach (var renderer in renderers[side]) renderer.SetPropertyBlock(properties);
                if (fistModels != null)
                {
                    var fist = fistModels[side];
                    fist.localPosition = hands[side].localPosition;
                    fist.localRotation = hands[side].localRotation;
                    fist.localScale = hands[side].localScale;
                    bool closed = curl >= 2f;
                    hands[side].gameObject.SetActive(!closed);
                    fist.gameObject.SetActive(closed);
                }
            }
        }

        internal static Quaternion Facing(Vector3[] j, int side)
        {
            var along = j[5] - j[0]; // Wrist to middle knuckle.
            var across = j[1] - j[13]; // Little to index knuckle.
            var normal = Vector3.Cross(across, along) * (side == 0 ? 1 : -1);
            return Quaternion.LookRotation(normal, along);
        }

        static float Curl(Vector3[] j)
        {
            float sum = 0;
            for (int tip = 4; tip < Count; tip += 4)
            {
                sum += Vector3.Angle(j[tip - 2] - j[tip - 3], j[tip] - j[tip - 1]);
            }
            // The FUZE shader bends a 7 cm finger by about 32 degrees per unit.
            return Mathf.Clamp(sum / (4f * 32f), 0, 2.5f);
        }

        public static SwimHandTake Load(string name)
        {
            var path = Path.Combine(Folder, name + ".json");
            try
            {
                if (File.Exists(path))
                {
                    var local = JsonUtility.FromJson<SwimHandTake>(File.ReadAllText(path));
                    if (local != null && local.Prepare()) return local;
                }
            }
            catch (Exception e) { Debug.LogWarning("Cannot read swim take: " + e.Message); }
            var asset = Resources.Load<TextAsset>("SwimLesson/Takes/" + name);
            if (!asset) return null;
            try
            {
                var bundled = JsonUtility.FromJson<SwimHandTake>(asset.text);
                return bundled != null && bundled.Prepare() ? bundled : null;
            }
            catch (ArgumentException e) { Debug.LogWarning("Invalid bundled swim take: " + e.Message); return null; }
        }

        public void Save(string name)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, name + ".json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(this));
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
    }
}
