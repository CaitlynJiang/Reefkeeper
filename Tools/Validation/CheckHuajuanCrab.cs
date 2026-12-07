using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Reefkeeper.Creatures;
using Reefkeeper.Photos;

// 花卷寄居蟹 (huajuan hermit crab) checks. Run through the project's Unity Pipeline script runner:
//   script run --file ../Tools/Validation/CheckHuajuanCrab.cs                 set-up (Edit mode) or behaviour (Play mode)
//   script run --file ../Tools/Validation/CheckHuajuanCrab.cs --entry Record  Play mode: behaviour + frames to artifacts/huajuan
// Build the crab first: Reefkeeper/CoralGrowth/16 (Blender) and 17 (prefab + scene).
// In Play mode the check runs over ~60 s; poll Temp/HuajuanCheck.log for ALL PASSED / FAILED.
public static class CheckHuajuanCrab
{
    const string Prefab = "Assets/Reefkeeper/Prefabs/Creatures/HuajuanCrab.prefab";
    const string Controller = "Assets/Reefkeeper/Animations/Huajuan/HuajuanCrab.controller";
    static readonly string[] Clips = { "Hide", "Peek", "LookAround", "Startle", "Scurry" };
    static void Need(bool ok, string why) { if (!ok) throw new Exception(why); }

    public static string Main() => Application.isPlaying ? Run("") : SetUp();

    public static string Record()
    {
        Need(Application.isPlaying, "Run in Play mode");
        return Run(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "artifacts", "huajuan")));
    }

    static string Run(string folder)
    {
        foreach (var old in UnityEngine.Object.FindObjectsByType<HuajuanCrabSmokeCheck>(FindObjectsSortMode.None)) UnityEngine.Object.Destroy(old.gameObject);
        var check = new GameObject("Huajuan crab check").AddComponent<HuajuanCrabSmokeCheck>();
        check.recordFolder = folder;
        return "Started; results in Temp/HuajuanCheck.log" + (folder.Length > 0 ? ", frames in " + folder : "");
    }

    static string SetUp()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Need(prefab, "No prefab at " + Prefab + " (run Reefkeeper/CoralGrowth/17)");
        var crab = prefab.GetComponent<HuajuanCrab>();
        Need(crab && crab.animator, "The prefab needs HuajuanCrab with its Animator");
        // Small: the source is ~85 cm across, the reef crab ~17 cm (art direction, 20%).
        float size = crab.animator.transform.lossyScale.x / prefab.transform.lossyScale.x;
        Need(size > 0.15f && size < 0.25f, $"The crab is {size:P0} of the source size, should be about 20%");
        var renderers = prefab.GetComponentsInChildren<Renderer>(true);
        var outlines = renderers.Where(r => r.name.EndsWith("_Outline")).ToArray();
        Need(outlines.Length >= 10 && outlines.All(r => r.shadowCastingMode == ShadowCastingMode.Off), "Every *_Outline renderer must have Cast Shadows off");
        Need(renderers.All(r => r.sharedMaterials.All(m => m && m.shader && m.shader.name.StartsWith("Reefkeeper/UnderWater/"))), "Every part needs the underwater Toon/Outline material");
        // A flat colour lost on the way from Blender comes out black (it did once: black legs and eye glints).
        var dark = renderers.Where(r => !r.name.EndsWith("_Outline")).SelectMany(r => r.sharedMaterials)
            .Where(m => m.GetColor("_BaseColor").maxColorComponent < 0.2f).Select(m => m.name).Distinct().ToArray();
        Need(dark.Length == 0, "Black body material(s): " + string.Join(", ", dark));
        int tris =prefab.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh ? f.sharedMesh.triangles.Length / 3 : 0);
        Need(tris > 4000 && tris < 6000, $"Unexpected triangle count {tris} (4,856 in the source)");

        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
        Need(ctrl, "No animator controller at " + Controller);
        var states = ctrl.layers[0].stateMachine.states.Select(s => s.state).ToDictionary(s => s.name);
        foreach (var clip in Clips)
        {
            Need(states.TryGetValue(clip, out var s) && s.motion is AnimationClip, "Controller state missing: " + clip);
            var c = (AnimationClip)s.motion;
            bool loop = clip == "Hide" || clip == "LookAround" || clip == "Scurry";
            Need(c.isLooping == loop, $"{clip} should {(loop ? "" : "not ")}loop");
            // Every clip keys every pivot (README), so no pose is left over from the last clip.
            Need(AnimationUtility.GetCurveBindings(c).Select(b => b.path).Distinct().Count() >= 18, $"{clip} does not key all 18 pivots");
        }

        Need(ReefSpecies.Known(HuajuanCrab.Species) && ReefSpecies.All.Count(s => s.kind == ReefSpecies.Kind.Animal) <= 16, "Species missing or the animal board is full");
        var scene = UnityEngine.Object.FindObjectsByType<HuajuanCrab>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Need(scene.Length == 1, $"Expected one crab in the open scene, found {scene.Length}");
        var placed = scene[0];
        Need(PrefabUtility.GetCorrespondingObjectFromSource(placed.gameObject) == prefab, "The scene crab is not the prefab");
        Need(placed.spots.Length >= 3 && placed.spots.All(s => s), $"Needs 3+ hiding spots, has {placed.spots.Length}");
        foreach (var s in placed.spots)
        {
            // On the seabed, with room for the crab.
            bool ground = Physics.Raycast(s.position + Vector3.up * 0.5f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore);
            Need(ground && hit.distance < 0.65f, $"{s.name} is not on the seabed");
        }
        float hop = placed.spots.Min(a => placed.spots.Where(b => b != a).Min(b => Vector3.Distance(a.position, b.position)));
        Need(placed.spots.All(a => placed.spots.Where(b => b != a).Min(b => Vector3.Distance(a.position, b.position)) <= placed.maxHop), "A spot is out of hopping range of all the others");
        return $"OK: prefab {tris} tris at {size:P0} size, {outlines.Length} outline hulls without shadows, 5 clips, {placed.spots.Length} spots (nearest hop {hop:F1} m)";
    }
}
