using UnityEngine;
using UnityEditor;
using Reefkeeper;
public static class SelectRefillSparkle
{
    public static string Main()
    {
        var station = Object.FindFirstObjectByType<ReefFeedRefill>(FindObjectsInactive.Include);
        if (!station || !station.sparkle) return "Refill sparkle not found.";
        Selection.activeGameObject = station.sparkle.gameObject;
        EditorGUIUtility.PingObject(station.sparkle.gameObject);
        return "Selected Refill sparkle under Fertilizer refill - 5 scallops / ReplenishFrame. Particle System ready to preview in Scene view.";
    }
}
