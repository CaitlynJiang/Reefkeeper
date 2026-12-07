using System;
using UnityEngine;

namespace Reefkeeper.UnderWater
{
    public enum DayPhase { Day, Dusk, Night }

    /// <summary>
    /// The reef's time of day: three states, day, dusk and night, each held for a while, with a
    /// gradual transition between them. One cycle is 48 minutes by default:
    /// day 14 > to dusk 5 > dusk 6 > to night 5 > night 12 > to dawn 3 > to day 3
    /// (so day to night takes 30). During a transition the colours slide through the golden hour or
    /// the blue hour and the sun (the moon at night) moves across the sky; while a state holds,
    /// nothing moves. See <see cref="UnderwaterTimeOfDay"/>.
    /// A session starts at the same point of the cycle as the player's own clock is in the real-world
    /// day below. The cycle runs on unscaled time and pauses with the app.
    /// Untick <see cref="useRealTime"/> to hold one hour instead, or tick <see cref="fastTest"/> to watch
    /// a whole day in a few minutes (the dive card's Time button does both).
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-50), RequireComponent(typeof(UnderwaterTimeOfDay))]
    public sealed class ReefClock : MonoBehaviour
    {
        [Tooltip("Run the day cycle, starting from the device's local time. Off = hold Test Hour.\n运行昼夜循环（起点取设备本地时间）；关闭则固定在测试时间")]
        public bool useRealTime = true;
        [Tooltip("Only used while Use Real Time is off: an hour of the real-world day below.\n测试用的钟点")]
        [Range(0f, 24f)] public float testHour = 12f;

        [Header("In-game cycle, minutes 游戏内循环（分钟）")]
        [Min(0.1f)] public float dayMinutes = 14f;
        [Tooltip("Day turning to dusk.\n白天→黄昏渐变")]
        [Min(0.1f)] public float toDuskMinutes = 5f;
        [Min(0.1f)] public float duskMinutes = 6f;
        [Tooltip("Dusk turning to night.\n黄昏→黑夜渐变")]
        [Min(0.1f)] public float toNightMinutes = 5f;
        [Min(0.1f)] public float nightMinutes = 12f;
        [Tooltip("Night turning to the warm dawn light.\n黑夜→黎明渐变")]
        [Min(0.1f)] public float toDawnMinutes = 3f;
        [Tooltip("Dawn turning to day.\n黎明→白天渐变")]
        [Min(0.1f)] public float toDayMinutes = 3f;

        [Header("Quick test 快速测试")]
        [Tooltip("Restart at the start of the day and run the whole cycle faster, so day to night takes Fast Minutes. For headset tests.\n从白天开头重新开始并加速，白天到黑夜只用下面的分钟数")]
        public bool fastTest;
        [Tooltip("Day to night in quick test, minutes.\n快速测试时白天到黑夜的分钟数")]
        [Min(0.5f)] public float fastMinutes = 5f;

        [Header("Real-world day: where a session starts 现实时间对应（决定开局天色）")]
        [Range(0f, 24f)] public float nightEnds = 5f;
        [Range(0f, 24f)] public float sunrise = 6f;
        [Range(0f, 24f)] public float dayStarts = 7f;
        [Range(0f, 24f)] public float dayEnds = 17f;
        [Range(0f, 24f)] public float duskStarts = 18f;
        [Range(0f, 24f)] public float duskEnds = 19f;
        [Range(0f, 24f)] public float nightStarts = 20f;

        UnderwaterTimeOfDay time;
        float startMinute = -1f, startTime, speed = 1f;
        bool ranFast;

        // Segments in cycle order.
        enum Segment { Day, ToDusk, Dusk, ToNight, Night, ToDawn, ToDay }
        const int SegmentCount = 7;

        float Minutes(int s) => s switch
        {
            0 => dayMinutes, 1 => toDuskMinutes, 2 => duskMinutes, 3 => toNightMinutes,
            4 => nightMinutes, 5 => toDawnMinutes, _ => toDayMinutes
        };

        float StartOf(int segment) { float t = 0; for (int s = 0; s < segment; s++) t += Minutes(s); return t; }

        /// <summary>Minutes from the start of the day until full night.</summary>
        public float DayToNightMinutes => StartOf((int)Segment.Night);

        /// <summary>Length of one whole cycle in minutes.</summary>
        public float CycleMinutes => StartOf(SegmentCount);

        /// <summary>How many cycle minutes pass per real minute.</summary>
        float Speed => fastTest ? DayToNightMinutes / Mathf.Max(0.5f, fastMinutes) : 1f;

        /// <summary>Minutes into the cycle (0 = the day begins) right now.</summary>
        public float CycleMinute
        {
            get
            {
                if (startMinute < 0f || !Application.isPlaying)
                {
                    startMinute = fastTest ? 0f : MinuteForHour((float)DateTime.Now.TimeOfDay.TotalHours);
                    startTime = Time.unscaledTime;
                    speed = Speed;
                    ranFast = fastTest;
                }
                else if (ranFast != fastTest)
                {
                    // Quick test starts from the beginning of the day; leaving it carries on from where it is.
                    startMinute = fastTest ? 0f : Mathf.Repeat(startMinute + (Time.unscaledTime - startTime) / 60f * speed, CycleMinutes);
                    startTime = Time.unscaledTime;
                    speed = Speed;
                    ranFast = fastTest;
                }
                return Mathf.Repeat(startMinute + (Time.unscaledTime - startTime) / 60f * speed, CycleMinutes);
            }
        }

        float Minute => useRealTime ? CycleMinute : MinuteForHour(testHour);

        /// <summary>Hour of the real-world day the cycle is at, 0 to 24. Follows the cycle, not the wall clock.</summary>
        public float Hour => useRealTime ? HourForMinute(CycleMinute) : Mathf.Repeat(testHour, 24f);

        /// <summary>0 day, 1 dusk, 2 night, and everything between.</summary>
        public float Blend => BlendForMinute(Minute);

        /// <summary>Where the sun is on its round, 0 to 2 PI: 0 day, PI/2 dusk, PI night, 3 PI/2 dawn.</summary>
        public float CycleAngle => AngleForMinute(Minute);

        /// <summary>The nearest of the three, for gameplay that needs a plain answer.</summary>
        public DayPhase Phase => (DayPhase)Mathf.RoundToInt(Blend);

        // ------------------------------------------------------------------ the cycle

        void Locate(float minute, out Segment segment, out float fraction)
        {
            minute = Mathf.Repeat(minute, CycleMinutes);
            for (int s = 0; s < SegmentCount; s++)
            {
                float m = Minutes(s);
                if (minute < m || s == SegmentCount - 1) { segment = (Segment)s; fraction = Mathf.Clamp01(minute / m); return; }
                minute -= m;
            }
            segment = Segment.Day; fraction = 0;
        }

        // Transitions ease in and out, so a state never starts or stops changing with a jolt.
        static float Ease(float f) => f * f * (3f - 2f * f);

        float BlendForMinute(float minute)
        {
            Locate(minute, out var s, out float f);
            const float day = UnderwaterTimeOfDay.Day, dusk = UnderwaterTimeOfDay.Dusk, night = UnderwaterTimeOfDay.Night;
            return s switch
            {
                Segment.Day => day,
                Segment.ToDusk => Mathf.Lerp(day, dusk, Ease(f)),
                Segment.Dusk => dusk,
                Segment.ToNight => Mathf.Lerp(dusk, night, Ease(f)),
                Segment.Night => night,
                Segment.ToDawn => Mathf.Lerp(night, dusk, Ease(f)),
                _ => Mathf.Lerp(dusk, day, Ease(f))
            };
        }

        // The sun's round: a quarter turn per transition, still while a state holds.
        float AngleForMinute(float minute)
        {
            Locate(minute, out var s, out float f);
            const float quarter = Mathf.PI * 0.5f;
            return s switch
            {
                Segment.Day => 0f,
                Segment.ToDusk => quarter * Ease(f),
                Segment.Dusk => quarter,
                Segment.ToNight => quarter * (1f + Ease(f)),
                Segment.Night => 2f * quarter,
                Segment.ToDawn => quarter * (2f + Ease(f)),
                _ => quarter * (3f + Ease(f))
            };
        }

        // Each cycle segment matches a stretch of the real-world day, so a session starts at the same
        // point: e.g. 18:30 is halfway through dusk in both.
        (float from, float to) RealHours(int s) => s switch
        {
            0 => (dayStarts, dayEnds), 1 => (dayEnds, duskStarts), 2 => (duskStarts, duskEnds),
            3 => (duskEnds, nightStarts), 4 => (nightStarts, nightEnds + 24f), 5 => (nightEnds, sunrise),
            _ => (sunrise, dayStarts)
        };

        /// <summary>The point of the cycle that matches an hour of the real-world day.</summary>
        public float MinuteForHour(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            for (int s = 0; s < SegmentCount; s++)
            {
                var (from, to) = RealHours(s);
                float h = s == 4 && hour < from ? hour + 24f : hour;
                if (h >= from && h < to) return StartOf(s) + Minutes(s) * Mathf.InverseLerp(from, to, h);
            }
            return 0f;
        }

        float HourForMinute(float minute)
        {
            Locate(minute, out var s, out float f);
            var (from, to) = RealHours((int)s);
            return Mathf.Repeat(Mathf.Lerp(from, to, f), 24f);
        }

        /// <summary>Time of day for an hour of the real-world day (what Test Hour shows).</summary>
        public float BlendAt(float hour) => BlendForMinute(MinuteForHour(hour));

        // ------------------------------------------------------------------ debug

        // Debug: Auto (the cycle) > Fast (quick test) > Day > Dusk > Night > Auto.
        static readonly (string label, float hour)[] DebugSteps = { ("Day", 12f), ("Dusk", 18.5f), ("Night", 23f) };

        /// <summary>Short name of what the debug button currently shows: Auto, Fast, Day, Dusk or Night.</summary>
        public string DebugLabel
        {
            get
            {
                if (useRealTime) return fastTest ? "Fast " + fastMinutes.ToString("0.#") + "m" : "Auto";
                foreach (var step in DebugSteps) if (Mathf.Approximately(testHour, step.hour)) return step.label;
                return testHour.ToString("0.#") + "h";
            }
        }

        /// <summary>
        /// Debug button: steps Auto > Fast > Day > Dusk > Night > Auto. Takes effect at once. Fast starts
        /// over from the start of the day and reaches night in <see cref="fastMinutes"/>; back on Auto
        /// the cycle runs at normal speed from where it is.
        /// </summary>
        public void CycleDebug()
        {
            if (useRealTime && !fastTest) { fastTest = true; startMinute = -1f; }
            else
            {
                int current = -1;
                if (!useRealTime)
                    for (int i = 0; i < DebugSteps.Length; i++) if (Mathf.Approximately(testHour, DebugSteps[i].hour)) current = i;
                int next = useRealTime ? 0 : current + 1;
                if (next >= DebugSteps.Length) { useRealTime = true; fastTest = false; }
                else { useRealTime = false; testHour = DebugSteps[next].hour; }
            }
            if (time) { time.cycleAngle = CycleAngle; time.SetTime(Blend); }
        }

        void OnEnable()
        {
            time = GetComponent<UnderwaterTimeOfDay>();
            // In the editor the preview slider owns the sun.
            time.cycleAngle = Application.isPlaying ? CycleAngle : -1f;
            time.SetTime(Blend);
        }

        void OnDisable() { if (time) time.cycleAngle = -1f; }

        // UnderwaterEnvironment applies the new value in its own Update, right after this one.
        void Update()
        {
            time.cycleAngle = CycleAngle;
            time.timeBlend = Blend;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessions()
        {
            foreach (var clock in Resources.FindObjectsOfTypeAll<ReefClock>()) clock.startMinute = -1f;
        }
    }
}
