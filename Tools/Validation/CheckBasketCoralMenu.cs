using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Reefkeeper;
using Reefkeeper.Corals;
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
        ShipwreckHabitat isolatedHabitat=null;string previousKey=null,testPref=null;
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
            var habitat=ShipwreckHabitat.Instance;
            if(habitat)
            {
                isolatedHabitat=habitat;previousKey=habitat.saveKey;
                habitat.saveKey="Reefkeeper.Validation.Basket."+Guid.NewGuid().ToString("N");
                testPref=ReefSaveSlots.Key(habitat.saveKey);habitat.ReloadSave();
            }
            var inventory=habitat?JsonUtility.ToJson(habitat.Data):null;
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
            Need(!menu.TakeGrown(-1) && !menu.TakeSeed(-1),"Invalid choice accepted");
            Canvas.ForceUpdateCanvases();Capture(cam);
            var buttons=(System.Collections.Generic.List<(RectTransform,Action,Color)>)typeof(ReefBasketCoralMenu).GetField("buttons",F).GetValue(menu);
            // An empty basket shows one empty-state card and only the close button.
            Need(buttons.Count==1 && menu.StockedCount==0,"Empty basket showed coral cells ("+buttons.Count+" buttons)");
            var target=buttons[0].Item1.position;
            Need(menu.Hit(new Ray(cam.transform.position,(target-cam.transform.position).normalized))==0,"Close button not clickable");
            Need(menu.IsOpen && lid.IsOpen && !menu.TakeGrown(0) && !menu.TakeSeed(0) && !menu.cargo.Capsule,"Empty basket issued stock or closed");
            Need(!menu.Canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>().Any(),"Empty basket showed stickers");
            Need(menu.Canvas.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text=="The basket is empty."),"Empty-state card missing");
            menu.Close();
            await Task.Delay(650);
            Need(Quaternion.Angle(closed,lid.hinge.localRotation)<.1f,"Lid did not close");
            if(habitat)Need(JsonUtility.ToJson(habitat.Data)==inventory,"Selecting empty stock changed inventory");
            var taken=Object.FindObjectsByType<ReefCoralFragment>(FindObjectsSortMode.None).First(f=>f.purchaseAllowed!=null);
            var wallet=Object.FindFirstObjectByType<ReefScallopReward>();
            wallet.Award(CoralRules.Price(taken.name),taken.transform.position);
            pickup.hand.enabled=true;pickup.Give(taken);
            Need(pickup.Held==taken && taken.purchaseAllowed==null,"Shop did not sell the selected seedling");
            At(taken,menu.cargo.coralDock.snapTarget.position);pickup.hand.EndManualInteraction();
            await Task.Delay(100);
            Need(menu.cargo.coralDock.Occupant==taken && menu.cargo.coralDock.GetComponent<ReefCoralNet>().IsVisible,"Purchased seed missing from hook or sling");
            await CheckCargo(menu,pickup,taken,cam);
            await CheckSeedlingStorage(menu,pickup,taken,habitat,lid);
            await Task.Delay(150);
            Need(lid.Toggle(),"Basket could not reopen");
            menu.Close();Need(!menu.IsOpen && !lid.IsOpen,"Close did not release modal");
            await Task.Delay(350);
            Need(!ReefBasketCoralMenu.BlocksInput,"Movement lock leaked after close");
            return "PASS: empty basket shows only the empty card, seedling stored over the basket mouth persists across reload and comes back free beside the basket, genuine shop seed in net, left and right magnetic holds, removal/re-arm, deliberate release, G priority, moving anchors and collision filtering";
        }
        finally
        {
            if(menu)menu.Close();
            if(mouse!=null)InputSystem.RemoveDevice(mouse);if(keyboard!=null)InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior=background;
            if(testView)Object.Destroy(testView);if(original)original.tag="MainCamera";
            if(isolatedHabitat){isolatedHabitat.saveKey=previousKey;isolatedHabitat.ReloadSave();PlayerPrefs.DeleteKey(testPref);}
            picker?.SetValue(null,savedPicker);Cursor.lockState=cursor;Cursor.visible=visible;
        }
    }
    // Letting a paid seedling go over the basket mouth stores it in the save; taking it back
    // spawns a free seedling beside the basket (never on a hook) once the lid has closed.
    static async Task CheckSeedlingStorage(ReefBasketCoralMenu menu,ReefCoralPickup pickup,ReefCoralFragment coral,ShipwreckHabitat habitat,ReefScooterBasketLid lid)
    {
        var cargo=menu.cargo;var mouth=cargo.Mouth;
        Need(mouth,"Basket mouth not found");
        // Between the mouth and a hook, the nearer one wins: a release at a hook still hooks.
        Need(Vector3.Distance(mouth.position,cargo.coralDock.Hook.position)>cargo.depositRadius*.5f &&
             Vector3.Distance(mouth.position,cargo.fertilizerDock.Hook.position)>cargo.depositRadius*.5f,
            "Basket mouth sits on a side hook");
        int species=habitat.SpeciesOf(coral.gameObject);Need(species>=0,"Shop seedling species unknown: "+coral.name);
        int before=habitat.Seedlings(species);
        pickup.Give(coral);await Task.Delay(100);Need(pickup.Held==coral,"Seedling not in hand");
        At(coral,mouth.position);pickup.hand.EndManualInteraction();
        await Task.Delay(100);
        Need(!coral && !pickup.Held && habitat.Seedlings(species)==before+1,"Seedling released over the basket was not stored");
        habitat.ReloadSave();
        Need(habitat.Seedlings(species)==before+1,"Stored seedling lost on save reload");
        await Task.Delay(300);
        Need(lid.Toggle(),"Basket did not open with a stored seedling");
        await Task.Delay(100);
        Need(menu.StockedCount>=1,"Stored seedling not listed");
        Need(menu.TakeSeed(species),"Basket refused the stored seedling");
        Need(!menu.IsOpen,"Taking a seedling left the grid open");
        for(int i=0;i<40 && habitat.Seedlings(species)!=before;i++)await Task.Delay(50);
        Need(lid.IsClosed && habitat.Seedlings(species)==before,"Seedling not taken after the lid closed");
        var spawned=Object.FindObjectsByType<ReefCoralFragment>(FindObjectsSortMode.None)
            .Where(f=>habitat.SpeciesOf(f.gameObject)==species && f.purchaseAllowed==null && !f.CargoDock)
            .OrderBy(f=>Vector3.Distance(f.transform.position,mouth.position)).FirstOrDefault();
        Need(spawned && Vector3.Distance(spawned.transform.position,mouth.position)<.5f,"Seedling did not appear beside the basket");
        Need(spawned.pinchToHold && spawned.leaveWhereReleased && !pickup.Held,"Spawned seedling should be free and pinch-held");
        spawned.gameObject.SetActive(false);Object.Destroy(spawned.gameObject);
        await Task.Delay(300);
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
        Need(left.Accepts(feed) && right.Accepts(coral) && !left.Store(feed),"Shared hooks must accept both types and protect occupied slots");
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
        feed.GrabDesktop();Need(feed.isSelected,"Actual fertilizer desktop XRI grab failed");
        await HoldAtHook(feed,right,cam);
        Need(right.Occupant==feed && !feed.Held && left.Occupant==coral,"Auto-docking disturbed occupied hook");
        Need(feed.PelletsRemaining==pellets && refill.RefillCount==refills,"Cargo refilled fertilizer");
        await CheckMountedCargoContacts(root, coral, feed);
        var local=root.InverseTransformPoint(coral.transform.position);var localFeed=root.InverseTransformPoint(feed.transform.position);
        root.SetPositionAndRotation(position+Vector3.up*.23f,Quaternion.Euler(0,35,0)*rotation);
        await Task.Delay(160);
        Need(Vector3.Distance(root.InverseTransformPoint(coral.transform.position),local)<.005f && Vector3.Distance(root.InverseTransformPoint(feed.transform.position),localFeed)<.005f,"Cargo did not follow scooter");
        root.SetPositionAndRotation(position,rotation);await Task.Delay(100);
        cam.transform.position=root.TransformPoint(new Vector3(.95f,.58f,-1.55f));cam.transform.LookAt(root.TransformPoint(new Vector3(0,.02f,.04f)));
        CaptureCargo(cam);
        feed.GrabDesktop();Need(!right.Occupant && !feed.CargoDock && feed.Held,"Fertilizer could not be taken back");
        At(feed,right.snapTarget.position);feed.ReleaseDesktop();
        refill.SeatInitially();await Task.Delay(100);
        Need(!right.Occupant && Vector3.Distance(feed.transform.position,refill.RestPosition)<.002f,"Refill and cargo fight over fertilizer");
        pickup.Give(coral);At(coral,left.transform.position+Vector3.up);pickup.DropHeld();
        Need(!pickup.Held && coral && !left.Occupant,"Purchased nursery seed did not detach");
        feed.GrabDesktop();await HoldAtHook(feed,left,cam);
        feed.GrabDesktop();await Task.Delay(450);
        Need(feed.Held && !left.Occupant,"Previously docked fertilizer snapped back before the hand could withdraw");
        cam.transform.position+=Vector3.up;await Task.Delay(250);
        await HoldAtHook(feed,left,cam);
        Need(left.Occupant==feed && !right.Occupant,"Left hook did not re-arm after withdrawing");
        feed.GrabDesktop();At(feed,right.snapTarget.position);feed.ReleaseDesktop();
        Need(right.Occupant==feed && !left.Occupant,"Release failed to switch directly to the opposite hook");
        CheckKeyboardPickup(menu.lid.scooter,right,feed,cam);
        cam.transform.position=menu.lid.transform.position-menu.lid.transform.forward*.65f+Vector3.up*.25f;
        cam.transform.LookAt(menu.lid.transform.position+Vector3.up*.12f);
    }
    static void CheckKeyboardPickup(ReefScooterPrototype scooter,ReefCargoDock hook,ReefFeedDispenser feed,Camera camera)
    {
        var motor=scooter.desktopSwimmer;
        var previousView=motor.view;
        var previousLock=Cursor.lockState;
        bool automated=feed.Automated;
        var previousSettings=InputSystem.settings;
        var testSettings=Object.Instantiate(previousSettings);
        InputSystem.settings=testSettings;
        var previousKeys=Keyboard.current;
        var keys=InputSystem.AddDevice<Keyboard>();
        var update=typeof(InputSystem).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Static,null,new[]{typeof(InputUpdateType)},null);
        Action<KeyboardState> keyState=state=>{
            InputSystem.QueueStateEvent(keys,state);
            update.Invoke(null,new object[]{InputUpdateType.Dynamic});
        };
        var pickupTest=typeof(ReefScooterPrototype).GetMethod("CanDesktopPickup",F);
        try
        {
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.EnableDevice(keys);keys.MakeCurrent();
            var center=feed.colliders[0].bounds.center;
            camera.transform.position=center+(center-scooter.transform.position).normalized*.60f;
            camera.transform.LookAt(center);
            motor.view=camera;
            feed.Automated=true;
            Cursor.lockState=CursorLockMode.Locked;
            Physics.SyncTransforms();
            Need((bool)typeof(ReefFeedDispenser).GetMethod("Aimed",F).Invoke(feed,new object[]{camera}),"G test is not aimed at the hanging box");
            Need(!(bool)pickupTest.Invoke(scooter,new object[]{camera}),"Scooter still claims G aimed at the hanging box");
            keyState(new KeyboardState());
            Need(!keys.gKey.wasPressedThisFrame,"G must start up");
            keyState(new KeyboardState(Key.G));
            Need(keys.gKey.wasPressedThisFrame,"Synthetic G key did not reach the Play Mode input loop");
            scooter.DriveDesktop(.016f);
            Update(feed);
            Need(feed.DesktopHeld && !scooter.DesktopHeld && !hook.Occupant,"G pickup state: feed="+feed.DesktopHeld+
                ", scooter="+scooter.DesktopHeld+", mounted="+(bool)hook.Occupant+", G="+Keyboard.current.gKey.wasPressedThisFrame+
                ", center="+Object.FindFirstObjectByType<ReefCoralPickup>().CenterAimMode+", focused="+typeof(ReefFeedDispenser).GetField("focused",F).GetValue(feed));
            keyState(new KeyboardState());
            feed.ReleaseDesktop();
        }
        finally
        {
            InputSystem.RemoveDevice(keys);
            if(previousKeys!=null)previousKeys.MakeCurrent();
            InputSystem.settings=previousSettings;Object.Destroy(testSettings);
            Cursor.lockState=previousLock;motor.view=previousView;feed.Automated=automated;
        }
    }
    static async Task HoldAtHook(ReefFeedDispenser feed,ReefCargoDock hook,Camera camera)
    {
        Need(feed.DesktopHeld,"Hold test needs a real XRI selection");
        camera.transform.position=hook.snapTarget.position-camera.transform.rotation*new Vector3(.23f,-.23f,.48f);
        for(int frame=0;frame<55 && hook.Occupant!=feed;frame++)await Task.Delay(40);
        Need(hook.Occupant==feed && !feed.Held,"Held fertilizer did not automatically snap to "+hook.name+
            "; grip distance="+Vector3.Distance(feed.attachTransform.position,hook.snapTarget.position));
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
