using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Reefkeeper.ShopTools
{
    /// <summary>
    /// The luxury observation deck, a whale of timber slats (D:/blender-5.2.3/projects/whale_deck, exported by
    /// export_whale_deck.py as one mesh with a submesh per material). Builds toon materials in the Blender colours,
    /// the game's glass for the canopy/balustrade, simple colliders (deck, pier, benches), and
    /// Resources/Shop/WhaleObservatory.prefab with the deck top at the root, facing the same way as the cabin.
    /// The mesh stays readable so the building animation can take it apart.
    /// </summary>
    public static class WhaleObservatoryBuilder
    {
        const string ModelPath = "Assets/Reefkeeper/Meshes/WhaleObservatory/WhaleObservatory.fbx";
        const string MatDir = "Assets/Reefkeeper/Materials/WhaleObservatory";
        const string PrefabPath = "Assets/Reefkeeper/Resources/Shop/WhaleObservatory.prefab";
        const string OutlinePath = "Assets/Reefkeeper/Materials/CatShop/Toon_Outline.mat";

        // Blender names -> colour, self light
        static readonly Dictionary<string, (string hex, float light)> Toon = new Dictionary<string, (string, float)>
        {
            ["Whale_Slats"] = ("B48C68", 0f), ["Whale_Slats_Low"] = ("9A7354", 0f), ["Deck_Timber"] = ("5E3A2C", 0f),
            ["Dark_Bronze"] = ("36352F", 0f), ["Cable"] = ("26302B", 0f), ["Glass_Floor"] = ("4F8F88", .1f),
            ["Cushions"] = ("B9773A", .05f), ["Moss"] = ("4E6638", 0f), ["Lamps"] = ("FFD9A0", 1f),
        };

        [MenuItem("Reefkeeper/Shop/Build whale observatory - 生成豪华观景台")]
        public static GameObject Build()
        {
            if (!File.Exists(ModelPath)) { Debug.LogWarning("[Shop] Run export_whale_deck.py first."); return null; }
            Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.bakeAxisConversion = true;
            importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = true;           // the building animation splits it into pieces
            importer.importNormals = ModelImporterNormals.Import;
            foreach (var kv in Toon) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), ToonMat(kv.Key, kv.Value.hex, kv.Value.light));
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Glass"), GlassMat());
            var outline = AssetDatabase.LoadAssetAtPath<Material>(OutlinePath);
            if (outline) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Outline"), outline);
            importer.SaveAndReimport();

            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            var root = new GameObject("WhaleObservatory");
            model.transform.SetParent(root.transform, false);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Colliders: the floor, the pier, the benches. The slats stay open to swim through.
            var colliders = new GameObject("Colliders").transform;
            colliders.SetParent(root.transform, false);
            var floor = new GameObject("Deck floor").AddComponent<MeshCollider>();
            floor.transform.SetParent(colliders, false);
            floor.sharedMesh = Disc(3.05f, -.25f, .02f, 24);
            var pier = new GameObject("Pier").AddComponent<CapsuleCollider>();
            pier.transform.SetParent(colliders, false);
            pier.center = new Vector3(0, -1.15f, 0); pier.radius = .42f; pier.height = 2.2f;
            foreach (float side in new[] { -1f, 1f })
            {
                var bench = new GameObject("Banquette").AddComponent<BoxCollider>();
                bench.transform.SetParent(colliders, false);
                bench.center = new Vector3(-1.3f, .3f, side * .6f);   // Blender x stays x; its y is Unity z
                bench.size = new Vector3(2f, .6f, .45f);
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[Shop] Built " + PrefabPath);
            return prefab;
        }

        static Material ToonMat(string name, string hex, float light)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Toon")); AssetDatabase.CreateAsset(m, path); }
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            m.SetColor("_BaseColor", c); m.SetFloat("_Emission", light);
            m.SetFloat("_CausticsAmount", light > .5f ? 0f : .4f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material GlassMat()
        {
            string path = $"{MatDir}/Glass.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Glass")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_Tint", new Color(.72f, .9f, .88f)); m.SetFloat("_Alpha", .1f);
            m.SetColor("_RimColor", new Color(.8f, .95f, .93f)); m.SetFloat("_RimAlpha", .35f);
            m.SetFloat("_LineWidth", 0f);         // flat panes: no fake rim line
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A flat closed disc (a short prism), for the deck floor's collider.</summary>
        static Mesh Disc(float r, float bottom, float top, int seg)
        {
            string path = $"{MatDir}/DeckCollider.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = new Mesh { name = "Whale deck collider" }; AssetDatabase.CreateAsset(mesh, path); }
            var v = new List<Vector3> { new Vector3(0, top, 0), new Vector3(0, bottom, 0) };
            for (int i = 0; i < seg; i++)
            {
                float a = 2 * Mathf.PI * i / seg;
                v.Add(new Vector3(r * Mathf.Cos(a), top, r * Mathf.Sin(a)));
                v.Add(new Vector3(r * Mathf.Cos(a), bottom, r * Mathf.Sin(a)));
            }
            var t = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                int a = 2 + 2 * i, b = 2 + 2 * ((i + 1) % seg);
                t.AddRange(new[] { 0, b, a, 1, a + 1, b + 1, a, b, b + 1, a, b + 1, a + 1 });
            }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
