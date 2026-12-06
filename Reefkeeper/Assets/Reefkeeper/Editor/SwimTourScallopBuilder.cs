using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Editor
{
    /// <summary>
    /// Builds the reef tour's scallop prefabs from the FBX files written by
    /// CoralGrowth/Blender/export_scallop.py: Toon material on the baked texture, the shared toon outline,
    /// no shadows (the outline shell would darken the shell). 巡礁贝壳预制体。
    /// </summary>
    public static class SwimTourScallopBuilder
    {
        const string MeshDir = "Assets/Reefkeeper/Meshes/SwimTour/";
        const string TexDir = "Assets/Reefkeeper/Textures/SwimTour/";
        const string MatDir = "Assets/Reefkeeper/Materials/SwimTour";
        const string PrefabDir = "Assets/Reefkeeper/Prefabs/SwimTour";
        const string OutlinePath = "Assets/Reefkeeper/Materials/CatShop/Toon_Outline.mat";
        public static readonly string[] Colours = { "White", "Coral", "Red" };
        public static string PrefabPath(string colour) => $"{PrefabDir}/Scallop_{colour}.prefab";

        [MenuItem("Reefkeeper/Swim tour/Build scallop prefabs - 生成巡礁贝壳")]
        public static void Build()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh();
            var outline = AssetDatabase.LoadAssetAtPath<Material>(OutlinePath);
            if (!outline) { Debug.LogError("[SwimTour] Missing " + OutlinePath); return; }
            foreach (var colour in Colours)
            {
                string name = "Scallop_" + colour, model = MeshDir + name + ".fbx";
                if (!File.Exists(model)) { Debug.LogError($"[SwimTour] Missing {model}; run export_scallop.py first."); continue; }
                var toon = Toon(name + "_Toon", TexDir + name + ".png");
                var imp = (ModelImporter)AssetImporter.GetAtPath(model);
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_Toon"), toon);
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_Outline"), outline);
                imp.importCameras = imp.importLights = false;
                imp.animationType = ModelImporterAnimationType.None;
                imp.importAnimation = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.isReadable = false;
                imp.SaveAndReimport();

                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = name;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath(colour));
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[SwimTour] Built scallop prefabs.");
        }

        static Material Toon(string name, string texture)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Reefkeeper/UnderWater/Toon"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture));
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
