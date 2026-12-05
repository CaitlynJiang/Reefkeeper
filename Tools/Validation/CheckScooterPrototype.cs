using System;
using System.Reflection;
using UnityEngine;
using Reefkeeper;
using Reefkeeper.Hands;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

// Run with Unity Pipeline in Play mode after entering the water. No save or scene writes.
public static class CheckScooterPrototype
{
    static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    static void Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

    public static string Prepare()
    {
        var workshop=Object.FindFirstObjectByType<ReefWorkshop>();
        workshop.desktopPlayer.SetActive(false); workshop.xrGroup.SetActive(true);
        var s=Object.FindFirstObjectByType<ReefScooterPrototype>();
        s.swimmer.enabled=true;s.swimmer.Automated=false;
        return "XR enabled for this test run only.";
    }

    public static string CheckInteractorWiring()
    {
        var s=Object.FindFirstObjectByType<ReefScooterPrototype>();
        Check(!ReefInput.HandsMode,"Controller simulator required for this wiring check");
        var l=ReefInput.DeviceRoot(0);var r=ReefInput.DeviceRoot(1);
        Check(l&&r,"Live controller roots missing");
        var li=l.GetComponentInChildren<NearFarInteractor>(true);var ri=r.GetComponentInChildren<NearFarInteractor>(true);
        Check(li&&ri,"NearFar interactors missing");
        var lp=l.position;var rp=r.position;
        try
        {
            l.position=s.leftGrip.transform.position;r.position=s.rightGrip.transform.position;
            Check(s.leftGrip.IsSelectableBy((IXRSelectInteractor)li),"Left grip rejected the real left interactor: "+li.handedness);
            Check(s.rightGrip.IsSelectableBy((IXRSelectInteractor)ri),"Right grip rejected the real right interactor: "+ri.handedness);
            Check(!s.leftGrip.IsSelectableBy((IXRSelectInteractor)ri),"Wrong hand accepted");
            l.position+=Vector3.back*2;
            Check(!s.leftGrip.IsSelectableBy((IXRSelectInteractor)li),"Remote ray can grab scooter");
            l.position=s.leftGrip.transform.position;
            var manager=s.leftGrip.interactionManager;
            manager.SelectEnter((IXRSelectInteractor)li,s.leftGrip);
            manager.SelectEnter((IXRSelectInteractor)ri,s.rightGrip);
            Check(s.leftGrip.Held&&s.rightGrip.Held,"XRI simultaneous selection failed");
            Check(s.leftGrip.Read(out _)&&s.rightGrip.Read(out _),"Selected grip read failed");
            Check(s.leftGrip.PowerGrip&&s.rightGrip.PowerGrip,"Controller grip power rejected");
            s.leftGrip.Release();s.rightGrip.Release();
            Check(!li.hasSelection&&!ri.hasSelection,"XRI selections were not cleared");
            return "PASS: real left/right NearFarInteractor wiring, simultaneous XRI selection, wrong-hand/far rejection and selection cleanup.";
        }
        finally { s.leftGrip.Release();s.rightGrip.Release();l.position=lp;r.position=rp; }
    }

