using System;
using UnityEngine;

namespace Reefkeeper.UnderWater
{
    public enum DayPhase { Day, Dusk, Night }

    /// <summary>
    /// Makes the reef's time of day follow the player's own clock. Every change is gradual: the
    /// hour before dusk and before night fades into it, and morning fades back through the same warm
    /// light. Only runs in Play mode, so the editor preview slider stays yours.
    /// Untick <see cref="useRealTime"/> to test any hour.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-50), RequireComponent(typeof(UnderwaterTimeOfDay))]
    public sealed class ReefClock : MonoBehaviour
    {
        [Tooltip("Follow the device's local time. Off = use Test Hour.\n跟随设备本地时间；关闭则用下面的测试时间")]
        public bool useRealTime = true;
        [Tooltip("Only used while Use Real Time is off.\n测试用的钟点")]
        [Range(0f, 24f)] public float testHour = 12f;

        [Header("Morning: night > warm light > day 早晨")]
        [Range(0f, 24f)] public float nightEnds = 5f;
        [Range(0f, 24f)] public float sunrise = 6f;
        [Range(0f, 24f)] public float dayStarts = 7f;

        [Header("Evening: day > dusk > night 傍晚")]
        [Range(0f, 24f)] public float dayEnds = 17f;
        [Range(0f, 24f)] public float duskStarts = 18f;
        [Range(0f, 24f)] public float duskEnds = 19f;
        [Range(0f, 24f)] public float nightStarts = 20f;

        UnderwaterTimeOfDay time;

        /// <summary>Hour of the day, 0 to 24.</summary>
        public float Hour => useRealTime ? (float)DateTime.Now.TimeOfDay.TotalHours : Mathf.Repeat(testHour, 24f);

        /// <summary>0 day, 1 dusk, 2 night, and everything between.</summary>
        public float Blend => BlendAt(Hour);

        /// <summary>The nearest of the three, for gameplay that needs a plain answer.</summary>
        public DayPhase Phase => (DayPhase)Mathf.RoundToInt(Blend);

        public float BlendAt(float hour)
        {
            const float day = UnderwaterTimeOfDay.Day, dusk = UnderwaterTimeOfDay.Dusk, night = UnderwaterTimeOfDay.Night;
            if (hour < nightEnds) return night;
            if (hour < sunrise) return Fade(night, dusk, nightEnds, sunrise, hour);
            if (hour < dayStarts) return Fade(dusk, day, sunrise, dayStarts, hour);
            if (hour < dayEnds) return day;
            if (hour < duskStarts) return Fade(day, dusk, dayEnds, duskStarts, hour);
            if (hour < duskEnds) return dusk;
            if (hour < nightStarts) return Fade(dusk, night, duskEnds, nightStarts, hour);
            return night;
        }

        static float Fade(float from, float to, float start, float end, float hour) =>
            Mathf.SmoothStep(from, to, Mathf.InverseLerp(start, end, hour));

        // Debug: Auto (real clock) > Day > Dusk > Night > Auto.
        static readonly (string label, float hour)[] DebugSteps = { ("Day", 12f), ("Dusk", 18.5f), ("Night", 23f) };

        /// <summary>Short name of what the debug button currently forces: Auto, Day, Dusk or Night.</summary>
        public string DebugLabel
        {
            get
            {
                if (useRealTime) return "Auto";
                foreach (var step in DebugSteps) if (Mathf.Approximately(testHour, step.hour)) return step.label;
                return testHour.ToString("0.#") + "h";
            }
        }

        /// <summary>Debug button: steps Auto > Day > Dusk > Night > Auto. Takes effect at once.</summary>
        public void CycleDebug()
        {
            int current = -1;
            if (!useRealTime)
                for (int i = 0; i < DebugSteps.Length; i++) if (Mathf.Approximately(testHour, DebugSteps[i].hour)) current = i;
            int next = current + 1;
            if (next >= DebugSteps.Length) useRealTime = true;
            else { useRealTime = false; testHour = DebugSteps[next].hour; }
            if (time) time.SetTime(Blend);
        }

        void OnEnable()
        {
            time = GetComponent<UnderwaterTimeOfDay>();
            time.SetTime(Blend);
        }

        // UnderwaterEnvironment applies the new value in its own Update, right after this one.
        void Update() => time.timeBlend = Blend;
    }
}
