using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper;
using Reefkeeper.Corals;
using Reefkeeper.Creatures;
using Reefkeeper.Photos;
using Reefkeeper.UnderWater;
using Object = UnityEngine.Object;

// Beauty shots of ImmersiveOpening: each landmark from a wide, a mid and a low hero view, at six
// times of day. Enter Play Mode in ImmersiveOpening, then Reefkeeper > Capture > Beauty shots.
// Keeps rendering in the background for a minute or two; it writes
// ../artifacts/beauty/<run>/<time>/<subject>-<view>.jpg and finally done.txt with a log.
// Only the runtime clock settings change, and they are restored afterwards. Saves are untouched.
public static class ReefBeautyShots
{
    const int W = 1920, H = 1080;
    static readonly (string name, float hour)[] Times =
        { ("1-dawn", 6.5f), ("2-day", 12f), ("3-golden", 17.5f), ("4-dusk", 18.5f), ("5-bluehour", 19.5f), ("6-night", 23f) };

    struct Shot { public string name; public Vector3 pos, look; public float fov; }

    [MenuItem("Reefkeeper/Capture/Beauty shots (Play Mode)")]
    static void Menu() => Debug.Log("[BeautyShots] " + Main());
    [MenuItem("Reefkeeper/Capture/Beauty shots (Play Mode)", true)]
    static bool CanCapture() => Application.isPlaying;

    public static string Main()
    {
        if (!Application.isPlaying) throw new Exception("Enter Play Mode in ImmersiveOpening first");
        string run = "../artifacts/beauty/" + DateTime.Now.ToString("MMdd-HHmm");
        Directory.CreateDirectory(run);
        _ = Run(run);
        return "started: " + Path.GetFullPath(run) + " (done.txt appears when finished)";
    }

    static async Task Run(string run)
    {
        var log = new StringBuilder();
        Camera cam = null;
        ReefClock clock = null;
        bool realTime = true, fast = false; float hour = 12f;
        try
        {
            var opening = Object.FindFirstObjectByType<OpeningDiveSequence>();
            if (opening)
            {
                opening.showSwimLesson = false;
                for (int i = 0; i < 100 && opening.State != OpeningDiveSequence.Phase.Swimming; i++)
                {
                    if (opening.State == OpeningDiveSequence.Phase.Seated && ReefEAWelcome.Active && ReefEAWelcome.Active.Confirm()) break;
                    await Task.Delay(100);
                }
                for (int i = 0; i < 80 && opening.State != OpeningDiveSequence.Phase.Swimming; i++) await Task.Delay(100);
                log.AppendLine("opening state: " + opening.State);
            }
            await Task.Delay(1500);
            var main = Camera.main;
            if (!main) throw new Exception("No main camera");
            cam = MakeCamera(main, log);
            var env = Object.FindFirstObjectByType<UnderwaterEnvironment>(FindObjectsInactive.Include);
            float surface = env ? env.surfaceY : 15f;
            Vector3 player = main.transform.position;
            var shots = PlanShots(player, main.transform.forward, surface, log);
            clock = Object.FindFirstObjectByType<ReefClock>(FindObjectsInactive.Include);
            if (clock) { realTime = clock.useRealTime; fast = clock.fastTest; hour = clock.testHour; }
            foreach (var (name, h) in Times)
            {
                if (clock)
                {
                    clock.useRealTime = false; clock.fastTest = false; clock.testHour = h;
                    var tod = clock.GetComponent<UnderwaterTimeOfDay>();
                    if (tod) { tod.cycleAngle = clock.CycleAngle; tod.SetTime(clock.Blend); }
                }
                await Task.Delay(3000);   // night glows and stall lights fade in
                string dir = run + "/" + name;
                Directory.CreateDirectory(dir);
                foreach (var shot in shots)
                {
                    Render(cam, shot, dir + "/" + shot.name + ".jpg");
                    await Task.Yield();
                }
                log.AppendLine(name + ": " + shots.Count + " shots");
            }
        }
        catch (Exception e) { log.AppendLine("ERROR " + e); }
        finally
        {
            if (clock)
            {
                clock.useRealTime = realTime; clock.fastTest = fast; clock.testHour = hour;
                var tod = clock.GetComponent<UnderwaterTimeOfDay>();
                if (tod) { tod.cycleAngle = clock.CycleAngle; tod.SetTime(clock.Blend); }
            }
            if (cam) Object.Destroy(cam.gameObject);
            File.WriteAllText(run + "/done.txt", log.ToString());
        }
    }

    static Camera MakeCamera(Camera main, StringBuilder log)
    {
        var go = new GameObject("Temporary beauty camera");
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        cam.enabled = false;
        cam.stereoTargetEye = StereoTargetEyeMask.None;
        cam.fieldOfView = 50f;
        cam.nearClipPlane = .05f;
        cam.farClipPlane = Mathf.Max(main.farClipPlane, 400f);
        var src = main.GetUniversalAdditionalCameraData();
        var dst = cam.GetUniversalAdditionalCameraData();
        dst.allowXRRendering = false;
        dst.renderPostProcessing = src.renderPostProcessing;
        dst.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        dst.antialiasingQuality = AntialiasingQuality.High;
        dst.volumeLayerMask = src.volumeLayerMask;
        dst.renderShadows = true;
        dst.requiresColorOption = src.requiresColorOption;
        dst.requiresDepthOption = src.requiresDepthOption;
        var field = typeof(UniversalAdditionalCameraData).GetField("m_RendererIndex", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field != null) { int index = (int)field.GetValue(src); dst.SetRenderer(index); log.AppendLine("renderer index " + index); }
        log.AppendLine("post " + src.renderPostProcessing + ", culling " + main.cullingMask);
        return cam;
    }

