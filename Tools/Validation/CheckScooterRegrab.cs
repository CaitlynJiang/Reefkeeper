using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Reefkeeper;
using Reefkeeper.Photos;
using Object=UnityEngine.Object;

// Play after diving and enabling the XR rig. Isolated geometry; no save/scene writes.
public static class CheckScooterRegrab
{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Need(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static void Set(object o,string name,object value)=>o.GetType().GetField(name,F).SetValue(o,value);
 static void Call(object o,string name)=>o.GetType().GetMethod(name,F).Invoke(o,null);
 public static string Main()
 {
  Need(Application.isPlaying,"Play required");
  var scooters=Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None);
  int catches=0;float maxReverse=0;
  foreach(var s in scooters)
  {
   var motor=s.swimmer;Need(motor.isActiveAndEnabled&&!motor.Automated,"Enable XR after diving");
   var rig=motor.transform;var cc=rig.GetComponent<CharacterController>();
   var rigPos=rig.position;var rigRot=rig.rotation;var wheelPos=s.transform.position;var wheelRot=s.transform.rotation;
   bool focus=(bool)typeof(ReefScooterPrototype).GetField("focused",F).GetValue(s);
   var l=new GameObject("Regrab test left").transform;var r=new GameObject("Regrab test right").transform;
   var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Regrab test wall";wall.SetActive(false);
   var corner=GameObject.CreatePrimitive(PrimitiveType.Cube);corner.name="Regrab test corner";corner.SetActive(false);
   try
   {
    Set(s,"focused",true);s.StopImmediately();
    cc.enabled=false;rig.position+=new Vector3(0,8,-20)-motor.view.transform.position;cc.enabled=true;
    s.transform.SetPositionAndRotation(motor.view.transform.position+Vector3.forward*.65f,Quaternion.identity);
    l.SetParent(motor.view.transform.parent,true);r.SetParent(motor.view.transform.parent,true);
    l.SetPositionAndRotation(s.leftGrip.transform.position,Quaternion.identity);r.SetPositionAndRotation(s.rightGrip.transform.position,Quaternion.identity);
    s.previewHands=true;s.previewLeft=l;s.previewRight=r;
    // Reproduce both start-from-rest and re-catch-while-decelerating with backwards old velocity.
    foreach(int hz in new[]{50,72,90,120})for(int trial=0;trial<6;trial++)
    {
     float dt=1f/hz;s.StopImmediately();s.previewLeftHeld=s.previewRightHeld=false;s.previewFists=false;
     Set(s,"driving",trial%2==0);Set(s,"coasting",trial%2==0);
     Set(s,"driveVelocity",Vector3.back*1.6f);Set(s,"driftVelocity",Vector3.back);
     typeof(ReefXRSwim).GetProperty("Velocity").SetValue(motor,Vector3.back*1.6f);
     typeof(ReefScooterPrototype).GetProperty("Heading").SetValue(s,Vector3.back);
     s.previewLeftHeld=true;var before=motor.view.transform.position;s.Drive(dt);
     Need(Vector3.Dot(s.Heading,s.transform.forward)>.99f,"Fresh catch kept backwards heading");
     Need(s.Speed<.001f&&motor.Velocity.sqrMagnitude<.000001f,"Backwards old speed survived catch");
     Need(Vector3.Distance(before,motor.view.transform.position)<.001f,"Catching moved player backwards");
     s.previewRightHeld=true;s.previewFists=true;
     for(int i=0;i<hz;i++)s.Drive(dt);
     Need(s.Powered&&motor.Velocity.z>0&&s.Speed<=s.cruiseSpeed+.001f,"Forward acceleration after catch failed");
     s.previewLeftHeld=s.previewRightHeld=false;s.Drive(dt); // release and catch again before stopping
     s.previewLeftHeld=s.previewRightHeld=true;s.previewFists=false;s.Drive(dt);
     Need(!s.Powered&&motor.Velocity.z>=-.0001f,"Fast re-catch reversed or skipped dwell");catches++;
    }
    s.StopImmediately();s.previewLeftHeld=s.previewRightHeld=true;s.previewFists=true;
    var start=motor.view.transform.position;
    wall.SetActive(true);wall.transform.SetPositionAndRotation(start+Vector3.forward*.8f,Quaternion.Euler(0,25,0));wall.transform.localScale=new Vector3(3,3,.15f);
    corner.SetActive(true);corner.transform.SetPositionAndRotation(start+new Vector3(-.75f,0,.35f),Quaternion.Euler(0,-25,0));corner.transform.localScale=new Vector3(.15f,3,3);
    Physics.SyncTransforms();
    for(int i=0;i<400;i++)
    {
     var before=motor.view.transform.position;s.Drive(1f/90);
     float reverse=-(motor.view.transform.position-before).z;maxReverse=Mathf.Max(maxReverse,reverse);
     Need(Vector3.Dot(motor.Velocity,s.Heading)>=-.0001f,"Collision response fed backwards speed into propulsion");
     Need(s.Speed<=s.cruiseSpeed+.001f,"Contact added speed");
     if(i%35==0){s.previewLeftHeld=s.previewRightHeld=false;s.Drive(1f/90);s.previewLeftHeld=s.previewRightHeld=true;}
    }
    Need(maxReverse<.025f,"Large backwards displacement at wall: "+maxReverse);
    Need(motor.view.transform.position.z<start.z+1,"Player passed through obstacle");
    s.StopImmediately();Need(s.Speed==0&&!s.Powered&&Vector3.Dot(s.Heading,s.transform.forward)>.99f,"Full reset retained stale heading/speed");
   }
   finally
   {
    s.StopImmediately();s.previewHands=s.previewFists=s.previewLeftHeld=s.previewRightHeld=false;s.previewLeft=s.previewRight=null;Set(s,"focused",focus);
    cc.enabled=false;rig.SetPositionAndRotation(rigPos,rigRot);cc.enabled=true;s.transform.SetPositionAndRotation(wheelPos,wheelRot);motor.ClearPropulsionVelocity();
    Object.DestroyImmediate(l.gameObject);Object.DestroyImmediate(r.gameObject);Object.DestroyImmediate(wall);Object.DestroyImmediate(corner);Physics.SyncTransforms();
   }
  }
  return $"PASS {scooters.Length} variants, {catches} repeated catches at 50/72/90/120 Hz, backwards-speed injection, coast re-catch, dwell, angled wall/corner collisions, speed cap and full reset; worst per-step backwards displacement {maxReverse:F5} m.";
 }

