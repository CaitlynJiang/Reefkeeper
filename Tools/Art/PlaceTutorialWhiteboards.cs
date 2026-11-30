// One-time scene authoring only. Existing board instances are never repositioned.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class PlaceTutorialWhiteboards
{
    const string PrefabPath = "Assets/Reefkeeper/Prefabs/Props/WoodenWhiteboard.prefab";
    const string GroupName = "Tutorial Whiteboards";

    public static string Main()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || !scene.path.EndsWith("ImmersiveOpening.unity"))
            throw new InvalidOperationException("Open ImmersiveOpening in Edit Mode first.");
        if (scene.isDirty) throw new InvalidOperationException("Preserve existing unsaved scene work before placing props.");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (!prefab || !prefab.transform.Find("Stand/LeftLeg"))
            throw new InvalidOperationException("Import the floor-standing whiteboard first.");
        var seabed = GameObject.Find("REEF / environment/Rippling sand seabed").GetComponent<Collider>();
        Physics.SyncTransforms();
        var backup = Path.GetFullPath("../artifacts/whiteboard-2026-11-29/ImmersiveOpening.before-floor-boards.unity");
        if (!File.Exists(backup)) File.Copy(scene.path, backup);
        var group = GameObject.Find(GroupName);
        if (!group)
        {
            group = new GameObject(GroupName);
            Undo.RegisterCreatedObjectUndo(group, "Place tutorial whiteboards");
        }
        int added = 0;
        added += Place(prefab, group.transform, seabed, "Targets Whiteboard", -.80f, -13.08f);
        added += Place(prefab, group.transform, seabed, "Tools Whiteboard", .68f, -13.08f);
        if (added > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Scene could not be saved.");
        }
        Selection.activeGameObject = group;
        return added + " floor-standing prefab instances placed behind the tables. Each instance and leg is editable. Existing instances untouched.";
    }

    static int Place(GameObject prefab, Transform parent, Collider seabed, string name, float x, float z)
    {
        if (parent.Find(name)) return 0;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Undo.RegisterCreatedObjectUndo(instance, "Place " + name);
        instance.name = name;
        instance.transform.SetPositionAndRotation(new Vector3(x, Ground(seabed, x, z), z), Quaternion.identity);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        foreach (var legName in new[] { "LeftLeg", "RightLeg", "RearLeg" })
        {
            // Serialized Transform overrides fit each foot to the uneven seabed once.
            // No runtime fitter can overwrite a later manual placement.
            var leg = instance.transform.Find("Stand/" + legName);
            var filter = leg.GetComponentInChildren<MeshFilter>();
            var points = filter.sharedMesh.vertices.Select(v => filter.transform.TransformPoint(v)).ToArray();
            float min = points.Min(v=>v.y), max = points.Max(v=>v.y);
            var bottom = points.Where(v=>v.y < min + .018f).ToArray();
            float footX = bottom.Average(v=>v.x), footZ = bottom.Average(v=>v.z);
            float targetY = Ground(seabed, footX, footZ) - .006f;
            var scale = leg.localScale;
            scale.y *= (max - targetY) / (max - min);
            leg.localScale = scale;
            float newTop = filter.sharedMesh.vertices.Max(v=>filter.transform.TransformPoint(v).y);
            leg.position += Vector3.up * (max - newTop);
            PrefabUtility.RecordPrefabInstancePropertyModifications(leg);
        }
        return 1;
    }

    static float Ground(Collider seabed, float x, float z)
    {
        if (!seabed.Raycast(new Ray(new Vector3(x, 4, z), Vector3.down), out var hit, 12))
            throw new InvalidOperationException("No seabed under whiteboard footprint.");
        return hit.point.y;
    }
}
