using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Finds the separate parts of a sub's meshes by material (its lamps, its seats): each connected island of a
    /// submesh whose material name contains a word, as world-space bounds. Read once when a sub is set up.
    /// </summary>
    public static class SubDeckParts
    {
        public static List<Bounds> Find(GameObject root, string materialWord, float mergeWithin = 0f)
        {
            var found = new List<Bounds>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (!renderer || !mesh || !mesh.isReadable) continue;
                var vertices = mesh.vertices;
                for (int sub = 0; sub < mesh.subMeshCount && sub < renderer.sharedMaterials.Length; sub++)
                {
                    var m = renderer.sharedMaterials[sub];
                    if (!m || m.name.IndexOf(materialWord, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var triangles = mesh.GetTriangles(sub);
                    var parent = new Dictionary<int, int>();
                    int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                    var welded = new Dictionary<Vector3Int, int>();
                    foreach (int i in triangles)
                    {
                        if (parent.ContainsKey(i)) continue;
                        parent[i] = i;
                        var key = Vector3Int.RoundToInt(vertices[i] * 1000);
                        if (welded.TryGetValue(key, out int same)) parent[i] = Find(same); else welded[key] = i;
                    }
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        parent[Find(triangles[t])] = Find(triangles[t + 1]);
                        parent[Find(triangles[t + 1])] = Find(triangles[t + 2]);
                    }
                    var islands = new Dictionary<int, Bounds>();
                    foreach (int i in triangles)
                    {
                        var p = filter.transform.TransformPoint(vertices[i]);
                        int r = Find(i);
                        if (islands.TryGetValue(r, out var b)) { b.Encapsulate(p); islands[r] = b; } else islands[r] = new Bounds(p, Vector3.zero);
                    }
                    found.AddRange(islands.Values);
                }
            }
            if (mergeWithin <= 0f) return found;
            // seat and backrest are separate islands: join parts that touch or nearly touch
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int a = 0; a < found.Count && !merged; a++)
                    for (int b = a + 1; b < found.Count && !merged; b++)
                    {
                        var grown = found[a]; grown.Expand(mergeWithin);
                        if (!grown.Intersects(found[b])) continue;
                        var j = found[a]; j.Encapsulate(found[b]); found[a] = j; found.RemoveAt(b); merged = true;
                    }
            }
            return found;
        }
    }
}
