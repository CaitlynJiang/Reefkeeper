using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Editor
{
    /// <summary>Bake the source coordinate conversion into meshes, leaving an upright identity root.</summary>
    public static class ReefFeedModelBuilder
    {
        public const string Folder = "Assets/Reefkeeper/Art/Fertilizer/Normalized";
        public const string BoxPath = Folder + "/FeedBox.prefab";
        public const string FramePath = Folder + "/ReplenishFrame.prefab";

        public static void FitGrabCollider(ReefFeedDispenser feed)
        {
            var bounds = new Bounds(); bool found = false;
            foreach (var mesh in feed.visual.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.sharedMesh) continue;
                var local = mesh.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var point = feed.transform.InverseTransformPoint(mesh.transform.TransformPoint(corner));
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                    else bounds.Encapsulate(point);
                }
            }
            if (!found) throw new InvalidOperationException("Feed model has no meshes.");
            var collider = feed.GetComponent<BoxCollider>();
            collider.center = bounds.center; collider.size = bounds.size + Vector3.one * .006f;
        }

        public static GameObject BuildBox(GameObject source, Dictionary<string, Material> materials)
        {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var temporary = new GameObject("Temporary source coordinate bake"); temporary.SetActive(false);
            temporary.transform.localRotation = Quaternion.Euler(0, 180, 0);
            temporary.transform.localScale = Vector3.one * 1.3f;
            var imported = (GameObject)PrefabUtility.InstantiatePrefab(source, temporary.transform);
            var root = new GameObject("FeedBox"); root.SetActive(false);
            try
            {
                var sourceFlap = imported.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Feed_Box_Spout");
                var sourceNozzle = imported.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Feed_Box_Socket");
                var hinge = new GameObject("Feed_Box_Spout").transform; hinge.SetParent(root.transform, false);
                hinge.localPosition = sourceFlap.position;
                // Functional hinge axis only; the user-facing model root remains (0,0,0).
                hinge.localRotation = Quaternion.Euler(0, 180, 0);
                var nozzle = new GameObject("Feed_Box_Socket").transform; nozzle.SetParent(root.transform, false);
                nozzle.localPosition = sourceNozzle.position; nozzle.localRotation = Quaternion.Euler(-90, 0, 0);
                foreach (var filter in imported.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer = filter.GetComponent<MeshRenderer>(); if (!renderer || !filter.sharedMesh) continue;
                    var parent = filter.transform.IsChildOf(sourceFlap) ? hinge : root.transform;
                    var matrix = parent.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                    mesh.name = filter.name;
                    mesh.vertices = mesh.vertices.Select(matrix.MultiplyPoint3x4).ToArray();
                    var normalMatrix = matrix.inverse.transpose;
                    if (mesh.normals.Length > 0) mesh.normals = mesh.normals.Select(n => normalMatrix.MultiplyVector(n).normalized).ToArray();
                    if (mesh.tangents.Length > 0) mesh.tangents = mesh.tangents.Select(t =>
                    {
                        Vector3 direction = matrix.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                        return new Vector4(direction.x, direction.y, direction.z, t.w * Mathf.Sign(matrix.determinant));
                    }).ToArray();
                    if (matrix.determinant < 0) for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var triangles = mesh.GetTriangles(s);
                        for (int i = 0; i < triangles.Length; i += 3) (triangles[i], triangles[i + 2]) = (triangles[i + 2], triangles[i]);
                        mesh.SetTriangles(triangles, s);
                    }
                    mesh.RecalculateBounds();
                    mesh = SaveMesh(mesh, Folder + "/" + filter.name + ".asset");
                    var part = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer)); part.transform.SetParent(parent, false);
                    part.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var output = part.GetComponent<MeshRenderer>();
                    output.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                    output.shadowCastingMode = ShadowCastingMode.Off;
                }
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, BoxPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(temporary); }
        }

        public static GameObject BuildFrame(Material material)
        {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            const float x = .15f, z = .125f, width = .009f, height = .006f;
            var outer = new[] { new Vector3(-x, 0, -z), new Vector3(-x, 0, z), new Vector3(x, 0, z), new Vector3(x, 0, -z) };
            var inner = new[] { new Vector3(-x + width, 0, -z + width), new Vector3(-x + width, 0, z - width),
                new Vector3(x - width, 0, z - width), new Vector3(x - width, 0, -z + width) };
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int start = vertices.Count; vertices.AddRange(new[] { a, b, c, d });
                uv.AddRange(new[] { Vector2.zero, new Vector2(0, Vector3.Distance(a, b) / .1f),
                    new Vector2(Vector3.Distance(b, c) / .1f, Vector3.Distance(a, b) / .1f), new Vector2(Vector3.Distance(b, c) / .1f, 0) });
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            Vector3 up = Vector3.up * height;
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Face(outer[i] + up, outer[j] + up, inner[j] + up, inner[i] + up);
                Face(outer[j], outer[i], inner[i], inner[j]);
                Face(outer[i], outer[j], outer[j] + up, outer[i] + up);
                Face(inner[j], inner[i], inner[i] + up, inner[j] + up);
            }
            var mesh = new Mesh { name = "ReplenishFrame" }; mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh = SaveMesh(mesh, Folder + "/ReplenishFrame.asset");
            var root = new GameObject("Replenish", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                root.GetComponent<MeshFilter>().sharedMesh = mesh; root.GetComponent<MeshRenderer>().sharedMaterial = material;
                return PrefabUtility.SaveAsPrefabAsset(root, FramePath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static Mesh BuildHologramFrame()
        {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            const float x = .09f, z = .065f, width = .008f, height = .025f;
            var outer = new[] { new Vector3(-x, 0, -z), new Vector3(-x, 0, z),
                new Vector3(x, 0, z), new Vector3(x, 0, -z) };
            var inner = outer.Select(v => new Vector3(v.x - Mathf.Sign(v.x) * width, 0,
                v.z - Mathf.Sign(v.z) * width)).ToArray();
            var vertices = new List<Vector3>(); var uv = new List<Vector2>();
            var baseTriangles = new List<int>(); var wallTriangles = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, List<int> triangles)
            {
                int n = vertices.Count; vertices.AddRange(new[] { a, b, c, d });
                uv.AddRange(new[] { ua, ub, uc, ud });
                triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                // Across the base strip, reuse the vinyl shader's soft luminous edge.
                Quad(outer[i], outer[j], inner[j], inner[i], new Vector2(.5f, 0), new Vector2(.5f, 0),
                    new Vector2(.5f, 1), new Vector2(.5f, 1), baseTriangles);
                var a = (outer[i] + inner[i]) * .5f; var b = (outer[j] + inner[j]) * .5f;
                float streaks = Vector3.Distance(a, b) / .018f;
                Quad(a, b, b + Vector3.up * height, a + Vector3.up * height,
                    Vector2.zero, new Vector2(streaks, 0), new Vector2(streaks, 1), Vector2.up, wallTriangles);
            }
            var mesh = new Mesh { name = "Replenish hologram frame", subMeshCount = 2 };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv);
            mesh.SetTriangles(baseTriangles, 0); mesh.SetTriangles(wallTriangles, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return SaveMesh(mesh, Folder + "/ReplenishHologramCompact.asset");
        }

        public static Material HologramBaseMaterial()
        {
            string path = Folder + "/RefillOutline.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Resources.Load<Material>("VinylShop/PlacementRing")) { name = "Refill green outline" };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", new Color(.32f, 1f, .46f, .7f));
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material HologramProjectionMaterial(Material baseMaterial)
        {
            var shader = Shader.Find("Reefkeeper/Refill Projection");
            if (!shader) throw new InvalidOperationException("Refill projection shader has not imported yet.");
            string path = Folder + "/RefillProjection.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(shader) { name = "Refill projection", enableInstancing = true }; AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", baseMaterial.GetColor("_BaseColor"));
            EditorUtility.SetDirty(material);
            return material;
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); UnityEngine.Object.DestroyImmediate(mesh); return existing;
        }
    }
}
