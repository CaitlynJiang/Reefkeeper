using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// Cleaning spots on the nursery racks in ImmersiveOpening.
    /// - Long-strand algae strips along a rack's branches, built from the worktable's "Trial Algae" sample
    ///   (same crust, fronds, materials and brush-clearing behaviour), each wrapped onto the bark it sits on.
    /// - The rack's fire coral rebuilt as compact pale-gold speckled sprig clusters whose crust is projected
    ///   onto the bark and whose sprigs root on the surface, replacing the long loose strips.
    /// - One fire coral cluster on a stone of the cairn.
    /// The main menu item does this for the ship-ribs frame (RackBase_Ribs) and the cairn; a second item does the
    /// same for the tree. Spots are found on the meshes themselves (branch axis from the surrounding surface), so
    /// the pass can be re-run after a rack changes; every new patch joins the workshop reset list.
    /// </summary>
    public static class NurseryTreeCleaningSpots
    {
        const string ScenePath = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string Folder = "Assets/Reefkeeper/Generated/NurseryTreeSpots";
        const string V3 = "Assets/Reefkeeper/Generated/V3/";
        const string CairnFireGroup = "Fire coral / cairn sample";

        [MenuItem("Reefkeeper/CoralGrowth/Ship ribs + cairn: branch algae + fitted fire coral - 船骨架海藻和贴合火珊瑚")]
        public static void Apply() => Apply("RackBase_Ribs", 3, 3, true, 0.3f);

        [MenuItem("Reefkeeper/CoralGrowth/Nursery tree: branch algae + fitted fire coral - 树枝海藻和贴合火珊瑚")]
        public static void ApplyTree() => Apply("RackBase_Tree", 3, 4, false, 0.12f);

        static string Short(string baseName) => baseName.Replace("RackBase_", "").ToLowerInvariant();
        static string AlgaeGroup(string baseName) => "Algae / " + Short(baseName) + " branch spots";
        static string FireGroup(string baseName) => "Fire coral / " + Short(baseName) + " samples";

        public static void Apply(string baseName, int algaeSpots, int fireSpots, bool cairnFire, float floorFraction)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open ImmersiveOpening first.");
            var workshop = Object.FindFirstObjectByType<ReefWorkshop>();
            var racks = workshop.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Coral racks"));
            var rack = racks.Cast<Transform>().First(t => t.name.StartsWith(baseName + " ")).GetComponent<MeshCollider>();
            var cairn = racks.Cast<Transform>().First(t => t.name.StartsWith("RackBase_Cairn")).GetComponent<MeshCollider>();
            var trial = Object.FindObjectsByType<RackDirtPatch>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(p => p.name == "Trial Algae");
            if (!trial) throw new InvalidOperationException("The worktable's Trial Algae sample is missing.");
            Undo.RegisterFullObjectHierarchyUndo(workshop.gameObject, "Rack cleaning spots: " + baseName);
            Directory.CreateDirectory(Folder);
            Physics.SyncTransforms();
            string prefix = baseName.Replace("RackBase_", "");

            // Find every spot before touching the scene, so a failed search changes nothing.
            var surface = new Surface(rack);
            var spots = FindBranchSpots(surface, rack, algaeSpots + fireSpots, floorFraction);
            var cairnSurface = cairnFire ? new Surface(cairn) : null;
            var cairnSpot = cairnFire ? FindCairnSpot(cairnSurface, cairn) : default;

            var removed = new HashSet<RackDirtPatch>();
            foreach (var name in new[] { AlgaeGroup(baseName), FireGroup(baseName) })
                removed.UnionWith(Clear(rack.transform, name));
            if (cairnFire) removed.UnionWith(Clear(cairn.transform, CairnFireGroup));
            var added = new List<RackDirtPatch>();
            var algaeGroup = Group(rack.transform, AlgaeGroup(baseName));
            var fireGroup = Group(rack.transform, FireGroup(baseName));
            int algae = 0, fire = 0;
            // Alternate along the rack so algae and fire coral mix rather than band by height.
            foreach (var spot in spots)
            {
                bool wantAlgae = (algae <= fire && algae < algaeSpots) || fire >= fireSpots;
                if (wantAlgae) added.Add(BuildAlgae(trial, algaeGroup, surface, spot, ++algae, prefix + "AlgaeCrust"));
                else added.Add(BuildFire(fireGroup, surface, spot, ++fire, prefix + "Fire"));
            }

            if (cairnFire)
            {
                var cairnGroup = Group(cairn.transform, CairnFireGroup);
                added.Add(BuildFire(cairnGroup, cairnSurface, cairnSpot, 1, "CairnFire", 1.4f));
            }

            // Same slots the old samples used, then the new ones; drop broken entries.
            var patches = new List<RackDirtPatch>();
            int next = 0;
            foreach (var p in workshop.patches)
            {
                if (p && !removed.Contains(p)) patches.Add(p);
                else if (next < added.Count) patches.Add(added[next++]);
            }
            while (next < added.Count) patches.Add(added[next++]);
            workshop.patches = patches.Where(p => p).Distinct().ToArray();
            EditorUtility.SetDirty(workshop);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Validate(baseName);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[RackSpots] {algae} algae strips and {fire} fitted fire coral clusters on {baseName}" + (cairnFire ? ", 1 fire coral cluster on the cairn." : "."));
        }

        // ------------------------------------------------------------------ spot finding

        struct Spot { public Vector3 point, normal, axis; public float radius; }

        /// <summary>
        /// Points on tube-like parts of the rack (trunk, arms, ribs), away from the planting cups, the ground and each
        /// other. The branch axis is the main direction of the surface around the point.
        /// </summary>
        static List<Spot> FindBranchSpots(Surface s, MeshCollider tree, int count, float floorFraction)
        {
            var sockets = tree.GetComponentsInChildren<RackSocket>(true).Select(k => k.transform.position).ToArray();
            var bounds = tree.bounds;
            // Above the base log / roots, on the arms and beams.
            float floor = bounds.min.y + bounds.size.y * floorFraction;
            var scored = new List<(Spot spot, float score)>();
            for (int i = 0; i < s.vertices.Length; i += 5)
            {
                if (!s.body[i]) continue;
                var p = s.vertices[i];
                var n = s.normals[i];
                if (s.NearObstacle(p, 0.12f)) continue;
                if (p.y < floor || n.y < -0.25f || sockets.Any(k => Vector3.Distance(k, p) < 0.32f)) continue;
                if (!Tube(s, p, 0.17f, out var axis, out var radius, out var linearity)) continue;
                if (linearity < 0.5f || radius < 0.035f || radius > 0.17f || Mathf.Abs(Vector3.Dot(axis, n)) > 0.4f) continue;
                // An algae strip runs 15 cm each way along the branch: keep both ends off ropes and cups too.
                var along = Vector3.ProjectOnPlane(axis, n).normalized;
                if (s.NearObstacle(p + along * 0.15f, 0.07f) || s.NearObstacle(p - along * 0.15f, 0.07f)) continue;
                // Facing sideways or up reads best; slight preference for sides the player walks past.
                float score = linearity + 0.35f * Mathf.Clamp01(n.y + 0.3f) + 0.35f * Mathf.Clamp01(-n.z) - 0.4f * Mathf.Abs(Vector3.Dot(axis, n)) - 0.004f * s.BlobsNear(p, 0.1f);
                scored.Add((new Spot { point = p, normal = n, axis = Vector3.ProjectOnPlane(axis, n).normalized, radius = radius }, score));
            }
            var picked = new List<Spot>();
            foreach (var c in scored.OrderByDescending(c => c.score))
            {
                if (picked.Any(q => Vector3.Distance(q.point, c.spot.point) < 0.33f)) continue;
                picked.Add(c.spot);
                if (picked.Count == count) break;
            }
            if (picked.Count < count) throw new InvalidOperationException($"Found only {picked.Count} branch spots on {tree.name} ({scored.Count} candidates).");
            return picked.OrderBy(q => q.point.y).ToList();
        }

        /// <summary>Principal direction of the surface vertices near <paramref name="p"/> and their distance to that line.</summary>
        static bool Tube(Surface s, Vector3 p, float r, out Vector3 axis, out float radius, out float linearity)
        {
            axis = Vector3.up; radius = 0; linearity = 0;
            var near = new List<Vector3>();
            float r2 = r * r;
            for (int i = 0; i < s.vertices.Length; i += 3)
                if (s.body[i] && (s.vertices[i] - p).sqrMagnitude < r2) near.Add(s.vertices[i]);
            if (near.Count < 12) return false;
            var c = Vector3.zero; foreach (var v in near) c += v; c /= near.Count;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var v in near)
            {
                var d = v - c;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            Vector3 Mul(Vector3 v) => new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
            var e = new Vector3(0.3f, 0.9f, 0.2f).normalized;
            for (int k = 0; k < 24; k++) e = Mul(e).normalized;
            float l1 = Vector3.Dot(e, Mul(e));
            // Second eigenvalue: largest variance perpendicular to e.
            var f = Vector3.Cross(e, Mathf.Abs(e.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            for (int k = 0; k < 24; k++) f = Vector3.ProjectOnPlane(Mul(f), e).normalized;
            float l2 = Vector3.Dot(f, Mul(f));
            if (l1 <= 1e-6f) return false;
            linearity = (l1 - l2) / l1;
            axis = e;
            float sum = 0;
            foreach (var v in near) sum += Vector3.ProjectOnPlane(v - c, e).magnitude;
            radius = sum / near.Count;
            return true;
        }

        /// <summary>A sloping stone shoulder on the cairn, facing the open side, clear of its cups and binding ring.</summary>
        static Spot FindCairnSpot(Surface s, MeshCollider cairn)
        {
            var sockets = cairn.GetComponentsInChildren<RackSocket>(true).Select(k => k.transform.position).ToArray();
            var b = cairn.bounds;
            Spot best = default; float bestScore = float.NegativeInfinity;
            for (int i = 0; i < s.vertices.Length; i += 7)
            {
                if (!s.body[i]) continue;
                var p = s.vertices[i]; var n = s.normals[i];
                if (s.NearObstacle(p, 0.16f)) continue;
                float h = (p.y - b.min.y) / b.size.y;
                if (h < 0.3f || h > 0.7f || n.y < 0.55f || s.BlobsNear(p, 0.11f) > 0) continue;
                if (sockets.Any(k => Vector3.Distance(k, p) < 0.4f)) continue;
                // Flat enough around the point that a small crust lies on stone, not over a lip.
                if (!s.Closest(p + n * 0.05f + Vector3.ProjectOnPlane(Vector3.right, n).normalized * 0.06f, 0.2f, out _, out var n1) || Vector3.Dot(n1, n) < 0.85f) continue;
                if (!s.Closest(p + n * 0.05f - Vector3.ProjectOnPlane(Vector3.right, n).normalized * 0.06f, 0.2f, out _, out var n2) || Vector3.Dot(n2, n) < 0.85f) continue;
                float score = Mathf.Clamp01(-n.z) * 1.4f - Mathf.Abs(h - 0.5f) * 2f - Mathf.Abs(n.y - 0.75f);
                if (score > bestScore) { bestScore = score; best = new Spot { point = p, normal = n, axis = Vector3.ProjectOnPlane(Vector3.right, n).normalized, radius = 0.3f }; }
            }
            if (float.IsNegativeInfinity(bestScore)) throw new InvalidOperationException("No stone shoulder on the cairn for fire coral.");
            return best;
        }

        // ------------------------------------------------------------------ algae strip (from Trial Algae)

        static RackDirtPatch BuildAlgae(RackDirtPatch trial, Transform group, Surface s, Spot spot, int index, string meshName)
        {
            const float length = 0.30f, width = 0.11f, thickness = 0.018f;
            var root = new GameObject("Branch algae spot " + index);
            root.transform.SetParent(group, false);
            root.transform.SetPositionAndRotation(spot.point, Quaternion.LookRotation(Vector3.Cross(spot.axis, spot.normal), spot.normal));
            SetWorldScaleOne(root.transform);
            var patch = root.AddComponent<RackDirtPatch>();
            patch.surfaceKind = ReefSurfaceKind.Algae;
            patch.requiredTravel = 1.4f;
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true; box.center = new Vector3(0, 0.035f, 0); box.size = new Vector3(length + 0.05f, 0.12f, width + 0.08f);

            // Crust: the trial's mesh, resized to a branch-sized strip and wrapped onto the bark.
            var src = trial.dirtVisual.GetComponent<MeshFilter>().sharedMesh;
            var sb = src.bounds;
            var coating = new GameObject("Algae coating");
            coating.transform.SetParent(root.transform, false);
            var mesh = Object.Instantiate(src);
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                float u = (v.x - sb.center.x) / Mathf.Max(1e-4f, sb.size.x), w = (v.z - sb.center.z) / Mathf.Max(1e-4f, sb.size.z);
                float h = (v.y - sb.min.y) / Mathf.Max(1e-4f, sb.size.y);
                var flat = root.transform.TransformPoint(new Vector3(u * length, 0, w * width));
                s.Closest(flat, 0.3f, out var q, out var n);
                verts[i] = root.transform.InverseTransformPoint(q + n * (0.003f + h * thickness));
            }
            mesh.vertices = verts; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            coating.AddComponent<MeshFilter>().sharedMesh = SaveMesh(meshName + index, mesh);
            coating.AddComponent<MeshRenderer>().sharedMaterials = trial.dirtVisual.sharedMaterials;
            patch.dirtVisual = coating.GetComponent<Renderer>();

            // Fronds: the trial's tufts at the same relative spots, rooted on the bark, leaning out and up.
            var crustLocal = trial.dirtVisual.transform;
            var ext = Vector3.Scale(sb.extents, crustLocal.localScale);
            var growth = new List<Transform>();
            foreach (var tuft in trial.growth)
            {
                var lp = tuft.localPosition - crustLocal.localPosition;
                float u = Mathf.Clamp(lp.x / Mathf.Max(1e-4f, ext.x), -1, 1), w = Mathf.Clamp(lp.z / Mathf.Max(1e-4f, ext.z), -1, 1);
                var flat = root.transform.TransformPoint(new Vector3(u * length * 0.44f, 0, w * width * 0.40f));
                s.Closest(flat, 0.3f, out var q, out var n);
                var copy = Object.Instantiate(tuft.gameObject, root.transform).transform;
                copy.name = tuft.name;
                var grow = (n * 0.8f + Vector3.up * 0.2f).normalized;
                var yaw = Quaternion.AngleAxis(tuft.localEulerAngles.y, grow);
                var forward = Vector3.ProjectOnPlane(spot.axis, grow).normalized;
                copy.SetPositionAndRotation(q - n * 0.004f, yaw * Quaternion.LookRotation(forward, grow));
                copy.localScale = Vector3.one * (tuft.localScale.x * 0.72f);
                growth.Add(copy);
            }
            patch.growth = growth.ToArray();
            return patch;
        }

        // ------------------------------------------------------------------ compact fire coral cluster

        static RackDirtPatch BuildFire(Transform group, Surface s, Spot spot, int index, string meshPrefix, float size = 1f)
        {
            var coatingMat = AssetDatabase.LoadAssetAtPath<Material>(V3 + "FireCoralCoating.mat");
            var amber = AssetDatabase.LoadAssetAtPath<Material>(V3 + "FireCoralAmber.mat");
            var spines = Enumerable.Range(0, 3).Select(i => AssetDatabase.LoadAssetAtPath<Mesh>(V3 + "FireCoralSpine" + i + ".asset")).ToArray();
            if (!coatingMat || !amber || spines.Any(m => !m)) throw new InvalidOperationException("Fire coral materials/meshes are missing from " + V3);

            // Smaller along a thin branch, so the crust never wraps past the sides of the bark.
            float half = Mathf.Min(0.06f, spot.radius * 0.9f) * size;
            float halfAlong = half * 1.3f;
            var root = new GameObject("Attached fire coral sample " + index);
            root.transform.SetParent(group, false);
            root.transform.SetPositionAndRotation(spot.point, Quaternion.LookRotation(Vector3.Cross(spot.axis, spot.normal), spot.normal));
            SetWorldScaleOne(root.transform);
            var patch = root.AddComponent<RackDirtPatch>();
            patch.surfaceKind = ReefSurfaceKind.FireCoral;
            patch.requiredTravel = 1.1f;
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true; box.center = new Vector3(0, 0.05f, 0); box.size = new Vector3(halfAlong * 2 + 0.06f, 0.16f, half * 2 + 0.07f);

            var random = new System.Random(7919 * index + meshPrefix.Length);
            var crust = new GameObject("Fire coral crust");
            crust.transform.SetParent(root.transform, false);
            crust.AddComponent<MeshFilter>().sharedMesh = SaveMesh(meshPrefix + "Crust" + index, Crust(root.transform, s, halfAlong, half, random));
            crust.AddComponent<MeshRenderer>().sharedMaterial = coatingMat;
            patch.dirtVisual = crust.GetComponent<Renderer>();

            // A tight cluster of short forked sprigs, each rooted on the surface under it.
            var growth = new List<Transform>();
            int sprigs = 9 + random.Next(3);
            for (int i = 0; i < sprigs; i++)
            {
                float a = i * 2.39996f + (float)random.NextDouble() * 0.5f;
                float r = Mathf.Sqrt((i + 0.5f) / sprigs) * 0.85f;
                var flat = root.transform.TransformPoint(new Vector3(Mathf.Cos(a) * r * halfAlong, 0, Mathf.Sin(a) * r * half));
                s.Closest(flat, 0.3f, out var q, out var n);
                var sprig = new GameObject("Fire coral sprig " + i).transform;
                sprig.SetParent(root.transform, false);
                sprig.gameObject.AddComponent<MeshFilter>().sharedMesh = spines[i % 3];
                sprig.gameObject.AddComponent<MeshRenderer>().sharedMaterial = amber;
                var grow = (spot.normal * 0.45f + n * 0.3f + Vector3.up * 0.25f).normalized;
                var fan = Vector3.ProjectOnPlane(Quaternion.AngleAxis((float)random.NextDouble() * 360f, grow) * spot.axis, grow).normalized;
                var lean = Quaternion.AngleAxis(((float)random.NextDouble() - 0.5f) * 24f, fan);
                sprig.SetPositionAndRotation(q - n * 0.003f, lean * Quaternion.LookRotation(Vector3.Cross(fan, grow), grow));
                float height = (0.085f + (float)random.NextDouble() * 0.065f) * size;
                sprig.localScale = new Vector3(height * 1.25f, height, height * 1.05f);
                growth.Add(sprig);
            }
            patch.growth = growth.ToArray();
            return patch;
        }

        /// <summary>An irregular oval crust in the root's tangent plane, every vertex projected onto the surface.</summary>
        static Mesh Crust(Transform root, Surface s, float halfAlong, float half, System.Random random)
        {
            const int rings = 5, sides = 14;
            var lobes = Enumerable.Range(0, sides).Select(_ => 0.82f + (float)random.NextDouble() * 0.3f).ToArray();
            var vertices = new List<Vector3>(); var triangles = new List<int>(); var uv = new List<Vector2>();
            for (int ring = 0; ring <= rings; ring++)
            {
                float t = ring / (float)rings;
                int count = ring == 0 ? 1 : sides;
                for (int k = 0; k < count; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    float lobe = ring == 0 ? 1 : lobes[k];
                    var flat = root.TransformPoint(new Vector3(Mathf.Cos(a) * t * halfAlong * lobe, 0, Mathf.Sin(a) * t * half * lobe));
                    s.Closest(flat, 0.3f, out var q, out var n);
                    // Thicker in the middle, feathered to the bark at the rim.
                    float lift = 0.0025f + 0.006f * (1 - t * t);
                    vertices.Add(root.InverseTransformPoint(q + n * lift));
                    uv.Add(new Vector2(0.5f + Mathf.Cos(a) * t * 0.5f, 0.5f + Mathf.Sin(a) * t * 0.5f));
                }
            }
            for (int k = 0; k < sides; k++) triangles.AddRange(new[] { 0, 1 + (k + 1) % sides, 1 + k });
            for (int ring = 1; ring < rings; ring++)
            {
                int a0 = 1 + (ring - 1) * sides, b0 = 1 + ring * sides;
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    triangles.AddRange(new[] { a0 + k, a0 + k1, b0 + k, a0 + k1, b0 + k1, b0 + k });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ validation

        public static void Validate(string baseName)
        {
            var workshop = Object.FindFirstObjectByType<ReefWorkshop>();
            var racks = workshop.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Coral racks"));
            foreach (var rack in racks.Cast<Transform>().Where(t => t.name.StartsWith(baseName + " ") || t.name.StartsWith("RackBase_Cairn")))
            {
                var collider = rack.GetComponent<MeshCollider>();
                var s = new Surface(collider);
                foreach (var group in rack.Cast<Transform>().Where(t => t.name == AlgaeGroup(baseName) || t.name == FireGroup(baseName) || t.name == CairnFireGroup))
                foreach (var p in group.GetComponentsInChildren<RackDirtPatch>(true))
                {
                    if (!workshop.patches.Contains(p)) throw new InvalidOperationException(p.name + " is missing from the workshop reset list.");
                    // Every crust vertex lies on the surface (within a few millimetres) ...
                    var mf = p.dirtVisual.GetComponent<MeshFilter>();
                    foreach (var v in mf.sharedMesh.vertices)
                    {
                        var w = mf.transform.TransformPoint(v);
                        if (!s.Closest(w, 0.1f, out var q, out _) || Vector3.Distance(q, w) > 0.025f)
                            throw new InvalidOperationException($"{rack.name}/{p.name}: crust floats {Vector3.Distance(q, w):F3} m off the surface.");
                    }
                    // ... and every frond or sprig is rooted on it.
                    foreach (var g in p.growth)
                        if (!s.Closest(g.position, 0.1f, out var q, out _) || Vector3.Distance(q, g.position) > 0.012f)
                            throw new InvalidOperationException($"{rack.name}/{p.name}/{g.name} is not rooted on the surface.");
                }
            }
            if (workshop.patches.Any(p => !p)) throw new InvalidOperationException("The workshop reset list has a missing patch.");
            Debug.Log("[RackSpots] Validated: every crust vertex and root sits on the rack or cairn surface; all spots reset with the workshop.");
        }

        // ------------------------------------------------------------------ helpers

        static IEnumerable<RackDirtPatch> Clear(Transform parent, string name)
        {
            var list = new List<RackDirtPatch>();
            foreach (var old in parent.Cast<Transform>().Where(t => t.name == name).ToArray())
            {
                list.AddRange(old.GetComponentsInChildren<RackDirtPatch>(true));
                Object.DestroyImmediate(old.gameObject);
            }
            return list;
        }

        static Transform Group(Transform parent, string name)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            return g;
        }

        static void SetWorldScaleOne(Transform t)
        {
            var p = t.parent ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(1 / p.x, 1 / p.y, 1 / p.z);
        }

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            string path = Folder + "/" + name + ".asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!existing) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            existing.Clear(); existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices; existing.normals = mesh.normals; existing.uv = mesh.uv;
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetIndices(mesh.GetIndices(i), mesh.GetTopology(i), i);
            existing.bounds = mesh.bounds; existing.UploadMeshData(false);
            Object.DestroyImmediate(mesh); EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>World-space copy of a collider mesh with closest-point queries (works on non-convex meshes).</summary>
        sealed class Surface
        {
            public readonly Vector3[] vertices, normals, obstacles, blobs;
            /// <summary>True for vertices on the main surface islands (bark, stones).</summary>
            public readonly bool[] body;
            readonly int[] triangles;
            readonly Vector3[] centres;
            readonly float[] radii;

            public Surface(MeshCollider collider)
            {
                var mesh = collider.sharedMesh;
                var m = collider.transform.localToWorldMatrix;
                var nm = m.inverse.transpose;
                vertices = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
                var src = mesh.normals;
                normals = src.Length == vertices.Length ? src.Select(n => nm.MultiplyVector(n).normalized).ToArray() : new Vector3[vertices.Length];
                // The meshes are one piece with separate islands: the bark (or stones), rope bindings,
                // planting cups and small moss blobs. Spots sit on the bark; ropes and cups are kept clear of.
                var all = mesh.triangles;
                var island = Islands(mesh.vertices, all, out var sizes);
                body = new bool[vertices.Length];
                var obstacle = new List<Vector3>(); var blob = new List<Vector3>();
                var hollow = new Dictionary<int, bool>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    int k = island[i];
                    if (sizes[k] < 60) { blob.Add(vertices[i]); continue; }
                    if (!hollow.TryGetValue(k, out bool h)) hollow[k] = h = sizes[k] < 150 || Hollow(k, island);
                    if (h) obstacle.Add(vertices[i]); else body[i] = true;
                }
                obstacles = obstacle.ToArray(); blobs = blob.ToArray();
                triangles = Enumerable.Range(0, all.Length / 3).Where(t => body[all[t * 3]]).SelectMany(t => new[] { all[t * 3], all[t * 3 + 1], all[t * 3 + 2] }).ToArray();
                int count = triangles.Length / 3;
                centres = new Vector3[count]; radii = new float[count];
                for (int t = 0; t < count; t++)
                {
                    var a = vertices[triangles[t * 3]]; var b = vertices[triangles[t * 3 + 1]]; var c = vertices[triangles[t * 3 + 2]];
                    var o = (a + b + c) / 3;
                    centres[t] = o;
                    radii[t] = Mathf.Max((a - o).magnitude, Mathf.Max((b - o).magnitude, (c - o).magnitude));
                }
            }

            /// <summary>How many moss-blob vertices lie within <paramref name="distance"/>: bare bark or stone scores 0.</summary>
            public int BlobsNear(Vector3 p, float distance)
            {
                float d2 = distance * distance; int n = 0;
                foreach (var o in blobs) if ((o - p).sqrMagnitude < d2) n++;
                return n;
            }

            public bool NearObstacle(Vector3 p, float distance)
            {
                float d2 = distance * distance;
                foreach (var o in obstacles) if ((o - p).sqrMagnitude < d2) return true;
                return false;
            }

            /// <summary>Connected pieces of the mesh (vertices welded by position); sizes are welded vertex counts.</summary>
            static int[] Islands(Vector3[] v, int[] tris, out Dictionary<int, int> sizes)
            {
                var key = new Dictionary<Vector3Int, int>();
                var id = new int[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var k = Vector3Int.RoundToInt(v[i] * 10000);
                    if (!key.TryGetValue(k, out int j)) { j = key.Count; key[k] = j; }
                    id[i] = j;
                }
                var parent = Enumerable.Range(0, key.Count).ToArray();
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                for (int i = 0; i < tris.Length; i += 3)
                {
                    parent[Find(id[tris[i]])] = Find(id[tris[i + 1]]);
                    parent[Find(id[tris[i + 2]])] = Find(id[tris[i + 1]]);
                }
                var result = new int[v.Length];
                var counted = new HashSet<int>();
                sizes = new Dictionary<int, int>();
                for (int i = 0; i < v.Length; i++)
                {
                    result[i] = Find(id[i]);
                    if (counted.Add(id[i])) sizes[result[i]] = sizes.TryGetValue(result[i], out int c) ? c + 1 : 1;
                }
                return result;
            }

            /// <summary>A ring (rope binding) has no vertex near the middle of its bounds; a stone or bark piece does.</summary>
            bool Hollow(int k, int[] island)
            {
                var b = new Bounds(); bool first = true;
                for (int i = 0; i < vertices.Length; i++)
                    if (island[i] == k) { if (first) { b = new Bounds(vertices[i], Vector3.zero); first = false; } else b.Encapsulate(vertices[i]); }
                float nearest = float.MaxValue;
                for (int i = 0; i < vertices.Length; i++)
                    if (island[i] == k) nearest = Mathf.Min(nearest, (vertices[i] - b.center).magnitude);
                return nearest > 0.45f * Mathf.Max(b.extents.x, b.extents.z);
            }

            public bool Closest(Vector3 p, float maxDistance, out Vector3 point, out Vector3 normal)
            {
                point = p; normal = Vector3.up;
                float best = maxDistance * maxDistance; int bestTri = -1; Vector3 bestBary = default;
                for (int t = 0; t < centres.Length; t++)
                {
                    float d = (centres[t] - p).magnitude - radii[t];
                    if (d > 0 && d * d > best) continue;
                    var a = vertices[triangles[t * 3]]; var b = vertices[triangles[t * 3 + 1]]; var c = vertices[triangles[t * 3 + 2]];
                    var q = ClosestOnTriangle(p, a, b, c, out var bary);
                    float dd = (q - p).sqrMagnitude;
                    if (dd < best) { best = dd; point = q; bestTri = t; bestBary = bary; }
                }
                if (bestTri < 0) return false;
                var na = normals[triangles[bestTri * 3]]; var nb = normals[triangles[bestTri * 3 + 1]]; var nc = normals[triangles[bestTri * 3 + 2]];
                normal = (na * bestBary.x + nb * bestBary.y + nc * bestBary.z).normalized;
                if (normal.sqrMagnitude < 0.5f)
                {
                    var a = vertices[triangles[bestTri * 3]];
                    normal = Vector3.Cross(vertices[triangles[bestTri * 3 + 1]] - a, vertices[triangles[bestTri * 3 + 2]] - a).normalized;
                }
                return true;
            }

            /// <summary>Closest point on triangle abc (Ericson, Real-Time Collision Detection 5.1.5) with barycentrics.</summary>
            static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 bary)
            {
                var ab = b - a; var ac = c - a; var ap = p - a;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0 && d2 <= 0) { bary = new Vector3(1, 0, 0); return a; }
                var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0 && d4 <= d3) { bary = new Vector3(0, 1, 0); return b; }
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0) { float v = d1 / (d1 - d3); bary = new Vector3(1 - v, v, 0); return a + v * ab; }
                var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0 && d5 <= d6) { bary = new Vector3(0, 0, 1); return c; }
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0 && d2 >= 0 && d6 <= 0) { float w = d2 / (d2 - d6); bary = new Vector3(1 - w, 0, w); return a + w * ac; }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                {
                    float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                    bary = new Vector3(0, 1 - w, w); return b + w * (c - b);
                }
                float denom = 1 / (va + vb + vc);
                float vv = vb * denom, ww = vc * denom;
                bary = new Vector3(1 - vv - ww, vv, ww);
                return a + ab * vv + ac * ww;
            }
        }
    }
}
