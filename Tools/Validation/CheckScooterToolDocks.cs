using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Reefkeeper;

// Run in Play after diving. Uses real XRI selection/release, no headset required.
public static class CheckScooterToolDocks
{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
 static void Late(object o)=>o.GetType().GetMethod("LateUpdate",F).Invoke(o,null);
 static void At(ReefBrushInteractable t,Transform target)
 {
  var a=t.attachTransform?t.attachTransform:t.transform;
  var local=t.transform.InverseTransformPoint(a.position);
  var rotation=target.rotation*Quaternion.Inverse(Quaternion.Inverse(t.transform.rotation)*a.rotation);
  t.transform.SetPositionAndRotation(target.position-rotation*Vector3.Scale(local,t.transform.lossyScale),rotation);
  var b=t.GetComponent<Rigidbody>();b.position=t.transform.position;b.rotation=rotation;
 }
 public static string Main()
 {
  Need(Application.isPlaying,"Play mode required");
  var w=UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>();var p=w.GetComponent<ReefBrushPickup>();
  var docks=UnityEngine.Object.FindObjectsByType<ReefToolDock>(FindObjectsSortMode.None);
  Need(docks.Length==4,"Need 2 docks per scooter");
  Need(!ReefToolMenu.BlocksWorldInput,"Close menus and finish dive first");
  var hand=p.hand;var tools=new[]{p.brush,p.scraper};var enabled=p.enabled;p.enabled=false;
  Action<ReefBrushInteractable> grab=t=>{hand.Requested=t;hand.transform.SetPositionAndRotation(t.transform.position,t.transform.rotation);hand.StartManualInteraction((IXRSelectInteractable)t);Need(t.isSelected,"XRI grab failed");};
  Action release=()=>{hand.EndManualInteraction();hand.Requested=null;};
  try
  {
   w.ReturnBrush();
   foreach(var dock in docks)
   {
    var t=tools[0];var throwing=t.GetComponent<ReefUnderwaterThrow>();
    var filters=t.GetComponentsInChildren<Collider>(true).Select(c=>(c,include:(int)c.includeLayers,exclude:(int)c.excludeLayers,priority:c.layerOverridePriority)).ToArray();
    grab(t);At(t,dock.transform);Need(!ReefToolDock.TryStoreReleased(t),"Stole selected tool");release();
    Need(dock.Occupant==t&&t.Dock==dock,"Normal XRI release did not dock");
    Need(filters.All(f=>(int)f.c.excludeLayers==-1),"Mounted tool still has physical contacts");
    Late(throwing);Need(!throwing.Flying&&t.GetComponent<Rigidbody>().isKinematic,"Throw overrode storage");
    Need(!t.GetComponent<ReefBrush>().Held,"Stored tool still cleans");
    var parent=dock.transform.parent;var pos=parent.position;var rot=parent.rotation;
    try
    {
     parent.SetPositionAndRotation(pos+new Vector3(.3f,.2f,.1f),rot*Quaternion.Euler(12,30,7));Late(dock);
     Need(Vector3.Distance(t.attachTransform.position,dock.transform.position)<.001f,"Tool did not follow scooter");
     Need(Quaternion.Angle(t.attachTransform.rotation,dock.transform.rotation)<.1f,"Dock rotation incorrect");
    }
    finally{parent.SetPositionAndRotation(pos,rot);Late(dock);}
    grab(t);Need(!dock.Occupant&&!t.Dock,"Grab did not free dock");
    Need(filters.All(f=>(int)f.c.includeLayers==f.include&&(int)f.c.excludeLayers==f.exclude&&f.c.layerOverridePriority==f.priority),"Re-grab did not restore tool contact filters");
    t.transform.position+=Vector3.up*2;release();Need(!t.Dock,"Far release resnapped");
    w.ReturnBrush();
   }
   var pair=docks.GroupBy(d=>d.transform.parent).First().ToArray();
   grab(tools[0]);At(tools[0],pair[0].transform);release();
   grab(tools[1]);At(tools[1],pair[0].transform);release();Need(pair[0].Occupant==tools[0]&&!tools[1].Dock,"Occupied slot replaced tool");
   grab(tools[1]);At(tools[1],pair[1].transform);release();Need(pair[1].Occupant==tools[1],"Second tool failed to dock");
   w.ReturnBrush();foreach(var d in docks)Late(d);
   Need(docks.All(d=>!d.Occupant),"Recall left a dock occupied");
   Need(Vector3.Distance(w.brush.transform.position,w.brushHome.position)<.001f&&Vector3.Distance(w.scraper.transform.position,w.scraperHome.position)<.001f,"Reset did not restore tools");
   grab(tools[0]);At(tools[0],pair[0].transform);hand.interactionManager.CancelInteractableSelection((IXRSelectInteractable)tools[0]);
   Need(!tools[0].Dock,"Canceled selection snapped");
   // Manual interactor bookkeeping still needs ending; do not issue a second normal exit at the dock.
   tools[0].transform.position+=Vector3.up*2;release();
   grab(tools[1]);At(tools[1],pair[0].transform);release();pair[0].enabled=false;Need(!tools[1].Dock,"Disabling dock retained ownership");pair[0].enabled=true;
   return "PASS: all four slots, real XRI grab/release/regrab, occupied-slot exclusion, both tools, moving/rotating scooters, queued throw cleared, no cleaning while stored, table recall, canceled releases and disabled docks. Headset feel still needs device testing.";
  }
  finally{if(hand.isPerformingManualInteraction)release();w.ReturnBrush();p.enabled=enabled;Physics.SyncTransforms();}
 }
 public static string Desktop()
 {
  Need(Application.isPlaying,"Play mode required");
  var w=UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>();var p=w.GetComponent<ReefBrushPickup>();
  var s=UnityEngine.Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None).First(x=>x.name.Contains("Twin"));
  var dock=s.GetComponentsInChildren<ReefToolDock>()[0];var motor=s.desktopSwimmer;var view=motor.view;
  var oldPos=view.transform.position;var oldRot=view.transform.rotation;var scooterPos=s.transform.position;var scooterRot=s.transform.rotation;
  var cursor=Cursor.lockState;var automated=p.Automated;var enabled=p.enabled;
  var focus=typeof(ReefScooterPrototype).GetField("focused",F);var oldFocus=focus.GetValue(s);
  var keys=InputSystem.AddDevice<Keyboard>();var mouse=InputSystem.AddDevice<Mouse>();
  var background=InputSystem.settings.backgroundBehavior;InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
  var editorInput=InputSystem.settings.editorInputBehaviorInPlayMode;
  InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
  InputSystem.EnableDevice(keys);InputSystem.EnableDevice(mouse);keys.MakeCurrent();mouse.MakeCurrent();
  var update=typeof(InputSystem).GetMethod("Update",BindingFlags.Static|BindingFlags.NonPublic,null,new[]{typeof(InputUpdateType)},null);
  Action<Key[]> input=buttons=>{InputSystem.QueueStateEvent(keys,new KeyboardState(buttons));update.Invoke(null,new object[]{InputUpdateType.Dynamic});};
  Action tick=()=>typeof(ReefBrushPickup).GetMethod("Update",F).Invoke(p,null);
  try
  {
   Need(motor.isActiveAndEnabled&&!motor.Automated,"Need desktop motor after diving");
   w.ReturnBrush();s.StopImmediately();focus.SetValue(s,true);p.Automated=true;p.enabled=false;Cursor.lockState=CursorLockMode.Locked;
   // Move to empty water for an unobstructed, deterministic input test.
   s.transform.SetPositionAndRotation(new Vector3(0,8,-12),Quaternion.identity);
   At(p.brush,dock.transform);Need(ReefToolDock.TryStoreReleased(p.brush),"Fixture dock failed");
   view.transform.SetPositionAndRotation(dock.transform.position+new Vector3(0,.25f,-1),Quaternion.LookRotation(new Vector3(0,-.25f,1)));
   Physics.SyncTransforms();input(Array.Empty<Key>());tick();
   Need(p.AimingBrush&&p.AimingAtDockedTool(),"Docked brush cannot be aimed");
   input(new[]{Key.G});ReefScooterPrototype.DriveForDesktop(motor,.02f);tick();
   Need(!s.DesktopHeld&&p.brush.isSelected&&!p.brush.Dock,"G did not prefer mounted tool: scooter="+s.DesktopHeld+" selected="+p.brush.isSelected+" dock="+(bool)p.brush.Dock+" aimed="+p.AimingBrush+" key="+keys.gKey.wasPressedThisFrame+" manual="+p.hand.isPerformingManualInteraction);
   input(Array.Empty<Key>());At(p.brush,dock.transform);input(new[]{Key.H});tick();
   Need(!p.brush.isSelected&&p.brush.Dock==dock,"H did not release into nearby dock");
   w.ReturnBrush();
   return "PASS: actual desktop G picks docked tool without taking scooter; H near dock stores it. Cursor, poses and inputs restored.";
  }
  finally
  {
   w.ReturnBrush();s.StopImmediately();s.transform.SetPositionAndRotation(scooterPos,scooterRot);focus.SetValue(s,oldFocus);
   view.transform.SetPositionAndRotation(oldPos,oldRot);p.Automated=automated;p.enabled=enabled;Cursor.lockState=cursor;
   InputSystem.RemoveDevice(keys);InputSystem.RemoveDevice(mouse);InputSystem.settings.backgroundBehavior=background;
   InputSystem.settings.editorInputBehaviorInPlayMode=editorInput;Physics.SyncTransforms();
  }
 }
}
