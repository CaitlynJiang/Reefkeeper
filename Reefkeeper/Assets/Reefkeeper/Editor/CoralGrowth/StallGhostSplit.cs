using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.ShopTools
{
    /// <summary>
    /// Takes the props the player keeps bumping into while shopping out of the stall's merged mesh and its collider:
    /// the coral cart, the basket barrel, and everything hanging under the roof. Each becomes its own mesh with no
    /// collider and a <see cref="ReefGhostParts"/> part that fades when the head comes close. The stall body keeps
    /// the rest (counter, posts, island) as its mesh and collider. Meshes go to Meshes/CatShop/StallSplit.asset.
    /// Run from the menu on CatStall.prefab; CatStallBuilder runs it too after rebuilding the stall.
    /// </summary>
    public static class StallGhostSplit
    {
        const string PrefabPath = "Assets/Reefkeeper/Prefabs/CatShop/CatStall.prefab";
        const string MeshPath = "Assets/Reefkeeper/Meshes/CatShop/StallSplit.asset";
        const string GhostPath = "Assets/Reefkeeper/Materials/CabinPoster/CabinPoster_Ghost.mat";
        const string Container = "Stall ghost parts 靠近虚化";
        const float RoofFrom = 1.35f;   // islands entirely above this (stall space, m) hang from the roof

        // in the stall root's space: island centres inside a box belong to it
        static readonly (string name, Bounds box)[] Zones =
        {
            ("Coral cart 珊瑚推车", new Bounds(new Vector3(-2.15f, .6f, .1f), new Vector3(2.1f, 1.6f, 1.0f))),
            ("Basket barrel 道具篮", new Bounds(new Vector3(1.62f, .65f, .05f), new Vector3(1.05f, 1.5f, 1.05f))),
        };
        const string Roof = "Roof decorations 顶部装饰";

        [MenuItem("Reefkeeper/Shop/Split stall props to ghost parts - 商铺道具靠近虚化")]
        public static void ApplyToPrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (Apply(root)) PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static bool Apply(GameObject root)
        {
            var body = root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "Stall");
            if (!body) { Debug.LogWarning("[Stall] No Stall mesh."); return false; }
            var source = body.sharedMesh;
            if (source && source.name == "Stall_Solid")
            {
                // already split: start again from the imported mesh
                var original = AssetDatabase.LoadAllAssetsAtPath("Assets/Reefkeeper/Meshes/CatShop/Stall.fbx").OfType<Mesh>().FirstOrDefault(m => m.name == "Stall");
                if (!original) { Debug.LogWarning("[Stall] Stall.fbx mesh not found."); return false; }
                source = original;
            }

            var v = source.vertices;
            var parent = new int[v.Length];
            for (int i = 0; i < v.Length; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var k = Vector3Int.RoundToInt(v[i] * 1000);
                if (weld.TryGetValue(k, out int j)) parent[Find(i)] = Find(j); else weld[k] = i;
            }
            var subs = new int[source.subMeshCount][];
            for (int s = 0; s < subs.Length; s++)
            {
                subs[s] = source.GetTriangles(s);
                for (int t = 0; t < subs[s].Length; t += 3) { parent[Find(subs[s][t])] = Find(subs[s][t + 1]); parent[Find(subs[s][t + 1])] = Find(subs[s][t + 2]); }
            }
            // island bounds, in the stall root's space (for the zones) and the mesh's own (for the fading)
            var toRoot = root.transform.worldToLocalMatrix * body.transform.localToWorldMatrix;
            var rootBox = new Dictionary<int, Bounds>(); var meshBox = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                int r = Find(i); var p = toRoot.MultiplyPoint3x4(v[i]);
                if (rootBox.TryGetValue(r, out var b)) { b.Encapsulate(p); rootBox[r] = b; } else rootBox[r] = new Bounds(p, Vector3.zero);
                if (meshBox.TryGetValue(r, out var m)) { m.Encapsulate(v[i]); meshBox[r] = m; } else meshBox[r] = new Bounds(v[i], Vector3.zero);
            }
            string ZoneOf(int island)
            {
                var b = rootBox[island];
                foreach (var z in Zones) if (z.box.Contains(b.center)) return z.name;
                return b.min.y > RoofFrom ? Roof : null;
            }
            var zoneOf = new Dictionary<int, string>();
            foreach (var r in rootBox.Keys) zoneOf[r] = ZoneOf(r);

            var names = Zones.Select(z => z.name).Append(Roof).ToArray();
            Mesh Cut(string zone, string name)
            {
                var keep = new List<int>[subs.Length];
                for (int s = 0; s < subs.Length; s++)
                {
                    keep[s] = new List<int>();
                    for (int t = 0; t < subs[s].Length; t += 3)
                        if (zoneOf[Find(subs[s][t])] == zone) keep[s].AddRange(new[] { subs[s][t], subs[s][t + 1], subs[s][t + 2] });
                }
                return Compact(source, keep, name);
            }
            var solid = Cut(null, "Stall_Solid");
            var pieces = names.Select(n => (n, mesh: Cut(n, "Stall_" + n.Split(' ')[0] + "_" + n.Split(' ')[1]))).Where(x => x.mesh.vertexCount > 0).ToList();

            // one asset holding all the pieces
            AssetDatabase.DeleteAsset(MeshPath);
            AssetDatabase.CreateAsset(solid, MeshPath);
            foreach (var p in pieces) AssetDatabase.AddObjectToAsset(p.mesh, MeshPath);
            AssetDatabase.SaveAssets();

            body.sharedMesh = solid;
            if (body.TryGetComponent<MeshCollider>(out var col)) col.sharedMesh = solid;
            var bodyRenderer = body.GetComponent<MeshRenderer>();

            var old = root.transform.Find(Container);
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject(Container);
            holder.transform.SetParent(root.transform, false);
            var ghosts = holder.AddComponent<ReefGhostParts>();
            ghosts.ghostTemplate = AssetDatabase.LoadAssetAtPath<Material>(GhostPath);
            foreach (var (n, mesh) in pieces)
            {
                var go = new GameObject(n);
                go.transform.SetParent(holder.transform, false);
                go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation);
                go.transform.localScale = body.transform.localScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = bodyRenderer.sharedMaterials;
                r.shadowCastingMode = bodyRenderer.shadowCastingMode; r.receiveShadows = bodyRenderer.receiveShadows;
                ghosts.parts.Add(new ReefGhostParts.Part
                {
                    renderer = r,
                    islands = zoneOf.Where(kv => kv.Value == n).Select(kv => meshBox[kv.Key]).ToArray(),
                });
            }
            Debug.Log("[Stall] Ghost parts: " + string.Join(", ", pieces.Select(p => $"{p.n} {p.mesh.triangles.Length / 3} tris")) + $"; body {solid.triangles.Length / 3} tris.");
            return true;
        }

        static Mesh Compact(Mesh source, List<int>[] subs, string name)
        {
            var map = new Dictionary<int, int>();
            var order = new List<int>();
            foreach (var list in subs) foreach (int i in list) if (!map.ContainsKey(i)) { map[i] = order.Count; order.Add(i); }
            var m = new Mesh { name = name, indexFormat = order.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            T[] Pick<T>(T[] all) => all != null && all.Length == source.vertexCount ? order.Select(i => all[i]).ToArray() : null;
            m.vertices = Pick(source.vertices);
            var n = Pick(source.normals); if (n != null) m.normals = n;
            var t = Pick(source.tangents); if (t != null) m.tangents = t;
            var c = Pick(source.colors); if (c != null) m.colors = c;
            for (int ch = 0; ch < 4; ch++)
            {
                var uv = new List<Vector4>(); source.GetUVs(ch, uv);
                if (uv.Count == source.vertexCount) m.SetUVs(ch, order.Select(i => uv[i]).ToList());
            }
            m.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) m.SetTriangles(subs[s].Select(i => map[i]).ToArray(), s, false);
            m.RecalculateBounds();
            return m;
        }
    }
}
