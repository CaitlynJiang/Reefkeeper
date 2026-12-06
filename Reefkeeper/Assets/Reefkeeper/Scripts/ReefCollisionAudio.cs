using UnityEngine;

namespace Reefkeeper
{
    // Called before the movement motor projects velocity away from the collision normal.
    [DisallowMultipleComponent]
    public sealed class ReefCollisionAudio : MonoBehaviour
    {
        public AudioClip clip;
        [Range(0, 1)] public float volume = .35f;
        public float minimumSpeed = .25f;
        public float cooldown = .8f;
        AudioSource source;
        float nextSound;
        bool touching, hitDuringMove;
        public int PlayedCount { get; private set; }

        void Awake()
        {
            if (!clip) clip = Resources.Load<AudioClip>("CollisionAudio/BodyImpact");
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0; // Body feedback remains audible regardless of head direction.
            source.dopplerLevel = 0;
        }

        public void Contact(Vector3 velocity, Vector3 normal)
        {
            if (!isActiveAndEnabled) return;
            float now = Time.unscaledTime;
            bool newContact = !touching;
            touching = hitDuringMove = true;
            float speed = -Vector3.Dot(velocity, normal);
            if (!newContact || now < nextSound || speed < minimumSpeed || !clip) return;
            nextSound = now + cooldown;
            source.PlayOneShot(clip, volume);
            PlayedCount++;
        }

        public void Move(CharacterController body, Vector3 motion)
        {
            hitDuringMove = false;
            body.Move(motion);
            // Rearm only after an actual collision-free move, not a timer: a slow frame
            // or holding still against the wall must never turn into another impact.
            if (!hitDuringMove) touching = false;
        }

        void OnDisable()
        {
            if (source) source.Stop();
            touching = hitDuringMove = false;
            nextSound = 0;
        }
    }
}
