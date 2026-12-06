using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Reefkeeper;
public static class CheckSaveSlotMenu
{
 static void Need(bool value,string text){if(!value)throw new Exception(text);}
 public static async Task<string> Main()
 {
  var menu=ReefSaveSlotMenu.Instance;Need(menu,"Missing opening selector");
  var opening=UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>();
  for(int wait=0;wait<100&&opening.State!=OpeningDiveSequence.Phase.Seated;wait++)await Task.Delay(100);
  Need(opening.State==OpeningDiveSequence.Phase.Seated,"Opening did not finish loading");
  Need(ReefSaveSlotMenu.BlocksInput&&!opening.TryBeginDive(),"Opening bypassed selector");
  var flags=BindingFlags.Instance|BindingFlags.NonPublic;
  var cells=(RectTransform[])typeof(ReefSaveSlotMenu).GetField("cells",flags).GetValue(menu);
  var labels=(Text[])typeof(ReefSaveSlotMenu).GetField("labels",flags).GetValue(menu);
  var backgrounds=(Image[])typeof(ReefSaveSlotMenu).GetField("backgrounds",flags).GetValue(menu);
  var refresh=typeof(ReefSaveSlotMenu).GetMethod("RefreshCells",flags);
  var update=typeof(ReefSaveSlotMenu).GetMethod("Update",flags);
  for(int frame=0;frame<60;frame++)update.Invoke(menu,null);
  for(int i=0;i<6;i++)
  {
   Need(cells[i],"Missing slot/clear cell");
   Need(labels[i]&&labels[i].font,"Unassigned or missing text/font: "+i);
   refresh.Invoke(menu,new object[]{i});
   Need(labels[i].text==(i%2==0?"Save "+(i/2+1):"Delete"),"Wrong/blank label: "+i);
   Need(backgrounds[i].color.g>.8f && labels[i].color.g<.2f,"Highlighted label unreadable: "+i);
   var origin=cells[i].position-cells[i].forward;
   int hit=(int)typeof(ReefSaveSlotMenu).GetMethod("Hit",flags).Invoke(menu,new object[]{new Ray(origin,cells[i].forward)});
   Need(hit==i,"World-space ray selected wrong cell");
   var space=Reefkeeper.Hands.ReefInput.HandTrackingSpace;
   Need(space,"Missing tracking space");
   Need(Reefkeeper.Hands.ReefEyeGaze.TryMakeRay(space,space.InverseTransformPoint(origin),
       Quaternion.Inverse(space.rotation)*Quaternion.LookRotation(cells[i].forward),out var gaze),"Invalid gaze conversion");
   Need((int)typeof(ReefSaveSlotMenu).GetMethod("Hit",flags).Invoke(menu,new object[]{gaze})==i,"Gaze-space ray missed slot");
  }
  // Exercise the actual XR fallback Update path; no hardware gaze is fabricated.
  var xr=typeof(OpeningDiveSequence).GetField("<IsXR>k__BackingField",flags);
  var oldXr=xr.GetValue(opening);var cameraRotation=opening.ActiveView.transform.rotation;
  try
  {
   xr.SetValue(opening,true);
   for(int i=0;i<6;i++)
   {
    opening.ActiveView.transform.LookAt(cells[i].position);
    update.Invoke(menu,null);
    Need((int)typeof(ReefSaveSlotMenu).GetField("previousHover",flags).GetValue(menu)==i,"XR fallback missed slot "+i);
    Need(labels[i].color.g<.2f,"XR highlight did not reach text "+i);
   }
  }
  finally{xr.SetValue(opening,oldXr);opening.ActiveView.transform.rotation=cameraRotation;refresh.Invoke(menu,new object[]{-1});}
  menu.Activate(3);Need((int)typeof(ReefSaveSlotMenu).GetField("confirmSlot",flags).GetValue(menu)==2,"Clear did not arm confirmation");
  refresh.Invoke(menu,new object[]{3});Need(labels[3].text=="Confirm","Confirmation label did not update");
  Need(!ReefSaveSlots.Selected,"Clear selected a slot");
  typeof(ReefSaveSlotMenu).GetField("confirmSlot",flags).SetValue(menu,-1);
  refresh.Invoke(menu,new object[]{-1});Canvas.ForceUpdateCanvases();
  var cam=opening.ActiveView;var rt=RenderTexture.GetTemporary(1200,800,24);var old=RenderTexture.active;
  try
  {
   RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;
   var image=new Texture2D(1200,800,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1200,800),0,0);image.Apply();
   File.WriteAllBytes(Path.GetFullPath("../artifacts/save-slots-preview.png"),image.EncodeToPNG());UnityEngine.Object.Destroy(image);
  }
  finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);}
  menu.Activate(0);await Task.Delay(2500);
  Need(ReefSaveSlots.Current==1&&ReefSaveSlots.Selected&&!ReefSaveSlotMenu.BlocksInput,"Selection lost during scene reload");
  Need(UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>(),"Opening missing after selection");
  return "PASS: 60 full menu updates without exceptions; six assigned readable labels and highlight states; gaze-space rays; actual XR head-aim fallback; two-step clear armed without deletion; slot selection survives scene reload. No physical PICO eye-tracking verification.";
 }
}
