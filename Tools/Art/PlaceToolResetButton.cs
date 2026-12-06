// One-time authoring: places an editable prefab; never runs at game startup.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;

public static class PlaceToolResetButton
{
    public static string Main()
    {
        var scene=SceneManager.GetActiveScene();
        if(Application.isPlaying || !scene.path.EndsWith("ImmersiveOpening.unity"))
            throw new InvalidOperationException("Open ImmersiveOpening in edit mode.");
        if(scene.isDirty)throw new InvalidOperationException("Save existing manual scene edits first.");
        if(UnityEngine.Object.FindFirstObjectByType<ReefToolResetButton>())return "Existing button preserved; edit its Transform directly.";
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Prefabs/Props/ToolResetButton.prefab");
        if(!prefab)throw new InvalidOperationException("Build the button prefab first.");
        var workshop=UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>();
        var table=workshop.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Tool rest");
        var bounds=table.GetComponent<Renderer>().bounds;
        // Use the artist's unit-scale assembly so changing table height moves the
        // button with the tabletop and tool home markers. Legacy scenes have no group.
        var parent=table.parent && table.parent.name=="Tool Table"
            && (table.parent.lossyScale-Vector3.one).sqrMagnitude<.0001f
            ? table.parent : workshop.transform;
        var backup=Path.GetFullPath("../artifacts/whiteboard-2026-11-29/ImmersiveOpening.before-reset-button.unity");
        if(!File.Exists(backup))File.Copy(scene.path,backup);
        var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,workshop.transform);
        Undo.RegisterCreatedObjectUndo(go,"Place tool reset button");
        go.name="Tool Reset Button";
        go.transform.SetPositionAndRotation(new Vector3(bounds.center.x,bounds.max.y+.001f,bounds.min.z+.125f),Quaternion.identity);
        go.transform.SetParent(parent,true);
        var button=go.GetComponent<ReefToolResetButton>();
        button.workshop=workshop;
        PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(button);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new IOException("Unable to save button placement.");
        Selection.activeGameObject=go;
        return "Physical tool reset button placed at "+go.transform.position.ToString("F3")+". Workshop reference assigned; transform and press settings editable.";
    }
}
