using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using Reefkeeper.Hands;
using Reefkeeper;
using Reefkeeper.Photos;
using Object = UnityEngine.Object;

// Play mode, after diving. No persistence or scene writes.
public static class CheckMintScooter
{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Need(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static void Call(object o,string name)=>o.GetType().GetMethod(name,F).Invoke(o,null);
 static void Set(object o,string name,object value)=>o.GetType().GetField(name,F).SetValue(o,value);
 public static string Pinch()
 {
  var s=Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None).First(x=>x.GetComponent<ReefScooterPresentation>());
  var lid=s.GetComponentInChildren<ReefScooterBasketLid>();
  var mode=typeof(XRInputModalityManager).GetField("s_CurrentInputMode",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  var value=mode.GetType().GetProperty("Value");var oldMode=value.GetValue(mode);
  var states=(ReefHands.State[])typeof(ReefHands).GetField("states",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
  var frame=typeof(ReefHands).GetField("frame",BindingFlags.Static|BindingFlags.NonPublic);
  var saved=states[0];var savedFrame=frame.GetValue(null);var hand=ReefInput.BareHandInteractor(0);
  bool wasActive=hand.transform.parent.gameObject.activeSelf;
  try
  {
   s.StopImmediately();value.SetValue(mode,XRInputModalityManager.InputMode.TrackedHand);hand.transform.parent.gameObject.SetActive(true);
   var point=ReefInput.HandTrackingSpace.InverseTransformPoint(lid.tab.bounds.center);
   states[0]=new ReefHands.State{Tracked=true,Pinch=true,Grab=true,Palm=new Pose(point,Quaternion.identity)};frame.SetValue(null,Time.frameCount);
   Need(lid.IsSelectableBy((IXRSelectInteractor)hand),"Nearby bare-hand pinch rejected");
   states[0].Pinch=false;states[0].Fist=true;Need(!lid.IsSelectableBy((IXRSelectInteractor)hand),"Fist opened basket");
   states[0].Pinch=true;states[0].Palm=new Pose(point+Vector3.right,Quaternion.identity);Need(!lid.IsSelectableBy((IXRSelectInteractor)hand),"Far pinch opened basket");
   states[0].Palm=new Pose(point,Quaternion.identity);states[0].Tracked=false;Need(!lid.IsSelectableBy((IXRSelectInteractor)hand),"Untracked pinch opened basket");
   return "PASS: actual bare-hand selector accepts nearby tracked pinch; rejects fist, distant and lost-tracking samples.";
  }
  finally{states[0]=saved;frame.SetValue(null,savedFrame);value.SetValue(mode,oldMode);hand.transform.parent.gameObject.SetActive(wasActive);}
 }
 public static async Task<string> Main()
 {
  Need(Application.isPlaying&&!ReefToolMenu.BlocksWorldInput,"Dive first");
  var s=Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None).First(x=>x.GetComponent<ReefScooterPresentation>());
  var clip=s.GetComponentInChildren<ReefScooterPhotoClip>();var lid=s.GetComponentInChildren<ReefScooterBasketLid>();var presentation=s.GetComponent<ReefScooterPresentation>();
  var pickup=Object.FindFirstObjectByType<ReefBrushPickup>();bool enabled=pickup.enabled;pickup.enabled=false;
  var hand=pickup.hand;var pos=s.transform.position;var rot=s.transform.rotation;
  bool focused=(bool)typeof(ReefScooterBasketLid).GetField("focused",F).GetValue(lid);Set(lid,"focused",true);
  ReefPrintedPhoto photo=null,other=null;var head=new GameObject("Clip test camera").transform;
  var camera=Camera.main;var cameraPosition=camera.transform.position;var cameraRotation=camera.transform.rotation;
  Action<ReefPrintedPhoto> grab=p=>{var g=p.GetComponent<XRGrabInteractable>();hand.Requested=g;hand.transform.SetPositionAndRotation(p.transform.position,p.transform.rotation);hand.StartManualInteraction((IXRSelectInteractable)g);Need(g.isSelected,"Real XRI photo selection failed");};
  Action release=()=>{hand.EndManualInteraction();hand.Requested=null;};
  try
  {
   s.StopImmediately();s.transform.position+=Vector3.up*4;
   Need(Mathf.Abs(Vector3.Distance(s.leftGrip.transform.position,s.rightGrip.transform.position)-.368f)<.001f,"Compact grip spacing changed");
   Need(Mathf.Abs(s.leftGrip.GetComponent<SphereCollider>().radius*s.transform.lossyScale.x-.085f)<.001f,"Grip acquisition radius changed");
   Need(s.GetComponentsInChildren<ReefToolDock>().Length==2,"Tool docks missing");
   head.position=clip.transform.position-clip.transform.forward*.42f+clip.transform.up*.04f;head.rotation=clip.transform.rotation;
   photo=ReefPrintedPhoto.Spawn(new Texture2D(4,4),head,"placeholder text","__clip_validation__");
   other=ReefPrintedPhoto.Spawn(new Texture2D(4,4),head,"placeholder text","__clip_other__");
   await Task.Delay(650);
   grab(photo);photo.transform.position=clip.transform.position;Need(!ReefScooterPhotoClip.TryStoreReleased(photo),"Clip stole selected print");release();
   Need(clip.Occupant==photo&&photo.Clip==clip,"XRI release did not store photo");
   Need((int)photo.GetComponent<Collider>().excludeLayers==-1,"Clipped photo still collides physically");
   Call(photo.GetComponent<ReefUnderwaterThrow>(),"LateUpdate");Need(!photo.GetComponent<ReefUnderwaterThrow>().Flying,"Throw replaced clip ownership");
   photo.lifetime=.15f;await Task.Delay(400);Need(photo&&photo.Clip==clip,"Clipped print expired");
   s.transform.SetPositionAndRotation(s.transform.position+Vector3.right*.2f,rot*Quaternion.Euler(10,30,5));Call(clip,"LateUpdate");
   Need(Vector3.Distance(photo.transform.position,clip.transform.position)<.0001f&&Quaternion.Angle(photo.transform.rotation,clip.transform.rotation)<.01f,"Print did not follow scooter");
   Need(!photo.Depositing&&!ReefPhotoAlbum.Has("__clip_validation__"),"Clip wrote to album");
   grab(other);other.transform.position=clip.transform.position;release();Need(clip.Occupant==photo&&!other.Clip,"Occupied clip replaced photo");
   photo.lifetime=120;grab(photo);Need(!photo.Clip&&!clip.Occupant,"Re-grab left clip occupied");photo.transform.position+=Vector3.up;release();Need(!photo.Clip,"Far release resnapped");
   Need((int)photo.GetComponent<Collider>().excludeLayers==0,"Removed photo contact filters not restored");
   grab(photo);photo.transform.position=clip.transform.position;hand.interactionManager.CancelInteractableSelection((IXRSelectInteractable)photo.GetComponent<XRGrabInteractable>());
   Need(!photo.Clip,"Canceled selection mounted print");photo.transform.position+=Vector3.up;release();
   photo.transform.position=clip.transform.position;Need(ReefScooterPhotoClip.TryStoreReleased(photo),"Clip could not be reused");
   clip.enabled=false;Need(!photo.Clip&&!clip.Occupant,"Disabled clip retained photo");clip.enabled=true;

   // Current basket opens only from its rear; stage the real viewing camera there.
   camera.transform.position=lid.transform.position-lid.transform.forward*.65f+Vector3.up*.25f;
   camera.transform.LookAt(lid.transform.position+Vector3.up*.12f);
   var closed=lid.hinge.localRotation;Need(lid.Toggle(),"Lid did not open");Need(!lid.Toggle(),"Lid debounce failed");
   await Task.Delay(550);Need(lid.IsOpen&&Quaternion.Angle(closed,lid.hinge.localRotation)>100,"Lid opening animation failed");
   Need(lid.Toggle(),"Lid did not close");await Task.Delay(550);Need(!lid.IsOpen&&Quaternion.Angle(closed,lid.hinge.localRotation)<.01f,"Lid closing animation failed");
   var before=presentation.leftRotor.localRotation;
   // Only the motor's state is staged here; presentation follows the same state as actual propulsion.
   Set(s,"<Powered>k__BackingField",true);Set(s,"driveVelocity",Vector3.forward*s.cruiseSpeed);
   for(int i=0;i<40;i++)Call(presentation,"LateUpdate");
   Need(presentation.Spin>0&&Quaternion.Angle(before,presentation.leftRotor.localRotation)>.001f,"Powered rotor not moving: spin="+presentation.Spin+" dt="+Time.deltaTime);
   Need(presentation.leftBubbles.emission.enabled&&presentation.rightBubbles.emission.enabled,"Powered exhaust disabled");
   foreach(var ps in new[]{presentation.leftBubbles,presentation.rightBubbles})
   {
    Need(ps.main.maxParticles<=28&&ps.main.simulationSpace==ParticleSystemSimulationSpace.World,"Exhaust budget/space wrong");
    Need(Vector3.Dot(ps.transform.forward,s.transform.forward)<-.99f,"Exhaust points forward");
    ps.Simulate(.5f,true,true,false);Need(ps.particleCount>0,"No particles emitted");
   }
   Need(!lid.Toggle(),"Basket toggled during thrust");
   s.StopImmediately();Call(presentation,"LateUpdate");Need(!presentation.leftBubbles.emission.enabled&&!presentation.rightBubbles.emission.enabled,"Exhaust kept emitting after release");
   await Task.Delay(850);Need(presentation.Spin<.001f,"Rotor did not coast to stop");
   presentation.enabled=false;Need(presentation.leftBubbles.particleCount==0&&presentation.rightBubbles.particleCount==0,"Disabled VFX left particles");presentation.enabled=true;
   return "PASS: preserved compact grip geometry; real XRI photo release/regrab, occupied/canceled/disabled handling, lifetime pause, moving/rotating follow, no album writes; lid open/close/debounce/thrust guard; both rotors and rear-facing bounded exhaust start/stop/cleanup.";
  }
  finally
  {
   if(hand.isPerformingManualInteraction)release();if(photo)Object.Destroy(photo.gameObject);if(other)Object.Destroy(other.gameObject);Object.Destroy(head.gameObject);
   s.StopImmediately();s.transform.SetPositionAndRotation(pos,rot);pickup.enabled=enabled;Physics.SyncTransforms();
   Set(lid,"focused",focused);camera.transform.SetPositionAndRotation(cameraPosition,cameraRotation);
  }
 }
}
