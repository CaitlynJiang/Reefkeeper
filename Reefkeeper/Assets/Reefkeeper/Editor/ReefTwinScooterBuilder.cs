using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Editor
{
    /// <summary>Explicit, one-time authoring of a low-poly scooter. Saved parts remain editable.</summary>
    public static class ReefTwinScooterBuilder
    {
        public const string Folder = "Assets/Reefkeeper/Generated/TwinScooter";
        public const string PrefabPath = Folder + "/TwinScooter.prefab";

        public static string Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before creating assets.");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)) return PrefabPath;
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Reefkeeper/Generated", "TwinScooter");
            var white = MakeMaterial("Shell white", new Color(.86f, .88f, .85f));
            var gray = MakeMaterial("Grip gray", new Color(.19f, .23f, .25f));
            var yellow = MakeMaterial("Safety yellow", new Color(1f, .75f, .13f));

            var bodyMesh = SaveMesh("Central pod", Lathe(new[] {
                new Vector2(0, -.205f), new Vector2(.052f, -.183f), new Vector2(.076f, -.12f),
                new Vector2(.079f, .045f), new Vector2(.063f, .139f), new Vector2(.035f, .183f), new Vector2(0, .202f)
            }, 12));
            var shellMesh = SaveMesh("Thruster hollow shell", Lathe(new[] {
                new Vector2(.066f, -.13f), new Vector2(.081f, -.11f), new Vector2(.081f, .087f),
                new Vector2(.067f, .121f), new Vector2(.035f, .143f), new Vector2(0, .148f),
                new Vector2(0, .105f), new Vector2(.052f, .10f), new Vector2(.063f, .075f),
                new Vector2(.063f, -.11f), new Vector2(.066f, -.13f)
            }, 12));
            var bandMesh = SaveMesh("Thruster yellow band", Lathe(new[] {
                new Vector2(.0814f, .026f), new Vector2(.082f, .029f), new Vector2(.082f, .043f), new Vector2(.0814f, .046f)
            }, 12));
            var grilleMesh = SaveMesh("Intake grille", Grille());
            var handleMesh = SaveMesh("Handle", Lathe(new[] {
                new Vector2(0, -.067f), new Vector2(.019f, -.067f), new Vector2(.022f, -.055f),
                new Vector2(.022f, .055f), new Vector2(.019f, .067f), new Vector2(0, .067f)
            }, 8));
            var crossbarMesh = HandlebarMesh();

            var root = new GameObject("Twin scooter whitebox");
            try
            {
                var scooter = root.AddComponent<ReefScooterPrototype>();
                scooter.collisionRadius = .32f;
                var rigidbody = root.AddComponent<Rigidbody>(); rigidbody.isKinematic = true; rigidbody.useGravity = false;
                var body = Part(root.transform, "Central white pod", bodyMesh, white, Vector3.zero);
                body.transform.localScale = new Vector3(1, .84f, 1);
                Box(root.transform, "Top gray inset", new Vector3(0, .066f, .014f), new Vector3(.047f, .012f, .11f), gray);
                Box(root.transform, "Forward yellow marker", new Vector3(0, .063f, .11f), new Vector3(.045f, .014f, .035f), yellow);
                AddHandlebar(root.transform, crossbarMesh, gray);

                for (int hand = 0; hand < 2; hand++)
                {
                    float side = hand == 0 ? -1 : 1;
                    var pod = new GameObject(hand == 0 ? "Left thruster" : "Right thruster");
                    pod.transform.SetParent(root.transform, false);
                    pod.transform.localPosition = new Vector3(side * .30f, 0, .012f);
                    pod.transform.localScale = new Vector3(.87f, .87f, 1);
                    Part(pod.transform, "White hollow shell", shellMesh, white, Vector3.zero);
                    Part(pod.transform, "Yellow band", bandMesh, yellow, Vector3.zero);
                    Part(pod.transform, "Recessed gray grille", grilleMesh, gray, Vector3.zero);

                    var gripObject = new GameObject(hand == 0 ? "Left grip" : "Right grip");
                    gripObject.transform.SetParent(root.transform, false);
                    gripObject.transform.localPosition = new Vector3(side * .18f, 0, -.028f);
                    var handle = Part(gripObject.transform, "Gray handle", handleMesh, gray, Vector3.zero);
                    handle.transform.localRotation = Quaternion.Euler(0, 90, 0);
                    // Root children are intentional: the shared propulsion solver uses local grip positions.
                    var collider = gripObject.AddComponent<SphereCollider>(); collider.radius = .075f; collider.isTrigger = false;
                    var grip = gripObject.AddComponent<ReefScooterGrip>(); grip.scooter = scooter; grip.hand = hand;
                    grip.colliders.Clear(); grip.colliders.Add(collider);
                    if (hand == 0) scooter.leftGrip = grip; else scooter.rightGrip = grip;
                }

                int triangles = 0;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>()) triangles += mf.sharedMesh.triangles.Length / 3;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("Twin scooter authored: " + triangles + " triangles, 3 shared materials, 0.743 m width, 0.407 m length, 0.36 m grip spacing. " + PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            return PrefabPath;
        }

        // Explicit migration of the first whitebox; keeps the scene placement and grip centres.
        public static string UseHorizontalHandlebar()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before editing the prefab.");
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var gray = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Grip gray.mat");
                foreach (var grip in root.GetComponentsInChildren<ReefScooterGrip>())
                {
                    var supports = grip.transform.Find("Yellow handle supports");
                    if (supports) UnityEngine.Object.DestroyImmediate(supports.gameObject);
                    var handle = grip.transform.Find("Gray handle");
                    if (!handle) throw new InvalidOperationException("Missing authored grip visual.");
                    handle.localRotation = Quaternion.Euler(0, 90, 0);
                }
                if (!root.transform.Find("Horizontal handlebar")) AddHandlebar(root.transform, HandlebarMesh(), gray);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            return "Saved one transverse handlebar with two selectable grip regions.";
        }

        static Mesh HandlebarMesh() => SaveMesh("Horizontal handlebar", Lathe(new[] {
            new Vector2(0, -.30f), new Vector2(.016f, -.30f), new Vector2(.018f, -.29f),
            new Vector2(.018f, .29f), new Vector2(.016f, .30f), new Vector2(0, .30f)
        }, 8));

        static void AddHandlebar(Transform parent, Mesh mesh, Material gray)
        {
            var bar = Part(parent, "Horizontal handlebar", mesh, gray, new Vector3(0, 0, -.028f));
            bar.transform.localRotation = Quaternion.Euler(0, 90, 0);
        }

        static Material MakeMaterial(string name, Color color)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", .2f); material.SetFloat("_Metallic", 0);
            AssetDatabase.CreateAsset(material, path); return material;
        }

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            string path = Folder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { UnityEngine.Object.DestroyImmediate(mesh); return existing; }
            mesh.name = name; AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; return go;
        }

        static void Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Radius/z profile, with inward returns for the hollow shell and smooth shading on broad surfaces.
        static Mesh Lathe(Vector2[] profile, int sides)
        {
            var vertices = new Vector3[profile.Length * sides];
            var triangles = new List<int>();
            for (int row = 0; row < profile.Length; row++)
            for (int segment = 0; segment < sides; segment++)
            {
                float angle = segment * Mathf.PI * 2 / sides;
                vertices[row * sides + segment] = new Vector3(Mathf.Cos(angle) * profile[row].x, Mathf.Sin(angle) * profile[row].x, profile[row].y);
                if (row == profile.Length - 1) continue;
                int a = row * sides + segment, b = row * sides + (segment + 1) % sides, c = a + sides, d = b + sides;
                if (profile[row].x > 0) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
                if (profile[row + 1].x > 0) { triangles.Add(b); triangles.Add(d); triangles.Add(c); }
            }
            var mesh = new Mesh { vertices = vertices, triangles = triangles.ToArray() };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        static Mesh Grille()
        {
            var pieces = new List<CombineInstance>();
            Add(pieces, Lathe(new[] { new Vector2(.065f, -.131f), new Vector2(.069f, -.132f), new Vector2(.069f, -.122f), new Vector2(.064f, -.121f) }, 12), Matrix4x4.identity);
            Add(pieces, Lathe(new[] { new Vector2(0, -.143f), new Vector2(.017f, -.143f), new Vector2(.021f, -.136f), new Vector2(.02f, -.114f), new Vector2(0, -.114f) }, 10), Matrix4x4.identity);
            for (int angle = 0; angle < 180; angle += 60)
                AddBox(pieces, new Vector3(0, 0, -.129f), new Vector3(.129f, .009f, .012f), Quaternion.Euler(0, 0, angle));
            return Combine(pieces);
        }

        static void Add(List<CombineInstance> pieces, Mesh mesh, Matrix4x4 matrix)
        { pieces.Add(new CombineInstance { mesh = mesh, transform = matrix }); }

        static void AddBox(List<CombineInstance> pieces, Vector3 position, Vector3 scale, Quaternion rotation)
        {
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = UnityEngine.Object.Instantiate(temp.GetComponent<MeshFilter>().sharedMesh);
            UnityEngine.Object.DestroyImmediate(temp);
            Add(pieces, mesh, Matrix4x4.TRS(position, rotation, scale));
        }

        static Mesh Combine(List<CombineInstance> pieces)
        {
            var mesh = new Mesh(); mesh.CombineMeshes(pieces.ToArray(), true, true);
            foreach (var piece in pieces) UnityEngine.Object.DestroyImmediate(piece.mesh);
            mesh.RecalculateBounds(); return mesh;
        }
    }
}
