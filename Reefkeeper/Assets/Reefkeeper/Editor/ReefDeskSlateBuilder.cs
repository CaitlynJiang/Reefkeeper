using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    public static class ReefDeskSlateBuilder
    {
        const string Folder = "Assets/Reefkeeper/Generated/DeskSlate";
        [Serializable] sealed class MeshFile { public Part[] parts; }
        [Serializable] sealed class Part
        {
            public string name, material, group;
            public Vector3[] vertices;
            public int[] triangles;
        }

        [MenuItem("Reefkeeper/Art/Update desk dive slate")]
        public static void Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before editing the desk.");
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            if (!desk) throw new InvalidOperationException("Open the scene containing the initial worktable.");
            var source = JsonUtility.FromJson<MeshFile>(File.ReadAllText("../ArtSource/DeskSlate/DeskSlate.meshes.json"));
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            Undo.RegisterFullObjectHierarchyUndo(desk.gameObject, "Update desk dive slate");
            foreach (var name in new[] { "Small board stand foot", "Board stand stem", "Dive board - adjust tilt here", "Dive slate - editable" })
            {
                var old = desk.transform.Find(name);
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
            }
            var tabletop = desk.transform.Find("Single tabletop");
            float top = tabletop.localPosition.y + tabletop.localScale.y / 2;
            float rear = tabletop.localPosition.z + tabletop.localScale.z / 2;
            var root = new GameObject("Dive slate - editable").transform;
            root.SetParent(desk.transform, false);
            root.localRotation = Quaternion.Euler(18, 0, 0);
            // Place the ring's mounting foot directly on the rear edge of this tabletop.
            root.localPosition = new Vector3(0, top + .004f, rear - .035f)
                - root.localRotation * new Vector3(-.105f, -.315f, .012f);
            var hinge = new GameObject("Page hinge - pinch to flip").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(0, 0, -.018f);
            var turn = hinge.gameObject.AddComponent<ReefDeskPage>();
            turn.hinge = hinge;
            turn.turnAngle = 180;

            foreach (var part in source.parts)
            {
                string path = Folder + "/" + part.name + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (!mesh) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, path); }
                mesh.Clear();
                mesh.name = part.name;
                mesh.vertices = part.vertices;
                mesh.triangles = part.triangles;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                var obj = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(part.group == "Leaf" ? hinge : root, false);
                obj.GetComponent<MeshFilter>().sharedMesh = mesh;
                obj.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(part.material);
                if (part.group == "Leaf")
                {
                    var collider = obj.AddComponent<BoxCollider>();
                    collider.center = mesh.bounds.center;
                    collider.size = mesh.bounds.size;
                    turn.colliders.Add(collider);
                }
            }
            ReefDeskGuideArt.Apply(false);
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
            EditorSceneManager.SaveScene(desk.gameObject.scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root.gameObject;
        }

        static Material MaterialFor(string name)
        {
            string path = Folder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            mat.color = name switch
            {
                "PVC" => new Color(.92f, .94f, .9f),
                "Mint" => new Color(.52f, .77f, .65f),
                "Strap" => new Color(.12f, .19f, .16f),
                _ => new Color(.58f, .64f, .61f)
            };
            mat.SetFloat("_Smoothness", .28f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        public static void BuildBatch()
        {
            EditorSceneManager.OpenScene("Assets/Reefkeeper/Scenes/ImmersiveOpening.unity");
            Build();
            Review();
        }

        public static void Review()
        {
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            var turn = desk.GetComponentInChildren<ReefDeskPage>();
            var root = desk.transform.Find("Dive slate - editable");
            var sheets = root.GetComponentsInChildren<MeshFilter>().Where(m => m.name.Contains("PVC page")).ToArray();
            if (sheets.Length < 2 || sheets.Any(s => Vector3.Distance(s.sharedMesh.bounds.size, sheets[0].sharedMesh.bounds.size) > .0001f))
                throw new Exception("The two slate pages must have matching dimensions.");
            if (turn.colliders.Count < 1 || turn.colliders.Any(c => !c) || desk.transform.Find("Board stand stem"))
                throw new Exception("Page interaction or stand replacement failed.");
            string output = Path.GetFullPath("../artifacts/desk-slate");
            Directory.CreateDirectory(output);
            Capture(desk.transform, output + "/unity-desk.png");
            turn.hinge.localRotation = Quaternion.Euler(0, turn.turnAngle, 0);
            Capture(desk.transform, output + "/unity-page-turned.png");
            turn.hinge.localRotation = Quaternion.identity;
            Debug.Log("DESK SLATE PASS: equal pages, existing interaction connected, stand removed.");
        }

        static void Capture(Transform desk, string path)
        {
            var obj = new GameObject("Slate review camera", typeof(Camera));
            var cam = obj.GetComponent<Camera>();
            cam.transform.position = desk.TransformPoint(new Vector3(1.5f, 2.05f, -2.5f));
            cam.transform.LookAt(desk.TransformPoint(new Vector3(0, 1.07f, .08f)));
            cam.fieldOfView = 42;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 100;
            var rt = new RenderTexture(1440, 1100, 24);
            var prior = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = prior;
            cam.targetTexture = null;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(obj);
        }
    }
}