 public static string Contacts()
 {
  var probe=new GameObject("Temporary capsule");probe.transform.position=new Vector3(400,8,400);
  var cc=probe.AddComponent<CharacterController>();cc.radius=.08f;cc.height=.3f;cc.minMoveDistance=0;cc.stepOffset=0;
  var origin=probe.transform.position;
  int checkedCount=0;
  try
  {
   foreach(var s in Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsSortMode.None))
   {
    var old=s.transform.position;
    try
    {
     s.StopImmediately();s.transform.position=origin;Physics.SyncTransforms();
     foreach(var c in s.GetComponentsInChildren<Collider>(true))
     {
      Need((int)c.excludeLayers==-1&&c.layerOverridePriority==64,"Scooter collider retains contact response: "+c.name);
      Need(!c.isTrigger,"Idle grip became invisible to solid-only caster");
      var at=c.bounds.center;
      cc.enabled=false;probe.transform.position=at+Vector3.back*.5f;cc.enabled=true;
      Physics.SyncTransforms();
      Need(Physics.OverlapSphere(at,.15f,~0,QueryTriggerInteraction.Ignore).Contains(c),"Interaction overlap lost collider");
      Need(c.Raycast(new Ray(at+Vector3.back*.5f,Vector3.forward),out _,1),"Interaction ray lost collider");
      cc.Move(Vector3.forward);Need(probe.transform.position.z>at.z+.49f,"Scooter pushed/stopped capsule");checkedCount++;
     }
    }finally{s.transform.position=old;Physics.SyncTransforms();}
   }
   // Verify reversible filters with a late-enabled capsule, including authored overrides.
   var prop=GameObject.CreatePrimitive(PrimitiveType.Cube);prop.transform.position=origin;prop.transform.localScale=new Vector3(2,2,.2f);
   var collider=prop.GetComponent<Collider>();collider.includeLayers=1<<4;collider.excludeLayers=1<<5;collider.layerOverridePriority=7;
   var contacts=new ReefScooterContacts();
   try
   {
    contacts.Capture(prop.transform);cc.enabled=false;probe.transform.position=origin+Vector3.back*.5f;cc.enabled=true;Physics.SyncTransforms();
    cc.Move(Vector3.forward);Need(probe.transform.position.z>origin.z+.49f,"Late-enabled capsule hit excluded prop");
    contacts.Restore();Need((int)collider.includeLayers==(1<<4)&&(int)collider.excludeLayers==(1<<5)&&collider.layerOverridePriority==7,"Authored filters not restored");
    cc.enabled=false;probe.transform.position=origin+Vector3.back*.5f;cc.enabled=true;Physics.SyncTransforms();cc.Move(Vector3.forward);
    Need(probe.transform.position.z<origin.z,"Removed prop did not recover physical collision");
   }finally{contacts.Restore();Object.DestroyImmediate(prop);}
   return $"PASS {checkedCount} authored colliders: no capsule blocking, ray/solid-overlap discoverable, late activation supported, removed prop contact settings restored.";
  }finally{Object.DestroyImmediate(probe);}
 }
}
