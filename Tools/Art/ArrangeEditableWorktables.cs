// One-time scene authoring. Plain Transform groups remain editable without runtime placement code.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;

public static class ArrangeEditableWorktables
{
    public static string Main()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || !scene.path.EndsWith("ImmersiveOpening.unity") || scene.isDirty)
            throw new InvalidOperationException("Open the saved ImmersiveOpening scene in Edit mode.");
        var workshop = UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>();
        if (workshop.transform.Find("Tool Table") || workshop.transform.Find("Practice Table"))
            throw new InvalidOperationException("Editable table groups already exist. Adjust their Transforms directly.");
        var table = workshop.transform.Find("Tool rest");
        var bench = workshop.transform.Find("Practice bench");
        var legs = workshop.transform.Find("Tool table legs");
        var oldSupport = workshop.transform.Find("Practice bench support");
        var algae = workshop.transform.Cast<Transform>().Single(t => t.name == "Practice spot / attached algae");
        var fire = workshop.transform.Cast<Transform>().Single(t => t.name == "Practice spot / fire coral");
        var button = workshop.GetComponentInChildren<ReefToolResetButton>(true);
        var leftBoard = GameObject.Find("Targets Whiteboard").transform;
        var rightBoard = GameObject.Find("Tools Whiteboard").transform;
        var seabed = GameObject.Find("REEF / environment/Rippling sand seabed").GetComponent<Collider>();
        if (!table || !bench || !legs || !oldSupport || !algae || !fire || !button || !seabed)
            throw new InvalidOperationException("Expected existing worktable objects are missing.");
        var backup = Path.GetFullPath("../artifacts/whiteboard-2026-11-29/ImmersiveOpening.before-editable-worktables.unity");
        if (!File.Exists(backup)) File.Copy(scene.path, backup);
        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Group worktables and align practice station");
        try
        {
            var toolGroup = Group("Tool Table", workshop.transform, table.position, table.rotation);
            // The artist already placed the tools correctly on the lowered table. Those poses are authoritative.
            PoseHome(workshop.brushHome, workshop.brush.transform);
            PoseHome(workshop.scraperHome, workshop.scraper.transform);
            foreach (var t in new[] { table, legs, button.transform, workshop.brushHome, workshop.scraperHome }) Parent(t, toolGroup);
            var unusedSupport = workshop.transform.Find("Tool rest support");
            if (unusedSupport) Parent(unusedSupport, toolGroup);
            Parent(workshop.brush.transform, workshop.brushHome);
            Parent(workshop.scraper.transform, workshop.scraperHome);

            var practiceGroup = Group("Practice Table", workshop.transform, bench.position, bench.rotation);
            foreach (var t in new[] { bench, algae, fire }) Parent(t, practiceGroup);
            Undo.RecordObject(practiceGroup, "Align practice table surface");
            practiceGroup.position += Vector3.up * (table.GetComponent<Renderer>().bounds.max.y - bench.GetComponent<Renderer>().bounds.max.y);
            Undo.DestroyObjectImmediate(oldSupport.gameObject);
            var practiceLegs = Group("Practice table legs", practiceGroup, practiceGroup.position, practiceGroup.rotation);
            var bounds = bench.GetComponent<Renderer>().bounds;
            var material = bench.GetComponent<Renderer>().sharedMaterial;
            foreach (int side in new[] { -1, 1 }) foreach (int end in new[] { -1, 1 })
            {
                float x = bounds.center.x + side * (bounds.extents.x - .09f);
                float z = bounds.center.z + end * (bounds.extents.z - .06f);
                float bottom = Ground(seabed, x, z) - .012f;
                float top = bounds.min.y;
                var leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(leg, "Add practice table leg");
                leg.name = (side < 0 ? "Left" : "Right") + (end < 0 ? " front leg" : " rear leg");
                leg.transform.SetParent(practiceLegs, false);
                leg.transform.SetPositionAndRotation(new Vector3(x, (bottom + top) * .5f, z), Quaternion.identity);
                leg.transform.localScale = new Vector3(.04f, top - bottom, .04f);
                leg.GetComponent<Renderer>().sharedMaterial = material;
            }

            Undo.RecordObject(leftBoard, "Align whiteboard height");
            leftBoard.position += Vector3.up * (rightBoard.Find("Board/WoodFrame").GetComponent<Renderer>().bounds.center.y - leftBoard.Find("Board/WoodFrame").GetComponent<Renderer>().bounds.center.y);
            PrefabUtility.RecordPrefabInstancePropertyModifications(leftBoard);
            FitBoardFeet(leftBoard, seabed);
            Physics.SyncTransforms();
            VerifyGroup(toolGroup, new[] { table, button.transform, workshop.brushHome, workshop.scraperHome, workshop.brush.transform, workshop.scraper.transform });
            VerifyGroup(practiceGroup, new[] { bench, algae, fire, practiceLegs });
            if (Vector3.Distance(workshop.brushHome.position, workshop.brush.transform.position) > .0001f ||
                Vector3.Distance(workshop.scraperHome.position, workshop.scraper.transform.position) > .0001f)
                throw new InvalidOperationException("Home pose does not match resting tool.");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save editable tables.");
            Undo.CollapseUndoOperations(undo);
            Selection.activeGameObject = toolGroup.gameObject;
            return "Saved: Tool Table groups tabletop, legs, button and tool home anchors; resting tools are anchor children. Existing right table placement preserved. Left tabletop and whiteboard aligned to right; four 12-triangle legs fitted to seabed. Translation/rotation follow checks passed; both homes match tools.";
        }
        catch { Undo.RevertAllDownToGroup(undo); throw; }
    }

    static Transform Group(string name, Transform parent, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create editable table group");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, rotation);
        return go.transform;
    }
    static void Parent(Transform child, Transform parent)
    {
        Undo.SetTransformParent(child, parent, "Group table parts");
        PrefabUtility.RecordPrefabInstancePropertyModifications(child);
    }
    static void PoseHome(Transform home, Transform tool)
    {
        Undo.RecordObject(home, "Sync reset pose to artist placement");
        home.SetPositionAndRotation(tool.position, tool.rotation);
    }
    static float Ground(Collider seabed, float x, float z)
    {
        if (!seabed.Raycast(new Ray(new Vector3(x, 4, z), Vector3.down), out var hit, 12))
            throw new InvalidOperationException("No seabed under support.");
        return hit.point.y;
    }
    static void FitBoardFeet(Transform board, Collider seabed)
    {
        foreach (var name in new[] { "LeftLeg", "RightLeg", "RearLeg" })
        {
            var leg = board.Find("Stand/" + name);
            var mesh = leg.GetComponentInChildren<MeshFilter>();
            var points = mesh.sharedMesh.vertices.Select(v => mesh.transform.TransformPoint(v)).ToArray();
            float min = points.Min(v => v.y), max = points.Max(v => v.y);
            var foot = points.Where(v => v.y < min + .018f).ToArray();
            float target = Ground(seabed, foot.Average(v => v.x), foot.Average(v => v.z)) - .006f;
            Undo.RecordObject(leg, "Fit whiteboard foot to seabed");
            var scale = leg.localScale; scale.y *= (max - target) / (max - min); leg.localScale = scale;
            leg.position += Vector3.up * (max - mesh.sharedMesh.vertices.Max(v => mesh.transform.TransformPoint(v).y));
            PrefabUtility.RecordPrefabInstancePropertyModifications(leg);
        }
    }
    static void VerifyGroup(Transform group, Transform[] children)
    {
        var position = group.position; var rotation = group.rotation;
        var locals = children.Select(t => group.InverseTransformPoint(t.position)).ToArray();
        var rotations = children.Select(t => Quaternion.Inverse(group.rotation) * t.rotation).ToArray();
        try
        {
            group.SetPositionAndRotation(position + new Vector3(.12f, -.08f, .06f), Quaternion.Euler(0, 17, 0) * rotation);
            for (int i = 0; i < children.Length; i++)
                if (Vector3.Distance(children[i].position, group.TransformPoint(locals[i])) > .0001f || Quaternion.Angle(children[i].rotation, group.rotation * rotations[i]) > .02f)
                    throw new InvalidOperationException("Table movement did not carry " + children[i].name);
        }
        finally { group.SetPositionAndRotation(position, rotation); Physics.SyncTransforms(); }
    }
}
