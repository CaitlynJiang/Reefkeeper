using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Reefkeeper.Corals;

namespace Reefkeeper.Editor
{
    public static class ReefFeedShopBuilder
    {
        [MenuItem("Reefkeeper/Fertilizer/Arrange disposable boxes on counter")]
        public static void Apply()
        {
            if (Application.isPlaying) throw new System.InvalidOperationException("Stop Play mode first.");
            var station = Object.FindFirstObjectByType<ReefFeedRefill>(FindObjectsInactive.Include);
            var shop = Object.FindFirstObjectByType<CoralShop>();
            if (!station || !station.dispenser || !shop) throw new System.InvalidOperationException("Missing fertilizer station or shop.");
            var old = station.transform.Find("Counter stock seats (editable)");
            if (old) throw new System.InvalidOperationException("Stock seats already exist; edit their transforms directly.");
            Undo.RegisterFullObjectHierarchyUndo(station.gameObject, "Arrange fertilizer shop");
            var feed = station.dispenser;
            feed.shopOutlineMaterial = shop.outline;
            var row = new GameObject("Counter stock seats (editable)").transform;
            row.SetParent(station.transform, false);
            row.SetPositionAndRotation(feed.transform.position, feed.transform.rotation);
            station.saleSeats = new Transform[3];
            station.editPreviews = new GameObject[3];
            var along = Vector3.ProjectOnPlane(shop.transform.right, Vector3.up).normalized;
            for (int i = 0; i < 3; i++)
            {
                var slot = new GameObject("Sale seat " + (i + 1) + " - move me").transform;
                slot.SetParent(row, false);
                slot.SetPositionAndRotation(feed.transform.position + along * (.29f * i), feed.transform.rotation);
                // Conform to the authored, slightly tilted tabletop without changing its geometry.
                var table = shop.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c.name == "Stall");
                if (table && table.Raycast(new Ray(slot.position + Vector3.up * .25f, Vector3.down), out var hit, .6f))
                    slot.position = new Vector3(slot.position.x, hit.point.y + .008f, slot.position.z);
                station.saleSeats[i] = slot;
                var preview = new GameObject("Edit preview - hidden in Play");
                preview.transform.SetParent(slot, false);
                preview.transform.localScale = feed.transform.lossyScale;
                Object.Instantiate(feed.visual.gameObject, preview.transform);
                station.editPreviews[i] = preview;
            }
            station.price = 5;
            // The three previews show the layout in Edit mode; the free runtime box is offered later.
            feed.gameObject.SetActive(false);
            // The replacement boxes use the original sparkle, but no longer need an empty-box frame.
            if (station.placementRing) station.placementRing.enabled = false;
            var progress = shop.GetComponent<LuckyCatProgress>();
            if (progress)
            {
                progress.fertilizerGiftLine = "A little gift: coral food! Your first box is on the house. Come back for more anytime!";
                progress.fertilizerRefillLine = "Coral food is 5 scallops a box. Happy corals start with a good meal!";
                EditorUtility.SetDirty(progress);
            }
            EditorUtility.SetDirty(feed);
            EditorUtility.SetDirty(station);
            EditorSceneManager.MarkSceneDirty(station.gameObject.scene);
            EditorSceneManager.SaveScene(station.gameObject.scene);
        }
    }
}
