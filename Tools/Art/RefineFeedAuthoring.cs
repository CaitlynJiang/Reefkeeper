using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Editor;

public static class RefineFeedAuthoring
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit mode required.");
        var scene = SceneManager.GetActiveScene();
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        if (!station || !scene.path.EndsWith("ImmersiveOpening.unity")) throw new InvalidOperationException("Open the existing feed scene.");
        Directory.CreateDirectory("../artifacts/fertilizer/rotation-fix");
        string backup = Path.GetFullPath("../artifacts/fertilizer/rotation-fix/before.unity");
        if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new InvalidOperationException("Could not back up current unsaved scene.");
        var feed = station.dispenser;
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Art/Fertilizer/Feed_Box.fbx");
        var materials = feed.visual.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m)
            .GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
        var model = ReefFeedModelBuilder.BuildBox(source, materials);
        var oldBars = station.transform.Cast<Transform>().Where(t => t.name == "Frame side" || t.name == "Frame end").ToArray();
        var existingFrame = station.transform.Find("ReplenishFrame") ?? station.transform.Find("Replenish");
        Material frameMaterial = oldBars.Length > 0 ? oldBars[0].GetComponent<Renderer>().sharedMaterial
            : existingFrame.GetComponent<Renderer>().sharedMaterial;
        var frame = ReefFeedModelBuilder.BuildFrame(frameMaterial);
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Normalize feed axes and replace thin refill frame");
        try
        {
            Undo.SetTransformParent(station.transform, null, "Remove tilted stall ancestor");
            Undo.RecordObject(station.transform, "Keep clean station yaw");
            station.transform.rotation = Quaternion.Euler(0, station.transform.eulerAngles.y, 0);
            foreach (var bar in oldBars) Undo.DestroyObjectImmediate(bar.gameObject);
            if (existingFrame) Undo.DestroyObjectImmediate(existingFrame.gameObject);
            var placedFrame = (GameObject)PrefabUtility.InstantiatePrefab(frame, station.transform);
            Undo.RegisterCreatedObjectUndo(placedFrame, "Single thin frame model");
            Undo.RecordObject(station.seat, "Align rest pose to thin frame");
            station.seat.localPosition = new Vector3(0, .006f, 0); station.seat.localRotation = Quaternion.identity;
            Undo.RecordObject(feed.transform, "Clean editable bottle pose");
            feed.transform.SetPositionAndRotation(station.seat.position, station.seat.rotation);
            Undo.RecordObject(feed.visual, "Remove baked coordinate rotations");
            feed.visual.localPosition = Vector3.zero; feed.visual.localRotation = Quaternion.identity; feed.visual.localScale = Vector3.one;
            foreach (Transform child in feed.visual.Cast<Transform>().ToArray()) Undo.DestroyObjectImmediate(child.gameObject);
            var placedModel = (GameObject)PrefabUtility.InstantiatePrefab(model, feed.visual);
            Undo.RegisterCreatedObjectUndo(placedModel, "Normalized feed model");
            Undo.RecordObject(feed, "Rebind functional source markers");
            feed.nozzle = placedModel.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Feed_Box_Socket");
            feed.flap = placedModel.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Feed_Box_Spout");
            Undo.RecordObject(station.sparkle.transform, "Align refill flash");
            station.sparkle.transform.localRotation = Quaternion.identity;
            station.sparkle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            EditorUtility.SetDirty(feed); EditorUtility.SetDirty(station);
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = feed.gameObject;
            Tools.pivotMode = PivotMode.Pivot; Tools.pivotRotation = PivotRotation.Local;
            Undo.CollapseUndoOperations(undo);
            return "Saved: top-level station has yaw only; Feed box/Feed visual/FeedBox/Replenish local rotations are zero. " +
                "Frame is one closed UV-mapped mesh, one material, 0.30 x 0.25m, 6mm thick, 9mm border. " +
                "Current unsaved scene backed up at " + backup;
        }
        catch { Undo.RevertAllDownToGroup(undo); throw; }
    }
}
