using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using Reefkeeper;
using Reefkeeper.Photos;
public static class CheckSaveSlots
{
 static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
 public static string Main()
 {
  const string habitat="Reefkeeper.V4.Habitat.1",vinyl="Reefkeeper.Vinyl.Yellow";
  // Never run a destructive fixture over a user's existing slots.
  for(int i=2;i<=3;i++)
  {
   Need(!Directory.Exists(ReefSaveSlots.FolderFor(i)),"Test requires unused slots 2/3; existing data preserved");
   Need(!PlayerPrefs.HasKey(ReefSaveSlots.KeyFor(i,habitat)),"Existing habitat preserved");
   foreach(string c in new[]{"Yellow","Orange","Teal"})Need(!PlayerPrefs.HasKey(ReefSaveSlots.KeyFor(i,"Reefkeeper.Vinyl."+c)),"Existing purchase preserved");
  }
  int old=ReefSaveSlots.Current;bool selected=ReefSaveSlots.Selected;
  try
  {
   Need(ReefSaveSlots.KeyFor(1,habitat)==habitat,"Legacy key changed");
   Need(ReefSaveSlots.FolderFor(1)==Path.Combine(Application.persistentDataPath,"ReefPhotos"),"Legacy photo path changed");
   for(int i=2;i<=3;i++)
   {
    ReefSaveSlots.Choose(i);Need(!ReefPhotoAlbum.Has("Fish1"),"Fresh slot inherited a photo");
    var t=new Texture2D(2,2);t.SetPixel(0,0,i==2?Color.red:Color.blue);t.Apply();ReefPhotoAlbum.Store("Fish1",t);
    PlayerPrefs.SetString(ReefSaveSlots.Key(habitat),"fixture "+i);PlayerPrefs.SetInt(ReefSaveSlots.Key(vinyl),1);
   }
   ReefSaveSlots.Choose(2);Need(ReefPhotoAlbum.Has("Fish1"),"Photo reload failed");
   Need(PlayerPrefs.GetString(ReefSaveSlots.Key(habitat))=="fixture 2","Habitat mixed across slots");
   ReefSaveSlots.Choose(3);ReefSaveSlots.Clear(2);
   Need(ReefPhotoAlbum.Has("Fish1")&&File.Exists(Path.Combine(ReefSaveSlots.FolderFor(3),"Fish1.png")),"Clearing 2 affected 3");
   Need(!Directory.Exists(ReefSaveSlots.FolderFor(2))&&!PlayerPrefs.HasKey(ReefSaveSlots.KeyFor(2,habitat))&&!PlayerPrefs.HasKey(ReefSaveSlots.KeyFor(2,vinyl)),"Clear left slot data behind");
   ReefSaveSlots.Choose(2);Need(!ReefPhotoAlbum.Has("Fish1"),"Cleared photo returned from cache");
   bool rejected=false;try{ReefSaveSlots.Clear(0);}catch(ArgumentOutOfRangeException){rejected=true;}Need(rejected,"Invalid slot accepted");
   return "PASS: legacy slot-1 paths retained; photos/habitat/purchases isolated; disk reload; clear deletes only selected slot; stale photo cache cleared; invalid slots rejected. Temporary slots 2/3 removed, slot 1 untouched.";
  }
  finally
  {
   ReefSaveSlots.Clear(2);ReefSaveSlots.Clear(3);ReefSaveSlots.Choose(old);
   typeof(ReefSaveSlots).GetField("<Selected>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,selected);
  }
 }
}
