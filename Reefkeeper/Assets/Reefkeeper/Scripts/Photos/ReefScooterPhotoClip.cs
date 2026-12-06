using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Photos
{
    /// <summary>A single physical print clip. Only a deliberate release nearby stores a print.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class ReefScooterPhotoClip : MonoBehaviour
    {
        [Min(.01f)] public float snapRadius = .10f;
        public ReefPrintedPhoto Occupant { get; private set; }
        static readonly List<ReefScooterPhotoClip> clips = new List<ReefScooterPhotoClip>();
        Rigidbody body;
        readonly ReefScooterContacts contacts = new ReefScooterContacts();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => clips.Clear();
        void OnEnable() { if (!clips.Contains(this)) clips.Add(this); }
        void OnDisable() { Release(); clips.Remove(this); }

        public static bool TryStoreReleased(ReefPrintedPhoto photo)
        {
            if (!photo || !photo.CanClip || ReefToolMenu.BlocksWorldInput) return false;
            ReefScooterPhotoClip nearest = null;
            float best = float.PositiveInfinity;
            foreach (var clip in clips)
            {
                if (!clip || !clip.isActiveAndEnabled || clip.Occupant) continue;
                float d = (photo.transform.position - clip.transform.position).sqrMagnitude;
                if (d < clip.snapRadius * clip.snapRadius && d < best) { best = d; nearest = clip; }
            }
            if (!nearest) return false;
            photo.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            nearest.Occupant = photo; photo.Clip = nearest;
            nearest.body = photo.GetComponent<Rigidbody>();
            nearest.contacts.Capture(photo.transform);
            nearest.Follow();
            return true;
        }
        public void Release()
        {
            contacts.Restore();
            if (Occupant) { Occupant.Clip = null; Occupant.RestartLifetime(); }
            Occupant = null; body = null;
        }
        void LateUpdate()
        {
            if (!Occupant) return;
            if (!Occupant.isActiveAndEnabled || Occupant.Depositing) { Release(); return; }
            Follow();
        }
        void Follow()
        {
            if (!Occupant) return;
            Occupant.transform.SetPositionAndRotation(transform.position, transform.rotation);
            if (body) { body.position = transform.position; body.rotation = transform.rotation; }
        }
    }
}
