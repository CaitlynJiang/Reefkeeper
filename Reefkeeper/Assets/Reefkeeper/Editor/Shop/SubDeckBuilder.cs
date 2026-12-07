using System.Collections.Generic;
using System.IO;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEngine;

namespace Reefkeeper.ShopTools
{
    /// <summary>
    /// The two observation subs (D:/blender-5.2.3/projects/sub_deck: SD_Basic, the yellow sub sold for 99, and SD_Lux,
    /// the long teal sub on copper tentacles sold for 199). export_subdeck_unity.py turns the glb files into
    /// Meshes/SubDeck/*.fbx; this makes toon materials in the Blender palette, the game's glass, mesh colliders for the
    /// hull (the door and windows are real openings), the door hinge, and Resources/Shop/SubDeck_Basic|Lux.prefab
    /// with the root on the sand under the middle of the sub. Meshes stay readable for the building show.
    /// </summary>
    public static class SubDeckBuilder
    {
        const string MeshDir = "Assets/Reefkeeper/Meshes/SubDeck/";
        const string MatDir = "Assets/Reefkeeper/Materials/SubDeck";
        const string PrefabDir = "Assets/Reefkeeper/Resources/Shop/";
        const string OutlinePath = "Assets/Reefkeeper/Materials/CatShop/Toon_Outline.mat";
        const string HullTexture = "Assets/Reefkeeper/Textures/SubDeck/Bake_Sd_LuxHull_SL_Hull.png";

        // build_subdeck.py palette (sRGB) and self light
        static readonly Dictionary<string, (string hex, float light)> Palette = new Dictionary<string, (string, float)>
        {
            ["Sd_yellow"] = ("E8B84E", 0), ["Sd_yellow_d"] = ("C9963A", 0), ["Sd_brass"] = ("C98C3E", 0), ["Sd_iron"] = ("5B5550", 0),
            ["Sd_navy"] = ("2F4A66", 0), ["Sd_red"] = ("C9543A", 0), ["Sd_cream"] = ("F2DAB6", .05f), ["Sd_teal"] = ("6E9DAA", 0),
            ["Sd_orange"] = ("E0823A", 0), ["Sd_copper"] = ("C9643E", 0), ["Sd_copper_l"] = ("E08A5C", 0), ["Sd_seat"] = ("3F6E9A", 0),
            ["Sd_seat_l"] = ("5A88B4", 0), ["Sd_floor"] = ("94603D", 0), ["Sd_floor_l"] = ("C08452", 0),
            ["Sd_LampRed"] = ("FF6A4A", 1), ["Sd_LampOrange"] = ("FFB04A", 1), ["Sd_LampWarm"] = ("FFE2A0", 1),
        };

        [MenuItem("Reefkeeper/Shop/Build observation subs - 生成观景潜艇")]
        public static void BuildAll()
        {
            Build("SD_Basic", "SubDeck_Basic", 145.5f);
            Build("SD_Lux", "SubDeck_Lux", 142f);
            AssetDatabase.SaveAssets();
        }

        static GameObject Build(string model, string prefabName, float doorAngle)
        {
            string path = MeshDir + model + ".fbx";
            if (!File.Exists(path)) { Debug.LogWarning("[Shop] Run sub_deck/export_subdeck_unity.py first."); return null; }
            Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.bakeAxisConversion = true;
            importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = true;
            foreach (var kv in Palette) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), Toon(kv.Key, kv.Value.hex, kv.Value.light, null));
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Sd_LuxHull_SL_Hull"), Toon("Sd_LuxHull", "FFFFFF", 0, AssetDatabase.LoadAssetAtPath<Texture2D>(HullTexture)));
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Sd_Glass"), Glass());
            var outline = AssetDatabase.LoadAssetAtPath<Material>(OutlinePath);
            if (outline) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Outline"), outline);
            importer.SaveAndReimport();

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Model";
            var root = new GameObject(prefabName);
            instance.transform.SetParent(root.transform, false);
            foreach (var r in instance.GetComponentsInChildren<MeshRenderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // the outline hull must not cast (README)
            // the hull keeps the player out of the walls; the door and windows are openings in it
            foreach (var f in instance.GetComponentsInChildren<MeshFilter>())
                if (f.name.EndsWith("_Static") || f.name.EndsWith("_Hull") || f.name.EndsWith("_Door")) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            var door = root.AddComponent<SubDeckDoor>();
            foreach (var t in instance.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith("_DoorHinge")) door.hinge = t;
            door.openAngle = doorAngle; door.openSign = -1;   // the import mirrors the hinge axis (the door also checks at runtime)
            var lights = root.AddComponent<SubDeckLights>();
            lights.haloMaterial = Halo(); lights.beamMaterial = Beam();
            root.AddComponent<SubDeckSeats>().firstSitCredits = model == "SD_Lux";   // the grand sub rolls the credits once
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + prefabName + ".prefab");
            Object.DestroyImmediate(root);
            Debug.Log("[Shop] Built " + PrefabDir + prefabName);
            return prefab;
        }

        static Material Toon(string name, string hex, float light, Texture2D map)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Toon")); AssetDatabase.CreateAsset(m, path); }
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            m.SetColor("_BaseColor", c); m.SetFloat("_Emission", light);
            m.SetFloat("_CausticsAmount", light > .5f ? 0f : .4f);
            if (map) m.SetTexture("_BaseMap", map);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Soft round additive sprite for the lamp halos.</summary>
        static Material Halo()
        {
            const string texPath = MatDir + "/Sd_HaloSprite.png", path = MatDir + "/Sd_Halo.mat";
            if (!File.Exists(texPath))
            {
                const int size = 64; var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                        float a = Mathf.Pow(Mathf.Clamp01(1 - d), 2.2f);
                        t.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                File.WriteAllBytes(texPath, t.EncodeToPNG()); Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(texPath);
                var ti = (TextureImporter)AssetImporter.GetAtPath(texPath); ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2);   // transparent, additive
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3100;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_BLENDMODE_ADD");
            m.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Beam()
        {
            const string path = MatDir + "/Sd_Beam.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Light Shaft")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_Color", new Color(1f, .9f, .65f)); m.SetFloat("_Intensity", .4f);
            m.SetFloat("_TopFade", .08f); m.SetFloat("_BottomFade", .7f); m.SetFloat("_FlickerAmount", .15f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Glass()
        {
            string path = $"{MatDir}/Sd_Glass.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Reefkeeper/UnderWater/Glass")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_Tint", new Color(.75f, .9f, .92f)); m.SetFloat("_Alpha", .12f);
            m.SetColor("_RimColor", new Color(.85f, .96f, .97f)); m.SetFloat("_RimAlpha", .4f);
            m.SetFloat("_LineWidth", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
