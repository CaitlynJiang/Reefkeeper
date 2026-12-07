using UnityEngine;

namespace Reefkeeper
{
    /// <summary>
    /// Shared pacing for short-lived UI text: Lucky Cat's lines, the swim lesson and reef tour cards,
    /// photo toasts and habitat notices. Tune it in Resources/ReefUITiming.asset.
    /// 所有临时UI文字的节奏：在 Resources/ReefUITiming.asset 里调。
    /// </summary>
    [CreateAssetMenu(menuName = "Reefkeeper/UI Timing", fileName = "ReefUITiming")]
    public sealed class ReefUITiming : ScriptableObject
    {
        [Header("How long messages stay  显示时长")]
        [Tooltip("Multiplies every fixed message duration written in code (e.g. 3.5 s becomes 3.5 x this).\n代码里写死的时长 x 这个倍率")]
        [Range(.5f, 3f)] public float durationScale = 1.5f;
        [Tooltip("No message stays up shorter than this (s).\n最短显示时长（秒）")]
        [Min(0)] public float minimumSeconds = 4f;
        [Tooltip("Reading time for long lines: base + seconds per character (s).\n长句按字数加时：基础秒数")]
        [Min(0)] public float readingBaseSeconds = 1.5f;
        [Tooltip("Extra seconds per character of text.\n每个字符加多少秒")]
        [Range(0, .2f)] public float secondsPerCharacter = .06f;

        [Header("Switching to a new message  文字切换")]
        [Tooltip("Old text fades out over this (s).\n旧文字淡出")]
        [Min(.01f)] public float fadeOutSeconds = .35f;
        [Tooltip("Empty pause between the old text and the new (s).\n中间空白缓冲")]
        [Min(0)] public float gapSeconds = .35f;
        [Tooltip("New text fades in over this (s).\n新文字淡入")]
        [Min(.01f)] public float fadeInSeconds = .45f;

        [Header("Tutorial steps  教程步骤")]
        [Tooltip("How long \"Well done!\" stays before it fades (s).\n\"Well done!\" 停留时长")]
        [Min(0)] public float wellDoneSeconds = 1.8f;
        [Tooltip("\"Well done!\" fades out over this (s).\n\"Well done!\" 淡出")]
        [Min(.01f)] public float stepFadeOutSeconds = .5f;
        [Tooltip("Empty pause before the next instruction, so the player can get ready (s).\n下一步出现前的准备时间")]
        [Min(0)] public float stepGapSeconds = 1.2f;
        [Tooltip("The next instruction fades in over this (s).\n下一步淡入")]
        [Min(.01f)] public float stepFadeInSeconds = .6f;
        [Tooltip("How long the swim lesson's closing \"Enjoy Diving\" stays (s).\n结束语停留时长")]
        [Min(0)] public float finishSeconds = 3f;

        static ReefUITiming instance;

        /// <summary>The project's timing asset, or built-in defaults when it is missing.</summary>
        public static ReefUITiming Get
        {
            get
            {
                if (instance) return instance;
                instance = Resources.Load<ReefUITiming>("ReefUITiming");
                if (!instance)
                {
                    instance = CreateInstance<ReefUITiming>();
                    instance.hideFlags = HideFlags.DontSave;
                }
                return instance;
            }
        }

        /// <summary>How long a message should stay: the code's duration scaled, at least the minimum, and long enough to read.</summary>
        public float Hold(float seconds, string text = null)
        {
            float reading = string.IsNullOrEmpty(text) ? 0 : readingBaseSeconds + text.Length * secondsPerCharacter;
            return Mathf.Max(seconds * durationScale, minimumSeconds, reading);
        }

        /// <summary>Fade out + gap + fade in, for replacing a message that is on screen.</summary>
        public float SwapSeconds => fadeOutSeconds + gapSeconds + fadeInSeconds;

        /// <summary>Moves a fade value toward shown/hidden at the fade-in or fade-out speed.</summary>
        public float Fade(float alpha, bool show, float dt) =>
            Mathf.MoveTowards(alpha, show ? 1 : 0, dt / (show ? fadeInSeconds : fadeOutSeconds));
    }
}
