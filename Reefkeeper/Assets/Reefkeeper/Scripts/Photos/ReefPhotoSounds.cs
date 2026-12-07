using UnityEngine;

namespace Reefkeeper.Photos
{
    /// <summary>Small synthesized camera sounds, so the feature needs no audio assets. Swap for recordings any time.</summary>
    public static class ReefPhotoSounds
    {
        const int Rate = 44100;

        /// <summary>Two-blade mechanical shutter: a sharp click, a short whoosh, a second softer click.</summary>
        public static AudioClip Shutter()
        {
            var random = new System.Random(7);
            return Make("Photo shutter", .22f, (t, i) =>
            {
                float noise = (float)(random.NextDouble() * 2 - 1);
                float click1 = Mathf.Exp(-t * 900) * (noise * .8f + Mathf.Sin(t * 2 * Mathf.PI * 2400) * .5f);
                float t2 = t - .085f;
                float click2 = t2 > 0 ? Mathf.Exp(-t2 * 700) * (noise * .55f + Mathf.Sin(t2 * 2 * Mathf.PI * 1800) * .35f) : 0;
                float whoosh = Mathf.Exp(-Mathf.Pow((t - .045f) / .03f, 2)) * noise * .12f;
                return click1 + click2 + whoosh;
            });
        }

        /// <summary>Instant-camera print: a soft motor whirr that rises and fades.</summary>
        public static AudioClip Print()
        {
            var random = new System.Random(11);
            float lowpass = 0;
            return Make("Photo print", .75f, (t, i) =>
            {
                float envelope = Mathf.Clamp01(t / .06f) * Mathf.Clamp01((.75f - t) / .2f);
                float motor = Mathf.Sin(t * 2 * Mathf.PI * (150 + t * 40)) * .35f + Mathf.Sin(t * 2 * Mathf.PI * 300) * .12f;
                lowpass = Mathf.Lerp(lowpass, (float)(random.NextDouble() * 2 - 1), .12f);
                return envelope * (motor * (.8f + .2f * Mathf.Sin(t * 2 * Mathf.PI * 22)) + lowpass * .5f) * .5f;
            });
        }

        /// <summary>Soft two-note chime when the viewfinder opens.</summary>
        public static AudioClip Open() => Make("Photo mode open", .28f, (t, i) =>
        {
            float a = Mathf.Sin(t * 2 * Mathf.PI * 880) * Mathf.Exp(-t * 18);
            float t2 = t - .09f;
            float b = t2 > 0 ? Mathf.Sin(t2 * 2 * Mathf.PI * 1320) * Mathf.Exp(-t2 * 16) : 0;
            return (a + b) * .35f;
        });

        /// <summary>A wooden part set in place under water: a dull knock with a short ring.</summary>
        public static AudioClip BuildKnock()
        {
            var random = new System.Random(23);
            float low = 0;
            return Make("Build knock", .22f, (t, i) =>
            {
                low = Mathf.Lerp(low, (float)(random.NextDouble() * 2 - 1), .25f);
                float body = Mathf.Sin(t * 2 * Mathf.PI * (210 - t * 350)) * Mathf.Exp(-t * 26);
                float ring = Mathf.Sin(t * 2 * Mathf.PI * 640) * Mathf.Exp(-t * 48) * .35f;
                // A crisp click on top: high frequencies are what tell the ear where it is.
                float click = (float)(random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 420) * .7f;
                return (body + ring + click + low * Mathf.Exp(-t * 90) * .8f) * .62f * Mathf.Clamp01((.22f - t) / .03f);
            });
        }

        /// <summary>Busy water under the building work, to loop: a soft low rush with bubbling.</summary>
        public static AudioClip BuildRumble(float seconds)
        {
            var random = new System.Random(31);
            float low = 0, lower = 0, phase = 0;
            return Make("Build rumble", seconds, (t, i) =>
            {
                low = Mathf.Lerp(low, (float)(random.NextDouble() * 2 - 1), .05f);
                lower = Mathf.Lerp(lower, low, .2f);
                float swell = Mathf.Clamp01(t / .25f) * Mathf.Clamp01((seconds - t) / .25f);
                float gate = Mathf.Max(0, Mathf.Sin(t * 2 * Mathf.PI * 3.1f) * Mathf.Sin(t * 2 * Mathf.PI * 1.3f));
                phase += (320 + 260 * Mathf.Repeat(t * 3.1f, 1)) / Rate;
                float bubbles = Mathf.Sin(phase * 2 * Mathf.PI) * gate * .12f;
                return swell * (lower * 2.2f + bubbles) * .55f;
            });
        }

