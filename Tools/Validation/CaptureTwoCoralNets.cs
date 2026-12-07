using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using Reefkeeper;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;
public static class CaptureTwoCoralNets
{
 public static async Task<string> Main()
 {
  if(!Application.isPlaying)throw new Exception("Play required");
  var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();
  opening.showSwimLesson=false;
  for(int i=0;i<100 && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)
  {
   if(opening.State==OpeningDiveSequence.Phase.Seated && ReefEAWelcome.Active && ReefEAWelcome.Active.Confirm())break;
   await Task.Delay(100);
  }
  for(int i=0;i<60 && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
  var cargo=Object.FindFirstObjectByType<ReefScooterCargo>();var shop=Object.FindFirstObjectByType<CoralShop>();var pickup=shop.corals;
  var stock=ShipwreckHabitat.Instance.species.Where(x=>x).ToArray();
  var go=new GameObject("Temporary coral preview camera");var cam=go.AddComponent<Camera>();cam.enabled=false;cam.fieldOfView=40;cam.nearClipPlane=.02f;cam.GetUniversalAdditionalCameraData().allowXRRendering=false;
  ReefCoralFragment item=null;string result="";
  Directory.CreateDirectory("../artifacts/coral-net");
  try
  {
   foreach(bool mature in new[]{false,true})
   for(int i=0;i<2;i++)
   {
    var species=stock[i==0?0:Math.Min(3,stock.Length-1)];
    var coral=Object.Instantiate(species);coral.SetStage(mature ? coral.StageCount-1 : 0,false);
    item=CoralSeating.MakePickable(coral,pickup,shop.outline,pickup.GetComponent<XRInteractionManager>());item.leaveWhereReleased=true;CoralCart.IgnoreBodies(item);
    if(!cargo.coralDock.Store(item))throw new Exception("Dock unavailable");
    await Task.Delay(1400);
    var bounds = new Bounds(cargo.coralDock.snapTarget.position,Vector3.zero);
    foreach(var renderer in item.GetComponentsInChildren<MeshRenderer>())
        if(renderer.enabled && !renderer.name.Contains("outline"))bounds.Encapsulate(renderer.bounds);
    foreach(var renderer in cargo.coralDock.GetComponentsInChildren<MeshRenderer>())
        if(renderer.enabled)bounds.Encapsulate(renderer.bounds);
    var focus=cargo.transform.TransformPoint(new Vector3(.23f,-.32f,.15f));
    cam.transform.position=focus+cargo.transform.TransformDirection(new Vector3(.68f,.28f,-.90f));cam.transform.LookAt(focus);
    if(mature)
    {
     float radius=bounds.extents.magnitude;
     cam.transform.position=bounds.center-cam.transform.forward*(radius/Mathf.Sin(cam.fieldOfView*.5f*Mathf.Deg2Rad)*1.08f);
    }
    var path="../artifacts/coral-net/"+species.name+"-"+(mature?"mature":"young")+"-v2.png";
    var rt=RenderTexture.GetTemporary(1400,1100,24);var old=RenderTexture.active;var texture=new Texture2D(1400,1100,TextureFormat.RGB24,false);
    try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1400,1100),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());}
    finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.Destroy(texture);}
    result+=species.name+" stage="+coral.stage+" maturity="+coral.Maturity+" bounds="+bounds.size.ToString("F2")+" scale="+item.transform.lossyScale.ToString("F2")+"; ";cargo.coralDock.Release();Object.Destroy(item.gameObject);item=null;await Task.Delay(100);
   }
   return result;
  }
  finally{if(item){if(cargo.coralDock.Occupant==item)cargo.coralDock.Release();Object.Destroy(item.gameObject);}Object.Destroy(go);}
 }
}
