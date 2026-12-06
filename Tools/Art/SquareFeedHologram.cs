using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Editor;
public static class SquareFeedHologram
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit mode required.");
        var scene = SceneManager.GetActiveScene();
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        if (!station || !station.placementRing || !scene.path.EndsWith("ImmersiveOpening.unity"))
            throw new InvalidOperationException("Missing authored refill hologram.");
        Directory.CreateDirectory("../artifacts/fertilizer/hologram-square");
        string backup = Path.GetFullPath("../artifacts/fertilizer/hologram-square/before.unity");
        if (!File.Exists(backup) && !EditorSceneManager.SaveScene(scene, backup, true)) throw new InvalidOperationException("Backup failed.");
        var renderer = station.placementRing; var filter = renderer.GetComponent<MeshFilter>();
        var material = ReefFeedModelBuilder.HologramBaseMaterial();
        Undo.RecordObjects(new UnityEngine.Object[] { station, renderer, filter, renderer.transform, renderer.gameObject }, "Square upward refill hologram");
        filter.sharedMesh = ReefFeedModelBuilder.BuildHologramFrame();
        renderer.sharedMaterials = new[] { material, ReefFeedModelBuilder.HologramProjectionMaterial(material) };
        renderer.transform.localScale = Vector3.one;
        renderer.transform.localRotation = Quaternion.identity;
        renderer.gameObject.name = "Placement hologram frame";
        station.ringRotationSpeed = 0;
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "Saved: 18 x 13cm green frame with a 2.5cm upward fading projection; box/seat poses retained.";
    }
}
