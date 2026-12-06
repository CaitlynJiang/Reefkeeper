using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class CaptureRefinedScooter
{
 public static string Main()
 {
  var source=Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsInactive.Include,FindObjectsSortMode.None).First(x=>x.GetComponent<ReefScooterPresentation>());
  var model=Object.Instantiate(source.gameObject);model.name="Temporary scooter capture";model.transform.SetParent(null);model.transform.SetPositionAndRotation(new Vector3(0,1000,0),Quaternion.identity);
  var go=new GameObject("Temporary capture camera");var cam=go.AddComponent<Camera>();cam.enabled=false;cam.orthographic=true;cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.17f,.22f,.24f);cam.nearClipPlane=.01f;cam.farClipPlane=20;cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;
  var globals=new Dictionary<string,float>();foreach(string k in new[]{"_UW_FogDensity","_UW_DepthLightFalloff","_UW_AmbientStrength"})globals[k]=Shader.GetGlobalFloat(k);
  var absorption=Shader.GetGlobalVector("_UW_Absorption");
  try
  {
   foreach(var b in model.GetComponentsInChildren<Behaviour>(true))b.enabled=false;
   foreach(var t in model.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
   foreach(var p in model.GetComponentsInChildren<ParticleSystem>(true))p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
   // Empty presentation matches Play mode; keep the snap anchor itself active.
   foreach(var tray in model.GetComponentsInChildren<ReefCargoTrayVisual>(true))if(tray.visuals)tray.visuals.gameObject.SetActive(false);
   Shader.SetGlobalFloat("_UW_FogDensity",0);Shader.SetGlobalFloat("_UW_DepthLightFalloff",0);Shader.SetGlobalFloat("_UW_AmbientStrength",.85f);Shader.SetGlobalVector("_UW_Absorption",Vector4.zero);
   var rs=model.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray();var bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
   Directory.CreateDirectory("../artifacts/scooter-refinement");
   Capture(cam,bounds,new Vector3(.9f,.5f,-1.5f),"three-quarter");Capture(cam,bounds,new Vector3(0,.12f,-1),"front");
   var workshop=Object.FindFirstObjectByType<ReefWorkshop>(FindObjectsInactive.Include);
   var pickup=workshop.GetComponent<ReefBrushPickup>();var tools=new[]{pickup.brush,pickup.scraper};
   var docks=model.GetComponentsInChildren<ReefToolDock>();
   for(int i=0;i<2;i++)
   {
    var item=Object.Instantiate(tools[i].gameObject);foreach(var b in item.GetComponentsInChildren<Behaviour>(true))b.enabled=false;
    var grab=item.GetComponent<ReefBrushInteractable>();var attach=grab.attachTransform?grab.attachTransform:item.transform;
    var offset=item.transform.InverseTransformPoint(attach.position);var relative=Quaternion.Inverse(item.transform.rotation)*attach.rotation;
    var rotation=docks[i].transform.rotation*Quaternion.Inverse(relative);
    item.transform.SetPositionAndRotation(docks[i].transform.position-rotation*Vector3.Scale(offset,item.transform.lossyScale),rotation);
    item.transform.SetParent(model.transform,true);foreach(var t in item.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
   }
   Capture(cam,bounds,new Vector3(.9f,.5f,-1.5f),"tools-mounted");
   var hook=model.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.name=="Orange fertilizer hook");
   Capture(cam,new Bounds(hook.bounds.center,Vector3.one*.2f),new Vector3(-1,.2f,-1.8f),"hook-closeup",.15f);
   return "Captured actual model front and three-quarter views";
  }
  finally{Object.DestroyImmediate(model);Object.DestroyImmediate(go);foreach(var pair in globals)Shader.SetGlobalFloat(pair.Key,pair.Value);Shader.SetGlobalVector("_UW_Absorption",absorption);}
 }
 static void Capture(Camera cam,Bounds bounds,Vector3 direction,string name,float size=.54f)
 {
  cam.transform.position=bounds.center+direction.normalized*3;cam.transform.LookAt(bounds.center);cam.orthographicSize=size;
  var rt=RenderTexture.GetTemporary(1200,1200,24);var old=RenderTexture.active;var tex=new Texture2D(1200,1200,TextureFormat.RGB24,false);
  try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1200,1200),0,0);tex.Apply();File.WriteAllBytes("../artifacts/scooter-refinement/"+name+".png",tex.EncodeToPNG());}
  finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(tex);}
 }
}
