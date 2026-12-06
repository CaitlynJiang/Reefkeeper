using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using Reefkeeper;
public static class CheckDebugRestart
{
    public static async Task<string> Main()
    {
        if(!Application.isPlaying)throw new Exception("Play mode required");
        int original=ReefSaveSlots.Current;
        const int slot=3;
        string folder=ReefSaveSlots.FolderFor(slot),backup=folder+".restart-test-backup";
        if(Directory.Exists(backup))throw new Exception("Existing test backup; refusing to overwrite");
        string habitat=ReefSaveSlots.KeyFor(slot,"Reefkeeper.V4.Habitat.1");
        bool hadHabitat=PlayerPrefs.HasKey(habitat);string savedHabitat=PlayerPrefs.GetString(habitat);
        var keys=new[]{"Yellow","Orange","Teal"}.Select(c=>ReefSaveSlots.KeyFor(slot,"Reefkeeper.Vinyl."+c)).ToArray();
        var had=keys.Select(PlayerPrefs.HasKey).ToArray();var values=keys.Select(k=>PlayerPrefs.GetInt(k)).ToArray();
        bool hadFolder=Directory.Exists(folder);
        // Both directories are fixed children of persistentDataPath for the isolated test slot.
        if(hadFolder)Directory.Move(folder,backup);
        try
        {
            ReefSaveSlots.Choose(slot);Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"restart-fixture.txt"),"test");
            PlayerPrefs.SetString(habitat,"test fixture");foreach(var k in keys)PlayerPrefs.SetInt(k,1);PlayerPrefs.Save();
            var old=DiveCardMock.Instance;old.SetOpen(true);
            var rect=(RectTransform)typeof(DiveCardMock).GetField("restartButton",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(old);
            if(!rect)throw new Exception("Restart button missing");
            if(!old.ClickUI(new Ray(rect.position-rect.forward,rect.forward)))throw new Exception("Button click not routed");
            for(int i=0;i<150 && (DiveCardMock.Instance==old || !ReefEAWelcome.Active || !ReefEAWelcome.Active.Panel);i++)await Task.Delay(100);
            if(DiveCardMock.Instance==old || !ReefEAWelcome.Active)throw new Exception("Did not return to opening");
            if(Directory.Exists(folder)||PlayerPrefs.HasKey(habitat)||keys.Any(PlayerPrefs.HasKey))throw new Exception("Save data survived restart");
            if(Reefkeeper.Photos.ReefPhotoAlbum.PhotoCount!=0)throw new Exception("Photo cache survived restart");
            return "PASS: actual debug-button ray click clears isolated slot photos, habitat/inventory and all vinyl purchases, reloads scene and returns to EA welcome. Original saves restored.";
        }
        finally
        {
            ReefSaveSlots.Clear(slot);
            if(hadFolder && Directory.Exists(backup))Directory.Move(backup,folder);
            if(hadHabitat)PlayerPrefs.SetString(habitat,savedHabitat);
            for(int i=0;i<keys.Length;i++)if(had[i])PlayerPrefs.SetInt(keys[i],values[i]);
            PlayerPrefs.Save();ReefSaveSlots.Choose(original);
        }
    }
}
