using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Editor;
public static class ReuseFeedHologram
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit mode required.");
        var scene = SceneManager.GetActiveScene();
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        if (!station || station.placementRing || !scene.path.EndsWith("ImmersiveOpening.unity"))
            throw new InvalidOperationException("Inspect scene or existing hologram before installing.");
        Directory.CreateDirectory("../artifacts/fertilizer/hologram");
        string backup = Path.GetFullPath("../artifacts/fertilizer/hologram/before.unity");
        if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new InvalidOperationException("Backup failed.");
        var frame = station.seat.parent; var original = frame.GetComponent<MeshRenderer>();
        Undo.RecordObjects(new UnityEngine.Object[] { station, original }, "Reuse record player hologram for refill");
        original.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(original);
        station.placementRing = ReefFeedBuilder.CreateRefillHologram(frame);
        Undo.RegisterCreatedObjectUndo(station.placementRing.gameObject, "Refill hologram");
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "Saved: shared VinylShop/PlacementRingMesh and PlacementRing material; original frame renderer hidden; seat, box and flash transforms preserved.";
    }
}