    public static string Main()
    {
        Check(Application.isPlaying, "Enter Play mode first.");
        // Pinch may overlap with curl detection; carry must win even in this ambiguous case.
        Check(!ReefScooterGrip.IsPowerGesture(new ReefHands.State { Tracked=true, Pinch=true, Fist=true }), "Pinch powered the scooter");
        Check(ReefScooterGrip.IsPowerGesture(new ReefHands.State { Tracked=true, Fist=true }), "Fist failed");
        Check(!ReefScooterGrip.IsPowerGesture(new ReefHands.State { Fist=true }), "Lost tracking retained thrust");
        foreach (int hz in new[] { 50, 72, 90, 120 })
        {
            Vector3 velocity = Vector3.zero;
            float dt = 1f / hz;
            for (int i=0;i<hz*4;i++)
            {
                var next = ReefScooterPrototype.NextVelocity(velocity, Vector3.forward, true, dt, 1.6f, .65f, 3);
                Check((next-velocity).magnitude <= .65f*dt+.00001f, "Acceleration jump"); velocity=next;
            }
            Check(Mathf.Abs(velocity.magnitude-1.6f)<.001f, "Cruise cap at "+hz);
            for(int i=0;i<hz;i++) velocity=ReefScooterPrototype.NextVelocity(velocity,Vector3.forward,false,dt,1.6f,.65f,3);
            Check(velocity==Vector3.zero,"Did not stop at "+hz);
        }
        Check(ReefScooterPrototype.DesiredHeading(Quaternion.Euler(0,0,-45),30,45,5,40).x>.4f,"Clockwise turn is not right");
        Check(ReefScooterPrototype.DesiredHeading(Quaternion.Euler(0,0,45),30,45,5,40).x<-.4f,"Counter-clockwise turn is not left");
        Check(ReefScooterPrototype.DesiredHeading(Quaternion.Euler(0,45,0),30,45,5,40).x>.6f,"Wheel facing ignored");
        Check(Mathf.Abs(ReefScooterPrototype.DesiredHeading(Quaternion.Euler(-80,0,0),30,45,5,40).y)<=Mathf.Sin(40*Mathf.Deg2Rad)+.001f,"Pitch clamp");
        Check(Quaternion.Angle(ReefScooterPrototype.TwoHandRotation(Vector3.zero,Vector3.forward,Quaternion.identity),Quaternion.identity)<.01f,"Coincident grips unstable");

        var s=Object.FindFirstObjectByType<ReefScooterPrototype>();
        var motor=s.swimmer;
        bool oldFocus=Field<bool>(s,"focused");
        Check(motor.isActiveAndEnabled && !motor.Automated,"XR swimmer must be active after diving (F2 if needed)");
        var rig=motor.transform; var view=motor.view.transform;
        Vector3 oldRig=rig.position,oldWheel=s.transform.position;
        Quaternion oldRotation=s.transform.rotation,oldRigRotation=rig.rotation;
        var left=new GameObject("Test left hand").transform; var right=new GameObject("Test right hand").transform;
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name="Test obstruction"; wall.SetActive(false);
        float cruise=0,drift=0;
        try
        {
            Call(s,"OnApplicationFocus",true); // Synthetic background-editor test only.
            var capsule=motor.GetComponent<CharacterController>();
            capsule.enabled=false; rig.position+=new Vector3(0,8,-12)-view.position; capsule.enabled=true;
            motor.ClearPropulsionVelocity(); Physics.SyncTransforms();
            s.transform.SetPositionAndRotation(view.position+Vector3.forward*.65f+Vector3.down*.15f,Quaternion.identity);
            left.SetParent(view.parent,true);right.SetParent(view.parent,true);
            left.SetPositionAndRotation(s.leftGrip.transform.position,Quaternion.identity);
            right.SetPositionAndRotation(s.rightGrip.transform.position,Quaternion.identity);
            s.previewHands=true;s.previewLeft=left;s.previewRight=right;s.previewFists=false;
            s.previewLeftHeld=s.previewRightHeld=true;
            for(int i=0;i<45;i++)s.Drive(1f/90);
            Check(s.Speed==0&&!s.Powered,"Two pinches generated thrust");
            s.previewFists=true;s.previewRightHeld=false;
            for(int i=0;i<45;i++)s.Drive(1f/90);
            Check(s.Speed==0&&!s.Powered,"One fist generated thrust");
            s.previewRightHeld=true;
            for(int i=0;i<9;i++)s.Drive(1f/90);
            Check(!s.Powered,"Safety dwell bypassed");
            for(int i=0;i<36;i++)s.Drive(1f/90);
            Check(s.Speed>.1f&&s.Speed<.3f,"Slow-start acceleration was lost (especially at 90Hz)");
            for(int i=0;i<300;i++)s.Drive(1f/90);
            cruise=s.Speed;Check(Mathf.Abs(cruise-1.6f)<.01f,"Actual motor did not reach cruise");
            Check(Quaternion.Angle(rig.rotation,oldRigRotation)<.001f,"Propulsion rotated player view");

            // Release one hand: keep carrying, lose thrust, stop within a second.
            s.previewRightHeld=false;
            for(int i=0;i<90;i++)s.Drive(1f/90);
            Check(s.Speed==0&&!s.Powered,"One-hand release did not stop player");
            // Re-grip and release both; the machine gets its own small bounded drift.
            s.previewRightHeld=true;
            for(int i=0;i<300;i++)s.Drive(1f/90);
            s.previewLeftHeld=s.previewRightHeld=false;
            s.Drive(1f/90);
            var release=s.transform.position;
            var headAtRelease=view.position;
            for(int i=0;i<180;i++) { s.Drive(1f/90); Call(s,"LateUpdate"); }
            drift=Vector3.Distance(release,s.transform.position);
            Check(s.Speed==0&&motor.Velocity==Vector3.zero,"Release body still moving");
            Check(drift>0&&drift<=s.maxDriftDistance+.001f,"Wheel drift unbounded");
            Check(drift>Vector3.Distance(headAtRelease,view.position),"Wheel did not drift slightly beyond player");
            Check(ReefScooterPrototype.Active==null,"Stale input owner");

            // Existing player capsule must stop against solids, independently of scooter visual movement.
            wall.SetActive(true);wall.transform.position=view.position+Vector3.forward*.8f;
            wall.transform.localScale=new Vector3(8,8,.1f);Physics.SyncTransforms();
            float limit=wall.transform.position.z-.05f;
            for(int i=0;i<120;i++)motor.MovePropelled(Vector3.forward*1.6f,1f/90);
            Check(view.position.z<limit,"Scooter bypassed player collision");
            // Focus loss releases all ownership and speed immediately.
            s.previewLeftHeld=s.previewRightHeld=true;s.Drive(.03f);
            Call(s,"OnApplicationFocus",false);
            Check(!s.Powered&&s.Speed==0&&motor.Velocity==Vector3.zero&&ReefScooterPrototype.Active==null,"Focus loss retained propulsion");
            Call(s,"OnApplicationFocus",true);
            return "PASS: pinch/curl priority, one/two-hand gating, dwell, 50/72/90/120Hz acceleration, cruise "+cruise.ToString("F2")+
                " m/s, release stop, bounded wheel drift "+drift.ToString("F2")+" m, steering sign/pitch, no forced camera rotation, collision, focus cleanup.";
        }
        finally
        {
            Call(s,"OnApplicationFocus",oldFocus);
            s.StopImmediately();s.previewHands=s.previewFists=s.previewLeftHeld=s.previewRightHeld=false;s.previewLeft=s.previewRight=null;
            var capsule=motor.GetComponent<CharacterController>();capsule.enabled=false;rig.SetPositionAndRotation(oldRig,oldRigRotation);capsule.enabled=true;
            s.transform.SetPositionAndRotation(oldWheel,oldRotation);motor.ClearPropulsionVelocity();
            Object.DestroyImmediate(left.gameObject);Object.DestroyImmediate(right.gameObject);Object.DestroyImmediate(wall);Physics.SyncTransforms();
        }
    }
}
