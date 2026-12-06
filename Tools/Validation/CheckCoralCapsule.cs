using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Reefkeeper;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Run with the ImmersiveOpening scene playing. The test owns a temporary PlayerPrefs key.
public static class CheckCoralCapsule
{
    public sealed class ContactProbe : MonoBehaviour
    {
        public ShipwreckHabitat habitat;
        public readonly List<string> contacts = new List<string>();
        void OnCollisionEnter(Collision hit)
        {
            var message = hit.collider.name + ": " + hit.contactCount;
            for (int i = 0; i < hit.contactCount; i++)
            {
                var c = hit.GetContact(i);
                message += " at " + c.point.ToString("F4") + " normal " + c.normal.ToString("F3") +
                    " surface=" + habitat.IsDeckSurface(hit.collider, c.point, c.normal);
            }
            contacts.Add(message);
        }
    }
    [Serializable]
    sealed class OldSave
    {
        public int[] inventory;
        public int[] placed = { -1, -1, -1, -1, -1 };
        public bool[] unlocked = new bool[2];
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static async Task Wait(Func<bool> ready, string message)
    {
        for (int step = 0; step < 100; step++)
        {
            if (ready()) return;
            await Task.Delay(50);
        }
        throw new InvalidOperationException(message);
    }

    static async Task OpenSea()
    {
        var opening = Object.FindFirstObjectByType<OpeningDiveSequence>();
        Require(opening, "Use the ImmersiveOpening scene");
        opening.showSwimLesson = false;
        await Wait(() => opening.State == OpeningDiveSequence.Phase.Seated ||
                         opening.State == OpeningDiveSequence.Phase.Swimming, "Opening did not initialize");
        if (opening.State == OpeningDiveSequence.Phase.Seated)
            Require(opening.earlyAccessOpening ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(), "Cannot confirm opening");
        await Wait(() => opening.State == OpeningDiveSequence.Phase.Swimming, "Dive did not begin");
    }

    static async Task Choose(ReefScooterBasketLid lid, int index, Func<bool> delivered)
    {
        var menu = lid.GetComponent<ReefBasketCoralMenu>();
        var view = Camera.main.transform;
        lid.scooter.StopImmediately();
        typeof(ReefScooterBasketLid).GetField("focused", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(lid, true);
        view.position = lid.transform.position - lid.transform.forward * .65f + Vector3.up * .25f;
        view.LookAt(lid.transform.position);
        try { await Wait(() => lid.Toggle(), "Rear-facing basket lid did not open"); }
        catch (Exception ex)
        {
            throw new Exception(ex.Message + " rear=" + lid.RearAccessible + " blocked=" + ReefToolMenu.BlocksWorldInput +
                " menu=" + menu.IsOpen + " held=" + Object.FindFirstObjectByType<ReefCoralPickup>().Held + " index=" + index);
        }
        Require(menu.IsOpen, "Coral grid did not open");
        await Task.Delay(450);
        Require(menu.Take(index), "Grid refused selection " + index);
        Require(!menu.IsOpen && !lid.IsOpen, "Grid or lid stayed open");
        await Wait(() => lid.IsClosed && delivered(), "Selection did not appear when the lid closed");
    }

    static void SetBallPosition(ReefCoralCapsule capsule, Vector3 at)
    {
        capsule.transform.position = at;
        capsule.GetComponent<Rigidbody>().position = at;
        Physics.SyncTransforms();
    }

    static async Task CheckJournal()
    {
        var card = DiveCardMock.Instance;
        card.SetOpen(true);
        Require(card.IsOpen, "Journal did not open");
        try
        {
            foreach (int tab in new[] { 0, 3, 1 })
            {
                card.SelectTab(tab);
                await Wait(() => card.SelectedTab == tab && !card.Flipping, "Journal did not switch to tab " + tab);
                var texts = card.Cards.GetComponentsInChildren<UnityEngine.UI.Text>().Select(t => t.text).ToArray();
                string visible = string.Join("\n", texts).ToLowerInvariant();
                Require(texts.Length > 0 && !new[] { "your shipwreck garden", "aim at a wreck spot", "playtest notes", "five fixed spots", "test kit" }
                    .Any(visible.Contains), "Old copy visible on tab " + tab + ": " + visible);
                if (tab == 1) Require(texts.Any(t => t.Contains(" x")), "Coral inventory grid missing");
            }
        }
        finally { card.SetOpen(false); }
        await Wait(() => !DiveCardMock.BlocksControls, "Closing journal left controls blocked");
    }

    static void Throw(ReefCoralCapsule capsule, Vector3 origin, Vector3 direction)
    {
        capsule.GrabDesktop();
        Require(capsule.DesktopHeld && !capsule.IsMounted, "Capsule could not be detached from its mount or picked up again");
        SetBallPosition(capsule, origin);
        capsule.ThrowDesktop(direction);
        Require(!capsule.DesktopHeld && capsule.GetComponent<ReefUnderwaterThrow>().Flying, "Desktop release did not launch a physical capsule");
    }

    // Pick the actual faces of two different planks, away from every legacy marker.
    static List<RaycastHit> FindDeckHits(ShipwreckHabitat habitat)
    {
        var deck = habitat.deck;
        var hits = new List<RaycastHit>();
        var old = habitat.slots.Where(s => s).ToArray();
        var bounds = deck.bounds;
        for (float x = bounds.min.x + .12f; x < bounds.max.x; x += .18f)
        for (float z = bounds.min.z + .12f; z < bounds.max.z; z += .18f)
        {
            var origin = new Vector3(x, bounds.max.y + .4f, z);
            if (!deck.Raycast(new Ray(origin, Vector3.down), out var hit, bounds.size.y + 1)) continue;
            if (!habitat.IsDeckSurface(deck, hit.point, hit.normal) ||
                old.Any(s => Vector3.Distance(s.position, hit.point) < .48f) ||
                hits.Any(p => Vector3.Distance(p.point, hit.point) < 1f)) continue;
            // Confirm the ball has a clear approach above this face, even under the observation cabin.
            var from = hit.point + Vector3.up * .31f;
            if (!Physics.SphereCast(from, .075f, Vector3.down, out var approach, .4f, ~0, QueryTriggerInteraction.Ignore) ||
                approach.collider != deck || !habitat.IsDeckSurface(deck, approach.point, approach.normal)) continue;
            hits.Add(hit);
            if (hits.Count == 2) return hits;
        }
        throw new Exception("Could not find two unobstructed, off-marker deck faces on " + deck.name);
    }

    static void Capture(Camera camera, Vector3 focus, Vector3 offset, string name)
    {
        Directory.CreateDirectory("../artifacts/coral-capsule");
        camera.transform.GetPositionAndRotation(out var position, out var rotation);
        var oldActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1280, 960, 24);
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            camera.transform.position = focus + offset;
            camera.transform.LookAt(focus);
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes("../artifacts/coral-capsule/" + name + ".png", image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = oldActive;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
            camera.transform.SetPositionAndRotation(position, rotation);
        }
    }

