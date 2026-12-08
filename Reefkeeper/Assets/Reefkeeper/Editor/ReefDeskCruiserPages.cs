using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    /// <summary>The reverse of the turning leaf and the sheet underneath form the Cruiser spread.</summary>
    public static class ReefDeskCruiserPages
    {
        const string Textures = "Assets/Reefkeeper/Textures/DeskGuide/";
        const string Materials = "Assets/Reefkeeper/Generated/DeskGuide/";
        const string Poster = "Cruiser poster - back of leaf";
        const string Under = "Cruiser right fixed PVC page";
        const string Tab = "Page tab - pinch to turn";

        [MenuItem("Reefkeeper/Art/Apply Cruiser slate pages and tabs")]
        public static void ApplyFromMenu() => Apply(true);

        public static void Apply(bool save)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before editing slate pages.");
            // Source art may not yet be imported when another builder runs on first import.
            if (!AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Guide_Cruiser_Poster.png") ||
                !AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + "Guide_Cruiser_Diagram.png")) return;
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            var root = desk ? desk.transform.Find("Dive slate - editable") : null;
            var hingeT = root ? root.Find("Page hinge - pinch to flip") : null;
            var turn = hingeT ? hingeT.GetComponent<ReefDeskPage>() : null;
            var leaf = turn ? turn.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == "Right turning PVC page") : null;
            if (!leaf) throw new InvalidOperationException("The ring-bound worktable slate is missing.");
            Undo.RegisterFullObjectHierarchyUndo(root.gameObject, "Add Cruiser slate spread");
            foreach (var old in new[] { leaf.transform.Find(Poster), root.Find(Under), leaf.transform.Find(Tab) })
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
            turn.colliders.RemoveAll(c => !c);
            turn.turnAngle = 180;
            var bounds = leaf.sharedMesh.bounds;
            var poster = ArtMaterial("Guide_Cruiser_Poster", "DeskGuide_CruiserPoster");
            var diagram = ArtMaterial("Guide_Cruiser_Diagram", "DeskGuide_CruiserDiagram");
            Art(leaf.transform, Poster, bounds, poster, true);

            var under = new GameObject(Under, typeof(MeshFilter), typeof(MeshRenderer));
            Undo.RegisterCreatedObjectUndo(under, "Add Cruiser slate spread");
            under.transform.SetParent(root, false);
            under.GetComponent<MeshFilter>().sharedMesh = leaf.sharedMesh;
            under.GetComponent<MeshRenderer>().sharedMaterial = leaf.GetComponent<MeshRenderer>().sharedMaterial;
            Art(under.transform, "Cruiser diagram - editable", bounds, diagram, false);

            BuildTab(leaf.transform, turn, Tab, new Vector3(bounds.max.x + .012f, .092f, 0), false, false);
            EditorUtility.SetDirty(turn);
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
            AssetDatabase.SaveAssets();
            if (save) EditorSceneManager.SaveScene(desk.gameObject.scene);
        }

        internal static Material ArtMaterial(string textureName, string name)
        {
            var path = Textures + textureName + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var material = Material(name, Color.white);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            material.SetFloat("_Cull", (float)CullMode.Back);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Material Material(string name, Color color)
        {
            string path = Materials + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            mat.SetFloat("_Smoothness", .2f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        internal static void Art(Transform parent, string name, Bounds bounds, Material mat, bool reverse)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = name;
            quad.transform.SetParent(parent, false);
            float h = bounds.size.y - .018f;
            float w = Mathf.Min(bounds.size.x - .018f, h * 8 / 11);
            quad.transform.localPosition = new Vector3(bounds.center.x, bounds.center.y, reverse ? bounds.max.z + .0008f : bounds.min.z - .0008f);
            quad.transform.localRotation = reverse ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
            quad.transform.localScale = new Vector3(w, h, 1);
            quad.GetComponent<MeshRenderer>().sharedMaterial = mat;
            quad.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        // pointRight: the front arrow advances to the right (a left-hand leaf). mintFront swaps the face colours
        // so the two tabs read as different pages.
        internal static void BuildTab(Transform leaf, ReefDeskPage turn, string name, Vector3 position, bool pointRight, bool mintFront)
        {
            var root = new GameObject(name).transform;
            root.SetParent(leaf, false);
            root.localPosition = position;
            var mint = Material("DeskGuide_TabMint", new Color(.52f, .76f, .65f));
            var orange = Material("DeskGuide_TabApricot", new Color(.92f, .62f, .36f));
            var cream = Material("DeskGuide_TabArrow", new Color(1f, .96f, .83f));
            var meshPath = Materials + "DeskGuide_RoundedTab.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (!mesh) { mesh = new Mesh { name = "Rounded PVC page tab" }; AssetDatabase.CreateAsset(mesh, meshPath); }
            // Two flat rounded faces plus a thin rim, no extra subdivision or texture.
            var v = new List<Vector3>(); var front = new List<int>(); var back = new List<int>(); var edge = new List<int>();
            const float w = .045f, h = .075f, r = .009f, z = .0038f;
            for (int face = 0; face < 2; face++)
                for (int corner = 0; corner < 4; corner++)
                    for (int i = 0; i <= 4; i++)
                    {
                        float a = (corner * 90 + i * 22.5f) * Mathf.Deg2Rad;
                        float cx = corner == 0 || corner == 3 ? w / 2 - r : -w / 2 + r;
                        float cy = corner < 2 ? h / 2 - r : -h / 2 + r;
                        v.Add(new Vector3(cx + r * Mathf.Cos(a), cy + r * Mathf.Sin(a), face == 0 ? -z : z));
                    }
            int n = v.Count / 2;
            for (int i = 1; i < n - 1; i++) { front.AddRange(new[] { 0, i + 1, i }); back.AddRange(new[] { n, n + i, n + i + 1 }); }
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; edge.AddRange(new[] { i, j, n + j, i, n + j, n + i }); }
            mesh.Clear();mesh.SetVertices(v);mesh.subMeshCount = 3;mesh.SetTriangles(front, 0);mesh.SetTriangles(back, 1);mesh.SetTriangles(edge, 2);mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials = mintFront ? new[] { mint, orange, orange } : new[] { orange, mint, mint };
            var collider = root.gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(w, h, .014f);
            turn.colliders.Add(collider);
            // Front points left to advance; after the leaf turns its reverse points right to return.
            Arrow(root, pointRight ? "Next - right arrow" : "Next - left arrow", cream, false, pointRight);
            Arrow(root, pointRight ? "Previous - left arrow" : "Previous - right arrow", cream, true, pointRight);
        }

        static void Arrow(Transform tab, string name, Material mat, bool back, bool pointRight)
        {
            var root = new GameObject(name).transform;
            root.SetParent(tab, false);root.localPosition = new Vector3(0, 0, back ? .0047f : -.0047f);
            if (pointRight) root.localRotation = Quaternion.Euler(0, 0, 180);
            // Both local chevrons point left; the reverse becomes right when rotated 180 degrees.
            for (int i = 0; i < 2; i++)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.name = "Arrow stroke";bar.transform.SetParent(root, false);
                bar.transform.localPosition = new Vector3(0, i == 0 ? .005f : -.005f, 0);
                bar.transform.localRotation = Quaternion.Euler(0, 0, i == 0 ? 45 : -45);
                bar.transform.localScale = new Vector3(.017f, .003f, .001f);
                bar.GetComponent<MeshRenderer>().sharedMaterial = mat;
                bar.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }
}
