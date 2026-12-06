using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Reefkeeper.Photos;

/// <summary>Play mode, with photo boards in the scene: a released print goes to the wall from far and near; a canceled release does not.</summary>
public static class CheckPhotoRelease
{
 static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
 public static async Task<string> Main()
 {
  Need(Application.isPlaying,"Play mode required");
  const string id="SeaTurtle";
  _=ReefPhotoAlbum.PhotoCount;
  var dict=(Dictionary<string,Texture2D>)typeof(ReefPhotoAlbum).GetField("photos",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
  dict.TryGetValue(id,out var previous);
  string file=Path.Combine(Application.persistentDataPath,"ReefPhotos",id+".png");
  byte[] backup=File.Exists(file)?File.ReadAllBytes(file):null;
  var wall=ReefPhotoWall.For(id);Need(wall,"No wall with a slot for "+id);
  var head=new GameObject("test head").transform;ReefPrintedPhoto print=null;Texture2D photo=null;string report="";
  try
  {
   foreach(float distance in new[]{9f,1.5f})
   {
    dict.Remove(id);
    head.position=wall.transform.position+wall.transform.forward*(distance+.42f)+Vector3.up*1.2f;head.rotation=Quaternion.LookRotation(-wall.transform.forward);
    photo=new Texture2D(16,16);
    print=ReefPrintedPhoto.Spawn(photo,head,"test",id);
    await Task.Delay(800);
    var grab=print.GetComponent<XRGrabInteractable>();
    typeof(ReefPrintedPhoto).GetField("everHeld",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(print,true);
    grab.selectExited.Invoke(new SelectExitEventArgs{isCanceled=true});
    await Task.Delay(900);
    Need(print&&!print.Depositing&&!ReefPhotoAlbum.Has(id),"Canceled release sent the print away");
    grab.selectExited.Invoke(new SelectExitEventArgs());
    int ms=0;while(ms<5000&&!ReefPhotoAlbum.Has(id)){await Task.Delay(50);ms+=50;}
    Need(ReefPhotoAlbum.Get(id)==photo,"Released print was not stored from "+distance+" m");
    await Task.Delay(900);
    Need(!print&&photo&&!ReefPrintedPhoto.HasPending(id),"Print or pending state left behind");
    report+=$" {distance} m: {ms} ms;";
   }
   return "PASS: canceled release stays; release stores once."+report;
  }
  finally
  {
   if(print)UnityEngine.Object.Destroy(print.gameObject);UnityEngine.Object.Destroy(head.gameObject);
   dict.Remove(id);if(previous)dict[id]=previous;
   if(backup!=null)File.WriteAllBytes(file,backup);else if(File.Exists(file))File.Delete(file);
   ((Action<string>)typeof(ReefPhotoAlbum).GetField("Changed",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null))?.Invoke(null);
  }
 }
}
