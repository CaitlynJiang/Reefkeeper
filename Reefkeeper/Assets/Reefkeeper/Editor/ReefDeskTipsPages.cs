using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    /// <summary>
    /// Makes the slate's left page a second leaf that turns to the right on the centre rings.
    /// Its reverse is the Controls page; the new sheet under it is the Diving tips page.
    /// The two leaves block each other while turned, and their tabs sit at different heights
    /// (right leaf high, left leaf low) so they never overlap on either edge.
    /// Placeholder art for now: Textures/DeskGuide/Guide_Controls.png and Guide_DivingTips.png.
    /// </summary>
    [InitializeOnLoad]
    public static class ReefDeskTipsPages
    {
        const string Textures = "Assets/Reefkeeper/Textures/DeskGuide/";
        const string LeftPage = "Left fixed PVC page";
        const string RightHinge = "Page hinge - pinch to flip";
        const string LeftHinge = "Left page hinge - pinch to flip";
        const string Back = "Controls - back of left leaf";
        const string Under = "Tips left fixed PVC page";
        const string Tab = "Left page tab - pinch to turn";
        // Height of the left leaf's tab; the right leaf's tab is at +.092, both .075 tall.
        const float TabY = -.092f;
        // The sheet under the left leaf sits this far behind it so they never z-fight.
        const float UnderDepth = .009f;

        static ReefDeskTipsPages()
        {
            // Add the pages once when the worktable scene is open without them; save the scene to keep them.
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying) return;
                var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
                var root = desk ? desk.transform.Find("Dive slate - editable") : null;
                if (root && root.Find(RightHinge) && !root.Find(LeftHinge)) Apply(false);
            };
        }

        [MenuItem("Reefkeeper/Art/Apply slate Controls and Tips pages")]
        public static void ApplyFromMenu() => Apply(true);

        public static void Apply(bool save)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before editing slate pages.");
            if (!AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Guide_Controls.png") ||
                !AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Guide_DivingTips.png")) return;
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            var root = desk ? desk.transform.Find("Dive slate - editable") : null;
            var rightHinge = root ? root.Find(RightHinge) : null;
            var right = rightHinge ? rightHinge.GetComponent<ReefDeskPage>() : null;
            var page = root ? root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == LeftPage) : null;
            if (!right || !page) throw new InvalidOperationException("The ring-bound worktable slate is missing.");
            Undo.RegisterFullObjectHierarchyUndo(root.gameObject, "Add Controls and Tips slate pages");

            var hinge = root.Find(LeftHinge);
            if (!hinge)
            {
                hinge = new GameObject(LeftHinge).transform;
                Undo.RegisterCreatedObjectUndo(hinge.gameObject, "Add Controls and Tips slate pages");
                hinge.SetParent(root, false);
            }
            // Same ring axis as the right leaf.
            hinge.localPosition = rightHinge.localPosition;
            hinge.localRotation = Quaternion.identity;
            rightHinge.localRotation = Quaternion.identity;
            hinge.SetSiblingIndex(rightHinge.GetSiblingIndex() + 1);
            if (page.transform.parent != hinge) page.transform.SetParent(hinge, true);

            foreach (var old in new[] { page.transform.Find(Back), page.transform.Find(Tab), root.Find(Under) })
                if (old) Undo.DestroyObjectImmediate(old.gameObject);

            var turn = hinge.GetComponent<ReefDeskPage>();
            if (!turn) turn = hinge.gameObject.AddComponent<ReefDeskPage>();
            turn.hinge = hinge;
            // Negative: the left leaf swings toward the player and lands on the right.
            turn.turnAngle = -180;
            turn.colliders.Clear();
            var bounds = page.sharedMesh.bounds;
            var collider = page.GetComponent<BoxCollider>();
            if (!collider) collider = page.gameObject.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            turn.colliders.Add(collider);

            var controls = ReefDeskCruiserPages.ArtMaterial("Guide_Controls", "DeskGuide_Controls");
            var tips = ReefDeskCruiserPages.ArtMaterial("Guide_DivingTips", "DeskGuide_DivingTips");
            ReefDeskCruiserPages.Art(page.transform, Back, bounds, controls, true);

            var under = new GameObject(Under, typeof(MeshFilter), typeof(MeshRenderer));
            Undo.RegisterCreatedObjectUndo(under, "Add Controls and Tips slate pages");
            under.transform.SetParent(root, false);
            under.transform.localPosition = root.InverseTransformPoint(page.transform.position) + new Vector3(0, 0, UnderDepth);
            under.transform.localRotation = Quaternion.Inverse(root.rotation) * page.transform.rotation;
            under.GetComponent<MeshFilter>().sharedMesh = page.sharedMesh;
            under.GetComponent<MeshRenderer>().sharedMaterial = page.GetComponent<MeshRenderer>().sharedMaterial;
            ReefDeskCruiserPages.Art(under.transform, "Diving tips - editable", bounds, tips, false);

            ReefDeskCruiserPages.BuildTab(page.transform, turn, Tab, new Vector3(bounds.min.x - .012f, TabY, bounds.center.z), true, true);

            // A leaf lying over the other stack would be swept through, so each waits for the other.
            turn.blockedBy = new[] { right };
            right.blockedBy = new[] { turn };
            EditorUtility.SetDirty(turn);
            EditorUtility.SetDirty(right);
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
            AssetDatabase.SaveAssets();
            if (save) EditorSceneManager.SaveScene(desk.gameObject.scene);
        }
    }
}
