using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Reefkeeper;
using Reefkeeper.Corals;
public static class CheckVinylMagnet
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,F).Invoke(o,args);
    static void Need(bool v,string s){if(!v)throw new Exception(s);}
    public static async Task<string> Main()
    {
        Need(Application.isPlaying,"Play required");
        ReefSaveSlots.Choose(ReefSaveSlots.Current);
        if(ReefToolMenu.Instance)ReefToolMenu.Instance.SetOpen(false);
        await Task.Delay(200);
        var opening=UnityEngine.Object.FindFirstObjectByType<OpeningDiveSequence>();
        for(int i=0;i<100&&opening.State==OpeningDiveSequence.Phase.Preparing;i++)await Task.Delay(100);
        if(opening.State==OpeningDiveSequence.Phase.Seated)
            Need(ReefEAWelcome.Active ? ReefEAWelcome.Active.Confirm() : opening.TryBeginDive(),"Dive blocked");
        for(int i=0;i<100&&opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
        var p=UnityEngine.Object.FindFirstObjectByType<VinylPlayer>();
        var records=p.recordRack.GetComponentsInChildren<ShopRecord>();Need(records.Length>=3,"Three records required");
        var owned=typeof(ShopRecord).GetField("owned",F);var homes=records.Select(r=>r.transform.position).ToArray();
        var rotations=records.Select(r=>r.transform.rotation).ToArray();var owners=records.Select(r=>(bool)owned.GetValue(r)).ToArray();
        var go=new GameObject("Temporary record magnet hand");var hand=go.AddComponent<ReefFeedDesktopInteractor>();hand.interactionManager=records[0].interactionManager;
        try
        {
            foreach(var r in records)owned.SetValue(r,true);
            var a=records[0];var b=records[1];
            hand.Begin(a);Need(a.isSelected,"Initial XRI grab failed");
            a.transform.SetPositionAndRotation(p.SeatPosition+p.transform.right*.15f+p.transform.up*.13f,Quaternion.Euler(37,83,12));
            Call(p,"LateUpdate");
            Need(p.Seated==a&&!a.isSelected&&!p.Playing,"Dragged tilted record did not snap before release");
            Need(!a.IsSelectableBy((IXRSelectInteractor)hand),"Same held pinch immediately regrabs snapped record");
            for(int i=0;i<75;i++)p.tonearm.StepMotion(1f/60);
            Need(p.Playing==a,"Snapped record did not start playback");
            hand.End();Call(a,"Update");
            hand.Begin(b);b.transform.position=p.SeatPosition+p.transform.up*.1f;Call(p,"LateUpdate");
            Need(p.Seated==b&&!b.isSelected&&Vector3.Distance(a.transform.position,homes[0])<.001f,"Held replacement did not return old record to rack");
            for(int i=0;i<75;i++)p.tonearm.StepMotion(1f/60);
            Need(p.Playing==b,"Replacement did not start playback");
            hand.End();Call(b,"Update");
            hand.Begin(b);Call(p,"LateUpdate");Need(b.isSelected&&!p.Seated,"Picking playing record immediately snapped it back");
            b.transform.position=p.SeatPosition+p.transform.right*.5f;Call(p,"LateUpdate");
            b.transform.position=p.SeatPosition+p.transform.up*.12f;Call(p,"LateUpdate");
            Need(p.Seated==b&&!b.isSelected,"Re-entering magnet after lifting did not snap");
            hand.End();
            // Natural release replacement path, including insufficiently centered positioning.
            a.transform.position=p.SeatPosition+p.transform.right*.16f;Call(p,"Release",a);
            Need(p.Seated==a&&Vector3.Distance(b.transform.position,homes[1])<.001f,"Loose release replacement failed");
            hand.Begin(records[2]);records[2].transform.position=p.SeatPosition+p.transform.up*.4f;Call(p,"LateUpdate");
            Need(records[2].isSelected&&p.Seated==a,"Far-above record was stolen by magnet");
            p.placementRing.gameObject.SetActive(false);ReefToolMenu.Instance.SetOpen(true);
            records[2].transform.position=p.SeatPosition;Call(p,"LateUpdate");
            Need(p.Seated==a,"Menu-owned input auto-seated record");
            hand.interactionManager.CancelInteractableSelection((IXRSelectInteractable)records[2]);hand.End();
            ReefToolMenu.Instance.SetOpen(false);
            owned.SetValue(records[2],false);Call(p,"Release",records[2]);
            Need(p.Seated==a,"Unowned record replaced purchased record");
            return "PASS: actual XRI held tilted/offset snap; same-pinch regrab blocked; automatic playback; held and released replacement return old record home; lift/re-enter works; far/menu/unowned guards. No purchase/save writes.";
        }
        finally
        {
            if(hand.hasSelection)hand.interactionManager.CancelInteractorSelection((IXRSelectInteractor)hand);hand.End();
            if(p.Seated)Call(p,"LiftRecord",p.Seated);
            for(int i=0;i<records.Length;i++){owned.SetValue(records[i],owners[i]);records[i].transform.SetPositionAndRotation(homes[i],rotations[i]);}
            p.placementRing.gameObject.SetActive(true);ReefToolMenu.Instance.SetOpen(false);
            UnityEngine.Object.Destroy(go);
        }
    }
}