        /// <summary>"Over here": a brass bell struck twice, bright enough to place.</summary>
        public static AudioClip BuildCall()
        {
            var random = new System.Random(41);
            return Make("Build call", 1.5f, (t, i) =>
            {
                float sum = 0;
                for (int n = 0; n < 2; n++)
                {
                    float s = t - n * .28f;
                    if (s <= 0) continue;
                    float f = (n == 0 ? 880f : 1174.66f) * 2 * Mathf.PI * s;
                    sum += (Mathf.Sin(f) + .55f * Mathf.Sin(f * 2.76f) * Mathf.Exp(-s * 6) + .3f * Mathf.Sin(f * 5.4f) * Mathf.Exp(-s * 12)) * Mathf.Exp(-s * 4.2f) * Mathf.Clamp01(s / .003f);
                    sum += (float)(random.NextDouble() * 2 - 1) * Mathf.Exp(-s * 300) * .5f;
                }
                return sum * .32f * Mathf.Clamp01((1.5f - t) / .3f);
            });
        }

        /// <summary>Bronze set in place: a short metallic clank with inharmonic ring.</summary>
        public static AudioClip BuildClank()
        {
            var random = new System.Random(53);
            return Make("Build clank", .6f, (t, i) =>
            {
                float hit = (float)(random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 260) * .8f;
                float ring = (Mathf.Sin(t * 2 * Mathf.PI * 415) + .7f * Mathf.Sin(t * 2 * Mathf.PI * 1027) + .45f * Mathf.Sin(t * 2 * Mathf.PI * 1903)) * Mathf.Exp(-t * 7);
                return (hit + ring * .32f) * .6f * Mathf.Clamp01((.6f - t) / .1f);
            });
        }

        /// <summary>A lamp coming on: a tiny glassy tick.</summary>
        public static AudioClip BuildTick() => Make("Build tick", .18f, (t, i) =>
            (Mathf.Sin(t * 2 * Mathf.PI * 2350) + .4f * Mathf.Sin(t * 2 * Mathf.PI * 3530)) * Mathf.Exp(-t * 38) * .35f * Mathf.Clamp01(t / .002f));

        /// <summary>A whale's long rising call with a slow wobble, softened as if heard through the water.</summary>
        public static AudioClip WhaleCall()
        {
            float phase = 0, low = 0;
            return Make("Whale call", 3.2f, (t, i) =>
            {
                float u = t / 3.2f;
                float f = 170 + 330 * Mathf.Sin(Mathf.PI * Mathf.Min(1, u * 1.25f) * .5f) - 120 * Mathf.Max(0, u - .7f) / .3f + 9 * Mathf.Sin(t * 2 * Mathf.PI * 5.5f);
                phase += f / Rate;
                float tone = Mathf.Sin(phase * 2 * Mathf.PI) + .35f * Mathf.Sin(phase * 4 * Mathf.PI) + .12f * Mathf.Sin(phase * 6 * Mathf.PI);
                low = Mathf.Lerp(low, tone, .25f);
                float env = Mathf.Clamp01(t / .35f) * Mathf.Clamp01((3.2f - t) / .9f);
                return low * env * .38f;
            });
        }

        /// <summary>A sub's sonar: a clear ping with a soft echo a moment later.</summary>
        public static AudioClip SonarPing() => Make("Sonar ping", 2.4f, (t, i) =>
        {
            float p = Mathf.Sin(t * 2 * Mathf.PI * 1180) * Mathf.Exp(-t * 3.2f) * Mathf.Clamp01(t / .004f);
            float e = t > .55f ? Mathf.Sin((t - .55f) * 2 * Mathf.PI * 1180) * Mathf.Exp(-(t - .55f) * 4f) * .3f : 0;
            return (p + e) * .4f;
        });

        /// <summary>A short, round submarine horn: two low notes.</summary>
        public static AudioClip SubHorn() => Make("Sub horn", 1.6f, (t, i) =>
        {
            float f = t < .55f ? 147f : 110f, s = t < .55f ? t : t - .55f;
            float env = Mathf.Clamp01(s / .05f) * Mathf.Clamp01(((t < .55f ? .5f : 1.05f) - s) / .12f);
            float w = Mathf.Sin(t * 2 * Mathf.PI * f) + .5f * Mathf.Sin(t * 4 * Mathf.PI * f) + .25f * Mathf.Sin(t * 6 * Mathf.PI * f);
            return w * env * .28f;
        });

        /// <summary>Finished: four rising bells and a shimmer.</summary>
        public static AudioClip BuildDone()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            return Make("Build done", 2f, (t, i) =>
            {
                float sum = 0;
                for (int n = 0; n < notes.Length; n++)
                {
                    float s = t - n * .13f;
                    if (s <= 0) continue;
                    float f = notes[n] * 2 * Mathf.PI * s;
                    sum += (Mathf.Sin(f) + .35f * Mathf.Sin(f * 2) * Mathf.Exp(-s * 5) + .15f * Mathf.Sin(f * 3) * Mathf.Exp(-s * 9))
                        * Mathf.Exp(-s * (n == 3 ? 2.4f : 3.6f)) * Mathf.Clamp01(s / .006f);
                }
                return sum * .26f * Mathf.Clamp01((2f - t) / .3f);
            });
        }

        static AudioClip Make(string name, float seconds, System.Func<float, int, float> sample)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate, i), -1, 1);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
