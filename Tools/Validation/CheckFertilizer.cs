using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Reefkeeper;
using Reefkeeper.Corals;
public static class CheckFertilizer
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, F).Invoke(o, args);
    static void Set(object o, string name, object value) => o.GetType().GetField(name, F).SetValue(o, value);
    static T Get<T>(object o, string name) => (T)o.GetType().GetField(name, F).GetValue(o);
    static void At(ReefFeedDispenser f, Transform seat)
    {
        f.transform.SetPositionAndRotation(seat.position, seat.rotation);
        var rb = f.GetComponent<Rigidbody>(); rb.position = f.transform.position; rb.rotation = f.transform.rotation;
        Physics.SyncTransforms();
    }
    public static async Task<string> Main()
    {
        Need(Application.isPlaying, "Play mode required");
        ReefSaveSlots.Choose(ReefSaveSlots.Current); // Runtime selection only; no save/reset/delete operations.
        var opening = UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>();
        for (int i = 0; i < 100 && opening.State == OpeningDiveSequence.Phase.Preparing; i++) await Task.Delay(100);
        if (opening.State == OpeningDiveSequence.Phase.Seated) Need(opening.earlyAccessOpening ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(), "Cannot start dive");
        for (int i = 0; i < 100 && opening.State != OpeningDiveSequence.Phase.Swimming; i++) await Task.Delay(100);
        Need(opening.State == OpeningDiveSequence.Phase.Swimming, "Dive did not finish");
        var giftStation = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>(); Need(giftStation, "Missing feed station");
        giftStation.OfferFirstGift(); // Care/refill fixture starts after the separately tested tutorial gift.
        var feed = UnityEngine.Object.FindFirstObjectByType<ReefFeedDispenser>(); Need(feed, "Missing feed box");
        var station = feed.refill; var w = feed.workshop; var pickup = w.GetComponent<ReefCoralPickup>();
        Need(feed.planting.requireFertilizerTool && feed.nozzle && feed.flap, "Physical feed not wired");
        Need(Vector3.Dot(feed.nozzle.forward, Vector3.up) > .9f, "Nozzle must point out of top while upright");
        var originalWallet = station.wallet;
        var isolated = new GameObject("Isolated refill wallet"); var wallet = isolated.AddComponent<ReefScallopReward>();
        station.wallet = wallet;
        var fixture = new GameObject("Fertilizer care fixture"); fixture.transform.position = new Vector3(70, 10, 70);
        var planting = feed.planting;
        var planted = Get<List<CoralNurture>>(planting, "planted");
        bool feedEnabled = feed.enabled; var position = feed.transform.position; var rotation = feed.transform.rotation;
        var oldRemaining = feed.PelletsRemaining;
        CoralNurture care = null;
        var p = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<CoralGrowth>("Assets/Reefkeeper/Prefabs/CoralGrowth/BranchCoral.prefab"), fixture.transform);
        p.transform.localPosition = Vector3.zero;
        var socket = fixture.AddComponent<RackSocket>(); socket.occupant = p;
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.transform.SetParent(fixture.transform, false); pad.transform.localPosition = Vector3.down * .2f;
        pad.SetActive(false);
        var patch = pad.AddComponent<RackDirtPatch>(); patch.dirtVisual = pad.GetComponent<Renderer>();
        pad.SetActive(true); socket.moss = patch; patch.ApplyStroke(1000);
        try
        {
            feed.enabled = false;
            care = p.gameObject.AddComponent<CoralNurture>(); care.mossReturnSeconds = Vector2.one * 1000; care.Begin(socket, p, "BranchCoral"); care.enabled = false;
            planted.Add(care);
            // Care must be enabled for pellet acceptance; it is stepped explicitly with no await in these checks.
            care.enabled = true;
            Call(care, "AdvanceCare", 30f); Need(care.Ready, "Fixture did not become ready");
            patch.ResetDirt();
            for (int i = 0; i < 20; i++) Call(feed, "AcceptPellet", care);
            Need(care.Stage == 0, "Dirty coral accepted fertilizer"); patch.ApplyStroke(1000);
            // Invalid contacts cannot progress a stage.
            Need(!(bool)Call(feed, "AcceptPellet", new object[] { null }), "Empty water accepted");
            for (int i = 0; i < feed.pelletsPerDose - 1; i++) Call(feed, "AcceptPellet", care);
            Need(care.Stage == 0, "Partial dose advanced stage");
            Call(feed, "AcceptPellet", care); Need(care.Stage == 1 && care.Progress == 0, "Full dose failed to grow");
            for (int i = 0; i < 30; i++) Call(feed, "AcceptPellet", care);
            Need(care.Stage == 1 && care.Progress == 0, "Unready coral accepted feed");
            Call(care, "AdvanceCare", 30f); Need(care.Ready, "Second-stage fixture not ready");
            // Verify the real trajectory/hit path, rather than calling only the dose method.
            var box = p.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, .15f, 0); box.size = Vector3.one * .35f; box.isTrigger = true;
            station.Detach(feed);
            feed.transform.SetPositionAndRotation(p.transform.position + Vector3.up * .7f, Quaternion.Euler(180, 0, 0));
            feed.transform.position += (p.transform.position + Vector3.up * .48f) - feed.nozzle.position;
            Physics.SyncTransforms();
            int before = feed.PelletsRemaining;
            for (int n = 0; n < feed.pelletsPerDose; n++)
            {
                Call(feed, "EmitPellet");
                for (int k = 0; k < 65; k++) Call(feed, "AdvancePellets", .02f);
            }
            Need(feed.PelletsRemaining == before - feed.pelletsPerDose, "Actual emission did not consume feed");
            Need(care.Stage == 2, "Real pellet collision did not fertilize coral");
            Call(care, "AdvanceCare", 30f); Need(care.FullyGrown, "Final maturity regressed");
            for (int i = 0; i < 20; i++) Call(feed, "AcceptPellet", care);
            Need(care.Stage == 2, "Mature coral advanced");
            Set(feed, "remaining", 0); At(feed, station.seat);
            Need(!station.TryPlace(feed) && wallet.Balance == 0 && feed.Empty, "Insufficient funds changed state");
            station.Detach(feed);
            wallet.Award(4, station.seat.position);
            Need(!station.TryPlace(feed) && wallet.Balance == 4 && feed.Empty, "Four shells paid for refill");
            station.Detach(feed);
            wallet.Award(6, station.seat.position);
            int count = station.RefillCount;
            Need(station.TryPlace(feed) && wallet.Balance == 5 && !feed.Empty && feed.PelletsRemaining == feed.capacity, "Refill failed or wrong price");
            Need(station.RefillCount == count + 1 && station.sparkle.isPlaying, "Missing refill/flash event");
            Call(station, "LateUpdate");
            Need(station.placementRing && !station.placementRing.enabled, "Refilled seated box should hide placement hologram");
            // Both independently authored poses must survive seating and follow the frame.
            var seatRotation = station.seat.localRotation;
            var bottleRotation = Get<Quaternion>(station, "bottleRotation");
            try
            {
                Set(station, "bottleRotation", Quaternion.Euler(8, 37, -6));
                station.seat.localRotation *= Quaternion.Euler(0, 23, 0);
                Call(station, "LateUpdate");
                Need(Quaternion.Angle(feed.transform.rotation, station.seat.rotation * Quaternion.Euler(8, 37, -6)) < .01f,
                    "Bottle rotation overwritten by frame/seat");
                Need(Vector3.Distance(feed.transform.position, station.RestPosition) < .001f, "Seat position lost");
            }
            finally { station.seat.localRotation = seatRotation; Set(station, "bottleRotation", bottleRotation); Call(station, "LateUpdate"); }
            for (int i = 0; i < 20; i++) Need(!station.TryPlace(feed), "Standing bottle charged again");
            Need(wallet.Balance == 5, "Repeated placement spent funds");
            // Real XRI selection/release must own payment. Canceled selection never pays.
            feed.enabled = true;
            feed.GrabDesktop(); Need(feed.Held && ReefFeedDispenser.AnyHeld, "Actual XRI pickup failed");
            var seatBeforeRing = station.seat.rotation;
            Call(station, "LateUpdate");
            Need(station.placementRing.enabled && Quaternion.Angle(seatBeforeRing, station.seat.rotation) < .001f,
                "Placement hologram failed to reveal, or spun the actual refill target");
            Set(feed, "remaining", 0); At(feed, station.seat);
            Need(!station.TryPlace(feed), "Held bottle refilled before release");
            feed.ReleaseDesktop(); Need(!feed.Held && !feed.Empty && wallet.Balance == 0, "Normal release did not refill exactly once");
            Need(!feed.GetComponent<ReefUnderwaterThrow>().Flying, "Refill did not suppress throw");
            feed.GrabDesktop(); Set(feed, "remaining", 0); At(feed, station.seat); wallet.Award(5, station.seat.position);
            feed.interactionManager.CancelInteractableSelection((IXRSelectInteractable)feed); feed.ReleaseDesktop();
            Need(feed.Empty && wallet.Balance == 5, "Canceled selection bought refill");
            station.Detach(feed); Set(feed, "remaining", feed.capacity - 1); At(feed, station.seat);
            Need(!station.TryPlace(feed) && wallet.Balance == 5, "Partial bottle refilled");
            Set(feed, "remaining", 0); feed.transform.position += Vector3.right;
            Need(!station.TryPlace(feed), "Far bottle refilled");
            At(feed, station.seat); feed.transform.rotation *= Quaternion.Euler(90, 0, 0);
            Need(!station.TryPlace(feed), "Sideways bottle refilled");
            Call(feed, "EmptyFeedback"); Need(feed.EmptyFeedbackCount > 0, "Missing empty feedback");
            Call(feed, "LateUpdate");
            Need(Mathf.Abs(feed.visual.localPosition.x) > .00001f, "Empty box not shaking");
            Need(Get<RectTransform>(feed, "meterFill").anchorMax.y == 0, "Empty UI not empty");
            return "PASS: physical source nozzle; partial/full doses; dirty/unready/mature rejection; real emitted pellets/collisions; capacity consumption; 0/4/5-shell payment; real XRI grab/release; exactly-once refills; selected/canceled/partial/far/sideways guards; independent bottle/frame rotations; throw suppression; flash; empty shake and meter. No saved collection data modified.";
        }
        finally
        {
            if (care) planted.Remove(care);
            feed.ReleaseForOtherActivity(); station.wallet = originalWallet;
            Set(feed, "remaining", oldRemaining); feed.transform.SetPositionAndRotation(position, rotation);
            feed.enabled = feedEnabled; station.SeatInitially();
            UnityEngine.Object.Destroy(fixture); UnityEngine.Object.Destroy(isolated); Physics.SyncTransforms();
        }
    }
}
