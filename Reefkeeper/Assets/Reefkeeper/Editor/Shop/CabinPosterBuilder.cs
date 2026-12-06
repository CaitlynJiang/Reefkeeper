using System.IO;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Reefkeeper.ShopTools
{
    /// <summary>
    /// The observation cabin poster (Figma "Poster · Observation Cabin"): a thick card on a wooden stand,
    /// Resources/Shop/CabinPoster.prefab, and an instance at the far right of the cat stall in the open scene.
    /// </summary>
    public static class CabinPosterBuilder
    {
        const string Art = "Assets/Reefkeeper/Textures/Shop/ObservationCabinPoster.png";
        const string PrefabPath = "Assets/Reefkeeper/Resources/Shop/CabinPoster.prefab";
        const string MatDir = "Assets/Reefkeeper/Materials/CabinPoster";
        const float Width = .6f, Height = .8f, Thickness = .035f, Centre = .98f;

        [MenuItem("Reefkeeper/Shop/Build and place cabin poster - 生成观景台海报")]
        public static void BuildAndPlace() => Place(Build());

        public static GameObject Build()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            var importer = (TextureImporter)AssetImporter.GetAtPath(Art);
            if (!importer) { Debug.LogWarning("[Shop] Missing " + Art); return null; }
            if (importer.maxTextureSize != 1024 || importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.maxTextureSize = 1024; importer.wrapMode = TextureWrapMode.Clamp; importer.mipmapEnabled = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            var picture = Toon("CabinPoster_Picture", Color.white, .35f);
            picture.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art));
            picture.SetFloat("_CausticsAmount", .15f);
            EditorUtility.SetDirty(picture);
            var card = Toon("CabinPoster_Card", new Color(.97f, .93f, .81f), .1f);
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/PhotoBoard/Pb_wood.mat");
            var dark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/PhotoBoard/Pb_wood_d.mat");

            var root = new GameObject("CabinPoster");
            var stand = new GameObject("Stand").transform; stand.SetParent(root.transform, false);
            foreach (int side in new[] { -1, 1 })
            {
                Box(stand, "Post", new Vector3(side * .2f, .72f, -.055f), new Vector3(.055f, 1.5f, .055f), wood);
                Box(stand, "Foot", new Vector3(side * .2f, .03f, 0), new Vector3(.07f, .07f, .42f), dark);
            }
            Box(stand, "Top rail", new Vector3(0, 1.42f, -.055f), new Vector3(.62f, .055f, .07f), dark);
            Box(stand, "Ledge", new Vector3(0, Centre - Height * .5f - .03f, -.02f), new Vector3(.56f, .04f, .1f), dark);

            var poster = new GameObject("Poster"); poster.transform.SetParent(root.transform, false);
            poster.transform.localPosition = new Vector3(0, Centre, 0);
            poster.AddComponent<BoxCollider>().size = new Vector3(Width, Height, Thickness + .03f);
            Box(poster.transform, "Card", Vector3.zero, new Vector3(Width, Height, Thickness), card);
            var front = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(front.GetComponent<Collider>());
            front.name = "Picture";
            front.transform.SetParent(poster.transform, false);
            front.transform.localPosition = new Vector3(0, 0, Thickness * .5f + .001f);
            front.transform.localRotation = Quaternion.Euler(0, 180, 0);
            front.transform.localScale = new Vector3(Width, Height, 1);
            var r = front.GetComponent<MeshRenderer>(); r.sharedMaterial = picture; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var offer = root.AddComponent<ObservationCabinOffer>();
            offer.poster = poster; offer.stand = stand;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        public static void Place(GameObject prefab)
        {
            var stall = GameObject.Find("CatStall");
            if (!prefab || !stall) { Debug.LogWarning("[Shop] No poster prefab or no CatStall in the open scene."); return; }
            foreach (var old in Object.FindObjectsByType<ObservationCabinOffer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Object.DestroyImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stall.scene);
            inst.name = "Cabin poster 观景台海报";
            var front = Vector3.ProjectOnPlane(stall.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, front); // the customer's left
            var spot = stall.transform.position - right * 3.35f + front * .95f;
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(spot + Vector3.up * 5, Vector3.down, 15, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(inst.transform) && hit.point.y > best) best = hit.point.y;
            if (best > float.NegativeInfinity) spot.y = best;
            inst.transform.SetPositionAndRotation(spot, Quaternion.LookRotation((front + right * .3f).normalized, Vector3.up));
            EditorSceneManager.MarkSceneDirty(stall.scene);
            Selection.activeGameObject = inst;
        }

        static void Box(Transform parent, string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at; go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static Material Toon(string name, Color color, float selfLight)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Toon")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Emission", selfLight);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
