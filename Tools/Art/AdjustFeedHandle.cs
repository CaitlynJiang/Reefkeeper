using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
public static class AdjustFeedHandle
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit mode required.");
        var scene = SceneManager.GetActiveScene();
        var feed = UnityEngine.Object.FindFirstObjectByType<ReefFeedDispenser>();
        if (!feed || !scene.path.EndsWith("ImmersiveOpening.unity")) throw new InvalidOperationException("Wrong scene.");
        Directory.CreateDirectory("../artifacts/fertilizer/handle-grip");
        string backup = Path.GetFullPath("../artifacts/fertilizer/handle-grip/before.unity");
        if (File.Exists(backup)) throw new InvalidOperationException("Already adjusted; inspect before rerunning.");
        if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new InvalidOperationException("Backup failed.");
        Undo.RecordObjects(new UnityEngine.Object[] { feed, feed.transform, feed.attachTransform }, "Smaller fertilizer box with handle grip");
        feed.transform.localScale *= .6f;
        feed.attachTransform.localPosition = new Vector3(-.013f, .3835f, .0156f);
        feed.attachTransform.localRotation = Quaternion.identity;
        feed.pourAngle = 65;
        feed.trackRotation = true; feed.trackPosition = true;
        feed.useDynamicAttach = false;
        feed.attachEaseInTime = 0;
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return $"Saved: scale={feed.transform.localScale}, handle grip={feed.attachTransform.localPosition}, pour={feed.pourAngle} degrees; authored position/rotation and refill frame retained.";
    }
}
