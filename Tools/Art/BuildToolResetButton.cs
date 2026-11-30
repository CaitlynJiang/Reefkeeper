// One-time asset authoring only. Run through Unity Pipeline script run.
// Does not place objects or save a scene; its workshop reference is assigned on the scene instance.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Reefkeeper;

public static class BuildToolResetButton
{
    const string Folder = "Assets/Reefkeeper/Generated/ToolResetButton";
    const string Prefab = "Assets/Reefkeeper/Prefabs/Props/ToolResetButton.prefab";
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run in edit mode.");
        if (File.Exists(Prefab)) throw new InvalidOperationException("Prefab already exists; preserve artist changes.");
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(Path.GetDirectoryName(Prefab));
        AssetDatabase.Refresh();
        var wood = Mat("Wood", new Color(.5271151f, .2307401f, .0843762f).gamma);
        var teal = Mat("Collar", new Color(.13f, .29f, .29f));
        var yellow = Mat("Cap", new Color(.98f, .73f, .28f));
        var ink = Mat("Arrow", new Color(.19f, .30f, .30f));
        var root = new GameObject("ToolResetButton");
        try
        {
            var baseGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseGo.name = "Wood base";
            baseGo.transform.SetParent(root.transform, false);
            baseGo.transform.localPosition = new Vector3(0, .019f, 0);
            baseGo.transform.localScale = new Vector3(.22f, .038f, .20f);
            baseGo.GetComponent<Renderer>().sharedMaterial = wood;
            var collar = Part("Collar", root.transform, Cylinder("Collar", .087f, .012f), teal, new Vector3(0,.044f,0));
            var cap = Part("Press cap", root.transform, Cylinder("Cap", .075f, .032f), yellow, new Vector3(0,.065f,0));
            var hit = cap.AddComponent<BoxCollider>();
            hit.size = new Vector3(.15f, .032f, .15f);
            var arrow = Part("Recall arrow", cap.transform, Arrow(), ink, new Vector3(0,.0165f,0));
            arrow.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var button = root.AddComponent<ReefToolResetButton>();
            button.cap = cap.transform;
            button.capRenderer = cap.GetComponent<Renderer>();
            button.pressSurface = hit;
            button.colliders.Clear();
            button.colliders.Add(hit);
            button.surfaceHeight = .081f;
            button.pressRadius = .075f;
            button.pressTravel = .012f;
            button.selectMode = UnityEngine.XR.Interaction.Toolkit.Interactables.InteractableSelectMode.Single;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            PrefabUtility.SaveAsPrefabAsset(root, Prefab);
            int triangles = 0;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>()) triangles += filter.sharedMesh.triangles.Length / 3;
            return "Physical tool reset button: " + triangles + " triangles, four opaque renderers, .22 x .0815 x .20m, bottom origin. " + Prefab;
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static GameObject Part(string name, Transform parent, Mesh mesh, Material material, Vector3 position)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    static Material Mat(string name, Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit")) { name = name, enableInstancing = true };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", .1f);
        material.SetFloat("_Surface", 0);
        material.SetColor("_SpecColor", new Color(.08f,.08f,.08f));
        AssetDatabase.CreateAsset(material, Folder + "/" + name + ".mat");
        return material;
    }

    static Mesh Cylinder(string name, float radius, float height)
    {
        const int n = 16;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2 / n;
            vertices.Add(new Vector3(Mathf.Cos(a)*radius, -height/2, Mathf.Sin(a)*radius));
            vertices.Add(new Vector3(Mathf.Cos(a)*radius, height/2, Mathf.Sin(a)*radius));
        }
        vertices.Add(Vector3.down * height/2);
        vertices.Add(Vector3.up * height/2);
        for (int i = 0; i < n; i++)
        {
            int a = i*2, b = ((i+1)%n)*2;
            triangles.AddRange(new[] { a,a+1,b, b,a+1,b+1, n*2,a,b, n*2+1,b+1,a+1 });
        }
        return SaveMesh(name, vertices, triangles);
    }

    static Mesh Arrow()
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        const int segments = 12;
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Lerp(35, 310, i/(float)segments) * Mathf.Deg2Rad;
            vertices.Add(new Vector3(Mathf.Cos(a)*.031f, 0, Mathf.Sin(a)*.031f));
            vertices.Add(new Vector3(Mathf.Cos(a)*.047f, 0, Mathf.Sin(a)*.047f));
            if (i < segments) { int k=i*2; triangles.AddRange(new[] { k,k+2,k+1, k+1,k+2,k+3 }); }
        }
        int j=vertices.Count;
        float end=310*Mathf.Deg2Rad;
        var center=new Vector3(Mathf.Cos(end)*.039f,0,Mathf.Sin(end)*.039f);
        var radial=new Vector3(Mathf.Cos(end),0,Mathf.Sin(end));
        var tangent=new Vector3(-Mathf.Sin(end),0,Mathf.Cos(end));
        vertices.Add(center+radial*.019f-tangent*.005f);
        vertices.Add(center-radial*.019f-tangent*.005f);
        vertices.Add(center+tangent*.024f);
        triangles.AddRange(new[] { j,j+1,j+2 });
        return SaveMesh("RecallArrow", vertices, triangles);
    }

    static Mesh SaveMesh(string name,List<Vector3> vertices,List<int> triangles)
    {
        var mesh=new Mesh { name=name };
        mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,Folder+"/"+name+".asset");return mesh;
    }
}
