using System.Collections.Generic;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.EditorTools
{
    /// <summary>
    /// Adds "Night lights" to the cat stall in the open scene. Copies the lantern glass and the paper
    /// lamps out of the stall model (they are separate shells in the mesh) into a small mesh that glows,
    /// plus a mesh of halos. Kept as a scene child so rebuilding CatStall.prefab doesn't remove it.
    /// </summary>
    public static class CatStallNightLightsBuilder
    {
        const string ChildName = "Night lights 夜间灯光";
        const string MeshDir = "Assets/Reefkeeper/Meshes/CatShop";
        const string MaterialDir = "Assets/Reefkeeper/Materials/CatShop";
        const float Swell = 0.0015f;

        // Stall model space: x to the left post, -y to the customer, z up (metres).
        static readonly Vector3 Lantern = new Vector3(1.2f, -0.42f, 1.82f);
        static readonly Vector3[] PaperLamps =
        {
            new Vector3(0.705f, -0.48f, 1.773f), new Vector3(0.47f, -0.48f, 1.709f), new Vector3(0.235f, -0.48f, 1.665f),
            new Vector3(0f, -0.48f, 1.65f), new Vector3(-0.235f, -0.48f, 1.665f), new Vector3(-0.47f, -0.48f, 1.709f),
            new Vector3(-0.705f, -0.48f, 1.773f),
        };

        [MenuItem("Reefkeeper/Shop/Build cat stall night lights - 猫店铺夜间灯光")]
        public static void Build()
        {
            var body = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(f => f.name == "Stall" && f.transform.parent && f.transform.parent.name == "CatStall");
            if (!body) { Debug.LogError("[ShopLights] No CatStall in the open scene."); return; }

            var root = body.transform.parent;
            var old = root.Find(ChildName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(ChildName).transform;
            group.SetParent(root, false);
            // Same frame as the stall model, so its coordinates can be used as they are.
            group.SetPositionAndRotation(body.transform.position, body.transform.rotation);
            group.localScale = body.transform.localScale;

            var bulbs = Part(group, "Bulbs", SaveMesh(ExtractShells(body.sharedMesh), "Stall_NightBulbs"), BulbMaterial(body));
            var halos = Part(group, "Halos", SaveMesh(HaloMesh(), "Stall_NightHalos"), HaloMaterial());

            var lights = group.gameObject.AddComponent<ShopNightLights>();
            lights.bulbs = bulbs;
            lights.halos = halos;
            lights.lamps = new[]
            {
                Lamp(group, "Counter lamp", new Vector3(0.15f, -0.55f, 1.78f), 3.2f, 2.0f, 0.02f),
                Lamp(group, "Lantern lamp", Lantern, 3.6f, 2.1f, 0.10f),
                Lamp(group, "Cart lamp", new Vector3(-1.45f, -0.65f, 1.75f), 3.2f, 1.9f, 0.02f),
            };

            var plain = new GameObject("Plain light (URP materials)").AddComponent<Light>();
            plain.transform.SetParent(group, false);
            plain.transform.localPosition = new Vector3(0f, -0.75f, 1.8f);
            plain.type = LightType.Point;
            plain.range = 4.5f;
            plain.shadows = LightShadows.None;
            plain.enabled = false;
            lights.plainLight = plain;

            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[ShopLights] Night lights added to " + root.name);
        }

        static ShopNightLights.Lamp Lamp(Transform parent, string name, Vector3 at, float reach, float strength, float flicker)
        {
            var point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = at;
            return new ShopNightLights.Lamp { point = point, reach = reach, strength = strength, flicker = flicker };
        }

        static Renderer Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>The connected shells whose centre is a lamp, pushed out a little along their normals.</summary>
        static Mesh ExtractShells(Mesh source)
        {
            using var dataArray = MeshUtility.AcquireReadOnlyMeshData(source);
            var data = dataArray[0];
            int n = data.vertexCount;
            var positions = new NativeArray<Vector3>(n, Allocator.Temp);
            var normals = new NativeArray<Vector3>(n, Allocator.Temp);
            var uvs = new NativeArray<Vector2>(n, Allocator.Temp);
            data.GetVertices(positions);
            data.GetNormals(normals);
            data.GetUVs(0, uvs);
            // The outline shares the vertices of submesh 0.
            var sub = data.GetSubMesh(0);
            var indices = new NativeArray<int>(sub.indexCount, Allocator.Temp);
            data.GetIndices(indices, 0);

            // Seams split vertices, so shells are joined by position.
            var ids = new Dictionary<Vector3Int, int>();
            var shell = new int[n];
            var parent = new List<int>();
            for (int i = 0; i < n; i++)
            {
                var key = Vector3Int.RoundToInt(positions[i] * 20000f);
                if (!ids.TryGetValue(key, out int id)) { id = parent.Count; ids[key] = id; parent.Add(id); }
                shell[i] = id;
            }
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            for (int i = 0; i < indices.Length; i += 3)
            {
                parent[Find(shell[indices[i]])] = Find(shell[indices[i + 1]]);
                parent[Find(shell[indices[i + 1]])] = Find(shell[indices[i + 2]]);
            }
            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int s = Find(shell[i]);
                if (bounds.TryGetValue(s, out var b)) { b.Encapsulate(positions[i]); bounds[s] = b; }
                else bounds[s] = new Bounds(positions[i], Vector3.zero);
            }
            var wanted = new HashSet<int>();
            foreach (var lamp in PaperLamps.Append(Lantern))
                foreach (var kv in bounds)
                    if ((kv.Value.center - lamp).sqrMagnitude < 0.01f * 0.01f && kv.Value.size.magnitude < 0.3f) wanted.Add(kv.Key);
            if (wanted.Count != PaperLamps.Length + 1)
                Debug.LogWarning($"[ShopLights] Found {wanted.Count} lamp shells in the stall model, expected {PaperLamps.Length + 1}.");

            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            var map = new Dictionary<int, int>();
            foreach (int i in indices)
            {
                if (!wanted.Contains(Find(shell[i]))) continue;
                if (!map.TryGetValue(i, out int m))
                {
                    map[i] = m = verts.Count;
                    verts.Add(positions[i] + normals[i] * Swell);
                    norms.Add(normals[i]);
                    uv.Add(uvs[i]);
                }
                tris.Add(m);
            }
            var mesh = new Mesh();
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Quads for the Glow Halo shader: centre in the position, corner and radius in UV0.</summary>
        static Mesh HaloMesh()
        {
            var verts = new List<Vector3>(); var corners = new List<Vector3>(); var colors = new List<Color>(); var tris = new List<int>();
            void Halo(Vector3 at, float radius, Color srgb, float strength, float thinBelow)
            {
                var c = srgb.linear * strength;
                c.a = thinBelow;
                int s = verts.Count;
                for (int i = 0; i < 4; i++)
                {
                    verts.Add(at);
                    corners.Add(new Vector3(i == 1 || i == 2 ? 1 : -1, i >= 2 ? 1 : -1, radius));
                    colors.Add(c);
                }
                tris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            var warm = new Color(1f, 0.66f, 0.30f);
            foreach (var p in PaperLamps) Halo(p, 0.17f, warm, 0.42f, 0f);
            Halo(Lantern, 0.42f, warm, 0.55f, 0f);
            Halo(Lantern, 0.95f, warm, 0.16f, 1f);
            Halo(new Vector3(0f, -0.35f, 1.6f), 1.5f, warm, 0.10f, 1f);   // the whole stall, hazy in the water
            var mesh = new Mesh();
            mesh.SetVertices(verts); mesh.SetUVs(0, corners); mesh.SetColors(colors); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(new Vector3(0f, -0.4f, 1.7f), Vector3.one * 5f);
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{MeshDir}/{name}.asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing);   // keeps references to it
            existing.name = name;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ------------------------------------------------------------------ materials

        static Material BulbMaterial(MeshFilter body)
        {
            var m = LoadOrCreate("Stall_NightBulbs", "Reefkeeper/UnderWater/Lamp");
            m.SetTexture("_BaseMap", body.GetComponent<Renderer>().sharedMaterials[0].GetTexture("_BaseMap"));
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material HaloMaterial() => LoadOrCreate("Stall_NightHalos", "Reefkeeper/UnderWater/Glow Halo");

        static Material LoadOrCreate(string name, string shader)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            Directory.CreateDirectory(MaterialDir);
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
