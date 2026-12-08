using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Reefkeeper.Editor
{
    // Puts the wordless tutorial art (brush -> algae, file -> fire coral) on the
    // worktable's slate pages as thin overlay quads. Re-run after
    // "Update desk dive slate", which rebuilds the slate and removes the overlays.
    [InitializeOnLoad]
    public static class ReefDeskGuideArt
    {
        const string TexFolder = "Assets/Reefkeeper/Textures/DeskGuide";
        const string MatFolder = "Assets/Reefkeeper/Generated/DeskGuide";
        const string OverlayName = "Guide art";
        static readonly (string page, string texture, string material)[] Pages =
        {
            ("Left fixed PVC page", "Guide_Left_Algae_Brush", "DeskGuide_LeftAlgae"),
            ("Right turning PVC page", "Guide_Right_FireCoral_File", "DeskGuide_RightFireCoral"),
        };

        static ReefDeskGuideArt()
        {
            // Apply once automatically when the worktable scene is open and the pages have no art yet.
            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying) return;
                var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
                if (!desk) return;
                var pages = Pages.Select(p => Find(desk.transform, p.page)).ToArray();
                if (pages.All(p => p) && pages.Any(p => !p.Find(OverlayName))) Apply(false);
            };
        }

        [MenuItem("Reefkeeper/Art/Apply desk guide pages")]
        public static void ApplyFromMenu() => Apply(true);

        public static void Apply(bool save)
        {
            if (Application.isPlaying) { Debug.LogWarning("Stop Play before editing the desk."); return; }
            var desk = Object.FindFirstObjectByType<ReefDeskTrial>();
            if (!desk) { Debug.LogWarning("Open the scene containing the worktable (ReefDeskTrial)."); return; }
            System.IO.Directory.CreateDirectory(MatFolder);
            int done = 0;
            foreach (var (pageName, texName, matName) in Pages)
            {
                var page = Find(desk.transform, pageName);
                var mf = page ? page.GetComponent<MeshFilter>() : null;
                if (!mf || !mf.sharedMesh) { Debug.LogWarning($"Desk guide: page '{pageName}' not found."); continue; }
                var mat = MaterialFor(texName, matName);
                if (!mat) continue;

                var old = page.Find(OverlayName);
                if (old) Undo.DestroyObjectImmediate(old.gameObject);
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.name = OverlayName;
                Undo.RegisterCreatedObjectUndo(quad, "Apply desk guide pages");
                quad.transform.SetParent(page, false);
                // Unity's Quad faces -Z, the side the player sees with the slate closed.
                var b = mf.sharedMesh.bounds;
                const float inset = .01f;
                float h = b.size.y - 2 * inset, w = Mathf.Min(b.size.x - 2 * inset, h * 1024f / 1440f);
                quad.transform.localPosition = new Vector3(b.center.x, b.center.y, b.min.z - .0006f);
                quad.transform.localRotation = Quaternion.identity;
                quad.transform.localScale = new Vector3(w, h, 1);
                var r = quad.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                done++;
            }
            ReefDeskCruiserPages.Apply(false);
            ReefDeskTipsPages.Apply(false);
            EditorSceneManager.MarkSceneDirty(desk.gameObject.scene);
            if (save) EditorSceneManager.SaveScene(desk.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"Desk guide: art placed on {done}/2 slate pages" + (save ? " and scene saved." : ". Save the scene to keep it."));
        }

        static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        static Material MaterialFor(string texName, string matName)
        {
            string texPath = $"{TexFolder}/{texName}.png";
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti &&
                (ti.wrapMode != TextureWrapMode.Clamp || !ti.alphaIsTransparency || ti.maxTextureSize != 2048))
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.maxTextureSize = 2048;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (!tex) { Debug.LogWarning($"Desk guide: missing texture {texPath}."); return null; }
            string matPath = $"{MatFolder}/{matName}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = matName };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.color = Color.white;
            mat.SetFloat("_Smoothness", .28f);
            mat.SetFloat("_AlphaClip", 1);
            mat.SetFloat("_Cutoff", .5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
