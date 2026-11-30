// One-time authoring helper. Run with Pipeline:
// script run --file ../Tools/Art/BuildWhiteboardPrefab.cs
// Creates assets only. Does not add objects to or save the current scene.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildWhiteboardPrefab
{
    const string Root = "Assets/Reefkeeper/";
    const string ModelPath = Root + "Meshes/Whiteboard/WoodenWhiteboard.fbx";
    const string MaterialPath = Root + "Materials/Whiteboard";
    const string PrefabPath = Root + "Prefabs/Props/WoodenWhiteboard.prefab";

    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        if (File.Exists(PrefabPath))
            throw new InvalidOperationException("Prefab already exists. Edit it in the Inspector; do not overwrite artist edits.");
        Directory.CreateDirectory(MaterialPath);
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        AssetDatabase.Refresh();
        var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (!importer) throw new InvalidOperationException("BuildWoodenWhiteboard.py must export the FBX first.");
        importer.globalScale = 1;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.isReadable = false;
        importer.addCollider = false;
        importer.SaveAndReimport();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var model = UnityEngine.Object.Instantiate(source);
        model.name = "Whiteboard authoring import";
        var result = new GameObject("WoodenWhiteboard");
        try
        {
            var face = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "ArtworkFace");
            var normal = face.transform.TransformDirection(face.sharedMesh.normals[0]);
            if (Mathf.Abs(Vector3.Dot(normal, Vector3.forward)) < .98f)
                throw new InvalidOperationException("Imported face is not vertical. Check FBX axes.");
            if (Vector3.Dot(normal, Vector3.forward) > 0)
                model.transform.rotation = Quaternion.Euler(0, 180, 0) * model.transform.rotation;

            // Native Unity groups have ordinary XYZ axes even though imported FBX meshes
            // retain Blender's axis conversion. This makes group scale Y mean height.
            foreach (var groupName in new[] { "Board", "Stand" })
            {
                var group = model.GetComponentsInChildren<Transform>().Single(t => t.name == groupName);
                var nativeGroup = new GameObject(groupName).transform;
                nativeGroup.SetParent(result.transform, false);
                foreach (var child in group.Cast<Transform>().ToArray()) child.SetParent(nativeGroup, true);
            }
            // Separate leg handles use native XYZ axes too, so local Y scale adjusts
            // vertical height without requiring the artist to understand FBX axes.
            var stand = result.transform.Find("Stand");
            foreach (var legName in new[] { "LeftLeg", "RightLeg", "RearLeg" })
            {
                var mesh = stand.Find(legName);
                var handle = new GameObject(legName).transform;
                handle.SetParent(stand, false);
                handle.position = mesh.GetComponent<Renderer>().bounds.center;
                mesh.SetParent(handle, true);
                mesh.name = "Mesh";
            }
            var honey = MakeMaterial("WoodHoney", new Color(.5271151f, .2307401f, .0843762f).gamma);
            var shade = MakeMaterial("WoodShade", new Color(.2961383f, .1169707f, .0466651f).gamma);
            var panelColor = new Color(.89f, .89f, .82f).gamma;
            var backing = MakeMaterial("BoardBacking", panelColor);
            var artwork = MakeMaterial("BoardArtwork", panelColor);
            foreach (var renderer in result.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = renderer.name == "ArtworkFace" ? artwork
                    : renderer.name == "PanelBacking" ? backing
                    : renderer.transform.IsChildOf(result.transform.Find("Stand")) ? shade : honey;
                renderer.shadowCastingMode = renderer.name == "ArtworkFace" ? ShadowCastingMode.Off : ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            var bounds = result.GetComponentsInChildren<Renderer>().Select(r => r.bounds).ToArray();
            var all = bounds[0];
            foreach (var bound in bounds.Skip(1)) all.Encapsulate(bound);
            // Origin is the ground contact plane; both groups remain independently editable.
            foreach (Transform group in result.transform)
                group.position -= Vector3.up * all.min.y;
            int triangles = result.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.triangles.Length / 3);
            if (triangles > 1000 || Mathf.Abs(all.size.x - .90f) > .025f || Mathf.Abs(all.size.y - 1.65f) > .025f)
                throw new InvalidOperationException("Unexpected imported dimensions or polygon count: " + all.size + ", " + triangles);
            PrefabUtility.SaveAsPrefabAsset(result, PrefabPath);
            return "Whiteboard prefab authored. " + triangles + " triangles; "
                + result.GetComponentsInChildren<MeshRenderer>().Length + " renderers; dimensions " + all.size
                + "; front -Z; blank artwork face 0.810 x 0.490 m, aspect 81:49. " + PrefabPath;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(model);
            UnityEngine.Object.DestroyImmediate(result);
        }
    }

    static Material MakeMaterial(string name, Color color)
    {
        string path = MaterialPath + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material) return material; // Preserve artist changes.
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        if (!shader) throw new InvalidOperationException("URP Simple Lit shader unavailable.");
        material = new Material(shader) { name = name, enableInstancing = true };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Surface", 0);
        material.SetFloat("_Smoothness", .08f);
        material.SetColor("_SpecColor", new Color(.08f, .08f, .08f, 1));
        material.SetFloat("_Cull", 2);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