    public static async Task<string> Main()
    {
        Require(Application.isPlaying, "Enter Play Mode first");
        await OpenSea();
        await CheckJournal();
        var habitat = ShipwreckHabitat.Instance;
        Require(habitat && habitat.deck, "No physical shipwreck deck");
        Require(!habitat.deck.GetComponentsInChildren<Transform>().Any(t => t.name.StartsWith("Habitat pad ")),
            "An original fixed planting pad is still active");
        var originalKey = habitat.saveKey;
        bool originalPersist = habitat.persist;
        var key = "Reefkeeper.Validation.Capsule." + Guid.NewGuid().ToString("N");
        var pref = ReefSaveSlots.Key(key);
        var originalView = Camera.main;
        var temp = new GameObject("Temporary capsule QA camera");
        var fakeTable = new GameObject("Non-deck collision fixture");
        try
        {
            originalView.tag = "Untagged";
            var cam = temp.AddComponent<Camera>();
            temp.tag = "MainCamera";
            cam.nearClipPlane = .02f;
            cam.fieldOfView = 43;
            cam.GetUniversalAdditionalCameraData().allowXRRendering = false;
            cam.enabled = true;
            var lid = Object.FindFirstObjectByType<ReefScooterBasketLid>();
            var menu = lid.GetComponent<ReefBasketCoralMenu>();
            var cargo = menu.cargo;
            habitat.persist = true;
            habitat.saveKey = key;
            int adult = habitat.Id("BranchCoral");
            int young = habitat.Id("DiscCoral");
            Require(adult >= 0 && young >= 0, "Test species missing");
            var legacy = new OldSave { inventory = new int[habitat.species.Length] };
            legacy.placed[0] = young;
            legacy.inventory[adult] = 2;
            PlayerPrefs.SetString(pref, JsonUtility.ToJson(legacy));
            habitat.ReloadSave();
            Require(habitat.Data.plants.Count == 1 && habitat.Data.plants[0].species == young, "Existing placed coral lost during migration");
            var migrated = habitat.Data.plants[0].localPosition;
            Require(Vector3.Distance(habitat.deck.transform.TransformPoint(migrated), habitat.slots[0].position) < .2f, "Old coral moved away from its original point");
            habitat.ReloadSave();
            Require(habitat.Data.plants.Count == 1 && habitat.Data.plants[0].localPosition == migrated, "Repeated migration duplicated/moved old coral");
            var targets = FindDeckHits(habitat);
            await Choose(lid, young, () => cargo.coralDock.Occupant is ReefCoralFragment);
            Require(!cargo.Capsule && habitat.Count(young) == 0, "Zero-stock specimen was issued as an adult");
            await Choose(lid, adult, () => cargo.Capsule);
            var ball = cargo.Capsule;
            Require(!cargo.coralDock.Occupant && ball.IsMounted && ball.Species == adult && habitat.Count(adult) == 2, "Adult was not correctly issued on the hook");
            foreach (var c in ball.GetComponentsInChildren<Collider>(true))
                Require(c.excludeLayers.value == -1 && c.includeLayers.value == 0, "Mounted capsule has push contacts");
            var sticker = ball.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Species sticker");
            var props = new MaterialPropertyBlock();
            Require(sticker && sticker.enabled, "Missing sticker renderer");
            sticker.GetPropertyBlock(props);
            Require(props.GetTexture("_MainTex") == habitat.Icon(adult), "Wrong coral sticker");
            await Task.Delay(1500);
            var focus = Vector3.Lerp(ball.transform.position, cargo.transform.position, .38f);
            Capture(cam, focus, cargo.transform.TransformDirection(new Vector3(.42f, .28f, -.91f)), "mounted");
            Capture(cam, ball.transform.position, ball.transform.TransformDirection(new Vector3(.12f, .12f, -.40f)), "sticker");
            var table = fakeTable.AddComponent<BoxCollider>();
            fakeTable.transform.position = new Vector3(100, 30, 100);
            table.size = new Vector3(2, .2f, 2);
            Physics.SyncTransforms();
            Throw(ball, table.bounds.center + Vector3.up * .5f, Vector3.down);
            await Task.Delay(450);
            Require(ball && !ball.IsSpent && habitat.Count(adult) == 2, "Non-deck throw consumed coral");
            Require(!habitat.TryPlantCapsule(adult, habitat.deck, targets[0].point, habitat.deck.transform.right), "Vertical side normal accepted");
            for (int i = 0; i < targets.Count; i++)
            {
                if (i != 0)
                {
                    await Choose(lid, adult, () => cargo.Capsule);
                    ball = cargo.Capsule;
                    Throw(ball, targets[0].point + Vector3.up * .30f, Vector3.down);
                    await Task.Delay(550);
                    Require(ball && !ball.IsSpent && habitat.Count(adult) == 1, "Overlapping throw consumed a second coral");
                }
                var probe = ball.gameObject.AddComponent<ContactProbe>();
                probe.habitat = habitat;
                Throw(ball, targets[i].point + Vector3.up * .30f, Vector3.down);
                int expected = 1 - i;
                try { await Wait(() => habitat.Count(adult) == expected, "Physical toss did not plant at deck hit " + i + " " + targets[i].point); }
                catch (Exception ex)
                {
                    throw new Exception(ex.Message + "; now=" + ball.transform.position.ToString("F4") + "; " + string.Join(" / ", probe.contacts));
                }
                Require(habitat.Data.plants.Count == 2 + i, "Throw planted wrong number of corals");
                var planted = habitat.Data.plants.Last();
                Require(planted.species == adult && Vector3.Distance(habitat.deck.transform.TransformPoint(planted.localPosition), targets[i].point) < .2f, "Wrong species or planting position");
                if (ball)
                    Require(ball.IsSpent && !ball.GetComponent<Collider>().enabled, "Burst capsule can still be triggered");
                await Wait(() => !ball, "Burst did not finish");
            }
            var first = habitat.Data.plants[1].localPosition;
            var second = habitat.Data.plants[2].localPosition;
            var display = Object.FindObjectsByType<HabitatSpot>(FindObjectsSortMode.None).First(s => s.plant == habitat.Data.plants[1]);
            var renderers = display.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Vector3 offset = new Vector3(-.72f, 1f, -1.42f);
            Capture(cam, bounds.center, offset, "deck");
            for (int i = 0; i < 2; i++) habitat.ReloadSave();
            Require(habitat.Count(adult) == 0 && habitat.Data.plants.Count == 3 &&
                    habitat.Data.plants[1].localPosition == first && habitat.Data.plants[2].localPosition == second,
                    "Saved arbitrary local coordinates or stock changed on reload");
            Require(habitat.Retrieve(1) && habitat.Count(adult) == 1, "Could not return planted adult to collection");
            habitat.ReloadSave();
            Require(habitat.Count(adult) == 1 && habitat.Data.plants.Count == 2, "Retrieval did not persist");
            return "PASS: migrated original position, baby/net and adult/sticker, mounted contacts, missed and occupied throws, two actual unconstrained deck throws, retrieval and repeated reloads. Deck hits " + targets[0].point + " and " + targets[1].point;
        }
        finally
        {
            habitat.saveKey = originalKey;
            habitat.persist = originalPersist;
            habitat.ReloadSave();
            PlayerPrefs.DeleteKey(pref);
            PlayerPrefs.Save();
            if (originalView) originalView.tag = "MainCamera";
            Object.Destroy(temp);
            Object.Destroy(fakeTable);
        }
    }
}
