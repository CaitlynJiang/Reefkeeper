using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class CheckScooterDesktop
{
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static void Update(DiveMotor motor)=>typeof(DiveMotor).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(motor,null);
 public static string Main()
 {
  var s=Object.FindFirstObjectByType<ReefScooterPrototype>();var motor=s.desktopSwimmer;
  Check(Application.isPlaying&&motor&&motor.isActiveAndEnabled&&!motor.Automated,"Desktop must be active after diving");
  var oldPosition=motor.transform.position;var oldRotation=motor.transform.rotation;var oldView=motor.view.transform.localRotation;
  var oldWheel=s.transform.position;var oldWheelRot=s.transform.rotation;
  var focusField=typeof(ReefScooterPrototype).GetField("focused",BindingFlags.Instance|BindingFlags.NonPublic);
  bool oldFocus=(bool)focusField.GetValue(s);focusField.SetValue(s,true);
  var keys=InputSystem.AddDevice<Keyboard>();var mouse=InputSystem.AddDevice<Mouse>();
  var behavior=InputSystem.settings.backgroundBehavior;InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
  Action<bool,bool,bool> input=(g,press,d)=>{InputSystem.QueueStateEvent(keys,new KeyboardState(g?new[]{Key.G}:d?new[]{Key.D}:Array.Empty<Key>()));InputSystem.QueueStateEvent(mouse,new MouseState{buttons=(ushort)(press?1:0)});InputSystem.Update();};
  try
  {
   var cc=motor.GetComponent<CharacterController>();cc.enabled=false;motor.transform.position=new Vector3(0,8,-12);cc.enabled=true;
   motor.SetViewAngles(0,0);motor.SetControl(true);motor.ClearPropulsionVelocity();
   s.transform.SetPositionAndRotation(motor.view.transform.position+Vector3.forward*1.2f,Quaternion.identity);Physics.SyncTransforms();
   input(false,false,false);Update(motor);
   input(true,false,false);Update(motor);Check(s.DesktopHeld,"G did not pick up aimed wheel");
   input(false,false,false);for(int i=0;i<30;i++)Update(motor);
   Check(!s.Powered&&s.Speed==0,"Carrying without LMB powered scooter");
   input(false,true,false);for(int i=0;i<Mathf.CeilToInt(4/Mathf.Max(.0001f,Time.deltaTime));i++)Update(motor);
   Check(s.Powered&&s.Speed>1.5f,"Held LMB did not accelerate through actual motor Update: held="+s.DesktopHeld+" powered="+s.Powered+" speed="+s.Speed+" dt="+Time.deltaTime+" cursor="+Cursor.lockState+" blocked="+ReefToolMenu.BlocksWorldInput);
   input(false,true,true);for(int i=0;i<Mathf.CeilToInt(2/Mathf.Max(.0001f,Time.deltaTime));i++)Update(motor);
   Check(s.Heading.x>.2f,"D did not steer right");
   input(false,false,false);for(int i=0;i<Mathf.CeilToInt(2/Mathf.Max(.0001f,Time.deltaTime));i++)Update(motor);
   Check(!s.Powered&&s.Speed==0&&motor.Velocity==Vector3.zero,"LMB release did not stop");
   input(true,false,false);Update(motor);Check(!s.DesktopHeld,"G did not drop");
   input(false,false,false);Update(motor);
   // Far-away G must not teleport a wheel into the player's hands.
   s.transform.position=motor.view.transform.position+Vector3.forward*10;Physics.SyncTransforms();
   input(true,false,false);Update(motor);Check(!s.DesktopHeld,"G grabbed distant wheel");
   return "PASS: real keyboard/mouse device events through DiveMotor.Update: G pickup/drop, idle carry, LMB acceleration/release, D steering, distance rejection.";
  }
  finally
  {
   s.StopImmediately();motor.ClearPropulsionVelocity();
   focusField.SetValue(s,oldFocus);
   var cc=motor.GetComponent<CharacterController>();cc.enabled=false;motor.transform.SetPositionAndRotation(oldPosition,oldRotation);motor.view.transform.localRotation=oldView;cc.enabled=true;
   s.transform.SetPositionAndRotation(oldWheel,oldWheelRot);Physics.SyncTransforms();
   InputSystem.RemoveDevice(keys);InputSystem.RemoveDevice(mouse);InputSystem.settings.backgroundBehavior=behavior;
  }
 }
}
