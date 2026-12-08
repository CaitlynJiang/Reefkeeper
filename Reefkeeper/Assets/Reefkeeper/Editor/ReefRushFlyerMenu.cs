using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Reefkeeper.Corals;

namespace Reefkeeper.EditorTools
{
    /// <summary>Adds the Reef Rush flyer's pin in front of Lucky's counter, to move where the flyer should hang.</summary>
    static class ReefRushFlyerMenu
    {
        const string Path = "Reefkeeper/Reef Rush/Add editable flyer pin";

        [MenuItem(Path)]
        static void Add()
        {
            var existing = Object.FindFirstObjectByType<ReefRushFlyerPin>(FindObjectsInactive.Include);
            if (existing) { Selection.activeObject = existing.gameObject; EditorGUIUtility.PingObject(existing); return; }
            var shop = Object.FindFirstObjectByType<CoralShop>(FindObjectsInactive.Include);
            if (!shop) { EditorUtility.DisplayDialog("Reef Rush", "No Lucky Cat shop (CoralShop) in the open scene.", "OK"); return; }
            var counter = shop.counterSpot ? shop.counterSpot.position : shop.transform.position;
            var customer = shop.cat ? Vector3.ProjectOnPlane(counter - shop.cat.transform.position, Vector3.up) : Vector3.zero;
            if (customer.sqrMagnitude < .01f) customer = Vector3.ProjectOnPlane(shop.transform.forward, Vector3.up);
            customer.Normalize();
            var go = new GameObject("Reef Rush flyer pin - editable");
            go.transform.SetParent(shop.transform, true);
            go.transform.SetPositionAndRotation(counter + customer * .35f + Vector3.up * .05f, Quaternion.LookRotation(-customer, Vector3.up));
            go.AddComponent<ReefRushFlyerPin>();
            Undo.RegisterCreatedObjectUndo(go, "Add flyer pin");
            Selection.activeObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        [MenuItem(Path, true)] static bool CanAdd() => !Application.isPlaying;
    }
}

namespace Reefkeeper.EditorTools
{
    /// <summary>Adds the Reef Rush start point (eyes and facing after the fade), at the automatic spot, to move.</summary>
    static class ReefRushStartMenu
    {
        const string Path = "Reefkeeper/Reef Rush/Add editable start point";

        [MenuItem(Path)]
        static void Add()
        {
            var existing = Object.FindFirstObjectByType<ReefRushStart>(FindObjectsInactive.Include);
            if (existing) { Selection.activeObject = existing.gameObject; EditorGUIUtility.PingObject(existing); return; }
            var tour = Object.FindFirstObjectByType<SwimTour>(FindObjectsInactive.Include);
            var first = tour ? tour.GetComponentInChildren<SwimTourPoint>(true) : null;
            if (!first) { EditorUtility.DisplayDialog("Reef Rush", "No swim tour stops (SwimTour / SwimTourPoint) in the open scene.", "OK"); return; }
            var shop = Object.FindFirstObjectByType<CoralShop>(FindObjectsInactive.Include);
            var pose = ReefRushFlyer.DefaultStart(first, shop ? shop.transform.position : first.Centre + Vector3.back);
            var go = new GameObject("Reef Rush start - editable");
            go.transform.SetPositionAndRotation(pose.position, pose.rotation);
            go.AddComponent<ReefRushStart>();
            Undo.RegisterCreatedObjectUndo(go, "Add Reef Rush start");
            Selection.activeObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        [MenuItem(Path, true)] static bool CanAdd() => !Application.isPlaying;
    }
}
