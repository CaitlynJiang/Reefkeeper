using UnityEditor;

namespace Reefkeeper.EditorTools
{
    /// <summary>Editor-only switch for the dive card's debug buttons. Takes effect the next time the card is built (enter Play again).</summary>
    static class DiveCardDebugMenu
    {
        const string Path = "Reefkeeper/Debug/Dive card debug buttons";

        [MenuItem(Path)]
        static void Toggle() => DiveCardMock.EditorDebug = !DiveCardMock.EditorDebug;

        [MenuItem(Path, true)]
        static bool Validate()
        {
            Menu.SetChecked(Path, DiveCardMock.EditorDebug);
            return true;
        }
    }
}
