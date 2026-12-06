using System;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using Reefkeeper;
public static class CheckDeskTrial
{
 public static async Task<string> Main()
 {
 if(!Application.isPlaying)throw new Exception("Play mode required");
 var trial=UnityEngine.Object.FindFirstObjectByType<ReefDeskTrial>();
 if(!trial||trial.workshop.brushHome!=trial.brushHome)throw new Exception("Trial homes not installed");
 var page=trial.GetComponentInChildren<ReefDeskPage>();
 // Test the same public action used by XRI select and desktop click.
 // Temporarily bypass the local experimental picker without selecting/deleting a save.
 var picker=typeof(ReefDeskTrial).Assembly.GetType("Reefkeeper.ReefSaveSlotMenu")?.GetField("<Instance>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
 var saved=picker?.GetValue(null);picker?.SetValue(null,null);
 var journal=DiveCardMock.Instance;bool journalEnabled=journal&&journal.enabled;if(journal)journal.enabled=false;
 try {
 page.Turn();await Task.Delay(850);
 if(!page.Turned||page.Turning||Quaternion.Angle(page.hinge.localRotation,Quaternion.Euler(0,page.turnAngle,0))>.5f)throw new Exception("Page did not turn");
 page.Turn();await Task.Delay(850);
 if(page.Turned||page.Turning)throw new Exception("Page did not return");
 var reset=trial.GetComponentInChildren<ReefToolResetButton>();
 var samples=trial.GetComponentsInChildren<RackDirtPatch>();
 if(reset.resetSamples.Length!=samples.Length)throw new Exception("Reset samples not wired");
 foreach(var patch in samples){patch.ApplyStroke(100,patch.RequiredTool);if(!patch.Complete)throw new Exception("Sample not cleanable");}
 trial.workshop.brush.transform.position+=Vector3.up;
 trial.workshop.scraper.transform.position+=Vector3.up;
 var focus=typeof(ReefToolResetButton).GetField("focused",BindingFlags.NonPublic|BindingFlags.Instance);var oldFocus=focus.GetValue(reset);
 try {focus.SetValue(reset,true);if(!reset.Press())throw new Exception("Reset unavailable");}finally{focus.SetValue(reset,oldFocus);}
 if(Vector3.Distance(trial.workshop.brush.transform.position,trial.brushHome.position)>.001f)throw new Exception("Brush did not return");
 if(Vector3.Distance(trial.workshop.scraper.transform.position,trial.scraperHome.position)>.001f)throw new Exception("Scraper did not return");
 foreach(var patch in samples)if(patch.Cleaned!=0||!patch.dirtVisual.enabled||System.Array.Exists(patch.growth,t=>!t.gameObject.activeSelf))throw new Exception("Sample did not fully restore");
 var items=new[]{System.Array.Find(samples,p=>p.surfaceKind==ReefSurfaceKind.Algae).transform,trial.workshop.brush.transform,reset.transform,trial.workshop.scraper.transform,System.Array.Find(samples,p=>p.surfaceKind==ReefSurfaceKind.FireCoral).transform};
 var bounds=System.Array.ConvertAll(items,t=>Reefkeeper.Editor.ReefDeskTrialBuilder.LocalBounds(t,trial.transform));
 for(int i=1;i<bounds.Length;i++)if(bounds[i].min.x-bounds[i-1].max.x<.08f)throw new Exception("Props overlap after reset");
 return "PASS: turn/return; one Reset restores both tools and fully cleaned algae/fire coral; correct five-column order and >=8cm visible geometry gaps after reset.";
 } finally {picker?.SetValue(null,saved);if(journal)journal.enabled=journalEnabled;}
 }
}
