using UnityEditor;
using Reefkeeper.Editor;
public static class InstallFertilizer
{
    public static string Main() { ReefFeedBuilder.Build(); return "Installed physical feed box and release-only 5-scallop refill station in ImmersiveOpening."; }
}
