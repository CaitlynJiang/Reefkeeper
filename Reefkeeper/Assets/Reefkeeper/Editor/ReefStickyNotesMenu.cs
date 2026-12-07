using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Reefkeeper.EditorTools
{
    /// <summary>Puts the worktable's two sticky notes into the open scene, on the edge facing the Scene view, to move and edit.</summary>
    static class ReefStickyNotesMenu
    {
        [MenuItem("Reefkeeper/Worktable/Add sticky notes")]
        static void Add()
        {
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>(FindObjectsInactive.Include);
            if (!desk) { EditorUtility.DisplayDialog("Sticky notes", "No worktable (ReefDeskTrial) in the open scene.", "OK"); return; }
            var view = SceneView.lastActiveSceneView;
            var viewer = view && view.camera ? view.camera.transform.position : desk.transform.position - desk.transform.forward * 2f;
            foreach (var note in ReefDeskInfoCards.CreateNotes(desk, viewer)) Undo.RegisterCreatedObjectUndo(note, "Add sticky notes");
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
        }

        [MenuItem("Reefkeeper/Worktable/Add sticky notes", true)]
        static bool CanAdd() => !Application.isPlaying;
    }
}
