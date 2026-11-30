using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// Hawksbill sea turtle + coral bite. Pipeline: ArtSource/SeaTurtle/*.glb -> sea_turtle.py (Blender)
    /// -> SeaTurtle.fbx / TurtleCoral.fbx; this builds:
    /// - toon + outline materials, SeaTurtle.controller and SeaTurtle.prefab. Swim, Rest and Bite
    ///   (= Turtle_Eat) are the authored clips; Glide, Hover and Flee are derived from Swim here;
    /// - TurtleCoral.prefab: the coral made for the Bite clip, as a one-stage CoralGrowth;
    /// - Resources/CoralBite: the bite effect and the surface points bites snap to (every coral prefab);
    /// - a test corner in TestScene_UnderWater (<see cref="SeaTurtleBiteDemo"/>).
    /// </summary>
    public static class SeaTurtleBuilder
    {
        const string ScriptPath = "Assets/Reefkeeper/Editor/CoralGrowth/Blender/sea_turtle.py";
        const string MeshDir = "Assets/Reefkeeper/Meshes/SeaTurtle";
        const string Fbx = MeshDir + "/SeaTurtle.fbx", CoralFbx = MeshDir + "/TurtleCoral.fbx";
        const string TexDir = "Assets/Reefkeeper/Textures/SeaTurtle";
        const string MatDir = "Assets/Reefkeeper/Materials/SeaTurtle";
        const string AnimDir = "Assets/Reefkeeper/Animations/SeaTurtle";
        const string PrefabDir = "Assets/Reefkeeper/Prefabs/CoralGrowth";
        const string FxDir = "Assets/Reefkeeper/Resources/CoralBite";
        const string Crunch = "Assets/Audio/SFX/coral_bite_crunch_placeholder.wav";
        const string ChipMesh = "Assets/Reefkeeper/Generated/V3/ScrapeDebrisChip.asset";
        const string ChipMaterial = "Assets/Reefkeeper/Generated/V3/ScrapeDebris.mat";
        const string BranchCoral = PrefabDir + "/BranchCoral.prefab";
        const string ScenePath = "Assets/Reefkeeper/Scenes/UnderWater/TestScene_UnderWater.unity";
        const string TestName = "Sea Turtle Test 海龟啃珊瑚测试";
        static readonly Vector3 CornerPosition = new Vector3(9.5f, 0f, -5.5f);
        const string BlenderPathKey = "Reefkeeper.CoralGrowth.BlenderPath";   // shared with CoralGrowthBuilder
        const string DefaultBlender = @"D:\blender-5.2.3\blender-5.2.3-candidate+v52.c361aec8a863-windows.amd64-release\blender.exe";

        // From the model's README: the Bite clip's beats (s) and how coral and turtle fit together (glTF axes).
        const float EatLength = 6f, GripTime = 2.1f, TearTime = 3f;
        static readonly float[] NibbleTimes = { 0.5f, 1f, 1.5f };
        static readonly Vector3 EatTarget = new Vector3(0f, -0.18807f, 0.63495f), CoralOffset = new Vector3(0f, -0.335f, 0.681f);
        const float CoralYaw = 1.177f * Mathf.Rad2Deg, CoralScale = 0.934f;   // yaw sign flipped for Unity's handedness

        [MenuItem("Reefkeeper/CoralGrowth/10. Convert sea turtle GLB in Blender - 用 Blender 转换海龟模型")]
        public static void RegenerateInBlender()
        {
            string blender = EditorPrefs.GetString(BlenderPathKey, DefaultBlender);
            if (!File.Exists(blender))
            {
                blender = EditorUtility.OpenFilePanel("Locate blender.exe 选择 blender.exe", "", "exe");
                if (string.IsNullOrEmpty(blender)) return;
                EditorPrefs.SetString(BlenderPathKey, blender);
            }
            var psi = new ProcessStartInfo(blender, $"-b --factory-startup --python \"{Path.GetFullPath(ScriptPath)}\"")
            {
                UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
            };
            try
            {
                EditorUtility.DisplayProgressBar("Sea turtle", "Blender is converting the turtle… 正在转换海龟", 0.5f);
                using var p = Process.Start(psi);
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || !output.Contains("[turtle] done")) Debug.LogError("[SeaTurtle] Blender run failed:\n" + output);
                else Debug.Log("[SeaTurtle] Blender finished:\n" + string.Join("\n", output.Split('\n').Where(l => l.StartsWith("[turtle]"))));
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
        }

        [MenuItem("Reefkeeper/CoralGrowth/11. Build sea turtle + bite test corner - 生成海龟和啃食测试角")]
        public static void BuildAll()
        {
            if (!File.Exists(Fbx) || !File.Exists(CoralFbx)) { Debug.LogWarning("[SeaTurtle] Run menu 10 first."); return; }
            foreach (var d in new[] { MatDir, AnimDir, FxDir }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            ConfigureImporters();
            var turtle = BuildTurtle();
            var coral = BuildTurtleCoral();
            BuildBiteFx();
            BuildBitePoints();
            PlaceInTestScene(turtle, coral);
        }

        // ------------------------------------------------------------------ import

        static void ConfigureImporters()
        {
            Texture("SeaTurtle", FilterMode.Trilinear, true, 1024);
            Texture("TurtleCoral", FilterMode.Point, false, 64);

            var imp = Model(Fbx);
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips)
            {
                string name = c.takeName.EndsWith("Eat") ? "Bite" : c.takeName.EndsWith("Rest") ? "Rest" : "Swim";
                c.name = name;
                c.loopTime = name != "Bite";
                c.events = name != "Bite" ? new AnimationEvent[0] : NibbleTimes
                    .Select(t => new AnimationEvent { functionName = "OnNibble", time = t / EatLength })
                    .Append(new AnimationEvent { functionName = "OnGrip", time = GripTime / EatLength })
                    .Append(new AnimationEvent { functionName = "OnBiteContact", time = TearTime / EatLength }).ToArray();
            }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();

            imp = Model(CoralFbx);
            clips = imp.defaultClipAnimations.Where(c => c.takeName.EndsWith("Coral_Shake")).Take(1).ToArray();
            foreach (var c in clips) { c.name = "Coral_Shake"; c.loopTime = false; }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }

        static void Texture(string name, FilterMode filter, bool mips, int size)
        {
            var tex = (TextureImporter)AssetImporter.GetAtPath($"{TexDir}/{name}.png");
            tex.sRGBTexture = true;
            tex.mipmapEnabled = mips;
            tex.filterMode = filter;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.npotScale = TextureImporterNPOTScale.None;
            tex.maxTextureSize = size;
            if (!mips) tex.textureCompression = TextureImporterCompression.Uncompressed;
            tex.SaveAndReimport();
        }

        static ModelImporter Model(string path)
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;   // only for the slot names
            imp.importCameras = imp.importLights = imp.importBlendShapes = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.isReadable = false;
            imp.importNormals = ModelImporterNormals.Import;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.optimizeGameObjects = false;
            imp.importAnimation = true;
            imp.animationCompression = ModelImporterAnimationCompression.Off;   // the beak must stay locked on the coral
            imp.clipAnimations = new ModelImporterClipAnimation[0];
            imp.SaveAndReimport();
            return imp;
        }

        static Material Mat(string name, string shader, System.Action<Material> setup)
        {
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = Shader.Find(shader);
            setup(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}.png");

        static GameObject Instantiate(string fbx, Transform parent, Material surface, Material outline)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), parent);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = r.sharedMaterials.Select(m => m.name.Contains("Outline") ? outline : surface).ToArray();
            return model;
        }

        static Transform Find(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        static AnimationClip FbxClip(string fbx, string name) =>
            AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().First(c => c.name == name);

        // ------------------------------------------------------------------ turtle

        public static SeaTurtle BuildTurtle()
        {
            var surface = Mat("SeaTurtle", "Reefkeeper/UnderWater/Toon", m => m.SetTexture("_BaseMap", Tex("SeaTurtle")));
            var outline = Mat("SeaTurtle_Outline", "Reefkeeper/UnderWater/Outline", m => { });
            var root = new GameObject("SeaTurtle");
            var model = Instantiate(Fbx, root.transform, surface, outline);
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // the bind-pose bounds don't cover the flipper strokes: pad them so it never pops out
                var b = smr.localBounds;
                b.Expand(0.4f);
                smr.localBounds = b;
            }
            animator.runtimeAnimatorController = BuildController(model);
            var turtle = root.AddComponent<SeaTurtle>();
            turtle.animator = animator;
            turtle.neck = Find(model, "neck2");
            turtle.head = Find(model, "head");
            turtle.eatTarget = EatTarget;
            model.AddComponent<SeaTurtleAnimEvents>().turtle = turtle;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/SeaTurtle.prefab");
            Object.DestroyImmediate(root);
            Debug.Log("[SeaTurtle] Built SeaTurtle.prefab.");
            return prefab.GetComponent<SeaTurtle>();
        }

        /// <summary>
        /// A clip made from Swim: motion scaled around the stroke's middle pose, right flippers optionally half a
        /// cycle late, the body shifted. Saved as its own .anim so an artist can replace it.
        /// </summary>
        static AnimationClip Derive(string name, AnimationClip swim, float amplitude, float timeScale, bool alternate, Vector3 bodyShift)
        {
            string path = $"{AnimDir}/{name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
            clip.ClearCurves();
            clip.frameRate = 30f;
            const int steps = 52;
            foreach (var bind in AnimationUtility.GetCurveBindings(swim))
            {
                var source = AnimationUtility.GetEditorCurve(swim, bind);
                string bone = bind.path.Substring(bind.path.LastIndexOf('/') + 1);
                float mean = Enumerable.Range(0, steps).Average(i => source.Evaluate(swim.length * i / steps));
                float phase = alternate && bone.EndsWith(".R") && !bone.StartsWith("lid") ? 0.5f : 0f;
                float k = bone.StartsWith("lid") || bone == "bite" ? 1f : amplitude;   // blinks stay whole
                float shift = bone != "body" ? 0f : bind.propertyName == "m_LocalPosition.x" ? bodyShift.x
                    : bind.propertyName == "m_LocalPosition.y" ? bodyShift.y : bind.propertyName == "m_LocalPosition.z" ? bodyShift.z : 0f;
                var keys = new Keyframe[steps + 1];
                for (int i = 0; i <= steps; i++)
                    keys[i] = new Keyframe(swim.length * timeScale * i / steps,
                        mean + (source.Evaluate(swim.length * Mathf.Repeat((float)i / steps + phase, 1f)) - mean) * k + shift);
                var curve = new AnimationCurve(keys);
                for (int i = 0; i <= steps; i++) AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                for (int i = 0; i <= steps; i++) AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetEditorCurve(clip, bind, curve);
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static AnimatorController BuildController(GameObject model)
        {
            var swim = FbxClip(Fbx, "Swim");
            var body = Find(model, "body");
            var low = body.parent.InverseTransformVector(Vector3.down * 0.03f);
            var glide = Derive("Glide", swim, 0.15f, 1.6f, false, Vector3.zero);
            var hoverClip = Derive("Hover", swim, 0.4f, 1.1f, true, Vector3.zero);
            var fleeClip = Derive("Flee", swim, 1f, 0.5f, false, low);

            // Rebuilt in place: deleting and recreating the asset left the prefab with a dead reference.
            string path = $"{AnimDir}/SeaTurtle.controller";
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!ctrl) ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (var s in sm.states) sm.RemoveState(s.state);
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(path).OfType<BlendTree>()) Object.DestroyImmediate(old, true);
            ctrl.parameters = new[]
            {
                new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f },
                new AnimatorControllerParameter { name = "Hover", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Rest", type = AnimatorControllerParameterType.Bool },
                new AnimatorControllerParameter { name = "Bite", type = AnimatorControllerParameterType.Trigger },
                new AnimatorControllerParameter { name = "Flee", type = AnimatorControllerParameterType.Trigger },
            };
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(glide, 0f);
            tree.AddChild(swim, 1f);
            AnimatorState State(string name, Motion motion) { var s = sm.AddState(name); s.motion = motion; return s; }
            var hover = State("Hover", hoverClip);
            var bite = State("Bite", FbxClip(Fbx, "Bite"));
            var flee = State("Flee", fleeClip);
            var restState = State("Rest", FbxClip(Fbx, "Rest"));
            restState.speed = 0.7f;
            sm.defaultState = loco;

            void Go(AnimatorStateTransition t, float duration, string when, bool yes = true)
            {
                t.hasExitTime = false; t.hasFixedDuration = true; t.duration = duration; t.canTransitionToSelf = false;
                t.AddCondition(yes ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, when);
            }
            void Exit(AnimatorStateTransition t, float exitTime, float duration)
            {
                t.hasExitTime = true; t.exitTime = exitTime; t.hasFixedDuration = true; t.duration = duration;
            }
            Go(loco.AddTransition(hover), 0.5f, "Hover");
            Go(hover.AddTransition(loco), 0.5f, "Hover", false);
            Go(sm.AddAnyStateTransition(bite), 0.3f, "Bite");     // README: 0.3 s cross-fades
            Go(sm.AddAnyStateTransition(flee), 0.3f, "Flee");
            Go(loco.AddTransition(restState), 1.2f, "Rest");
            Go(hover.AddTransition(restState), 1.2f, "Rest");
            Go(restState.AddTransition(hover), 1.2f, "Rest", false);
            Exit(bite.AddTransition(hover), 0.94f, 0.35f);
            Exit(flee.AddTransition(loco), 4f, 0.6f);             // about 5 s of fast strokes, then cruise
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        // ------------------------------------------------------------------ the turtle's coral

        /// <summary>The coral from Turtle_Coral.glb: bites, Coral_Shake (idle until played) and a "Bite point".</summary>
        public static GameObject BuildTurtleCoral()
        {
            var surface = Mat("TurtleCoral", "Reefkeeper/UnderWater/Lit Coral", m => m.SetTexture("_BaseMap", Tex("TurtleCoral")));
            var outline = Mat("TurtleCoral_Outline", "Reefkeeper/UnderWater/Coral Outline", m => { });
            var root = new GameObject("TurtleCoral");
            var stage = new GameObject("Stage 1").transform;
            stage.SetParent(root.transform, false);
            var model = Instantiate(CoralFbx, stage, surface, outline);
            model.transform.localScale *= CoralScale;

            string path = $"{AnimDir}/TurtleCoral.controller";
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!ctrl)
            {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
                ctrl.layers[0].stateMachine.defaultState = ctrl.layers[0].stateMachine.AddState("Still");
                ctrl.layers[0].stateMachine.AddState("Coral_Shake");
            }
            ctrl.layers[0].stateMachine.states.First(s => s.state.name == "Coral_Shake").state.motion = FbxClip(CoralFbx, "Coral_Shake");
            EditorUtility.SetDirty(ctrl);
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = ctrl;

            var growth = root.AddComponent<CoralGrowth>();
            growth.stages = new[] { stage };
            growth.swayDegrees = 0.5f;      // it carries its own rock
            growth.pokeStrength = 0.06f;    // Coral_Shake does the moving

            var toCoral = Quaternion.Euler(0f, -CoralYaw, 0f);
            var point = new GameObject("Bite point").transform;
            point.SetParent(root.transform, false);
            point.SetLocalPositionAndRotation(toCoral * (EatTarget - CoralOffset), toCoral);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/TurtleCoral.prefab");
            Object.DestroyImmediate(root);
            Debug.Log("[SeaTurtle] Built TurtleCoral.prefab.");
            return prefab;
        }

        // ------------------------------------------------------------------ bite effect

        /// <summary>Up to 300 points of every coral stage's surface (outline shells left out).</summary>
        public static void BuildBitePoints()
        {
            string path = $"{FxDir}/CoralBitePoints.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CoralBitePoints>(path);
            if (!asset) { asset = ScriptableObject.CreateInstance<CoralBitePoints>(); AssetDatabase.CreateAsset(asset, path); }
            var entries = new List<CoralBitePoints.Entry>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            {
                var growth = AssetDatabase.LoadAssetAtPath<CoralGrowth>(AssetDatabase.GUIDToAssetPath(guid));
                if (!growth) continue;
                foreach (var mf in growth.stages.Where(s => s).SelectMany(s => s.GetComponentsInChildren<MeshFilter>(true)))
                {
                    var mesh = mf.sharedMesh;
                    if (!mesh || mf.name.EndsWith("Rock") || entries.Any(e => e.mesh == mesh)) continue;
                    var mats = mf.GetComponent<Renderer>().sharedMaterials;
                    var copy = Object.Instantiate(mesh);   // readable in the Editor even when the asset isn't
                    var points = copy.vertices;
                    var normals = copy.normals;
                    var used = Enumerable.Range(0, copy.subMeshCount).Where(i => i >= mats.Length || !mats[i].name.Contains("Outline"))
                        .SelectMany(i => copy.GetIndices(i)).Distinct().ToArray();
                    Object.DestroyImmediate(copy);
                    float stride = Mathf.Max(1f, used.Length / 300f);
                    var picked = new List<int>();
                    for (float i = 0; i < used.Length; i += stride) picked.Add(used[(int)i]);
                    entries.Add(new CoralBitePoints.Entry { mesh = mesh, points = picked.Select(i => points[i]).ToArray(), normals = picked.Select(i => normals[i]).ToArray() });
                }
            }
            asset.entries = entries.ToArray();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SeaTurtle] Bite points for {entries.Count} coral meshes.");
        }

        public static CoralBiteFx BuildBiteFx()
        {
            Directory.CreateDirectory(FxDir);
            AssetDatabase.Refresh();
            var root = new GameObject("CoralBiteFx");
            var fx = root.AddComponent<CoralBiteFx>();

            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 0.5f;
            source.maxDistance = 10f;
            source.dopplerLevel = 0f;
            fx.source = source;
            fx.crunch = AssetDatabase.LoadAssetAtPath<AudioClip>(Crunch);

            // coral chips: same mesh + Coral Debris material as the scraper's shavings
            var chips = NewSystem(root.transform, "Chips");
            var main = chips.main;
            main.maxParticles = 128;
            main.startSize3D = true;
            main.startRotation3D = true;
            main.gravityModifier = 0.012f;    // sinks, slowly
            var drag = chips.limitVelocityOverLifetime; drag.enabled = true; drag.limit = 0.12f; drag.dampen = 0.06f; drag.drag = 0.6f;
            var noise = chips.noise; noise.enabled = true; noise.strength = 0.03f; noise.frequency = 0.6f; noise.scrollSpeed = 0.2f; noise.quality = ParticleSystemNoiseQuality.Low;
            var spin = chips.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-2f, 2f); spin.y = new ParticleSystem.MinMaxCurve(-3f, 3f); spin.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            Fade(chips, 0.85f);
            var size = chips.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.5f));
            var cr = chips.GetComponent<ParticleSystemRenderer>();
            cr.renderMode = ParticleSystemRenderMode.Mesh;
            cr.mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ChipMesh);
            cr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ChipMaterial);
            cr.SetActiveVertexStreams(new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color });
            cr.enableGPUInstancing = false;
            fx.chips = chips;

            // soft motes: a little cloud of coral dust (marine-snow particle shader)
            var motes = NewSystem(root.transform, "Motes");
            var mm = motes.main;
            mm.maxParticles = 64;
            mm.gravityModifier = 0.004f;
            var mdrag = motes.limitVelocityOverLifetime; mdrag.enabled = true; mdrag.limit = 0.05f; mdrag.dampen = 0.08f;
            var mnoise = motes.noise; mnoise.enabled = true; mnoise.strength = 0.02f; mnoise.frequency = 0.5f; mnoise.quality = ParticleSystemNoiseQuality.Low;
            Fade(motes, 0.55f);
            var ms = motes.sizeOverLifetime; ms.enabled = true; ms.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.8f));
            string moteMatPath = $"{FxDir}/CoralBiteMote.mat";
            var moteMat = AssetDatabase.LoadAssetAtPath<Material>(moteMatPath);
            if (!moteMat) { moteMat = new Material(Shader.Find("Reefkeeper/UnderWater/Particle")); AssetDatabase.CreateAsset(moteMat, moteMatPath); }
            moteMat.SetColor("_Color", new Color(1f, 0.97f, 0.9f, 0.8f));
            moteMat.SetFloat("_Brightness", 1.25f);
            moteMat.SetFloat("_Softness", 0.85f);
            moteMat.SetFloat("_NearFade", 0.25f);
            EditorUtility.SetDirty(moteMat);
            var mr = motes.GetComponent<ParticleSystemRenderer>();
            mr.renderMode = ParticleSystemRenderMode.Billboard;
            mr.sharedMaterial = moteMat;
            fx.motes = motes;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{FxDir}/CoralBiteFx.prefab");
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[SeaTurtle] Built Resources/CoralBite/CoralBiteFx.prefab (crunch is a placeholder sound).");
            return prefab.GetComponent<CoralBiteFx>();
        }

        static ParticleSystem NewSystem(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;              // always "playing" with no emission: bites Emit() into it
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.Automatic;
            main.startSpeed = 0f;
            main.startLifetime = 3f;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            return ps;
        }

        static void Fade(ParticleSystem ps, float peak)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.06f), new GradientAlphaKey(peak * 0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        // ------------------------------------------------------------------ main scene

        const string MainScene = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string MainName = "Sea turtle 海龟";

        [MenuItem("Reefkeeper/CoralGrowth/12. Put the sea turtle in the main scene - 把海龟放进主场景")]
        public static void PlaceInMainScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != MainScene)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(MainScene, OpenSceneMode.Single);
            }
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == MainName) Object.DestroyImmediate(r);

            // Its bed is under the wreck's bow, on the open side toward the racks; lie along the sand.
            var group = new GameObject(MainName).transform;
            var bed = Object.FindAnyObjectByType<ReefSeabed>().GetComponent<MeshCollider>();
            bed.Raycast(new Ray(new Vector3(2.7f, 30f, 6.2f), Vector3.down), out var ground, 80f);
            var lair = new GameObject("Lair 睡觉的地方 (under the wreck)").transform;
            lair.SetParent(group, false);
            lair.SetPositionAndRotation(ground.point, Quaternion.FromToRotation(Vector3.up, ground.normal) * Quaternion.Euler(0f, 205f, 0f));
            var exit = new GameObject("Lair exit 出口").transform;
            exit.SetParent(group, false);
            exit.position = new Vector3(1.6f, 0.5f, 3.2f);

            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/SeaTurtle.prefab"), group);
            go.transform.SetPositionAndRotation(lair.position, lair.rotation);
            var visitor = go.AddComponent<SeaTurtleVisitor>();
            visitor.lair = lair;
            visitor.lairExit = exit;
            var area = new GameObject("Wander area 晃悠范围 (centre)").transform;
            area.SetParent(group, false);
            area.position = new Vector3(0f, -0.9f, -8f);   // between the racks, clear of the big decorative corals
            visitor.area = area;
            visitor.wanderRadius = 3.6f;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[SeaTurtle] Asleep under the wreck at {lair.position}.");
        }

        // ------------------------------------------------------------------ test corner

        /// <summary>
        /// On free sand right of the coral-crab corner: the turtle visits its own coral, then a grown
        /// branch coral, in turn; a second branch coral is never bitten (reference).
        /// </summary>
        public static void PlaceInTestScene(SeaTurtle turtle, GameObject turtleCoral)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == TestName) Object.DestroyImmediate(r);

            var group = new GameObject(TestName).transform;
            group.position = CornerPosition;
            GameObject Put(GameObject prefab, string name, Vector3 at, float yaw)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                go.name = name;
                go.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                return go;
            }
            var branchPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BranchCoral);
            CoralGrowth Branch(string name, Vector3 at)
            {
                var c = Put(branchPrefab, name, at, 180f).GetComponent<CoralGrowth>();
                c.SetStage(c.StageCount - 1, false);
                EditorUtility.SetDirty(c);
                return c;
            }
            var own = Put(turtleCoral, "TurtleCoral (bait 诱饵珊瑚)", Vector3.zero, 140f);
            var branch = Branch("BranchCoral (bait 诱饵珊瑚)", new Vector3(2f, 0f, 0f));
            Branch("BranchCoral (unbitten reference 对照)", new Vector3(3.2f, 0f, 0.4f));
            var t = Put(turtle.gameObject, "SeaTurtle (demo loop, P = pause)", new Vector3(-1.4f, 0.8f, 0.6f), 110f);

            var demo = group.gameObject.AddComponent<SeaTurtleBiteDemo>();
            demo.turtle = t.GetComponent<SeaTurtle>();
            demo.targets = new[]
            {
                new SeaTurtleBiteDemo.Target { coral = own.GetComponent<CoralGrowth>(), bitePoint = own.transform.Find("Bite point") },
                new SeaTurtleBiteDemo.Target { coral = branch },
            };

            // the fly camera's F key cycles through the test corners
            var fly = Camera.main ? Camera.main.GetComponent<FlyCamera>() : null;
            if (fly)
            {
                var points = fly.focusPoints.Where(p => p && p.name != TestName).ToList();
                points.Add(group);
                fly.focusPoints = points.ToArray();
                EditorUtility.SetDirty(fly);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[SeaTurtle] Placed the test corner at {group.position}.");
        }
    }
}
