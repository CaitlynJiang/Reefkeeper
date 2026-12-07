using System;
using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// The nursery slot the hanging rack used in ImmersiveOpening now takes a table rack with four
    /// flat cradles, the same job as RackBase_Tree: the driftwood arch (RackBase_Arch) or the ship's
    /// frame (RackBase_Ribs); either menu item swaps out whatever stands there. Finger Coral (the only
    /// coral that needed hooks) leaves Lucky Cat's stock. The cradles get the same covers as the
    /// tree's (two fire coral pads, two algae mounds), and fire coral colonies grow on the bark in
    /// place of the previous rack's, in the same slots of the workshop's reset list.
    /// </summary>
    public static class NurseryRackSlot
    {
        const string ScenePath = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string PrefabDir = "Assets/Reefkeeper/Prefabs/CoralGrowth/RackBases/";
        const string FirePadPrefab = "Assets/Reefkeeper/Generated/V3/FireCoralPad.prefab";
        const string MeshFolder = "Assets/Reefkeeper/Generated/V3";
        const string SamplesSuffix = " samples";

        /// <summary>Bases that can stand in the old hanging rack's slot (all table racks like the tree).</summary>
        static readonly string[] SlotBases = { "RackBase_Hanging", "RackBase_Arch", "RackBase_Ribs" };

        [MenuItem("Reefkeeper/CoralGrowth/Nursery slot 2-2: driftwood arch - 拱门架")]
        public static void ApplyArch() => Apply("RackBase_Arch");

        [MenuItem("Reefkeeper/CoralGrowth/Nursery slot 2-2: ship ribs - 船骨架")]
        public static void ApplyRibs() => Apply("RackBase_Ribs");

        /// <summary>Puts the named base in the slot the hanging rack used, replacing whatever stands there.</summary>
        public static void Apply(string baseName)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open ImmersiveOpening first.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + baseName + ".prefab");
            if (!prefab) throw new InvalidOperationException("Missing prefab " + baseName);

            var workshop = Object.FindFirstObjectByType<ReefWorkshop>();
            var racks = workshop.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("Coral racks"));
            var tree = Child(racks, "RackBase_Tree");
            var occupants = racks.Cast<Transform>().Where(t => SlotBases.Any(n => t.name.StartsWith(n))).ToList();
            var old = occupants.FirstOrDefault(t => !t.name.StartsWith(baseName + " "));
            var rack = occupants.FirstOrDefault(t => t.name.StartsWith(baseName + " "));
            if (!old && !rack) throw new InvalidOperationException("Nothing stands in the hanging rack's slot.");
            Undo.RegisterFullObjectHierarchyUndo(workshop.gameObject, "Nursery slot: " + baseName);

            var oldColonies = new HashSet<RackDirtPatch>();
            if (!rack)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, racks);
                rack = go.transform;
                rack.name = baseName + " " + old.name.Split(' ').Last();
                rack.SetSiblingIndex(old.GetSiblingIndex() + 1);
                rack.SetLocalPositionAndRotation(old.localPosition, old.localRotation);
                rack.localScale = old.localScale;
                // Stand on the same seabed the previous rack stood on.
                float drop = rack.GetComponent<Renderer>().bounds.min.y - old.GetComponent<Renderer>().bounds.min.y;
                rack.position -= Vector3.up * drop;
                Undo.RegisterCreatedObjectUndo(go, "Add " + baseName);
            }
            foreach (var t in occupants.Where(t => t != rack))
            {
                foreach (var p in t.GetComponentsInChildren<RackDirtPatch>(true)) oldColonies.Add(p);
                Undo.DestroyObjectImmediate(t.gameObject);
            }

            CoverSockets(tree, rack);
            var samples = AttachSamples(rack.GetComponent<MeshCollider>(), baseName, 3);
            // Same reset slots the previous rack's bark colonies used.
            var patches = new List<RackDirtPatch>();
            int next = 0;
            foreach (var p in workshop.patches)
            {
                // A rerun destroys the previous samples, which leaves their slots empty.
                if (p && !oldColonies.Contains(p)) patches.Add(p);
                else if (next < samples.Length) patches.Add(samples[next++]);
            }
            while (next < samples.Length) patches.Add(samples[next++]);
            workshop.patches = patches.Distinct().ToArray();
            EditorUtility.SetDirty(workshop);

            RemoveFingerCoralFromShop();

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Validate(baseName);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = rack.gameObject;
            Debug.Log($"[RackSlot] {baseName} stands in the old hanging rack's slot; Finger Coral is off the shop list.");
        }

        static Transform Child(Transform parent, string prefix) =>
            parent.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(prefix));

        static RackSocket[] Sockets(Transform rack) =>
            rack.GetComponentsInChildren<RackSocket>(true).OrderBy(s => s.name, StringComparer.Ordinal).ToArray();

        /// <summary>Each arch cradle gets a copy of the matching tree cradle's cover.</summary>
        static void CoverSockets(Transform tree, Transform arch)
        {
            var from = Sockets(tree);
            var to = Sockets(arch);
            for (int i = 0; i < to.Length; i++)
            {
                var src = from[i % from.Length];
                var dst = to[i];
                dst.kind = src.kind;
                dst.grade = src.grade;
                foreach (var old in dst.GetComponentsInChildren<RackDirtPatch>(true)) Object.DestroyImmediate(old.gameObject);
                dst.moss = src.moss ? Copy(src.moss, dst.transform) : null;
                EditorUtility.SetDirty(dst);
            }
        }

        static RackDirtPatch Copy(RackDirtPatch src, Transform parent)
        {
            RackDirtPatch copy;
            if (PrefabUtility.IsAnyPrefabInstanceRoot(src.gameObject))
            {
                var prefab = PrefabUtility.GetCorrespondingObjectFromSource(src);
                copy = (RackDirtPatch)PrefabUtility.InstantiatePrefab(prefab, parent);
                // The overrides the tree's pads carry: a crust fitted to the cradle, a wider trigger.
                copy.dirtVisual.GetComponent<MeshFilter>().sharedMesh = src.dirtVisual.GetComponent<MeshFilter>().sharedMesh;
                var a = src.GetComponent<BoxCollider>();
                var b = copy.GetComponent<BoxCollider>();
                b.center = a.center; b.size = a.size;
                copy.requiredTravel = src.requiredTravel;
                PrefabUtility.RecordPrefabInstancePropertyModifications(copy.dirtVisual.GetComponent<MeshFilter>());
                PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                PrefabUtility.RecordPrefabInstancePropertyModifications(copy);
            }
            else copy = Object.Instantiate(src, parent);
            copy.name = src.name;
            copy.transform.SetLocalPositionAndRotation(src.transform.localPosition, src.transform.localRotation);
            copy.transform.localScale = src.transform.localScale;
            return copy;
        }

        /// <summary>Fire coral colonies seated on the arch's front bark (legs, beam, spire), as on the tree.</summary>
        static RackDirtPatch[] AttachSamples(MeshCollider rack, string baseName, int count)
        {
            string groupName = "Fire coral / " + baseName.Replace("RackBase_", "").ToLowerInvariant() + SamplesSuffix;
            var old = rack.transform.Cast<Transform>().FirstOrDefault(t => t.name == groupName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(groupName).transform;
            group.SetParent(rack.transform, false);
            Physics.SyncTransforms();
            var prefab = AssetDatabase.LoadAssetAtPath<RackDirtPatch>(FirePadPrefab);
            // Rack-local (x, y) seen from the front, scanned bottom-up across the frame's width;
            // colonies keep apart, so they spread over legs, ribs and beams.
            var bounds = rack.sharedMesh.bounds;
            var candidates = new List<Vector2>();
            for (float y = bounds.min.y + 0.2f; y < bounds.max.y - 0.15f; y += 0.08f)
                foreach (float f in new[] { 0.15f, 0.85f, 0.35f, 0.65f, 0.5f })
                    candidates.Add(new Vector2(Mathf.Lerp(bounds.min.x, bounds.max.x, f), y));
            var result = new List<RackDirtPatch>();
            foreach (var c in candidates)
            {
                var ray = new Ray(rack.transform.TransformPoint(new Vector3(c.x, c.y, -1)), rack.transform.forward);
                if (!rack.Raycast(ray, out var hit, 5) || result.Any(p => Vector3.Distance(p.transform.position, hit.point) < 0.43f)) continue;
                var pad = (RackDirtPatch)PrefabUtility.InstantiatePrefab(prefab, group);
                pad.name = "Attached fire coral sample " + (result.Count + 1);
                var along = Vector3.ProjectOnPlane(Vector3.up, hit.normal).normalized;
                if (along.sqrMagnitude < 0.01f) along = rack.transform.forward;
                pad.transform.SetPositionAndRotation(hit.point + hit.normal * 0.004f, Quaternion.LookRotation(Vector3.Cross(along, hit.normal), hit.normal));
                var parentScale = group.lossyScale;
                float size = 0.50f + result.Count * 0.035f;
                pad.transform.localScale = new Vector3(size / parentScale.x, size / parentScale.y, size / parentScale.z);
                Conform(pad, rack, result.Count + 1);
                result.Add(pad);
                if (result.Count == count) break;
            }
            if (result.Count < count) throw new InvalidOperationException($"Could only seat {result.Count} fire coral samples on {baseName}.");
            return result.ToArray();
        }

        /// <summary>Projects the crust and each branch root onto the curved bark (as V3CleaningRefinement does for the tree).</summary>
        static void Conform(RackDirtPatch pad, MeshCollider rack, int index)
        {
            var filter = pad.dirtVisual.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(filter.sharedMesh);
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var hit = Seat(rack, pad.transform, filter.transform.TransformPoint(vertices[i]));
                vertices[i] = filter.transform.InverseTransformPoint(hit.point + pad.transform.up * 0.002f);
            }
            mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            filter.sharedMesh = SaveMesh(rack.sharedMesh.name.Replace("RackBase_", "") + "FireCoralCrust" + index, mesh);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            foreach (var spine in pad.growth)
            {
                var hit = Seat(rack, pad.transform, spine.position);
                var bend = spine.localRotation;
                var grow = (Vector3.up * 0.80f + hit.normal * 0.45f).normalized;
                var fan = Vector3.ProjectOnPlane(hit.normal, grow).normalized;
                if (fan.sqrMagnitude < 0.01f) fan = pad.transform.forward;
                spine.SetPositionAndRotation(hit.point + pad.transform.up * 0.002f, Quaternion.LookRotation(fan, grow) * bend);
                PrefabUtility.RecordPrefabInstancePropertyModifications(spine);
            }
        }

        static RaycastHit Seat(MeshCollider rack, Transform pad, Vector3 point)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (rack.Raycast(new Ray(point + pad.up * 0.20f, -pad.up), out var hit, 0.50f)) return hit;
                point = Vector3.Lerp(point, pad.position, 0.25f);   // tuck in at a narrow edge
            }
            throw new InvalidOperationException("Could not seat fire coral on " + rack.name);
        }

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            string path = MeshFolder + "/" + name + ".asset";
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

        /// <summary>Finger Coral only grew on hooks; with the hanging rack gone the cat stops selling it.</summary>
        static void RemoveFingerCoralFromShop()
        {
            foreach (var shop in Object.FindObjectsByType<CoralShop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.RecordObject(shop, "Remove Finger Coral from shop");
                shop.stock = shop.stock.Where(c => c && CoralRules.Species(c.gameObject) != CoralRules.Finger).ToArray();
                EditorUtility.SetDirty(shop);
            }
            // The decorative heap in the cart (hidden once the shop opens) shows the same lineup.
            foreach (var heap in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(t => t.name == "Cart corals (display)"))
            foreach (Transform c in heap)
                if (c.name == CoralRules.Finger && c.gameObject.activeSelf)
                {
                    Undo.RecordObject(c.gameObject, "Hide Finger Coral display");
                    c.gameObject.SetActive(false);
                }
        }

        public static void Validate(string baseName)
        {
            var workshop = Object.FindFirstObjectByType<ReefWorkshop>();
            if (workshop.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("RackBase_Hanging")))
                throw new InvalidOperationException("The hanging rack is still in the scene.");
            var arch = workshop.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith(baseName + " "));
            var sockets = Sockets(arch);
            if (sockets.Length != 4 || sockets.Any(s => s.kind != RackSocket.Kind.Table || s.grade != RackSocket.Grade.B || !s.moss))
                throw new InvalidOperationException(baseName + " needs four covered flat-cradle (B) sockets.");
            if (Object.FindObjectsByType<RackSocket>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(s => s.kind == RackSocket.Kind.Hang))
                throw new InvalidOperationException("A hanging hook socket is left in the scene.");
            if (workshop.patches.Any(p => !p)) throw new InvalidOperationException("The workshop reset list has a missing patch.");
            var samples = arch.GetComponentsInChildren<RackDirtPatch>(true).Where(p => p.name.StartsWith("Attached fire coral sample")).ToArray();
            if (samples.Length == 0 || samples.Any(p => !workshop.patches.Contains(p)))
                throw new InvalidOperationException(baseName + " fire coral samples are missing reset wiring.");
            foreach (var shop in Object.FindObjectsByType<CoralShop>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shop.stock.Any(c => c && CoralRules.Species(c.gameObject) == CoralRules.Finger))
                    throw new InvalidOperationException("Finger Coral is still in the shop stock.");
            Debug.Log($"[RackSlot] Validated: {baseName} with {sockets.Length} covered cradles, {samples.Length} bark samples, no hooks, no Finger Coral for sale.");
        }
    }
}
