using System.Diagnostics;
using System.IO;
using System.Linq;
using Reefkeeper.Creatures;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// Seal pup. Pipeline: ArtSource/Seal/Seal.glb (D:\blender-5.2.3\projects\seal) -> seal_pup.py (Blender)
    /// -> Meshes/Seal/SealPup.fbx; this builds the toon + outline materials, SealPup.controller (Swim / TurnL /
    /// TurnR blended by Turn, Idle while hovering, Roll on a trigger), SealPup.prefab, and puts one in the kelp
    /// forest behind the wreck in the main scene.
    /// </summary>
    public static class SealPupBuilder
    {
        const string ScriptPath = "Assets/Reefkeeper/Editor/CoralGrowth/Blender/seal_pup.py";
        const string Fbx = "Assets/Reefkeeper/Meshes/Seal/SealPup.fbx";
        const string Texture = "Assets/Reefkeeper/Textures/Seal/SealPup.png";
        const string MatDir = "Assets/Reefkeeper/Materials/Seal";
        const string AnimDir = "Assets/Reefkeeper/Animations/Seal";
        const string PrefabPath = "Assets/Reefkeeper/Prefabs/Creatures/SealPup.prefab";
        const string MainScene = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string Forest = "Glow kelp 发光海藻 · behind the wreck 沉船后";
        const string SceneName = "Seal pup 小海豹";
        const string BlenderPathKey = "Reefkeeper.CoralGrowth.BlenderPath";
        const string DefaultBlender = @"D:\blender-5.2.3\blender-5.2.3-candidate+v52.c361aec8a863-windows.amd64-release\blender.exe";

        [MenuItem("Reefkeeper/CoralGrowth/14. Convert seal pup GLB in Blender - 用 Blender 转换小海豹模型")]
        public static void Convert()
        {
            string blender = EditorPrefs.GetString(BlenderPathKey, DefaultBlender);
            if (!File.Exists(blender))
            {
                blender = EditorUtility.OpenFilePanel("Locate blender.exe 选择 blender.exe", "", "exe");
                if (string.IsNullOrEmpty(blender)) return;
                EditorPrefs.SetString(BlenderPathKey, blender);
            }
            var psi = new ProcessStartInfo(blender, $"-b --factory-startup --python \"{Path.GetFullPath(ScriptPath)}\"")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (!output.Contains("[seal] done")) Debug.LogError("[SealPup] Blender run failed:\n" + output);
            }
            AssetDatabase.Refresh();
        }

        [MenuItem("Reefkeeper/CoralGrowth/15. Build seal pup + put it in the kelp forest - 生成小海豹并放进海藻区")]
        public static void BuildAndPlace()
        {
            var prefab = BuildPrefab();
            if (EditorSceneManager.GetActiveScene().path != MainScene)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(MainScene);
            }
            Place(prefab);
        }

        const string Silhouette = "Assets/Reefkeeper/Resources/DiveCards/Marine/SealPup.png";

        /// <summary>
        /// The pup in its idle pose, seen from the side, on a clear background: the photo wall shows it as a faded
        /// silhouette on the empty card until the pup is photographed (ReefPhotoWall.Placeholder).
        /// </summary>
        [MenuItem("Reefkeeper/CoralGrowth/16. Render seal pup photo-wall silhouette - 小海豹照片墙剪影")]
        public static void RenderSilhouette()
        {
            const int size = 512;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!prefab) { Debug.LogError("[SealPup] Build the prefab first (menu 15)."); return; }
            var scene = EditorSceneManager.NewPreviewScene();
            var pup = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var seal = pup.GetComponent<SealPup>();
            seal.model.SetActive(true);
            Clip("Idle").SampleAnimation(seal.model, 1.2f);   // a relaxed moment of the hover
            var bounds = new Bounds(seal.model.transform.position, Vector3.zero);
            foreach (var r in seal.model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            var cam = new GameObject("Silhouette camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.z) * 1.12f;
            // From its left side and a little in front, so the head and both flippers read.
            var look = Quaternion.Euler(8f, 112f, 0f);
            cam.transform.SetPositionAndRotation(bounds.center - look * Vector3.forward * 5f, look);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.clear;
            var light = new GameObject("Light").AddComponent<Light>();
            SceneManager.MoveGameObjectToScene(light.gameObject, scene);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var shot = new Texture2D(size, size, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            RenderTexture.active = previous;
            // The wall only needs the shape: solid where the pup is, clear around it.
            var pixels = shot.GetPixels32();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, pixels[i].a);
            shot.SetPixels32(pixels);
            File.WriteAllBytes(Silhouette, shot.EncodeToPNG());
            Object.DestroyImmediate(shot);
            cam.targetTexture = null;
            rt.Release();
            EditorSceneManager.ClosePreviewScene(scene);
            AssetDatabase.ImportAsset(Silhouette);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Silhouette);
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            Debug.Log("[SealPup] Rendered " + Silhouette);
        }

        public static GameObject BuildPrefab()
        {
            foreach (var d in new[] { MatDir, AnimDir, Path.GetDirectoryName(PrefabPath) }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            Import();
            var surface = Mat("SealPup", "Reefkeeper/UnderWater/Toon", m => m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Texture)));
            var outline = Mat("SealPup_Outline", "Reefkeeper/UnderWater/Outline", m => m.SetColor("_BaseColor", new Color(0.17f, 0.2f, 0.25f)));

            var root = new GameObject("SealPup");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.sharedMaterials = r.sharedMaterials.Select(m => m && m.name.Contains("Outline") ? outline : surface).ToArray();
                r.shadowCastingMode = ShadowCastingMode.Off;   // the outline hull would darken the body
                var b = r.localBounds; b.Expand(0.4f); r.localBounds = b;   // the roll goes past the bind pose
            }
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.runtimeAnimatorController = Controller();
            var pup = root.AddComponent<SealPup>();
            pup.model = model;
            pup.animator = animator;
            pup.head = Bone(model, "head");
            pup.body = Bone(model, "body");
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("[SealPup] Built " + PrefabPath);
            return saved;
        }

        static void Import()
        {
            var tex = (TextureImporter)AssetImporter.GetAtPath(Texture);
            tex.sRGBTexture = true; tex.mipmapEnabled = true; tex.filterMode = FilterMode.Trilinear;
            tex.wrapMode = TextureWrapMode.Clamp; tex.maxTextureSize = 1024;
            tex.SaveAndReimport();
            var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            imp.importCameras = imp.importLights = imp.importBlendShapes = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.isReadable = false;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.optimizeGameObjects = false;
            imp.importAnimation = true;
            imp.clipAnimations = new ModelImporterClipAnimation[0];
            imp.SaveAndReimport();
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = c.takeName.Substring(c.takeName.LastIndexOf('_') + 1);   // Seal_Swim -> Swim
                c.loopTime = c.name != "Roll";
            }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }

        static Material Mat(string name, string shader, System.Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = Shader.Find(shader);
            setup(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Transform Bone(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        static AnimationClip Clip(string name) => AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().First(c => c.name == name);

        static AnimatorController Controller()
        {
            string path = $"{AnimDir}/SealPup.controller";
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!ctrl) ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (var s in sm.states) sm.RemoveState(s.state);
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(path).OfType<BlendTree>()) Object.DestroyImmediate(old, true);
            ctrl.parameters = new[]
            {
                new AnimatorControllerParameter { name = "Turn", type = AnimatorControllerParameterType.Float },
                new AnimatorControllerParameter { name = "Hover", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Roll", type = AnimatorControllerParameterType.Trigger },
            };
            // The three strokes share their phase (README), so they blend by how hard it turns.
            var swim = ctrl.CreateBlendTreeInController("Swim", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Turn";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("TurnL"), -1f);
            tree.AddChild(Clip("Swim"), 0f);
            tree.AddChild(Clip("TurnR"), 1f);
            var idle = sm.AddState("Idle"); idle.motion = Clip("Idle");
            var roll = sm.AddState("Roll"); roll.motion = Clip("Roll");
            sm.defaultState = swim;
            AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float duration)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = false; t.hasFixedDuration = true; t.duration = duration;
                return t;
            }
            Go(swim, idle, 0.6f).AddCondition(AnimatorConditionMode.If, 0, "Hover");
            Go(idle, swim, 0.4f).AddCondition(AnimatorConditionMode.IfNot, 0, "Hover");
            Go(swim, roll, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Roll");
            Go(idle, roll, 0.3f).AddCondition(AnimatorConditionMode.If, 0, "Roll");
            var back = roll.AddTransition(swim);   // the roll starts and ends in the swimming pose (README)
            back.hasExitTime = true; back.exitTime = 0.95f; back.hasFixedDuration = true; back.duration = 0.15f;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void Place(GameObject prefab)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var forest = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Forest);
            if (!forest) { Debug.LogError("[SealPup] No kelp forest named " + Forest); return; }
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == SceneName)) Object.DestroyImmediate(old);
            var renderers = forest.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var pup = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            pup.name = SceneName;
            pup.transform.position = bounds.center;
            var seal = pup.GetComponent<SealPup>();
            // Its swimming room: the forest's footprint, from the sand up to a little over head height.
            seal.zone = new Bounds(new Vector3(bounds.center.x, bounds.min.y + 3f, bounds.center.z), new Vector3(bounds.size.x, 6f, bounds.size.z));
            EditorUtility.SetDirty(seal);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[SealPup] Placed in the kelp forest: zone {seal.zone}");
        }
    }
}
