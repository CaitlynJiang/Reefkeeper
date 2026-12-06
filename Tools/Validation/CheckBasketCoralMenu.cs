using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Reefkeeper;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper.Hands;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object=UnityEngine.Object;

public static class CheckBasketCoralMenu
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Need(bool value,string message){if(!value)throw new Exception(message);}
    static void Update(object obj)=>obj.GetType().GetMethod("Update",F).Invoke(obj,null);
    public static async Task<string> Main()
    {
        Need(Application.isPlaying,"Play Mode required");
        var picker=typeof(ReefScooterCargo).Assembly.GetType("Reefkeeper.ReefSaveSlotMenu")?.GetField("<Instance>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
        var savedPicker=picker?.GetValue(null);picker?.SetValue(null,null);
        ReefBasketCoralMenu menu=null;GameObject testView=null;Camera original=null;
        Mouse mouse=null;Keyboard keyboard=null;
        var cursor=Cursor.lockState;bool visible=Cursor.visible;
        var background=InputSystem.settings.backgroundBehavior;
        try
        {
            var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();
            for(int i=0;i<50 && opening.State!=OpeningDiveSequence.Phase.Seated && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
            opening.showSwimLesson=false;
            if(opening.State==OpeningDiveSequence.Phase.Seated)Need(opening.earlyAccessOpening ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(),"Dive rejected");
            for(int i=0;i<50 && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
            Need(opening.State==OpeningDiveSequence.Phase.Swimming,"Dive not complete");
            var lid=Object.FindFirstObjectByType<ReefScooterBasketLid>();menu=lid.GetComponent<ReefBasketCoralMenu>();
            var pickup=Object.FindFirstObjectByType<ReefCoralPickup>();Need(!pickup.Held,"Test requires empty coral hand");
            var habitat=ShipwreckHabitat.Instance;var inventory=habitat?JsonUtility.ToJson(habitat.Data):null;
            original=Camera.main;original.tag="Untagged";
            testView=new GameObject("Temporary basket test camera");var cam=testView.AddComponent<Camera>();testView.tag="MainCamera";
            cam.nearClipPlane=.03f;cam.fieldOfView=65;cam.GetUniversalAdditionalCameraData().allowXRRendering=false;
            typeof(ReefScooterBasketLid).GetField("focused",F).SetValue(lid,true);
            lid.scooter.StopImmediately();
            cam.transform.position=lid.transform.position+lid.transform.forward*.65f+Vector3.up*.25f;
            cam.transform.LookAt(lid.transform.position);
            Need(!lid.RearAccessible && !lid.Toggle(),"Basket opened from driving side");
            cam.transform.position=lid.transform.position-lid.transform.forward*.65f+Vector3.up*.25f;
            cam.transform.LookAt(lid.transform.position+Vector3.up*.12f);
            PinchGate(lid);
            var closed=lid.hinge.localRotation;
            Need(lid.RearAccessible && lid.Toggle(),"Rear tab did not open UI");
            await Task.Delay(700);
            Need(menu.IsOpen && lid.IsOpen && Quaternion.Angle(closed,lid.hinge.localRotation)>100,"Open animation/UI failed");
            Need(menu.Canvas.sortingOrder<96,"Basket covers dialogue");
            Need(ReefToolMenu.BlocksWorldInput && !lid.scooter.CanGrab,"World/grip input not blocked");
            var xr=lid.scooter.swimmer;var desktop=lid.scooter.desktopSwimmer;
            var xrPosition=xr.transform.position;var desktopPosition=desktop.transform.position;
            xr.MovePropelled(Vector3.forward*3,.05f);desktop.MovePropelled(Vector3.forward*3,.05f);
            desktop.Tick(Vector3.forward,true,false,.05f);
            Need(xr.transform.position==xrPosition && desktop.transform.position==desktopPosition && xr.Velocity==Vector3.zero && desktop.Velocity==Vector3.zero,"Open UI allowed movement");
            Need(!menu.Take(-1),"Invalid choice accepted");
            Canvas.ForceUpdateCanvases();Capture(cam);
            var first=menu.Canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>().First();
            var target=first.rectTransform.position;
            Need(menu.Hit(new Ray(cam.transform.position,(target-cam.transform.position).normalized))==0,"First coral sticker not clickable");
            var buttons=(System.Collections.Generic.List<(RectTransform,Action,Color)>)typeof(ReefBasketCoralMenu).GetField("buttons",F).GetValue(menu);
            buttons[0].Item2();
            Need(!menu.IsOpen && !lid.IsOpen && menu.LastTaken,"Grid button callback did not dispense/close");
            var taken=menu.LastTaken;
            Need(!taken.gameObject.activeSelf && !menu.cargo.coralDock.Occupant,"Coral appeared before lid closed");
            Need(!menu.Take(0),"Duplicate click dispensed twice");
            await Task.Delay(650);
            Need(!pickup.Held && !taken.isSelected && menu.cargo.coralDock.Occupant==taken,"Coral did not appear on left dock");
            Need(Quaternion.Angle(closed,lid.hinge.localRotation)<.1f,"Lid did not close");
            if(habitat)Need(JsonUtility.ToJson(habitat.Data)==inventory,"Mock changed saved inventory");
            Need(menu.cargo.coralDock.GetComponent<ReefCoralNet>().IsVisible,"Docked coral net missing");
            await CheckCargo(menu,pickup,taken,cam);
            await Task.Delay(150);
            Need(lid.Toggle(),"Basket could not reopen");
            menu.Close();Need(!menu.IsOpen && !lid.IsOpen,"Close did not release modal");
            await Task.Delay(350);
            Need(!ReefBasketCoralMenu.BlocksInput,"Movement lock leaked after close");
            return "PASS: double hook release/regrab, coral net, basket replacement/return, fertilizer hook snap, moving anchors and inventory unchanged";
        }
        finally
        {
            if(menu)menu.Close();
            if(mouse!=null)InputSystem.RemoveDevice(mouse);if(keyboard!=null)InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior=background;
            if(testView)Object.Destroy(testView);if(original)original.tag="MainCamera";
            picker?.SetValue(null,savedPicker);Cursor.lockState=cursor;Cursor.visible=visible;
        }
    }
    static void At(UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable item,Vector3 point)
    {
        var attach=item.attachTransform?item.attachTransform:item.transform;
        item.transform.position+=point-attach.position;
        var body=item.GetComponent<Rigidbody>();body.position=item.transform.position;body.rotation=item.transform.rotation;
    }
    static async Task CheckCargo(ReefBasketCoralMenu menu,ReefCoralPickup pickup,ReefCoralFragment coral,Camera cam)
    {
        var cargo=menu.cargo;var left=cargo.coralDock;var right=cargo.fertilizerDock;
        var root=cargo.transform;var position=root.position;var rotation=root.rotation;
        // This Editor scene has the desktop slot disabled when XR simulation is off.
        // Enable the real XRI test interactor; headset hands use their own interactors.
        pickup.hand.enabled=true;
        var refill=Object.FindFirstObjectByType<ReefFeedRefill>();refill.OfferFirstGift();var feed=refill.dispenser;
        var pellets=feed.PelletsRemaining;var refills=refill.RefillCount;
        Need(root.GetComponentsInChildren<ReefToolDock>().Length==2,"Cleaning tool docks lost");
        Need(!right.Store(coral) && !left.Store(feed),"Dock accepts wrong item kind");
        pickup.Give(coral);
        Need(coral.isSelected && !left.Occupant && !coral.CargoDock,"XRI grab failed to detach coral");
        await Task.Delay(300);
        Need(!left.Store(coral),"Dock stole held coral");
        At(coral,left.snapTarget.position);pickup.hand.EndManualInteraction();
        Need(left.Occupant==coral && !pickup.Held && !coral.isSelected,"Natural XRI release did not dock");
        await Task.Delay(300);Need(!coral.isSelected && left.Occupant==coral,"Pending regrab undid dock");
        pickup.Give(coral);At(coral,left.transform.position+Vector3.up*.5f);pickup.DropHeld();
        Need(coral && coral.gameObject.activeSelf && !left.Occupant,"Far release deleted/docked coral");
        At(coral,left.snapTarget.position);Need(ReefCargoDock.TryStoreReleased(coral),"Nearby released coral did not snap");
        Need(menu.lid.Toggle(),"Cannot reopen for replacement");await Task.Delay(500);
        Need(menu.Take(1),"Replacement selection rejected");
        Need(left.Occupant==coral,"Old coral retired before new ready");
        await Task.Delay(650);var replacement=menu.LastTaken;
        Need(!coral && replacement && left.Occupant==replacement,"Replacement left duplicate or lost new coral");
        feed.GrabDesktop();Need(feed.isSelected,"Actual fertilizer desktop XRI grab failed");
        At(feed,right.snapTarget.position);feed.ReleaseDesktop();
        Need(right.Occupant==feed && !feed.Held,"Fertilizer release did not dock");
        Need(feed.PelletsRemaining==pellets && refill.RefillCount==refills,"Cargo refilled fertilizer");
        await CheckMountedCargoContacts(root, replacement, feed);
        var local=root.InverseTransformPoint(replacement.transform.position);var localFeed=root.InverseTransformPoint(feed.transform.position);
        root.SetPositionAndRotation(position+Vector3.up*.23f,Quaternion.Euler(0,35,0)*rotation);
        await Task.Delay(160);
        Need(Vector3.Distance(root.InverseTransformPoint(replacement.transform.position),local)<.005f && Vector3.Distance(root.InverseTransformPoint(feed.transform.position),localFeed)<.005f,"Cargo did not follow scooter");
        root.SetPositionAndRotation(position,rotation);await Task.Delay(100);
        cam.transform.position=root.TransformPoint(new Vector3(.95f,.58f,-1.55f));cam.transform.LookAt(root.TransformPoint(new Vector3(0,.02f,.04f)));
        CaptureCargo(cam);
        feed.GrabDesktop();Need(!right.Occupant && !feed.CargoDock && feed.Held,"Fertilizer could not be taken back");
        At(feed,right.snapTarget.position);feed.ReleaseDesktop();
        refill.SeatInitially();await Task.Delay(100);
        Need(!right.Occupant && Vector3.Distance(feed.transform.position,refill.RestPosition)<.002f,"Refill and cargo fight over fertilizer");
        pickup.Give(replacement);At(replacement,cargo.basketReturn.position);pickup.hand.EndManualInteraction();
        Need(!pickup.Held && !replacement.gameObject.activeSelf && !left.Occupant,"Basket return failed");
        await Task.Delay(300);Need(!replacement,"Returned object survived");
        cam.transform.position=menu.lid.transform.position-menu.lid.transform.forward*.65f+Vector3.up*.25f;
        cam.transform.LookAt(menu.lid.transform.position+Vector3.up*.12f);
    }
    static async Task CheckMountedCargoContacts(Transform scooter, ReefCoralFragment coral, ReefFeedDispenser fertilizer)
    {
        var original = scooter.position;
        var probe = new GameObject("Mounted cargo collision probe");
        try
        {
            scooter.position = new Vector3(400, 8, 400);
            await Task.Delay(150);
            var controller = probe.AddComponent<CharacterController>();
            controller.radius = .08f;
            controller.height = .30f;
            controller.stepOffset = 0;
            controller.minMoveDistance = 0;
            foreach (var item in new Transform[] { coral.transform, fertilizer.transform })
            {
                foreach (var collider in item.GetComponentsInChildren<Collider>(true))
                    Need(collider.excludeLayers.value == -1 && collider.includeLayers.value == 0, "Mounted contact override missing on " + collider.name);
                Physics.SyncTransforms();
                var target = item.GetComponentInChildren<Collider>().bounds.center;
                controller.enabled = false;
                probe.transform.position = target - Vector3.forward;
                controller.enabled = true;
                Physics.SyncTransforms();
                controller.Move(Vector3.forward * 2);
                Need(Vector3.Distance(probe.transform.position, target + Vector3.forward) < .01f, "Mounted cargo obstructed player capsule: " + item.name);
            }
        }
        finally
        {
            scooter.position = original;
            Object.DestroyImmediate(probe);
            await Task.Delay(100);
        }
    }
    static void CaptureCargo(Camera cam)
    {
        Directory.CreateDirectory("../artifacts/scooter-cargo");
        var rt=RenderTexture.GetTemporary(1280,960,24);var old=RenderTexture.active;var t=new Texture2D(1280,960,TextureFormat.RGB24,false);
        try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;t.ReadPixels(new Rect(0,0,1280,960),0,0);t.Apply();File.WriteAllBytes("../artifacts/scooter-cargo/preview.png",t.EncodeToPNG());}
        finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.Destroy(t);}
    }
    static void Capture(Camera cam)
    {
        Directory.CreateDirectory("../artifacts/basket-menu");
        var rt=RenderTexture.GetTemporary(1280,960,24);var old=RenderTexture.active;
        var texture=new Texture2D(1280,960,TextureFormat.RGB24,false);
        try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1280,960),0,0);texture.Apply();File.WriteAllBytes("../artifacts/basket-menu/preview.png",texture.EncodeToPNG());}
        finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.Destroy(texture);}
    }
    static void PinchGate(ReefScooterBasketLid lid)
    {
        var mode=typeof(XRInputModalityManager).GetField("s_CurrentInputMode",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        var value=mode.GetType().GetProperty("Value");var oldMode=value.GetValue(mode);
        var states=(ReefHands.State[])typeof(ReefHands).GetField("states",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        var frame=typeof(ReefHands).GetField("frame",BindingFlags.Static|BindingFlags.NonPublic);
        var saved=states[0];var savedFrame=frame.GetValue(null);var hand=ReefInput.BareHandInteractor(0);
        bool wasActive=hand.transform.parent.gameObject.activeSelf;
        try
        {
            value.SetValue(mode,XRInputModalityManager.InputMode.TrackedHand);hand.transform.parent.gameObject.SetActive(true);
            var point=ReefInput.HandTrackingSpace.InverseTransformPoint(lid.tab.bounds.center);
            states[0]=new ReefHands.State{Tracked=true,Pinch=true,Grab=true,Palm=new Pose(point,Quaternion.identity)};frame.SetValue(null,Time.frameCount);
            Need(lid.IsSelectableBy((IXRSelectInteractor)hand),"Rear near-pinch rejected");
            states[0].Pinch=false;states[0].Fist=true;Need(!lid.IsSelectableBy((IXRSelectInteractor)hand),"Fist opened basket");
            states[0].Pinch=true;states[0].Palm=new Pose(point+Vector3.right,Quaternion.identity);Need(!lid.IsSelectableBy((IXRSelectInteractor)hand),"Far pinch opened basket");
        }
        finally{states[0]=saved;frame.SetValue(null,savedFrame);value.SetValue(mode,oldMode);hand.transform.parent.gameObject.SetActive(wasActive);}
    }
}