    static List<Shot> PlanShots(Vector3 player, Vector3 playerForward, float surface, StringBuilder log)
    {
        var subjects = new List<(string name, Bounds b)>();
        void Add(string name, Component c, Bounds? fixedBounds = null)
        {
            if (!c && fixedBounds == null) { log.AppendLine("missing " + name); return; }
            var b = fixedBounds ?? RendererBounds(c.transform);
            log.AppendLine($"{name}: centre {b.center:F1} size {b.size:F1}");
            subjects.Add((name, b));
        }
        Add("shipwreck", ShipwreckHabitat.Instance);
        Add("lucky-cat-shop", Object.FindFirstObjectByType<CoralShop>());
        var sockets = Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None);
        if (sockets.Length > 0)
        {
            var b = new Bounds(sockets[0].transform.position, Vector3.zero);
            foreach (var s in sockets) b.Encapsulate(s.transform.position);
            b.Expand(1.5f);
            Add("nursery", null, b);
        }
        var seal = Object.FindFirstObjectByType<SealPup>(FindObjectsInactive.Include);
        if (seal) { var z = seal.zone; z.size = Vector3.Min(z.size, new Vector3(14, 8, 14)); Add("kelp-forest", null, z); }
        Add("photo-wall", Object.FindFirstObjectByType<ReefPhotoWall>());
        Add("sea-turtle", Object.FindFirstObjectByType<SeaTurtle>());

        var shots = new List<Shot>();
        foreach (var (name, b) in subjects)
        {
            float r = Mathf.Clamp(b.extents.magnitude, 1.2f, 12f);
            Vector3 toPlayer = Vector3.ProjectOnPlane(player - b.center, Vector3.up);
            Vector3 dir = toPlayer.sqrMagnitude > .01f ? toPlayer.normalized : Vector3.forward;
            Vector3 focus = b.center;
            shots.Add(Place(name + "-wide", focus, Quaternion.Euler(0, 28, 0) * dir, r * 2.8f, r * .9f, 50f, surface));
            shots.Add(Place(name + "-mid", focus, Quaternion.Euler(0, -32, 0) * dir, r * 1.6f, r * .25f, 45f, surface));
            shots.Add(Low(name + "-low", focus, Quaternion.Euler(0, 6, 0) * dir, r * 1.2f, r, surface));
        }
        // Player's first view after the dive, and a high overview of the whole garden.
        shots.Add(new Shot { name = "player-view", pos = player, look = player + playerForward, fov = 60f });
        if (subjects.Count > 0)
        {
            var all = subjects[0].b; foreach (var s in subjects) all.Encapsulate(s.b);
            var back = Vector3.ProjectOnPlane(player - all.center, Vector3.up).normalized;
            if (back.sqrMagnitude < .01f) back = Vector3.back;
            var pos = all.center + back * (all.extents.magnitude * 1.1f);
            pos.y = Mathf.Min(surface - .8f, all.max.y + 6f);
            shots.Add(new Shot { name = "overview", pos = pos, look = all.center, fov = 60f });
        }
        foreach (var s in shots) log.AppendLine($"  {s.name}: cam {s.pos:F1} look {s.look:F1}");
        return shots;
    }

    static Shot Place(string name, Vector3 focus, Vector3 dir, float distance, float height, float fov, float surface)
    {
        var pos = focus + dir * distance + Vector3.up * height;
        return new Shot { name = name, pos = Clear(focus, pos, surface), look = focus, fov = fov };
    }

    // Close to the seabed, looking slightly up at the subject.
    static Shot Low(string name, Vector3 focus, Vector3 dir, float distance, float r, float surface)
    {
        var pos = focus + dir * distance;
        pos.y = Ground(pos) + .45f;
        return new Shot { name = name, pos = Clear(focus + Vector3.up * r * .25f, pos, surface), look = focus + Vector3.up * r * .25f, fov = 55f };
    }

    static float Ground(Vector3 p) =>
        Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y - 2f;

    // Keep the camera under the surface, above the seabed and with a clear line to the subject.
    static Vector3 Clear(Vector3 look, Vector3 pos, float surface)
    {
        for (int i = 0; i < 6; i++)
        {
            pos.y = Mathf.Clamp(pos.y, Ground(pos) + .35f, surface - .6f);
            var to = pos - look;
            bool blocked = Physics.Raycast(look, to.normalized, out var hit, to.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && hit.distance > to.magnitude * .35f;
            if (!blocked && !Physics.CheckSphere(pos, .25f, ~0, QueryTriggerInteraction.Ignore)) break;
            pos = blocked ? Vector3.Lerp(look, hit.point, .9f) + Vector3.up * .6f : pos + Vector3.up * .8f;
        }
        return pos;
    }

    static Bounds RendererBounds(Transform root)
    {
        bool any = false; var b = new Bounds(root.position, Vector3.one);
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r.bounds.size.magnitude > 60f) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static void Render(Camera cam, Shot shot, string path)
    {
        cam.transform.position = shot.pos;
        cam.transform.LookAt(shot.look);
        cam.fieldOfView = shot.fov;
        var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 4);
        var old = RenderTexture.active;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        try
        {
            RenderPipeline.SubmitRenderRequest(cam, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToJPG(93));
        }
        finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); Object.Destroy(tex); }
    }
}
