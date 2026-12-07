#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Reefkeeper.Photos;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Creatures
{
    /// <summary>
    /// Editor check of the huajuan hermit crab in the main scene (Tools/Validation/CheckHuajuanCrab.cs adds it in
    /// Play mode). The diver swims up to the crab's rock from the open side (nothing to see), round the back
    /// (it peeks, looks around, can be photographed), takes its photo (it bolts to another rock), follows it and
    /// comes too close (it bolts again). Results are logged as [HuajuanCheck] and written to Temp/HuajuanCheck.log;
    /// with <see cref="recordFolder"/> set it also writes the diver's view as numbered JPGs (30 fps).
    /// </summary>
    public sealed class HuajuanCrabSmokeCheck : MonoBehaviour
    {
        public string recordFolder = "";
        int failures;
        XROrigin origin;
        ReefXRSwim swim;
        HuajuanCrab crab;
        Vector3 look;
        bool lookAtCrab = true;
        public bool Finished { get; private set; }
        public int Failures => failures;

        void Say(string text)
        {
            var line = $"[HuajuanCheck] {Time.time:F1}s {text}";
            Debug.Log(line);
            File.AppendAllText("Temp/HuajuanCheck.log", line + Environment.NewLine);
        }
        void Require(bool ok, string what) { Say((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }

        Transform Eye => Camera.main.transform;
        Vector3 Shell => crab.transform.position + Vector3.up * 0.12f;   // the shell of the ~17 cm crab

        IEnumerator Start()
        {
            File.WriteAllText("Temp/HuajuanCheck.log", "");
            var opening = FindFirstObjectByType<OpeningDiveSequence>();
            origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            swim = origin.GetComponentInChildren<ReefXRSwim>(true);
            crab = FindFirstObjectByType<HuajuanCrab>();
            while (opening && opening.State < OpeningDiveSequence.Phase.Seated) yield return null;
            if (opening && !opening.IsXR)
                yield return (IEnumerator)typeof(OpeningDiveSequence).GetMethod("SwitchSurfacePreview", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(opening, null);
            if (opening)
            {
                opening.showSwimLesson = false;
                // The EA build starts from its welcome panel's button, like the other checks.
                for (int i = 0; i < 300 && opening.State == OpeningDiveSequence.Phase.Seated; i++)
                {
                    if (opening.earlyAccessOpening ? ReefEAWelcome.Active && ReefEAWelcome.Active.Confirm() : opening.TryBeginDive()) break;
                    yield return null;
                }
            }
            while (opening && opening.State != OpeningDiveSequence.Phase.Swimming) yield return null;
            yield return new WaitForSeconds(0.5f);

            // ---- set-up
            Require(crab, "a huajuan crab is in the scene");
            if (!crab) { Finish(); yield break; }
            Require(crab.spots.Length >= 3 && crab.spots.All(s => s), $"it has hiding spots ({crab.spots.Length})");
            Require(ReefSpecies.Known(HuajuanCrab.Species), "it is a photo species");
            var outlines = crab.GetComponentsInChildren<Renderer>(true).Where(r => r.name.EndsWith("_Outline")).ToArray();
            Require(outlines.Length > 0 && outlines.All(r => r.shadowCastingMode == ShadowCastingMode.Off), $"outline hulls cast no shadow ({outlines.Length})");
            Require(crab.State == HuajuanCrab.Phase.Hidden && Vector3.Distance(Flat(crab.transform.position), Flat(crab.Spot.position)) < 0.2f, "it starts hidden at its first spot");
            float chance = crab.peekChance;
            // A fresh save has no camera yet (bought from Lucky Cat); the check uses it anyway, then puts it back.
            bool unlocked = ReefPhotoMode.Unlocked;
            ReefPhotoMode.Unlocked = true;
            // Recording: midday, so the video is not the real clock's night.
            var clock = FindFirstObjectByType<Reefkeeper.UnderWater.ReefClock>();
            bool realTime = clock && clock.useRealTime; float hour = clock ? clock.testHour : 12f;
            if (clock && recordFolder.Length > 0) { clock.useRealTime = false; clock.testHour = 12f; }
            if (recordFolder.Length > 0) StartCoroutine(Record());

            // ---- from the open side of the rock: only the rock
            var spot = crab.Spot;
            crab.peekChance = 0f;
            look = spot.position - spot.forward * 1.5f + Vector3.up * 0.6f;
            lookAtCrab = false;
            Place(spot.position - spot.forward * 7f);
            yield return Glide(EyeAt(spot.position - spot.forward * 4.5f), 2.5f);
            yield return new WaitForSeconds(1.5f);
            Require(crab.State == HuajuanCrab.Phase.Hidden && !crab.PlayerBehind, "from the open side it stays hidden and does not count as found");
            Require(!Photographable(), "and there is nothing to photograph");

            // ---- round the back: found; with no luck it stays down, with luck it peeks
            lookAtCrab = true;
            yield return Around(spot, 3.6f, 5f);
            yield return new WaitForSeconds(1f);
            Require(crab.PlayerBehind, $"behind the rock the player has found it ({Vector3.Distance(Flat(Eye.position), Flat(crab.transform.position)):F1} m)");
            Require(crab.State == HuajuanCrab.Phase.Hidden, "with peek chance 0 it stays crouched");
            crab.peekChance = 1f;
            float t0 = Time.time;
            while (crab.State == HuajuanCrab.Phase.Hidden && Time.time - t0 < crab.retrySeconds + 1f) yield return null;
            Require(crab.State == HuajuanCrab.Phase.Peeking, $"with luck it peeks on the next try ({Time.time - t0:F1}s)");
            // A little closer for the photo (still outside its startle distance).
            yield return Glide(Near(1.9f), 1.2f);
            Require(Photographable(), $"peeking, it can be photographed ({Vector3.Distance(Eye.position, Shell):F1} m from the mask; eye {Eye.position:F2}, crab {crab.transform.position:F2}, wanted {Near(1.9f):F2}, ground {Ground(Eye.position):F2})");
            while (crab.State == HuajuanCrab.Phase.Peeking) yield return null;
            Require(crab.State == HuajuanCrab.Phase.Looking, "it looks around after peeking");
            yield return new WaitForSeconds(1.2f);

            // ---- photo: the flash sends it to another rock
            int from = crab.SpotIndex, hops = crab.Hops;
            var mode = ReefPhotoMode.Instance;
            bool shot = false;
            void OnShot(string s) { if (s == HuajuanCrab.Species) shot = true; }
            ReefPhotoMode.PhotoTaken += OnShot;
            if (mode)
            {
                try { typeof(ReefPhotoMode).GetMethod("Open", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mode, null); }
                catch (Exception e) { Say("photo mode open threw " + (e.InnerException ?? e).Message); }
                yield return new WaitForSeconds(1f);
                try { typeof(ReefPhotoMode).GetMethod("Shoot", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(mode, null); }
                catch (Exception e) { Say("shoot threw " + (e.InnerException ?? e).Message); }
            }
            ReefPhotoMode.PhotoTaken -= OnShot;
            Require(shot, "its photo is taken through the game's photo mode");
            t0 = Time.time;
            while (crab.State != HuajuanCrab.Phase.Scurrying && Time.time - t0 < 2f) yield return null;
            Require(crab.State == HuajuanCrab.Phase.Scurrying && crab.LastScare == "flash", $"the flash startles it and it scurries off ({crab.State}, {crab.LastScare})");
            float runStart = Time.time; var runFrom = crab.transform.position; float faced = 0f; int frames = 0;
            var follow = StartCoroutine(Follow(4f));
            while (crab.State == HuajuanCrab.Phase.Scurrying && Time.time - runStart < 20f)
            {
                yield return null;
                var moved = crab.transform.position - runFrom; moved.y = 0f;
                if (moved.magnitude > 0.05f)
                {
                    // It runs sideways: its run axis points the way it moves.
                    faced += Vector3.Dot(crab.transform.TransformDirection(crab.runAxis).normalized, moved.normalized); frames++;
                    runFrom = crab.transform.position;
                }
            }
            Say("its way: " + string.Join(" > ", crab.LastPath.Select(p => p.ToString("F1"))));
            Require(frames > 0 && faced / frames > 0.8f, $"it runs sideways along its run axis ({(frames > 0 ? faced / frames : 0):F2})");
            while (crab.State != HuajuanCrab.Phase.Hidden && Time.time - runStart < 25f) yield return null;
            StopCoroutine(follow);
            Require(crab.State == HuajuanCrab.Phase.Hidden && crab.SpotIndex != from && crab.Hops == hops + 1,
                $"it hides again at another rock: spot {from} -> {crab.SpotIndex} in {Time.time - runStart:F1}s");
            Require(Vector3.Distance(Flat(crab.transform.position), Flat(crab.Spot.position)) < 0.3f, "right at that spot");

            // ---- follow it round the new rock and come too close
            spot = crab.Spot;
            yield return new WaitForSeconds(Mathf.Max(0f, crab.calmDown - 2f));
            yield return Around(spot, 3.4f, 7f);
            t0 = Time.time;
            while (crab.State == HuajuanCrab.Phase.Hidden && Time.time - t0 < crab.retrySeconds + 2f) yield return null;
            Require(crab.State == HuajuanCrab.Phase.Peeking || crab.State == HuajuanCrab.Phase.Looking, $"found again behind its new rock, it peeks ({crab.State})");
            yield return new WaitForSeconds(2f);   // well inside its shortest look-around
            from = crab.SpotIndex;
            yield return Glide(Near(1.1f), 1.6f, () => crab.State == HuajuanCrab.Phase.Startled);
            t0 = Time.time;
            while (crab.State != HuajuanCrab.Phase.Startled && crab.State != HuajuanCrab.Phase.Scurrying && Time.time - t0 < 2f) yield return null;
            Require(crab.LastScare == "close", $"coming too close scares it ({crab.LastScare})");
            follow = StartCoroutine(Follow(4f));
            while (crab.State != HuajuanCrab.Phase.Hidden && Time.time - t0 < 25f) yield return null;
            StopCoroutine(follow);
            Require(crab.State == HuajuanCrab.Phase.Hidden && crab.SpotIndex != from, $"and it hides at yet another rock ({from} -> {crab.SpotIndex})");
            yield return new WaitForSeconds(1.5f);
            crab.peekChance = chance;
            ReefPhotoMode.Unlocked = unlocked;
            if (clock) { clock.useRealTime = realTime; clock.testHour = hour; }
            Finish();
        }

        void Finish()
        {
            if (origin && origin.CameraFloorOffsetObject) origin.CameraFloorOffsetObject.transform.localRotation = Quaternion.identity;
            Say(failures == 0 ? "ALL PASSED" : $"FAILED: {failures}");
            Finished = true;
            if (recordFolder.Length > 0) File.WriteAllText(Path.Combine(recordFolder, "done.txt"), "END");
        }

        bool Photographable() => ReefPhotoTargets.TryFind(Eye.position, Eye.forward, out var s) && s.species == HuajuanCrab.Species;

        // ------------------------------------------------------------------ moving the diver

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

        static float Ground(Vector3 p)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, 30f, p.z), Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore);
            return hits.Length == 0 ? p.y : hits.Where(h => !(h.collider is CharacterController)).Select(h => h.point.y).DefaultIfEmpty(p.y).Max();
        }

        /// <summary>The mask at this point (x, z), a swimmer's height over whatever is below.</summary>
        static Vector3 EyeAt(Vector3 p) => new Vector3(p.x, Ground(p) + 1.5f, p.z);

        void Place(Vector3 p) { SetEye(EyeAt(p)); }

        void SetEye(Vector3 eye)
        {
            var body = swim.GetComponent<CharacterController>();
            body.enabled = false;
            origin.transform.position += eye - Eye.position;
            body.enabled = true;
            swim.Tick(Vector3.zero, false, true, 0f);
        }

        /// <summary>A mask position this far (flat) from the crab on the player's side, a little above its shell.</summary>
        Vector3 Near(float distance)
        {
            var p = crab.transform.position + Flat3(Eye.position - crab.transform.position).normalized * distance;
            p.y = Mathf.Max(crab.transform.position.y + 1.1f, Ground(p) + 0.5f);
            return p;
        }

        /// <summary>Swim smoothly to a mask position.</summary>
        IEnumerator Glide(Vector3 end, float seconds, Func<bool> stop = null)
        {
            var from = Eye.position;
            for (float t = 0f; t < 1f && (stop == null || !stop()); t += Time.deltaTime / seconds)
            {
                var p = Vector3.Lerp(from, end, Mathf.SmoothStep(0f, 1f, t));
                p.y = Mathf.Max(p.y, Ground(p) + 1.2f);
                SetEye(p);
                yield return null;
            }
        }

        /// <summary>Keep up with the running crab, this far behind it, swimming no faster than a diver.</summary>
        IEnumerator Follow(float distance)
        {
            while (true)
            {
                var want = crab.transform.position + Flat3(Eye.position - crab.transform.position).normalized * distance;
                // Swim up over the reef if that is what it takes to keep it in sight.
                float floor = Ground(want) + 1.2f;
                want.y = Mathf.Max(crab.transform.position.y + 1.6f, floor);
                for (float up = 0f; up < 3.5f; up += 0.5f)
                {
                    var p = want + Vector3.up * up;
                    if (!Physics.Linecast(p, Shell, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.collider.transform.IsChildOf(crab.transform)) { want = p; break; }
                }
                SetEye(Vector3.MoveTowards(Eye.position, want, 3f * Time.deltaTime));
                yield return null;
            }
        }

        /// <summary>Swim round the rock to this distance in front of the crab at a spot, keeping clear of the rock.</summary>
        IEnumerator Around(Transform spot, float distance, float seconds)
        {
            var centre = spot.position - spot.forward * 1.5f;
            var start = Flat3(Eye.position - centre);
            var end = Flat3(spot.position + spot.forward * distance - centre);
            float r0 = Mathf.Max(start.magnitude, 4f), r1 = end.magnitude;
            float a = Vector3.SignedAngle(start, end, Vector3.up);
            var from = Eye.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                var dir = Quaternion.Euler(0f, a * e, 0f) * start.normalized;
                float r = Mathf.Lerp(r0, r1, e) + Mathf.Sin(e * Mathf.PI) * 1.5f;   // a wide berth round the rock
                SetEye(new Vector3(0f, Mathf.Lerp(from.y, EyeAt(centre + dir * r).y, e), 0f) + Flat3(centre + dir * r));
                yield return null;
            }
        }

        void LateUpdate()
        {
            // The diver turns to watch the crab (or the rock it hides behind).
            if (!crab || !origin) return;
            var target = lookAtCrab ? Shell : look;
            var to = target - Eye.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(Eye.forward, Vector3.up), to, Vector3.up) * (1f - Mathf.Exp(-Time.deltaTime * 5f));
            origin.transform.RotateAround(Eye.position, Vector3.up, turn);
            // And tilts the head down to it (the simulated headset looks level): pitch the camera offset.
            var offset = origin.CameraFloorOffsetObject ? origin.CameraFloorOffsetObject.transform : null;
            if (offset)
            {
                float pitch = Mathf.Clamp(-Mathf.Atan2((target - Eye.position).y, to.magnitude) * Mathf.Rad2Deg, -10f, 50f);
                var e = offset.localEulerAngles;
                float now = Mathf.DeltaAngle(0f, e.x);
                offset.localRotation = Quaternion.Euler(Mathf.Lerp(now, pitch, 1f - Mathf.Exp(-Time.deltaTime * 4f)), 0f, 0f);
            }
        }

        IEnumerator Record()
        {
            Directory.CreateDirectory(recordFolder);
            foreach (var old in Directory.GetFiles(recordFolder, "f*.jpg")) File.Delete(old);
            Time.captureFramerate = 30;
            var cam = new GameObject("Huajuan check camera").AddComponent<Camera>();
            cam.CopyFrom(Camera.main);
            cam.fieldOfView = 62f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.depth = -50;
            var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var end = new WaitForEndOfFrame();
            Quaternion view = Eye.rotation;
            Vector3 at = Eye.position;
            for (int n = 0; !Finished; n++)
            {
                // The diver's eyes, aimed (smoothly) at the crab or its rock, as a person would look. While it runs,
                // a camera swims after it over the reef (the diver can't keep up round the rocks).
                bool running = crab.State == HuajuanCrab.Phase.Scurrying || crab.State == HuajuanCrab.Phase.Settling;
                var where = Eye.position;
                if (running)
                {
                    where = crab.transform.position + Flat3(at - crab.transform.position).normalized * 1.4f + Vector3.up * 0.8f;
                    for (float up = 0f; up < 3f; up += 0.25f)
                        if (!Physics.Linecast(where + Vector3.up * up, Shell, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.collider.transform.IsChildOf(crab.transform)) { where += Vector3.up * up; break; }
                }
                at = Vector3.Lerp(at, where, 1f - Mathf.Exp(-Time.deltaTime * (running ? 3f : 8f)));
                var target = lookAtCrab ? Shell : look;
                var want = Quaternion.LookRotation(target - at, Vector3.up);
                view = Quaternion.Slerp(view, want, 1f - Mathf.Exp(-Time.deltaTime * 4f));
                cam.transform.SetPositionAndRotation(at, view);
                yield return end;
                RenderTexture.active = rt;
                shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(recordFolder, $"f{n:D5}.jpg"), shot.EncodeToJPG(90));
            }
            Time.captureFramerate = 0;
        }
    }
}
#endif
