using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Mucus
{
    /// <summary>Whitebox drawing: jelly blobs, a stretchy tube, and soft halos batched in one mesh.</summary>
    public static class MucusVisuals
    {
        static Mesh sphere;
        public static Material NewMaterial() => new Material(Resources.Load<Shader>("Mucus/Mucus"));

        public static Transform Blob(string name, Transform parent, Material material)
        {
            if (!sphere)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere = temp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(temp);
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = sphere;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }
    }

    /// <summary>A tube through world-space points with a radius each.</summary>
    public sealed class MucusTube
    {
        const int Sides = 8;
        readonly Mesh mesh = new Mesh();
        readonly MeshRenderer renderer;
        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<int> triangles = new List<int>();

        public MucusTube(string name, Material material)
        {
            mesh.MarkDynamic();
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.enabled = false;
        }

        public void Hide() { if (renderer) renderer.enabled = false; }
        public void Dispose() { if (renderer) Object.Destroy(renderer.gameObject); Object.Destroy(mesh); }

        public void Draw(IReadOnlyList<Vector3> points, IReadOnlyList<float> radii)
        {
            vertices.Clear(); normals.Clear(); triangles.Clear();
            for (int i = 0; i < points.Count; i++)
            {
                var dir = (points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                var side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var up = Vector3.Cross(side, dir);
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * Mathf.PI * 2f / Sides;
                    var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    vertices.Add(points[i] + n * radii[i]);
                    normals.Add(n);
                    if (i == 0) continue;
                    int v = i * Sides + s, w = i * Sides + (s + 1) % Sides;
                    triangles.Add(v - Sides); triangles.Add(v); triangles.Add(w);
                    triangles.Add(v - Sides); triangles.Add(w); triangles.Add(w - Sides);
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(triangles, 0);
            renderer.enabled = true;
        }
    }

    /// <summary>Soft additive dots, using the same halo shader as the glowing coral.</summary>
    public sealed class MucusHalos
    {
        readonly Mesh mesh = new Mesh();
        readonly List<Vector3> vertices = new List<Vector3>(), corners = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        public MucusHalos()
        {
            mesh.MarkDynamic();
            var go = new GameObject("Mucus halos");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = new Material(Resources.Load<Shader>("CoralGlow/GlowHalo"));
            holder = go;
        }

        /// <summary>True if the last frame drew something.</summary>
        public bool Any { get; private set; }
        public void Dispose() { if (holder) { Object.Destroy(holder.GetComponent<MeshRenderer>().sharedMaterial); Object.Destroy(holder); } Object.Destroy(mesh); }
        readonly GameObject holder;

        public void Begin() { vertices.Clear(); corners.Clear(); colors.Clear(); triangles.Clear(); }

        public void Add(Vector3 centre, float radius, Color color, float strength)
        {
            var c = color.linear * strength; c.a = 0;
            int start = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(centre);
                corners.Add(new Vector3(i == 1 || i == 2 ? 1 : -1, i >= 2 ? 1 : -1, radius));
                colors.Add(c);
            }
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
            triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
        }

        public void End()
        {
            Any = vertices.Count > 0;
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0, corners); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
        }
    }
}
