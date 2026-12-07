using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Reefkeeper.Creatures;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// 花卷寄居蟹 hermit crab. Pipeline: ArtSource/Huajuan (Crab_Huajuan.glb + huajuan_anim.blend, made in
    /// Downloads\crabs\huajuan) -> huajuan_crab.py (Blender) -> Meshes/Huajuan/Crab_Huajuan.fbx and one
    /// Crab_Huajuan@Clip.fbx per clip; this builds the toon + outline materials, HuajuanCrab.controller (Hide,
    /// Peek, LookAround, Startle, Scurry, played by HuajuanCrab), HuajuanCrab.prefab, and puts one in the main
    /// scene with hiding spots behind a few reef rocks east of the turtle's den (see <see cref="Rocks"/>).
    /// </summary>
    public static class HuajuanCrabBuilder
    {
        const string ScriptPath = "Assets/Reefkeeper/Editor/CoralGrowth/Blender/huajuan_crab.py";
        const string MeshDir = "Assets/Reefkeeper/Meshes/Huajuan";
        const string Fbx = MeshDir + "/Crab_Huajuan.fbx";
        const string MaterialTable = MeshDir + "/Crab_Huajuan.materials.json";
        const string TexDir = "Assets/Reefkeeper/Textures/Huajuan";
        public const float Size = 0.2f;
        const string MatDir = "Assets/Reefkeeper/Materials/Huajuan";
        const string AnimDir = "Assets/Reefkeeper/Animations/Huajuan";
        const string PrefabPath = "Assets/Reefkeeper/Prefabs/Creatures/HuajuanCrab.prefab";
        const string MainScene = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string Environment = "REEF / environment";
        const string RockName = "Reef limestone";
        public const string SceneName = "Huajuan crab 花卷寄居蟹";
        const string BlenderPathKey = "Reefkeeper.CoralGrowth.BlenderPath";
        const string DefaultBlender = @"C:\Applications\blender\blender.exe";
        public static readonly string[] Clips = { "Hide", "Peek", "LookAround", "Startle", "Scurry" };
        static readonly HashSet<string> Loops = new HashSet<string> { "Hide", "LookAround", "Scurry" };

        /// <summary>
        /// GUESSES (待确认): rocks for it to hide behind, by their centre on the seabed (x, z), and the compass
        /// direction (degrees, 0 = +Z) of the side it hides on: away from the reef's middle, so divers coming from
        /// the stall and the turtle's den see only the rock (the small one is low enough that the pink shell shows over
        /// it: a hint). Hops of 3.5 to 8 m, beside swim tour stops 3 (turtle's den) and 4 (cabin roof). Its taller
        /// neighbour (8.4, 1.9) was tried too, but its open side is the same as the small rock's, 1.4 m away. The nearest Reef limestone to each centre is used and the
        /// side is moved up to 60° either way until there is room for the crab.
        /// </summary>
        static readonly (Vector2 rock, float side, string note)[] Rocks =
        {
            (new Vector2(9.0f, 3.2f), 70f, "small rock east of the turtle's den, shell shows over it 海龟窝东边小石头（壳会露出来）"),
            (new Vector2(6.5f, 8.8f), 30f, "big rock by the cabin, north side 观景台旁大石头北侧"),
            (new Vector2(6.5f, 8.8f), 120f, "big rock by the cabin, east side 观景台旁大石头东侧"),
        };

        [System.Serializable] class MatEntry { public string name; public bool outline; public string texture; public float[] color; }
        [System.Serializable] class MatList { public MatEntry[] materials; }

        [MenuItem("Reefkeeper/CoralGrowth/16. Convert huajuan crab GLB in Blender - 用 Blender 转换花卷寄居蟹")]
        public static void Convert()
        {
            string blender = EditorPrefs.GetString(BlenderPathKey, DefaultBlender);
            if (!File.Exists(blender)) blender = DefaultBlender;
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
                if (!output.Contains("[huajuan] done")) Debug.LogError("[Huajuan] Blender run failed:\n" + output);
            }
            AssetDatabase.Refresh();
        }

        [MenuItem("Reefkeeper/CoralGrowth/17. Build huajuan crab + hide it behind reef rocks - 生成花卷寄居蟹并放到石头后")]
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

        public static GameObject BuildPrefab()
        {
            foreach (var d in new[] { MatDir, AnimDir, Path.GetDirectoryName(PrefabPath) }) Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
            Import();
            var materials = Materials();

            var root = new GameObject("HuajuanCrab");
            // The source crab is about 85 cm across; in the reef it is a small thing (art direction: 20%). The clips key
            // the model's own root, scale included, so the size goes on a parent in between.
            var sizer = new GameObject("Size");
            sizer.transform.SetParent(root.transform, false);
            sizer.transform.localScale = Vector3.one * Size;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx), sizer.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.sharedMaterials = r.sharedMaterials.Select(m => m && materials.TryGetValue(m.name, out var mine) ? mine : m).ToArray();
                bool outline = r.name.EndsWith("_Outline");
                // The outline hulls would cast a shadow over the whole crab (README).
                r.shadowCastingMode = outline ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (outline) r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
            }
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.runtimeAnimatorController = Controller();
            var crab = root.AddComponent<HuajuanCrab>();
            crab.animator = animator;
            // Scurry runs toward the big brain-coral claw (Blender +X, "CrH_ClawPivot1"): whichever side that is here.
            var claw = model.GetComponentsInChildren<Transform>(true).First(t => t.name == "CrH_ClawPivot1");
            crab.runAxis = new Vector3(Mathf.Sign(root.transform.InverseTransformPoint(claw.position).x), 0f, 0f);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[Huajuan] Built {PrefabPath} (runs along local {crab.runAxis})");
            return saved;
        }

        static void Import()
        {
            foreach (var png in Directory.GetFiles(TexDir, "*.png"))
            {
                var tex = (TextureImporter)AssetImporter.GetAtPath(png.Replace('\\', '/'));
                tex.sRGBTexture = true; tex.mipmapEnabled = true; tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp; tex.maxTextureSize = 512;
                tex.SaveAndReimport();
            }
            var imp = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            Common(imp);
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            imp.importAnimation = false;
            imp.SaveAndReimport();
            foreach (var clip in Clips)
            {
                imp = (ModelImporter)AssetImporter.GetAtPath(ClipFbx(clip));
                Common(imp);
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.importAnimation = true;
                imp.clipAnimations = new ModelImporterClipAnimation[0];
                imp.SaveAndReimport();
                var takes = imp.defaultClipAnimations;
                foreach (var c in takes) { c.name = clip; c.loopTime = Loops.Contains(clip); }
                imp.clipAnimations = takes.Take(1).ToArray();
                imp.SaveAndReimport();
            }
        }

        static void Common(ModelImporter imp)
        {
            imp.importCameras = imp.importLights = imp.importBlendShapes = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.isReadable = false;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.optimizeGameObjects = false;
            imp.animationCompression = ModelImporterAnimationCompression.Optimal;
        }

        static string ClipFbx(string clip) => $"{MeshDir}/Crab_Huajuan@{clip}.fbx";

        /// <summary>FBX material name -> project material (toon for the parts, flat outline for the hulls).</summary>
        static Dictionary<string, Material> Materials()
        {
            var list = JsonUtility.FromJson<MatList>(File.ReadAllText(MaterialTable));
            var result = new Dictionary<string, Material>();
            foreach (var e in list.materials)
            {
                result[e.name] = e.outline
                    ? Mat("Huajuan_Outline", "Reefkeeper/UnderWater/Outline", m => m.SetColor("_BaseColor", ColorOf(e)))
                    : Mat("Huajuan_" + e.name, "Reefkeeper/UnderWater/Toon", m =>
                    {
                        var tex = string.IsNullOrEmpty(e.texture) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{e.texture}.png");
                        m.SetTexture("_BaseMap", tex);
                        m.SetColor("_BaseColor", (tex ? Color.white : ColorOf(e)) * Tint(e.name));
                        // Less of the cyan water light, so it keeps the colours it has in Blender.
                        m.SetFloat("_SceneLight", 0.25f);
                    });
            }
            return result;
        }

        // The cyan water light turns orange to yellow and cream to grey-white; warm the shell, body, claws and legs back.
        static Color Tint(string material) =>
            material.StartsWith("Cr_H_") ? new Color(1f, 0.9f, 0.84f) :
            material.Contains("Eye") || material == "Cr_White" ? Color.white :
            new Color(1f, 0.78f, 0.7f);

        // Blender writes the colour as a linear [r, g, b, a] list; material colours are set in sRGB.
        static Color ColorOf(MatEntry e) => e.color != null && e.color.Length >= 3
            ? new Color(e.color[0], e.color[1], e.color[2], e.color.Length > 3 ? e.color[3] : 1f).gamma
            : Color.white;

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

        static AnimationClip Clip(string name) => AssetDatabase.LoadAllAssetsAtPath(ClipFbx(name)).OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));

        static AnimatorController Controller()
        {
            string path = $"{AnimDir}/HuajuanCrab.controller";
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!ctrl) ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            foreach (var t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
            foreach (var s in sm.states) sm.RemoveState(s.state);
            // HuajuanCrab cross-fades between these itself (README: Peek ends on LookAround's first frame,
            // Startle on Scurry's), so there are no transitions to fight it.
            foreach (var clip in Clips)
            {
                var state = sm.AddState(clip);
                state.motion = Clip(clip);
                state.writeDefaultValues = true;
                if (clip == "Hide") sm.defaultState = state;
                if (clip == "Scurry") state.speed = 1.5f;   // quicker little steps for the small crab
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        // ------------------------------------------------------------------ the scene

        static void Place(GameObject prefab)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Environment);
            if (!env) { Debug.LogError("[Huajuan] No " + Environment + " in the scene"); return; }
            foreach (var old in scene.GetRootGameObjects().Where(g => g.name == SceneName)) Object.DestroyImmediate(old);
            var rocks = env.GetComponentsInChildren<Transform>().Where(t => t.name == RockName && t.GetComponentInChildren<Collider>()).ToList();

            var home = new GameObject(SceneName);
            var spotsRoot = new GameObject("Hide spots - guessed rocks 藏身点（石头是猜的，待确认）").transform;
            spotsRoot.SetParent(home.transform, false);
            var spots = new List<Transform>();
            for (int i = 0; i < Rocks.Length; i++)
            {
                var (centre, side, note) = Rocks[i];
                var rock = rocks.OrderBy(r => Vector2.Distance(Flat(Bounds(r).center), centre)).FirstOrDefault();
                if (!rock || Vector2.Distance(Flat(Bounds(rock).center), centre) > 2f) { Debug.LogWarning($"[Huajuan] No rock near {centre}"); continue; }
                if (!FindSpot(rock, side, out var pos, out var facing, out string report))
                { Debug.LogWarning($"[Huajuan] No room behind the rock at {centre}: {report}"); continue; }
                var spot = new GameObject($"Spot {(char)('A' + i)} · {note} · GUESS").transform;
                spot.SetParent(spotsRoot, false);
                spot.SetPositionAndRotation(pos, Quaternion.LookRotation(facing, Vector3.up));
                spots.Add(spot);
                Debug.Log($"[Huajuan] Spot {(char)('A' + i)} behind rock {Bounds(rock).center:F1}: {pos:F2}, facing {Quaternion.LookRotation(facing).eulerAngles.y:F0}°. {report}");
            }

            var crab = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            crab.name = "Huajuan crab";
            crab.transform.SetParent(home.transform, false);
            var behaviour = crab.GetComponent<HuajuanCrab>();
            behaviour.spots = spots.ToArray();
            behaviour.startSpot = 0;
            if (spots.Count > 0) crab.transform.SetPositionAndRotation(spots[0].position, spots[0].rotation);
            EditorUtility.SetDirty(behaviour);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Huajuan] Placed with {spots.Count} hiding spots");
        }

        /// <summary>
        /// The foot of the rock on that side, with room for the crab (about 1.5 m across and 1 m high), on the
        /// seabed and not up on the rock, with level sand in front for the player; tried at the wanted side first, then up to 60° either way.
        /// </summary>
        static bool FindSpot(Transform rock, float side, out Vector3 pos, out Vector3 facing, out string report)
        {
            var colliders = rock.GetComponentsInChildren<Collider>();
            var b = Bounds(rock);
            float reach = Mathf.Max(b.extents.x, b.extents.z) + 4f;
            float baseY = SeabedAround(b, colliders);
            report = "";
            foreach (float offset in new[] { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f })
            {
                var dir = Quaternion.Euler(0f, side + offset, 0f) * Vector3.forward;
                Vector3 surface = default; bool found = false;
                foreach (float h in new[] { 0.4f, 0.8f, 0.2f })
                    if (found = RayToRock(colliders, new Ray(new Vector3(b.center.x, baseY + h, b.center.z) + dir * reach, -dir), reach * 2f, out surface)) break;
                if (!found) { report += $" {side + offset:F0}°: no surface at {baseY:F1};"; continue; }
                var p = surface + dir * 0.8f;
                if (!SeabedAt(p, colliders, out float y)) { report += $" {side + offset:F0}°: no seabed;"; continue; }
                p.y = y;
                if (Mathf.Abs(y - baseY) > 0.7f) { report += $" {side + offset:F0}°: slope {y - baseY:F1} m;"; continue; }
                // Open, fairly level sand in front, where the player will stand to find it (not a hillside).
                float front = TopAt(p + dir * 2.5f);
                if (Mathf.Abs(front - y) > 0.9f)
                { report += $" {side + offset:F0}°: no level ground in front ({front - y:F1} m);"; continue; }
                bool crowded = Physics.OverlapSphere(p + Vector3.up * 0.65f, 0.55f, ~0, QueryTriggerInteraction.Ignore).Any(c => !colliders.Contains(c));
                if (crowded) { report += $" {side + offset:F0}°: crowded;"; continue; }
                pos = p; facing = dir;
                // From the other side of the rock, the crab should not be in sight.
                var eye = new Vector3(b.center.x, baseY + 1.6f, b.center.z) - dir * (reach + 1f);
                bool hidden = Physics.Linecast(eye, p + Vector3.up * 0.6f, out var hit, ~0, QueryTriggerInteraction.Ignore) && colliders.Contains(hit.collider);
                report += $" used {side + offset:F0}° (rock {b.max.y - baseY:F1} m high, crab hidden from the far side: {hidden})";
                return true;
            }
            pos = default; facing = default;
            return false;
        }

        static bool RayToRock(Collider[] colliders, Ray ray, float length, out Vector3 point)
        {
            point = default; float best = float.MaxValue;
            foreach (var c in colliders)
                if (c.Raycast(ray, out var hit, length) && hit.distance < best) { best = hit.distance; point = hit.point; }
            return best < float.MaxValue;
        }

        static bool SeabedAt(Vector3 p, Collider[] rock, out float y)
        {
            y = 0f;
            // The lowest surface under the point is the sand, not a coral, a neighbouring rock or the cabin.
            var hits = Physics.RaycastAll(p + Vector3.up * 6f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !rock.Contains(h.collider)).OrderByDescending(h => h.distance).ToArray();
            if (hits.Length == 0) return false;
            y = hits[0].point.y;
            return true;
        }

        /// <summary>The highest surface under a point: what a diver there would be swimming over.</summary>
        static float TopAt(Vector3 p) => Physics.RaycastAll(p + Vector3.up * 8f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore)
            .Select(h => h.point.y).DefaultIfEmpty(p.y).Max();

        static float SeabedAround(Bounds b, Collider[] rock)
        {
            var ys = new List<float>();
            for (int k = 0; k < 12; k++)
            {
                var p = b.center + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * (Mathf.Max(b.extents.x, b.extents.z) + 0.8f);
                if (SeabedAt(p, rock, out float y)) ys.Add(y);
            }
            ys.Sort();
            return ys.Count > 0 ? ys[ys.Count / 2] : b.min.y;
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
    }
}
