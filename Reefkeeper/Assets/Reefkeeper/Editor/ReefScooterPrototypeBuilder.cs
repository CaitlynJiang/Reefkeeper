using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;

namespace Reefkeeper.Editor
{
    // Explicit authoring utility, never an automatic runtime spawn or scene-rewriting callback.
    public static class ReefScooterPrototypeBuilder
    {
        const string Folder = "Assets/Reefkeeper/Generated/ScooterPrototype";
        public static string Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before authoring the scooter.");
            if (UnityEngine.Object.FindFirstObjectByType<ReefScooterPrototype>(FindObjectsInactive.Include))
                return "Scooter already exists; edit its Transform and Inspector values directly.";
            var workshop = UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>(FindObjectsInactive.Include);
            var opening = UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>(FindObjectsInactive.Include);
            if (!workshop || !opening) throw new InvalidOperationException("Open the existing ImmersiveOpening scene first.");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Reefkeeper/Generated", "ScooterPrototype");
            var blue = Material("Ocean", new Color(.06f, .38f, .48f));
            var dark = Material("Grip", new Color(.065f, .1f, .12f));
            var yellow = Material("Marker", new Color(1, .73f, .2f));
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Wheel.asset");
            if (!mesh) { mesh = Wheel(); AssetDatabase.CreateAsset(mesh, Folder + "/Wheel.asset"); }
            var root = new GameObject("Scooter prototype");
            var scooter = root.AddComponent<ReefScooterPrototype>();
            var body = root.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            var ring = new GameObject("Wheel"); ring.transform.SetParent(root.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = mesh;
            ring.AddComponent<MeshRenderer>().sharedMaterial = blue;
            Box(root.transform, "Crossbar", Vector3.zero, new Vector3(.43f, .035f, .04f), blue);
            Box(root.transform, "Hub", Vector3.zero, new Vector3(.10f, .085f, .07f), yellow);
            Box(root.transform, "Top marker", new Vector3(0, .23f, 0), new Vector3(.05f, .05f, .055f), yellow);
            scooter.leftGrip = Grip(root.transform, scooter, 0, dark);
            scooter.rightGrip = Grip(root.transform, scooter, 1, dark);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/ScooterPrototype.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            root = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(root, "Place scooter prototype");
            scooter = root.GetComponent<ReefScooterPrototype>();
            scooter.swimmer = workshop.xrGroup.GetComponentInChildren<ReefXRSwim>(true);
            scooter.desktopSwimmer = workshop.desktopPlayer.GetComponent<DiveMotor>();
            Undo.RecordObject(scooter.desktopSwimmer, "Connect desktop scooter controls");
            scooter.desktopSwimmer.scooter = scooter;
            EditorUtility.SetDirty(scooter.desktopSwimmer);
            if (!scooter.swimmer) throw new InvalidOperationException("Existing XR swim motor missing.");
            Undo.RecordObject(scooter.swimmer, "Connect scooter propulsion");
            scooter.swimmer.scooter = scooter;
            // Beside the tool table, close to the incoming player, clear of brushes and whiteboards.
            root.transform.position = workshop.brushHome.parent.position + new Vector3(1.05f, .55f, -.65f);
            root.transform.rotation = Quaternion.Euler(0, opening.underwaterHeading, 0);
            if (opening.underwaterEnvironment) root.transform.SetParent(opening.underwaterEnvironment.transform, true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(scooter);
            PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
            EditorUtility.SetDirty(scooter.swimmer);
            EditorSceneManager.MarkSceneDirty(root.scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(root.scene);
            Selection.activeGameObject = root;
            SceneView.lastActiveSceneView?.Frame(new Bounds(root.transform.position, Vector3.one * 1.4f), false);
            return "Created editable scooter prefab beside tool table: " + root.transform.position + "; 444 triangles; two near-only grips. Scene saved.";
        }

        static Material Material(string name, Color color)
        {
            string path = Folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", .25f);
                AssetDatabase.CreateAsset(m, path);
            }
            return m;
        }

        static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material; return go;
        }

        static ReefScooterGrip Grip(Transform parent, ReefScooterPrototype scooter, int hand, Material material)
        {
            var go = new GameObject(hand == 0 ? "Left grip" : "Right grip");
            go.transform.SetParent(parent, false); go.transform.localPosition = Vector3.right * (hand == 0 ? -.23f : .23f);
            Box(go.transform, "Grip visual", Vector3.zero, new Vector3(.055f, .14f, .065f), material);
            var collider = go.AddComponent<SphereCollider>(); collider.radius = .085f; collider.isTrigger = false;
            var grip = go.AddComponent<ReefScooterGrip>(); grip.scooter = scooter; grip.hand = hand;
            grip.colliders.Clear(); grip.colliders.Add(collider); return grip;
        }

        public static string UseCompactWheel()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before authoring the scooter.");
            string path = Folder + "/ScooterPrototype.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Wheel slim.asset");
                if (!mesh) { mesh = Wheel(.023f * .8f); AssetDatabase.CreateAsset(mesh, Folder + "/Wheel slim.asset"); }
                root.transform.localScale = Vector3.one * .8f;
                root.transform.Find("Wheel").GetComponent<MeshFilter>().sharedMesh = mesh;
                root.transform.Find("Crossbar").localScale = new Vector3(.43f, .035f * .8f, .04f * .8f);
                foreach (var grip in root.GetComponentsInChildren<ReefScooterGrip>())
                {
                    grip.transform.Find("Grip visual").localScale = new Vector3(.055f * .8f, .14f, .065f * .8f);
                    // Keep the same world-space acquisition tolerance after reducing the visuals.
                    grip.GetComponent<SphereCollider>().radius = .085f / .8f;
                }
                foreach (var dock in root.GetComponentsInChildren<ReefToolDock>())
                    dock.transform.localScale = Vector3.one / .8f; // Tools retain their original size.
                root.GetComponent<ReefScooterPrototype>().collisionRadius = .25f * .8f;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                return "Compact ring: 80% overall scale, 80% extra tube/grip thickness, unchanged mesh triangle count and world grab tolerance.";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Mesh Wheel(float tubeRadius = .023f)
        {
            const int around = 32, tube = 6;
            var vertices = new Vector3[around * tube]; var normals = new Vector3[vertices.Length];
            var indices = new int[around * tube * 6];
            for (int a = 0; a < around; a++)
            for (int b = 0; b < tube; b++)
            {
                float theta = a * Mathf.PI * 2 / around, phi = b * Mathf.PI * 2 / tube;
                var radial = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0);
                int i = a * tube + b;
                normals[i] = radial * Mathf.Cos(phi) + Vector3.forward * Mathf.Sin(phi);
                vertices[i] = radial * .23f + normals[i] * tubeRadius;
                int j = ((a + 1) % around) * tube + b, k = a * tube + (b + 1) % tube, l = ((a + 1) % around) * tube + (b + 1) % tube;
                int t = i * 6; indices[t] = i; indices[t+1] = j; indices[t+2] = k; indices[t+3] = k; indices[t+4] = j; indices[t+5] = l;
            }
            var mesh = new Mesh { name = "Scooter wheel 384 triangles", vertices = vertices, normals = normals, triangles = indices };
            mesh.RecalculateBounds(); return mesh;
        }
    }
}
