using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using Reefkeeper;
using Reefkeeper.Corals;
using Reefkeeper.Photos;

public static class CheckFertilizerGift
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, F).Invoke(o, args);
    static void Set(object o, string field, object value) => o.GetType().GetField(field, F).SetValue(o, value);
    static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, F).GetValue(o);

    public static async Task<string> Main()
    {
        Need(Application.isPlaying, "Play mode required");
        ReefSaveSlots.Choose(ReefSaveSlots.Current);
        var opening = UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>();
        for (int i = 0; i < 100 && opening.State == OpeningDiveSequence.Phase.Preparing; i++) await Task.Delay(100);
        if (opening.State == OpeningDiveSequence.Phase.Seated) Need(opening.earlyAccessOpening ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(), "Dive blocked");
        for (int i = 0; i < 100 && opening.State != OpeningDiveSequence.Phase.Swimming; i++) await Task.Delay(100);
        Need(opening.State == OpeningDiveSequence.Phase.Swimming, "Dive incomplete");
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        var feed = station.dispenser;
        var shop = UnityEngine.Object.FindFirstObjectByType<CoralShop>(); var progress = shop.Progress;
        Need(progress && progress.fertilizerGiftLine != "placeholder text" && progress.fertilizerRefillLine != "placeholder text", "Approved short dialogue not loaded");
        var photo = ReefPhotoMode.Instance;
        var view = Camera.main; var position = view.transform.position; var rotation = view.transform.rotation;
        var motor = view.GetComponentInParent<DiveMotor>(); bool motorEnabled = motor && motor.enabled;
        bool photoEnabled = photo.enabled, feedEnabled = feed.enabled;
        _ = ReefPhotoAlbum.PhotoCount;
        var album = (Dictionary<string, Texture2D>)typeof(ReefPhotoAlbum).GetField("photos", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        album.TryGetValue(LuckyCatProgress.CatSpecies, out var previousCat);
        album.Remove(LuckyCatProgress.CatSpecies); // Memory only. No Store/ResetAll/files/PlayerPrefs writes.
        var originalWallet = station.wallet; var progressWallet = Get<ReefScallopReward>(progress, "wallet");
        var temporary = new GameObject("Isolated fertilizer gift wallet"); var wallet = temporary.AddComponent<ReefScallopReward>();
        int captures = 0;
        Action<string> captured = s => { if (s == LuckyCatProgress.CatSpecies) captures++; };
        ReefPhotoMode.PhotoTaken += captured;
        var oldPrints = UnityEngine.Object.FindObjectsByType<ReefPrintedPhoto>(FindObjectsSortMode.None);
        try
        {
            if (motor) motor.enabled = false; photo.enabled = false;
            station.wallet = wallet; Set(progress, "wallet", wallet);
            Call(station, "Awake");
            Need(!station.GiftAvailable && !feed.gameObject.activeSelf, "First box visible before Lucky photo");
            feed.GrabDesktop(); Need(!feed.Held, "Hidden gift can be grabbed");
            Set(progress, "<CameraOwned>k__BackingField", false); Set(progress, "catPhotoTaken", false);
            Call(progress, "OnPhotoTaken", LuckyCatProgress.CatSpecies);
            Need(!Get<bool>(progress, "fertilizerGiftPending"), "Gift unlocked before camera ownership");
            Call(progress, "OfferCamera");
            var cameraItem = Get<ShopCounterItem>(progress, "cameraItem"); Need(cameraItem && cameraItem.price == 0, "Camera gift missing");
            progress.OnItemTaken(cameraItem);
            Need(progress.CameraOwned && ReefPhotoMode.Unlocked && !station.GiftAvailable, "Taking camera incorrectly grants fertilizer");
            Call(progress, "OnPhotoTaken", "Fish1"); Need(!Get<bool>(progress, "fertilizerGiftPending"), "Other species unlocked fertilizer");
            var renderers = shop.cat.GetComponentsInChildren<Renderer>(); var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            Vector3 center = bounds.center;
            view.transform.SetPositionAndRotation(center + new Vector3(0, .05f, -1.1f), Quaternion.LookRotation(new Vector3(0, -.05f, 1.1f)));
            Set(photo, "view", view); Set(photo, "shotCooldown", 0f); Set(photo, "closeAt", -1f); Set(photo, "hasTarget", false);
            Call(photo, "Shoot"); Need(captures == 0 && !station.GiftAvailable, "Rejected capture granted gift");
            Set(photo, "hasTarget", true);
            Set(photo, "target", new ReefPhotoTargets.Subject { species = LuckyCatProgress.CatSpecies, point = view.transform.position - view.transform.forward, transform = shop.cat.transform });
            Set(photo, "shotCooldown", 0f); Call(photo, "Shoot"); Need(captures == 0, "Out-of-frame capture raised PhotoTaken");
            Set(photo, "target", new ReefPhotoTargets.Subject { species = LuckyCatProgress.CatSpecies, point = center, transform = shop.cat.transform });
            Set(photo, "shotCooldown", 0f); Set(photo, "closeAt", -1f); Call(photo, "Shoot");
            Need(captures == 1 && Get<bool>(progress, "fertilizerGiftPending"), "Successful real shutter did not schedule gift");
            Need(!ReefPhotoAlbum.Has(LuckyCatProgress.CatSpecies) && ReefPrintedPhoto.HasPending(LuckyCatProgress.CatSpecies), "Gift unexpectedly requires album/wall deposit");
            Need(!feed.gameObject.activeSelf, "Gift appeared before Lucky's dialogue beat");
            Call(progress, "OnPhotoTaken", LuckyCatProgress.CatSpecies); // Duplicate capture/delivery signal.
            await Task.Delay(2800);
            Need(station.GiftAvailable && feed.gameObject.activeSelf && feed.PelletsRemaining == feed.capacity, "Gift did not appear full after dialogue");
            Need(wallet.Balance == 0 && station.RefillCount == 0 && !station.GiftClaimed, "Free gift charged money or counted as refill");
            Need(shop.Line == progress.fertilizerGiftLine, "Lucky did not deliver gift line");
            Need(progress.TalkLine(out var line, out _) && line == progress.fertilizerGiftLine, "Unclaimed gift reminder missing");
            Need(!station.OfferFirstGift(), "Duplicate gift accepted");
            feed.GrabDesktop(); Need(feed.Held && station.GiftClaimed && wallet.Balance == 0, "First pickup did not stay free");
            feed.ReleaseForOtherActivity(); station.SeatInitially();
            Set(feed, "remaining", 0);
            Need(progress.TalkLine(out line, out _) && line == progress.fertilizerRefillLine, "Empty-can refill reminder missing");
            station.Detach(feed); wallet.Award(5, station.seat.position);
            Need(station.TryPlace(feed) && wallet.Balance == 0 && !feed.Empty && station.RefillCount == 1, "Post-gift refill is not five scallops");
            Set(feed, "remaining", feed.capacity - 1);
            Call(progress, "OnPhotoTaken", LuckyCatProgress.CatSpecies); await Task.Delay(1400);
            Need(feed.PelletsRemaining == feed.capacity - 1 && station.RefillCount == 1, "Repeated photo duplicated/refilled the gift");
            // A pre-existing saved Lucky portrait must not deadlock returning players.
            album[LuckyCatProgress.CatSpecies] = previousCat ? previousCat : new Texture2D(2, 2);
            var mockPhoto = album[LuckyCatProgress.CatSpecies];
            Call(station, "Awake"); Need(station.GiftAvailable && feed.gameObject.activeSelf, "Existing Lucky photo did not retain gift eligibility");
            album.Remove(LuckyCatProgress.CatSpecies); if (!previousCat) UnityEngine.Object.Destroy(mockPhoto);
            return "PASS: hidden/locked first box; camera alone and other species do not unlock; rejected/out-of-frame shots do not fire; real successful shutter schedules Lucky dialogue then a full free box before wall deposit; once-only gift; free actual pickup; empty reminder; paid 5-scallop refill; saved-photo compatibility. No saved photos/collection modified.";
        }
        finally
        {
            ReefPhotoMode.PhotoTaken -= captured;
            feed.ReleaseForOtherActivity(); station.wallet = originalWallet; Set(progress, "wallet", progressWallet);
            if (previousCat) album[LuckyCatProgress.CatSpecies] = previousCat; else album.Remove(LuckyCatProgress.CatSpecies);
            foreach (var print in UnityEngine.Object.FindObjectsByType<ReefPrintedPhoto>(FindObjectsSortMode.None)) if (!oldPrints.Contains(print)) UnityEngine.Object.Destroy(print.gameObject);
            photo.enabled = photoEnabled; feed.enabled = feedEnabled;
            view.transform.SetPositionAndRotation(position, rotation); if (motor) motor.enabled = motorEnabled;
            UnityEngine.Object.Destroy(temporary);
        }
    }
}
