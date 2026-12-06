using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using Reefkeeper;
using Reefkeeper.Hands;
using Object=UnityEngine.Object;
public static class CheckToolGrabGeometry
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
    static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Geometry(ReefBrush tool)
    {
        var grab=tool.GetComponent<ReefBrushInteractable>();
        var renderers=tool.GetComponentsInChildren<MeshRenderer>().Where(r=>!r.name.Contains("outline")).ToArray();
        foreach(var r in renderers)
        {
            Need(r.enabled && !r.forceRenderingOff,"Hidden tool renderer: "+r.name);
            Need(Vector3.Distance(r.bounds.center,grab.attachTransform.position)<.65f,"Visual far from grip: "+r.name);
        }
        var handle=tool.transform.Find(tool.toolKind==CleaningToolKind.Brush?"Wooden handle":"Ergonomic file handle").GetComponent<Renderer>();
        Need(grab.colliders.Any(c=>Vector3.Distance(c.ClosestPoint(handle.bounds.center),handle.bounds.center)<.03f),"No grab collider at visible handle: "+tool.name);
        Need(grab.colliders.Any(c=>Vector3.Distance(c.ClosestPoint(tool.bristles.position),tool.bristles.position)<.04f),"Cleaning tip separated from tool: "+tool.name);
    }
    static void Hand(int index,Vector3 world,bool pinch)
    {
        var point=ReefInput.HandTrackingSpace.InverseTransformPoint(world);
        ((ReefHands.State[])typeof(ReefHands).GetField("states",F).GetValue(null))[index]=new ReefHands.State{Tracked=true,Pinch=pinch,Grab=pinch,Palm=new Pose(point,Quaternion.identity),PinchPoint=point+Vector3.forward*.05f};
        typeof(ReefHands).GetField("frame",F).SetValue(null,Time.frameCount);
    }
    public static async Task<string> Main()
    {
        Need(Application.isPlaying,"Play Mode required");
        var picker=typeof(ReefBrush).Assembly.GetType("Reefkeeper.ReefSaveSlotMenu")?.GetField("<Instance>k__BackingField",F);
        var savedPicker=picker?.GetValue(null);picker?.SetValue(null,null);
        var mode=typeof(XRInputModalityManager).GetField("s_CurrentInputMode",F).GetValue(null);
        var value=mode.GetType().GetProperty("Value");var oldMode=value.GetValue(mode);
        var roots=(Transform[])typeof(ReefInput).GetField("hands",F).GetValue(null);
        var active=roots.Select(r=>r.gameObject.activeSelf).ToArray();
        var states=(ReefHands.State[])typeof(ReefHands).GetField("states",F).GetValue(null);var savedStates=states.ToArray();
        var w=Object.FindFirstObjectByType<ReefWorkshop>();var trial=Object.FindFirstObjectByType<ReefDeskTrial>();
        bool xrWasActive=w.xrGroup.activeSelf;
        var deskPos=trial.transform.position;var deskRot=trial.transform.rotation;
        var interactors=new[]{ReefInput.BareHandInteractor(0),ReefInput.BareHandInteractor(1)};var enabled=interactors.Select(i=>i.enabled).ToArray();
        try
        {
            var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();
            for(int i=0;i<50 && opening.State!=OpeningDiveSequence.Phase.Seated && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
            opening.showSwimLesson=false;if(opening.State==OpeningDiveSequence.Phase.Seated)Need(opening.earlyAccessOpening ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(),"Dive rejected");
            for(int i=0;i<50 && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
            Need(!ReefToolMenu.BlocksWorldInput,"Input still blocked");
            w.xrGroup.SetActive(true);value.SetValue(mode,XRInputModalityManager.InputMode.TrackedHand);
            for(int h=0;h<2;h++){roots[h].gameObject.SetActive(true);interactors[h].enabled=true;}
            foreach(var tool in new[]{w.brush,w.scraper})
            {
                var grab=tool.GetComponent<ReefBrushInteractable>();var ease=grab.attachEaseInTime;grab.attachEaseInTime=0;
                try
                {
                    Geometry(tool);
                    for(int h=0;h<2;h++)for(int cycle=0;cycle<3;cycle++)
                    {
                        var interactor=interactors[h];Hand(h,grab.attachTransform.position,false);
                        Need(!grab.IsSelectableBy((IXRSelectInteractor)interactor),"Tool accepts open hand");
                        Hand(h,grab.attachTransform.position,true);
                        Need(grab.IsSelectableBy((IXRSelectInteractor)interactor),"Pinch rejected: "+tool.name);
                        var manager=grab.interactionManager;manager.SelectEnter((IXRSelectInteractor)interactor,(IXRSelectInteractable)grab);
                        Need(grab.isSelected,"Actual XRI selection failed");
                        var destination=Camera.main.transform.TransformPoint(new Vector3(h==0?-.22f:.22f,-.2f,.6f));
                        Hand(h,destination,true);
                        grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                        grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender);
                        Geometry(tool);
                        Need(Vector3.Distance(grab.attachTransform.position,destination)<.2f,"Held tool not at hand: "+tool.name+" distance="+Vector3.Distance(grab.attachTransform.position,destination));
                        Hand(h,destination,false);manager.SelectExit((IXRSelectInteractor)interactor,(IXRSelectInteractable)grab);
                        Need(!grab.isSelected,"Release failed");w.ReturnTool(tool);Geometry(tool);
                        var home=tool==w.brush?w.brushHome:w.scraperHome;
                        Need(Vector3.Distance(tool.transform.position,home.position)<.001f,"Reset missed home");
                    }
                }
                finally{grab.attachEaseInTime=ease;}
            }
            trial.transform.SetPositionAndRotation(deskPos+new Vector3(.7f,.1f,.3f),Quaternion.Euler(0,35,0)*deskRot);w.ReturnBrush();Physics.SyncTransforms();
            Geometry(w.brush);Geometry(w.scraper);
            return "PASS: both visible handles overlap grab colliders; cleaning tips aligned; actual XRI left/right pinch pickup, hand pose, release and reset (3 cycles each); renderers remain visible and within 65cm of grip; moved/rotated desk preserves alignment. Synthetic tracking, not headset hardware.";
        }
        finally
        {
            trial.transform.SetPositionAndRotation(deskPos,deskRot);w.ReturnBrush();
            value.SetValue(mode,oldMode);for(int h=0;h<2;h++){interactors[h].enabled=enabled[h];roots[h].gameObject.SetActive(active[h]);states[h]=savedStates[h];}
            w.xrGroup.SetActive(xrWasActive);typeof(ReefHands).GetField("frame",F).SetValue(null,-1);picker?.SetValue(null,savedPicker);
        }
    }
}
