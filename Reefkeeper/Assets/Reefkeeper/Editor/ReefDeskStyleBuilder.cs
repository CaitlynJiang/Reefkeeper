using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Reefkeeper.Editor
{
    public static class ReefDeskStyleBuilder
    {
        const string Folder = "Assets/Reefkeeper/Generated/DeskTrial/";

        [MenuItem("Reefkeeper/Art/Apply brown outlined worktable")]
        public static void Apply()
        {
            if (Application.isPlaying) throw new System.InvalidOperationException("Stop Play before editing the table.");
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            if (!desk) throw new System.InvalidOperationException("No worktable found.");
            var wood = AssetDatabase.LoadAssetAtPath<Material>(Folder + "WorktableWood.mat");
            if (!wood)
            {
                wood = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/MusicCorner/Mc_wood.mat"));
                wood.name = "Worktable brown wood";
                AssetDatabase.CreateAsset(wood, Folder + "WorktableWood.mat");
            }
            var outline = AssetDatabase.LoadAssetAtPath<Material>(Folder + "WorktableOutline.mat");
            if (!outline)
            {
                outline = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/CatShop/Toon_Outline.mat"));
                outline.name = "Worktable black outline";
                outline.SetColor("_BaseColor", new Color(.045f, .035f, .025f, 1));
                AssetDatabase.CreateAsset(outline, Folder + "WorktableOutline.mat");
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "WorktableOutlineCube.asset");
            if (!mesh)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh = Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
                Object.DestroyImmediate(cube);
                mesh.name = "Inverted cube outline";
                var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                { int tmp = triangles[i]; triangles[i] = triangles[i + 1]; triangles[i + 1] = tmp; }
                mesh.triangles = triangles;
                mesh.normals = mesh.normals.Select(n => -n).ToArray();
                AssetDatabase.CreateAsset(mesh, Folder + "WorktableOutlineCube.asset");
            }
            Undo.RegisterFullObjectHierarchyUndo(desk.gameObject, "Brown worktable and outline");
            foreach (Transform part in desk.transform)
            {
                if (part.name != "Single tabletop" && part.name != "Leg") continue;
                var renderer = part.GetComponent<MeshRenderer>();
                if (!renderer) continue;
                renderer.sharedMaterial = wood;
                var edge = part.Find("Black outline - visual only");
                if (!edge)
                {
                    edge = new GameObject("Black outline - visual only", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    edge.SetParent(part, false);
                }
                // 2.5 mm on each side; compensate for the thin tabletop and tall legs separately.
                var scale = part.lossyScale;
                edge.localScale = new Vector3(1 + .005f / Mathf.Abs(scale.x),
                    1 + .005f / Mathf.Abs(scale.y), 1 + .005f / Mathf.Abs(scale.z));
                edge.GetComponent<MeshFilter>().sharedMesh = mesh;
                var ink = edge.GetComponent<MeshRenderer>();
                ink.sharedMaterial = outline;
                ink.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ink.receiveShadows = false;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
            EditorSceneManager.SaveScene(desk.gameObject.scene);
        }
    }
}
