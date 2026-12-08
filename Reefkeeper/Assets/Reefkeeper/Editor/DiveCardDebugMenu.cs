using UnityEditor;
using UnityEngine;

namespace Reefkeeper.EditorTools
{
    /// <summary>Build options menu: switch the dive card (and its debug buttons) on or off for the Editor and the next build.</summary>
    static class DiveCardDebugMenu
    {
        const string Toggle = "Reefkeeper/Build options/Dive card + debug buttons";
        const string Select = "Reefkeeper/Build options/Select build options asset";

        [MenuItem(Toggle)]
        static void Flip()
        {
            var options = GetOrCreate();
            Undo.RecordObject(options, "Toggle dive card");
            options.diveCard = !options.diveCard;
            EditorUtility.SetDirty(options);
            AssetDatabase.SaveAssets();
            Debug.Log("[Build options] Dive card + debug buttons: " + (options.diveCard ? "ON" : "OFF") + (Application.isPlaying ? " (debug buttons update on the next Play)" : ""));
        }

        [MenuItem(Toggle, true)]
        static bool Check() { Menu.SetChecked(Toggle, ReefBuildOptions.DiveCard); return true; }

        [MenuItem(Select)]
        static void SelectAsset() { Selection.activeObject = GetOrCreate(); EditorGUIUtility.PingObject(Selection.activeObject); }

        static ReefBuildOptions GetOrCreate()
        {
            var options = AssetDatabase.LoadAssetAtPath<ReefBuildOptions>(ReefBuildOptions.AssetPath);
            if (options) return options;
            options = ScriptableObject.CreateInstance<ReefBuildOptions>();
            AssetDatabase.CreateAsset(options, ReefBuildOptions.AssetPath);
            AssetDatabase.SaveAssets();
            ReefBuildOptions.Invalidate();
            return options;
        }
    }
}
