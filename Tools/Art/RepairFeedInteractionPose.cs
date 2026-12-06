using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Editor;

public static class RepairFeedInteractionPose
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit mode required.");
        var scene = SceneManager.GetActiveScene();
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        if (!station || !scene.path.EndsWith("ImmersiveOpening.unity")) throw new InvalidOperationException("Wrong scene.");
        var feed = station.dispenser;
        var model = feed.visual.Find("FeedBox");
        var frame = station.transform.Find("ReplenishFrame");
        if (!model || !frame) throw new InvalidOperationException("Expected authored model and frame.");
        if (model.localScale != Vector3.one || feed.visual.localScale != Vector3.one)
            throw new InvalidOperationException("Inspect non-unit model scale before migration.");
        var meshes = feed.visual.GetComponentsInChildren<MeshFilter>(true);
        var matrices = meshes.Select(m => m.transform.localToWorldMatrix).ToArray();
        Directory.CreateDirectory("../artifacts/fertilizer/grab-fix");
        var backup = Path.GetFullPath("../artifacts/fertilizer/grab-fix/before.unity");
        if (File.Exists(backup)) throw new InvalidOperationException("Migration backup already exists; inspect before rerunning.");
        if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new InvalidOperationException("Backup failed.");
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Align fertilizer interaction with authored artwork");
        try
        {
            var position = model.position; var rotation = model.rotation;
            Undo.RecordObjects(new UnityEngine.Object[] { feed.transform, feed.visual, model, feed.GetComponent<BoxCollider>(), station.seat }, "Align feed interaction");
            feed.transform.SetPositionAndRotation(position, rotation);
            feed.visual.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            PrefabUtility.RecordPrefabInstancePropertyModifications(model);
            for (int i = 0; i < meshes.Length; i++)
                for (int j = 0; j < 16; j++)
                    if (Mathf.Abs(meshes[i].transform.localToWorldMatrix[j] - matrices[i][j]) > .0001f)
                        throw new InvalidOperationException("Visible artwork moved during alignment.");
            ReefFeedModelBuilder.FitGrabCollider(feed);
            // The editable frame now carries its actual snap target and flash.
            Undo.SetTransformParent(station.seat, frame, "Attach refill target to visible frame");
            station.seat.SetPositionAndRotation(position, rotation);
            if (station.sparkle) Undo.SetTransformParent(station.sparkle.transform, frame, "Attach refill flash to frame");
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Undo.CollapseUndoOperations(group);
            return "PASS: all visible mesh world matrices preserved; body, collider and grip aligned; collider fitted to model including handle; seat and flash follow ReplenishFrame. Backup: " + backup;
        }
        catch { Undo.RevertAllDownToGroup(group); throw; }
    }
}
