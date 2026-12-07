using UnityEditor;

namespace Reefkeeper.Editor
{
    /// <summary>Switches the dive torch model for the next Play: grey dive torch (CC-BY asset) or yellow cylinders.</summary>
    public static class ReefDiveTorchLookMenu
    {
        const string Grey = "Reefkeeper/Dive torch look/Grey dive torch";
        const string Yellow = "Reefkeeper/Dive torch look/Yellow cylinders";

        [MenuItem(Grey)] static void UseGrey() => Set(ReefFlashlight.Look.GreyDiveTorch);
        [MenuItem(Yellow)] static void UseYellow() => Set(ReefFlashlight.Look.YellowCylinders);

        [MenuItem(Grey, true)] static bool CheckGrey() { Menu.SetChecked(Grey, Current == ReefFlashlight.Look.GreyDiveTorch); return true; }
        [MenuItem(Yellow, true)] static bool CheckYellow() { Menu.SetChecked(Yellow, Current == ReefFlashlight.Look.YellowCylinders); return true; }

        static ReefFlashlight.Look Current => (ReefFlashlight.Look)EditorPrefs.GetInt(ReefFlashlight.StylePref, 0);
        static void Set(ReefFlashlight.Look look)
        {
            EditorPrefs.SetInt(ReefFlashlight.StylePref, (int)look);
            ReefFlashlight.Style = look;
        }
    }
}
