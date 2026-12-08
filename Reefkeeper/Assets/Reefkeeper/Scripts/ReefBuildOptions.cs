using UnityEngine;

namespace Reefkeeper
{
    /// <summary>
    /// What goes into a build, kept in Resources/ReefBuildOptions.asset so the Editor and the build agree.
    /// Change it from Reefkeeper > Build options (or select the asset), before building.
    /// 打包选项：潜水卡（调试用）开关。编辑器和打包读同一个文件。
    /// </summary>
    public sealed class ReefBuildOptions : ScriptableObject
    {
        public const string ResourcePath = "ReefBuildOptions";
        public const string AssetPath = "Assets/Reefkeeper/Resources/ReefBuildOptions.asset";

        [Tooltip("The dive card (journal) with all its debug buttons. Off: it never opens, and Lucky skips handing it over.\n潜水卡（含全部调试按钮）。关掉后打不开，Lucky 也不再把它交给玩家。")]
        public bool diveCard = true;

        static ReefBuildOptions cached;
        static bool loaded;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Invalidate();
        public static void Invalidate() { cached = null; loaded = false; }

        public static ReefBuildOptions Current
        {
            get
            {
                if (!loaded) { cached = Resources.Load<ReefBuildOptions>(ResourcePath); loaded = true; }
                return cached;
            }
        }

        /// <summary>True when there is no options asset yet (the dive card stays on).</summary>
        public static bool DiveCard => !Current || Current.diveCard;
    }
}
