using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Reefkeeper.Editor
{
    /// <summary>Adds the dive torch's editable home to the worktable, at the current default pose, and selects it.</summary>
    public static class ReefDiveTorchHomeMenu
    {
        const string Path = "Reefkeeper/Dive torch/Add editable torch home";

        [MenuItem(Path)]
        static void Add()
        {
            var existing = Object.FindFirstObjectByType<ReefFlashlightHome>(FindObjectsInactive.Include);
            if (existing) { Selection.activeObject = existing.gameObject; EditorGUIUtility.PingObject(existing); return; }
            var workshop = Object.FindFirstObjectByType<ReefWorkshop>(FindObjectsInactive.Include);
            var table = workshop && workshop.brushHome ? workshop.brushHome.parent : null;
            if (!table) { EditorUtility.DisplayDialog("Dive torch", "No worktable (ReefWorkshop with a brush home) in the open scene.", "OK"); return; }
            var go = new GameObject("Torch home - editable");
            go.transform.SetParent(table, false);
            go.transform.localPosition = ReefFlashlight.TablePosition;
            go.transform.localEulerAngles = ReefFlashlight.TableEuler;
            go.AddComponent<ReefFlashlightHome>();
            Undo.RegisterCreatedObjectUndo(go, "Add editable torch home");
            Selection.activeObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        [MenuItem(Path, true)] static bool CanAdd() => !Application.isPlaying;
    }
}
