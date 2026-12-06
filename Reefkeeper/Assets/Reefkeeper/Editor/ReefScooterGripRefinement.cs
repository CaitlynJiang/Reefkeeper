using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    /// <summary>Explicit visual-only refinement of the mint ring. Keeps existing grab proxies and dock components.</summary>
    public static class ReefScooterGripRefinement
    {
        const string Folder = "Assets/Reefkeeper/Generated/ScooterPrototype/MintBasket";
        const float WheelRadius = .23f;

        public static void Apply(Transform root, Material orange)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before authoring.");
            if (!root || !orange) throw new ArgumentNullException("Scooter root and orange material are required.");
            var motor = root.GetComponent<ReefScooterPrototype>();
            if (!motor || !motor.leftGrip || !motor.rightGrip) throw new InvalidOperationException("Expected the ring scooter's two existing grips.");
            foreach (var grip in new[] { motor.leftGrip, motor.rightGrip })
            {
                // Do not move the grip root or change its acquisition sphere. Only replace known visuals.
                Hide(grip.transform, "Grip visual");
                Hide(grip.transform, "Rounded grip " + grip.hand);
                var mesh = GripArc(root, grip.transform, grip.hand == 0 ? Mathf.PI : 0);
                PutMesh(grip.transform, "Curved grip " + grip.hand, mesh, AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Leather brown.mat"));
            }

            foreach (var dock in root.GetComponentsInChildren<ReefToolDock>(true))
            {
                bool left = dock.name.Contains("left");
                // Preserve the original storage pose: tools point along scooter +Z.
                // Only the clip visual rolls to hug the outer rim; the snap frame stays unchanged.
                dock.transform.localPosition = new Vector3(left ? -.235f : .235f, .18f, .035f);
                dock.transform.localRotation = Quaternion.identity;
                // Existing 1.25 scale compensates the compact scooter's .8 root scale; preserve it.
                Hide(dock.transform, "Gray pad");
                Hide(dock.transform, "Yellow clip left");
                Hide(dock.transform, "Yellow clip right");
                PutMesh(dock.transform, "Curved orange tool clips", ToolClipsMesh(), orange);
                float roll = Mathf.Atan2(.235f, .18f) * Mathf.Rad2Deg;
                dock.transform.Find("Curved orange tool clips").localRotation = Quaternion.Euler(0, 0, left ? roll : -roll);
                EditorUtility.SetDirty(dock.transform);
            }
        }

        public static string UpdateToolClipMesh()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Stop Play before authoring.");
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"/Curved orange tool clips.asset");
            if(!saved)throw new InvalidOperationException("Author the tool clips first.");
            CopyMesh(ToolClipsMesh(),saved);
            AssetDatabase.SaveAssetIfDirty(saved);
            return "Resized clip mesh to file handle; all dock poses and tolerances preserved.";
        }

        static Mesh ToolClipsMesh()
        {
            var geo=new Geometry();
            // Narrow spine retains the rim contact; cuffs follow the tapered file handle.
            geo.Box(new Vector3(0,-.038f,0),new Vector3(.018f,.022f,.116f));
            Clamp(geo,-.044f,.034f);
            Clamp(geo,.044f,.028f);
            return geo.Mesh("Curved orange tool clips");
        }

        static void Hide(Transform parent, string name)
        {
            var child = parent.Find(name);
            if (child) child.gameObject.SetActive(false);
        }

        static Mesh GripArc(Transform scooter, Transform grip, float centerAngle)
        {
            const int arcs = 16, sides = 12;
            const float halfSpan = 20f * Mathf.Deg2Rad;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int a = 0; a <= arcs; a++)
            {
                float f = a / (float)arcs;
                float theta = centerAngle + Mathf.Lerp(-halfSpan, halfSpan, f);
                var radial = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0);
                // Tapered ends hug the .0184m wheel tube; the center remains comfortable and rounded.
                float radius = Mathf.Lerp(.0215f, .026f, Mathf.Sin(f * Mathf.PI));
                for (int b = 0; b <= sides; b++)
                {
                    float phi = b * Mathf.PI * 2 / sides;
                    var normal = radial * Mathf.Cos(phi) + Vector3.forward * Mathf.Sin(phi);
                    var p = radial * WheelRadius + normal * radius;
                    v.Add(grip.InverseTransformPoint(scooter.TransformPoint(p)));
                    n.Add(grip.InverseTransformDirection(scooter.TransformDirection(normal)).normalized);
                    if (a < arcs && b < sides)
                    {
                        int i = a * (sides + 1) + b, next = i + sides + 1;
                        t.AddRange(new[] { i, next, i + 1, i + 1, next, next + 1 });
                    }
                }
            }
            // Closed end faces. The underlying wheel continues through the sleeve.
            for (int end = 0; end < 2; end++)
            {
                int a = end == 0 ? 0 : arcs;
                float theta = centerAngle + (end == 0 ? -halfSpan : halfSpan);
                var radial = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0);
                var tangent = new Vector3(-Mathf.Sin(theta), Mathf.Cos(theta), 0) * (end == 0 ? -1 : 1);
                int c = v.Count;
                v.Add(grip.InverseTransformPoint(scooter.TransformPoint(radial * WheelRadius)));
                n.Add(grip.InverseTransformDirection(scooter.TransformDirection(tangent)).normalized);
                for (int b = 0; b < sides; b++)
                {
                    int i = a * (sides + 1) + b;
                    if (end == 0) t.AddRange(new[] { c, i + 1, i });
                    else t.AddRange(new[] { c, i, i + 1 });
                }
            }
            var mesh = new Mesh { name = "Curved grip sleeve" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            return mesh;
        }

        static void Clamp(Geometry g, float z, float innerRadius)
        {
            const int segments = 20;
            const float start = 140f, end = 400f, halfDepth = .007f;
            for (int i = 0; i < segments; i++)
            {
                float a = Mathf.Lerp(start, end, i / (float)segments) * Mathf.Deg2Rad;
                float b = Mathf.Lerp(start, end, (i + 1f) / segments) * Mathf.Deg2Rad;
                Vector3 Inner(float p, float depth) => new Vector3(Mathf.Cos(p) * innerRadius, Mathf.Sin(p) * innerRadius, z + depth);
                Vector3 Outer(float p, float depth) => new Vector3(Mathf.Cos(p) * (innerRadius+.005f), Mathf.Sin(p) * (innerRadius+.005f), z + depth);
                g.Quad(Outer(a, -halfDepth), Outer(b, -halfDepth), Outer(b, halfDepth), Outer(a, halfDepth));
                g.Quad(Inner(b, -halfDepth), Inner(a, -halfDepth), Inner(a, halfDepth), Inner(b, halfDepth));
                g.Quad(Inner(a, -halfDepth), Inner(b, -halfDepth), Outer(b, -halfDepth), Outer(a, -halfDepth));
                g.Quad(Outer(a, halfDepth), Outer(b, halfDepth), Inner(b, halfDepth), Inner(a, halfDepth));
                if (i == 0) g.Quad(Inner(a, halfDepth), Inner(a, -halfDepth), Outer(a, -halfDepth), Outer(a, halfDepth));
                if (i == segments - 1) g.Quad(Outer(b, halfDepth), Outer(b, -halfDepth), Inner(b, -halfDepth), Inner(b, halfDepth));
            }
        }

        static void PutMesh(Transform parent, string name, Mesh mesh, Material material)
        {
            string path = Folder + "/" + name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved) { CopyMesh(mesh,saved); AssetDatabase.SaveAssetIfDirty(saved); }
            else { saved = mesh; AssetDatabase.CreateAsset(saved, path); }
            var child = parent.Find(name);
            if (!child) { child = new GameObject(name).transform; child.SetParent(parent, false); }
            child.localPosition = Vector3.zero; child.localRotation = Quaternion.identity; child.localScale = Vector3.one;
            var filter = child.GetComponent<MeshFilter>(); if(!filter)filter=child.gameObject.AddComponent<MeshFilter>(); filter.sharedMesh = saved;
            var renderer = child.GetComponent<MeshRenderer>(); if(!renderer)renderer=child.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            child.gameObject.SetActive(true);
        }

        static void CopyMesh(Mesh source,Mesh saved)
        {
            saved.Clear();saved.vertices=source.vertices;saved.normals=source.normals;saved.triangles=source.triangles;saved.bounds=source.bounds;
            saved.UploadMeshData(false);Object.DestroyImmediate(source);EditorUtility.SetDirty(saved);
        }

        sealed class Geometry
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = vertices.Count; vertices.AddRange(new[] { a, b, c, d });
                indices.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            public void Box(Vector3 p, Vector3 size)
            {
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = p + Vector3.Scale(size * .5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Quad(v[0], v[2], v[3], v[1]); Quad(v[4], v[5], v[7], v[6]);
                Quad(v[0], v[4], v[6], v[2]); Quad(v[1], v[3], v[7], v[5]);
                Quad(v[2], v[6], v[7], v[3]); Quad(v[0], v[1], v[5], v[4]);
            }
            public Mesh Mesh(string name)
            {
                var mesh = new Mesh { name = name }; mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
            }
        }
    }
}
