using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Reefkeeper;
using Reefkeeper.Editor;
using Object=UnityEngine.Object;
public static class CheckDeskToolHomes
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    public static string Main()
    {
        Need(Application.isPlaying,"Play mode required");
        var trial=Object.FindFirstObjectByType<ReefDeskTrial>();var w=trial.workshop;var root=trial.transform;
        var savedPosition=root.position;var savedRotation=root.rotation;
        var picker=typeof(ReefSaveSlotMenu).GetField("<Instance>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
        var savedPicker=picker.GetValue(null);picker.SetValue(null,null);
        try
        {
            Need(w.brushHome==trial.brushHome && w.scraperHome==trial.scraperHome,"Workshop references disagree with new desk");
            CheckPose(w.brush,trial.brushHome);CheckPose(w.scraper,trial.scraperHome);
            trial.enabled=false;
            Need(w.brushHome==trial.brushHome && w.scraperHome==trial.scraperHome,"Disabling trial switched back to old table");
            trial.enabled=true;
            root.SetPositionAndRotation(savedPosition+new Vector3(1.2f,.3f,-.8f),Quaternion.Euler(0,15,0)*savedRotation);
            Physics.SyncTransforms();
            CheckPose(w.brush,trial.brushHome);CheckPose(w.scraper,trial.scraperHome);
            var buttons=Object.FindObjectsByType<ReefToolResetButton>(FindObjectsSortMode.None).Where(b=>b.workshop==w).ToArray();
            Need(buttons.Length>=2,"Expected old/new Reset buttons");
            foreach(var reset in buttons)
            {
                foreach(var p in reset.resetSamples)if(p)p.ApplyStroke(100,p.RequiredTool);
                w.brush.transform.position+=Vector3.up*2;w.scraper.transform.position+=Vector3.right*2;
                var focus=typeof(ReefToolResetButton).GetField("focused",F);var saved=focus.GetValue(reset);
                typeof(ReefToolResetButton).GetField("nextPress",F).SetValue(reset,0f);
                try{focus.SetValue(reset,true);Need(reset.Press(),"Reset rejected");}finally{focus.SetValue(reset,saved);}
                CheckPose(w.brush,trial.brushHome);CheckPose(w.scraper,trial.scraperHome);
                foreach(var p in reset.resetSamples)if(p)Need(p.Cleaned==0,"Reset did not restore sample");
            }
            var table=root.Find("Single tabletop");
            float top=table.localPosition.y+table.localScale.y/2;
            foreach(var tool in new[]{w.brush,w.scraper})
            {
                var b=ReefDeskTrialBuilder.LocalBounds(tool.transform,root);
                Need(b.min.y>=top-.001f && b.min.y<=top+.015f,"Tool floats or clips through tabletop");
                Need(b.min.z>=table.localPosition.z-table.localScale.z/2 && b.max.z<=table.localPosition.z+table.localScale.z/2,"Tool extends off table");
            }
            var samples=trial.GetComponentsInChildren<RackDirtPatch>();
            var items=new[]{samples.First(p=>p.surfaceKind==ReefSurfaceKind.Algae).transform,w.brush.transform,trial.GetComponentInChildren<ReefToolResetButton>().transform,w.scraper.transform,samples.First(p=>p.surfaceKind==ReefSurfaceKind.FireCoral).transform};
            var bounds=items.Select(t=>ReefDeskTrialBuilder.LocalBounds(t,root)).ToArray();
            for(int i=1;i<bounds.Length;i++)Need(bounds[i].min.x-bounds[i-1].max.x>=.03f,"Tool/sample columns overlap or gap < 3cm");
            return "PASS: initial spawn matches Editor anchors; moved/rotated table carries tools and homes; both old/new physical Reset buttons return displaced tools to new table; trial disable/re-enable keeps references; samples restore; tools on tabletop and five columns clear.";
        }
        finally{root.SetPositionAndRotation(savedPosition,savedRotation);w.ReturnBrush();picker.SetValue(null,savedPicker);}
    }
    static void CheckPose(ReefBrush tool,Transform home)
    {
        Need(Vector3.Distance(tool.transform.position,home.position)<.001f && Quaternion.Angle(tool.transform.rotation,home.rotation)<.1f,"Tool disagrees with home: "+tool.name);
    }
}
