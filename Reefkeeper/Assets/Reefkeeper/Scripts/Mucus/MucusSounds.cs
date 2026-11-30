using UnityEngine;

namespace Reefkeeper.Mucus
{
    /// <summary>Placeholder sounds made in code: the pop when a ball comes off, and a fish's nibble.</summary>
    public static class MucusSounds
    {
        static AudioSource source;
        static AudioClip pop, nibble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { source = null; pop = nibble = null; }

        public static void Pop(Vector3 at) => Play(at, pop ? pop : pop = Make("Mucus pop", 0.14f, 260f, 900f, 26f), 0.7f, 1f);
        public static void Nibble(Vector3 at) => Play(at, nibble ? nibble : nibble = Make("Mucus nibble", 0.05f, 900f, 1500f, 90f), 0.22f, Random.Range(0.85f, 1.2f));

        static void Play(Vector3 at, AudioClip clip, float volume, float pitch)
        {
            if (!source)
            {
                source = new GameObject("Mucus sounds").AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.minDistance = 0.6f;
                source.maxDistance = 12f;
            }
            source.transform.position = at;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
        }

        static AudioClip Make(string name, float seconds, float from, float to, float decay)
        {
            const int rate = 44100;
            var data = new float[(int)(seconds * rate)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                phase += Mathf.Lerp(from, to, t / seconds) / rate;
                data[i] = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Exp(-t * decay) * Mathf.Min(1f, t * 600f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
