using UnityEngine;

namespace Reefkeeper
{
    /// <summary>Authored rotors and two small world-space exhausts; follows the existing motor.</summary>
    [DisallowMultipleComponent]
    public sealed class ReefScooterPresentation : MonoBehaviour
    {
        public ReefScooterPrototype scooter;
        public Transform leftRotor, rightRotor;
        public ParticleSystem leftBubbles, rightBubbles;
        [Min(0)] public float rotorDegreesPerSecond = 1080;
        [Min(.01f)] public float spinUpSeconds = .45f, spinDownSeconds = .7f;
        [Min(0)] public float bubblesPerSecond = 12;
        public float Spin { get; private set; }

        void LateUpdate()
        {
            bool powered = scooter && scooter.isActiveAndEnabled && scooter.Powered;
            float target = powered ? Mathf.Lerp(.35f, 1, Mathf.Clamp01(scooter.Speed / Mathf.Max(.1f, scooter.cruiseSpeed))) : 0;
            Spin = Mathf.MoveTowards(Spin, target, Time.deltaTime / Mathf.Max(.01f, powered ? spinUpSeconds : spinDownSeconds));
            float angle = Spin * rotorDegreesPerSecond * Time.deltaTime;
            if (leftRotor) leftRotor.Rotate(0, 0, angle, Space.Self);
            if (rightRotor) rightRotor.Rotate(0, 0, -angle, Space.Self);
            Exhaust(leftBubbles, powered); Exhaust(rightBubbles, powered);
        }

        void Exhaust(ParticleSystem bubbles, bool powered)
        {
            if (!bubbles) return;
            var emission = bubbles.emission;
            emission.enabled = powered;
            emission.rateOverTime = bubblesPerSecond * Mathf.Max(.35f, Spin);
            if (powered && !bubbles.isPlaying) bubbles.Play();
        }

        void OnDisable()
        {
            Spin = 0;
            if (leftBubbles) leftBubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (rightBubbles) rightBubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
