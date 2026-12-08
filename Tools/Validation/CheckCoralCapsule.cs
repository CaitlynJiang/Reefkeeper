using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Reefkeeper;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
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
        var habitat = ShipwreckHabitat.Instance;
        if (delivered == null)
        {
            Require(habitat.Count(index) == 0 && !menu.TakeGrown(index) && lid.IsOpen, "Empty basket species could be dispensed");
            menu.Close();
            await Wait(() => lid.IsClosed && !ReefToolMenu.BlocksWorldInput, "Lid did not close after rejecting empty stock");
            return;
        }
        if (menu.StockedCount <= 6)
            Require(menu.Canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>().Any(i => i.texture == habitat.Icon(index)),
                "Harvested species did not show its mature sticker");
        Require(menu.TakeGrown(index), "Grid refused selection " + index);
        Require(!menu.IsOpen && !lid.IsOpen, "Grid or lid stayed open");
        await Wait(() => lid.IsClosed && delivered(), "Selection did not appear when the lid closed");
    }

    static void SetBallPosition(ReefCoralCapsule capsule, Vector3 at)
    {
        capsule.transform.position = at;
        capsule.GetComponent<Rigidbody>().position = at;
        Physics.SyncTransforms();
    }

    static void GripAt(ShipwreckHabitat habitat, ReefWorkshop workshop, Vector3 world)
    {
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var mode = typeof(XRInputModalityManager).GetField("s_CurrentInputMode", statics).GetValue(null);
        var value = mode.GetType().GetProperty("Value");
        var oldMode = value.GetValue(mode);
        var frame = typeof(ReefHands).GetField("frame", statics);
        var oldFrame = frame.GetValue(null);
        var hands = (ReefHands.State[])typeof(ReefHands).GetField("states", statics).GetValue(null);
        var left = hands[0];
        var right = hands[1];
        var xrActive = workshop.xrGroup.activeSelf;
        try
        {
            workshop.xrGroup.SetActive(true);
            value.SetValue(mode, XRInputModalityManager.InputMode.TrackedHand);
            var point = ReefInput.HandTrackingSpace.InverseTransformPoint(world);
            hands[0] = default;
            hands[1] = new ReefHands.State { Tracked = true, Fist = true, FistDown = true, Grab = true,
                PinchPoint = point, Palm = new Pose(point, Quaternion.identity), IndexTip = new Pose(point, Quaternion.identity) };
            frame.SetValue(null, Time.frameCount);
            if (ReefInput.HandBusy(1)) return;
            Require(ReefHands.Get(1).FistDown, "Grip did not reach the free-hand input path");
            typeof(ShipwreckHabitat).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(habitat, null);
        }
        finally
        {
            workshop.xrGroup.SetActive(xrActive);
            value.SetValue(mode, oldMode);
            hands[0] = left; hands[1] = right;
            frame.SetValue(null, oldFrame);
        }
    }

    static async Task HarvestShopSeed(ShipwreckHabitat habitat, ReefScooterCargo cargo, ReefScooterBasketLid lid)
    {
        habitat.ReloadSave();
        var seed = Object.FindObjectsByType<ReefCoralFragment>(FindObjectsSortMode.None)
            .First(f => f.purchaseAllowed != null && CoralRules.CanPlant(f.name, RackSocket.Grade.B));
        int species = habitat.Id(seed.name);
        Require(species >= 0 && habitat.Count(species) == 0, "Expected an empty isolated inventory");
        await Choose(lid, species, null);
        var left = cargo.coralDock;
        var right = cargo.fertilizerDock;
        var refill = Object.FindFirstObjectByType<ReefFeedRefill>();
        refill.OfferFirstGift();
        var feed = refill.dispenser;
        feed.GrabDesktop();
        Require(feed.DesktopHeld, "Cannot grab fertilizer from the refill station");
        feed.transform.position += left.snapTarget.position - feed.attachTransform.position;
        feed.GetComponent<Rigidbody>().position = feed.transform.position;
        feed.ReleaseDesktop();
        Require(left.Occupant == feed, "Fertilizer could not mount left hook first");
        var pickup = Object.FindFirstObjectByType<ReefCoralPickup>();
        bool oldHand = pickup.hand.enabled;
        string shotKey = ReefSaveSlots.Key("Reefkeeper.Photos.Taken." + habitat.species[species].name);
        bool hadShot = PlayerPrefs.HasKey(shotKey); int oldShot = PlayerPrefs.GetInt(shotKey);
        try
        {
            var wallet = Object.FindFirstObjectByType<ReefScallopReward>();
            int price = CoralRules.Price(seed.name);
            wallet.Award(price, seed.transform.position);
            int before = wallet.Balance;
            pickup.hand.enabled = true;
            pickup.Give(seed);
            Require(pickup.Held == seed && before - wallet.Balance == price, "Real cart seed purchase failed");
            var grip = seed.attachTransform ? seed.attachTransform : seed.transform;
            seed.transform.position += right.snapTarget.position - grip.position;
            seed.GetComponent<Rigidbody>().position = seed.transform.position;
            pickup.hand.EndManualInteraction();
            await Wait(() => right.GetComponent<ReefCoralNet>() && right.GetComponent<ReefCoralNet>().IsVisible, "Seed sling missing on right hook");
            Require(left.Occupant == feed && !left.GetComponent<ReefCoralNet>().IsVisible, "Fertilizer was replaced or placed inside sling");
            var socket = Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None)
                .First(s => s.grade == RackSocket.Grade.B && s.IsFree && s.moss && s.moss.surfaceKind == ReefSurfaceKind.Algae);
            socket.moss.ApplyStroke(1000);
            pickup.hand.enabled = true;
            pickup.Give(seed);
            Require(pickup.Held == seed && !right.Occupant, "Seed did not leave the other hook");
            var nursery = Object.FindFirstObjectByType<CoralPlanting>();
            var care = nursery.Plant(socket);
            Require(care && care.Stage == 0 && !socket.IsFree, "Purchased seed could not be planted in nursery");
            GripAt(habitat, pickup.workshop, care.transform.position);
            Require(habitat.Count(species) == 0 && !socket.IsFree, "Immature coral harvested");
            care.secondsPerStage = .1f;
            if (care.socket && care.socket.moss) care.socket.moss.regrows = false;
            for (int i = 0; i < 2; i++)
            {
                await Wait(() => care.Ready, "Nursery growth did not become ready for feeding");
                Require(nursery.Fertilize(care), "Nursery rejected feed " + i);
            }
            await Wait(() => care.FullyGrown, "Third stage never finished growing");
            await Task.Delay(450);
            var tip = care.coral.BitePoint(care.transform.position + Vector3.up * 4);
            GripAt(habitat, pickup.workshop, tip + Vector3.up * 2);
            Require(habitat.Count(species) == 0, "Distant untargeted grip harvested coral");
            Reefkeeper.Photos.ReefPhotoAlbum.RecordPhotographed(habitat.species[species].name);
            GripAt(habitat, pickup.workshop, tip);
            Require(habitat.Count(species) == 1 && socket.IsFree, "Gripping photographed mature canopy did not harvest one coral");
            GripAt(habitat, pickup.workshop, tip);
            Require(habitat.Count(species) == 1, "Second grip duplicated harvest");
            habitat.ReloadSave();
            Require(habitat.Count(species) == 1, "Harvest did not survive reloading isolated save");
            await Choose(lid, species, () => cargo.Capsule);
            var ball = cargo.Capsule;
            Require(ball && !ball.IsMounted && left.Occupant == feed && !right.Occupant && habitat.Count(species) == 1,
                "Adult capsule was hooked, displaced the fertilizer or debited stock early");
            RequireBesideBasket(ball, cargo);
            await CheckHangInNet(ball, right);
            var hit = FindDeckHits(habitat)[0];
            Throw(ball, hit.point + Vector3.up * .30f, Vector3.down);
            await Wait(() => habitat.Data.plants.Count == 1, "Thrown harvested specimen did not plant");
            Require(habitat.Count(species) == 0 && habitat.Data.plants[0].species == species, "Harvested stock not conserved after planting");
            await Wait(() => !ball, "Spent nursery ball survived burst");
        }
        finally
        {
            pickup.hand.enabled = oldHand;
            if (hadShot) PlayerPrefs.SetInt(shotKey, oldShot); else PlayerPrefs.DeleteKey(shotKey);
            PlayerPrefs.Save();
            refill.SeatInitially();
        }
    }

    static async Task CheckDebugGrant(ShipwreckHabitat habitat)
    {
        int branch = habitat.Id("BranchCoral"), disc = habitat.Id("DiscCoral"), lemon = habitat.Id("TubeSponge_Lemon");
        habitat.Data.testKitUsed = true;
        habitat.Data.inventory[disc] = 2;
        var card = DiveCardMock.Instance;
        card.SetOpen(true);
        card.GoToPage(0);
        await Wait(() => card.Page == 0 && !card.Flipping, "Testing page did not open");
        if (!DiveCardMock.DebugEnabled)
        {
            Require(!card.Cards.GetComponentsInChildren<RectTransform>(true).Any(r => r.name == "Debug mature corals"), "Release debug grant must not exist");
            card.SetOpen(false);
            await Wait(() => !DiveCardMock.BlocksControls, "Closing journal did not release input");
            return;
        }
        var button = card.Cards.GetComponentsInChildren<RectTransform>(true).First(r => r.name == "Debug mature corals");
        await Wait(() => button.gameObject.activeInHierarchy, "Testing button hidden on front page");
        Func<bool> press = () => card.ClickUI(new Ray(button.position - button.forward * .2f, button.forward));
        try
        {
            Require(press() && habitat.Count(branch) == 1 && habitat.Count(disc) == 2 && habitat.Count(lemon) == 1,
                "Debug grant did not top up three species while retaining existing adults");
            int revision = habitat.Revision;
            Require(press() && habitat.Revision == revision, "Consecutive debug presses duplicated stock or wrote an unchanged save");
            habitat.ReloadSave();
            Require(habitat.Count(branch) == 1 && habitat.Count(disc) == 2 && habitat.Count(lemon) == 1, "Debug adults lost on reload");
            Require(FindDeckHits(habitat).Any(hit => habitat.TryPlantCapsule(branch, hit.collider, hit.point, hit.normal)), "Could not consume one Debug adult");
            Require(press() && habitat.Count(branch) == 1 && habitat.Count(disc) == 2 && habitat.Count(lemon) == 1,
                "Spent Debug adult was not replenished");
        }
        finally { card.SetOpen(false); }
        await Wait(() => !DiveCardMock.BlocksControls, "Closing debug journal did not release input");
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

    static void RequireBesideBasket(ReefCoralCapsule capsule, ReefScooterCargo cargo)
    {
        var mouth = cargo.Mouth;
        Require(mouth, "Basket mouth not found");
        float distance = Vector3.Distance(capsule.transform.position, mouth.position);
        Require(distance > cargo.depositRadius && distance < .5f, "Capsule not beside the basket (" + distance.ToString("F2") + " m from its mouth)");
    }

    // Let go beside the free hook: the capsule hangs in the seed's net bag, rides with the
    // scooter and is never pulled into the basket while it hangs there.
    static async Task CheckHangInNet(ReefCoralCapsule capsule, ReefCargoDock hook)
    {
        Require(hook.IsFree, "Free hook expected for the capsule");
        capsule.GrabDesktop();
        SetBallPosition(capsule, hook.Hook.position);
        capsule.ThrowDesktop(Vector3.down);
        Require(capsule && capsule.MountedDock == hook && hook.Occupant == capsule && !capsule.IsReturning,
            "Capsule let go beside the free hook did not hang in its net bag");
        var net = hook.GetComponent<ReefCoralNet>();
        await Wait(() => net && net.IsVisible, "Net bag not drawn around the hanging capsule");
        Require(capsule.transform.position.y < hook.Hook.position.y, "Capsule does not hang below its hook");
        var local = hook.transform.InverseTransformPoint(capsule.transform.position);
        var scooter = hook.GetComponentInParent<ReefScooterPrototype>(true).transform;
        var start = scooter.position;
        try
        {
            scooter.position += scooter.right * .6f;
            await Task.Delay(1500);
            Require(capsule && capsule.isActiveAndEnabled && capsule.MountedDock == hook && !capsule.IsReturning,
                "Hanging capsule fell off, vanished or was pulled into the basket");
            Require(Vector3.Distance(hook.transform.InverseTransformPoint(capsule.transform.position), local) < .005f,
                "Hanging capsule did not ride with the scooter");
        }
        finally { scooter.position = start; }
        capsule.GrabDesktop();
        Require(capsule.DesktopHeld && !capsule.IsMounted && hook.IsFree, "Capsule could not be taken back out of the net bag");
        await Wait(() => !net.IsVisible, "Net bag stayed after the capsule left");
        // Still held: the planting throw below picks it up from here.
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
            await HarvestShopSeed(habitat, cargo, lid);
            await CheckDebugGrant(habitat);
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
            await Choose(lid, young, null);
            Require(!cargo.Capsule && !cargo.coralDock.Occupant && habitat.Count(young) == 0, "Zero-stock specimen was dispensed");
            await Choose(lid, adult, () => cargo.Capsule);
            var ball = cargo.Capsule;
            Require(!cargo.coralDock.Occupant && !ball.IsMounted && ball.Species == adult && habitat.Count(adult) == 2,
                "Adult was not spawned free beside the basket");
            RequireBesideBasket(ball, cargo);
            var sticker = ball.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Species sticker");
            var props = new MaterialPropertyBlock();
            Require(sticker && sticker.enabled, "Missing sticker renderer");
            sticker.GetPropertyBlock(props);
            Require(props.GetTexture("_MainTex") == habitat.Icon(adult), "Wrong coral sticker");
            await Task.Delay(1500);
            var focus = Vector3.Lerp(ball.transform.position, cargo.transform.position, .38f);
            Capture(cam, focus, cargo.transform.TransformDirection(new Vector3(.42f, .28f, -.91f)), "beside-basket");
            Capture(cam, ball.transform.position, ball.transform.TransformDirection(new Vector3(.12f, .12f, -.40f)), "sticker");
            // Let go over the basket mouth: the capsule goes back into storage, stock unchanged.
            ball.GrabDesktop();
            Require(ball.DesktopHeld, "Spawned capsule could not be picked up");
            SetBallPosition(ball, cargo.Mouth.position);
            ball.ThrowDesktop(Vector3.down);
            await Wait(() => !ball, "Capsule released over the basket was not stored");
            Require(habitat.Count(adult) == 2 && habitat.ScooterCapsule < 0 && !cargo.Capsule, "Storing a capsule changed stock");
            await Choose(lid, adult, () => cargo.Capsule);
            ball = cargo.Capsule;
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
            return "PASS: zero-stock rejection, purchased shop seed and fertilizer side by side, growing all nursery stages, photographed mature grip on the canopy, saved harvest, adult capsule spawned free beside the basket and stored back over its mouth, harvest-to-deck throw, debug grants, migration, missed and occupied throws, retrieval and reload. Deck hits " + targets[0].point + " and " + targets[1].point;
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
