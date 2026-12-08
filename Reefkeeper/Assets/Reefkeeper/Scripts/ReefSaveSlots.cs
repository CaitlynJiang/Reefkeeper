using System;
using System.IO;
using UnityEngine;

namespace Reefkeeper
{
    public static class ReefSaveSlots
    {
        public static int Current { get; private set; } = 1;
        public static bool Selected { get; private set; }
        public static string Key(string original) => KeyFor(Current, original);
        public static string KeyFor(int slot, string original)
        { Validate(slot); return slot == 1 ? original : "Reefkeeper.Slot" + slot + "." + original; }
        public static string PhotoFolder => FolderFor(Current);
        public static string FolderFor(int slot)
        {
            Validate(slot);
            return Path.Combine(Application.persistentDataPath, slot == 1 ? "ReefPhotos" : "ReefPhotos_Slot" + slot);
        }
        static void Validate(int slot) { if(slot < 1 || slot > 3) throw new ArgumentOutOfRangeException(nameof(slot)); }
        public static void Choose(int slot)
        { Validate(slot); Current = slot; Selected = true; Photos.ReefPhotoAlbum.Unload(); }
        public static void Clear(int slot)
        {
            Validate(slot);
            // Only this slot's known save data; never delete the persistent-data root.
            string folder = FolderFor(slot);
            if(Directory.Exists(folder)) Directory.Delete(folder, true);
            Photos.ReefPhotoAlbum.ClearPhotographed(slot);
            PlayerPrefs.DeleteKey(KeyFor(slot, "Reefkeeper.V4.Habitat.1"));
            PlayerPrefs.DeleteKey(SwimTour.SaveKeyFor(slot));
            PlayerPrefs.DeleteKey(Corals.ReefRushFlyer.FirstLapKeyFor(slot));
            PlayerPrefs.DeleteKey(KeyFor(slot, ReefFeedRefill.ShopSaveKey));
            PlayerPrefs.DeleteKey(Corals.SubDeckCredits.SeenKeyFor(slot));
            foreach(string color in new[]{"Yellow", "Orange", "Teal"})
                PlayerPrefs.DeleteKey(KeyFor(slot, "Reefkeeper.Vinyl." + color));
            PlayerPrefs.Save();
            if(slot == Current) Photos.ReefPhotoAlbum.Unload();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Current = 1; Selected = false; }
    }
}
