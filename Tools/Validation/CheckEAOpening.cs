using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class CheckEAOpening
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    public static async Task<string> Main()
    {
        Need(Application.isPlaying,"Play mode required");
        var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();
        for(int i=0;i<80 && opening.State!=OpeningDiveSequence.Phase.Seated;i++)await Task.Delay(100);
        var welcome=ReefEAWelcome.Active;Need(welcome && opening.earlyAccessOpening,"EA not active");
        Need(opening.showSwimLesson && !SwimLesson.Running,"Tutorial should wait for water entry");
        Need(ReefSaveSlots.Selected && ReefSaveSlots.Current==1 && !ReefSaveSlotMenu.Instance,"Slot selector not bypassed");
        Need(RenderSettings.skybox==opening.earlyAccessSky && !opening.seatedBody.activeSelf && !opening.surfaceWater.enabled,"Legacy opening still visible");
        Need(ReefToolMenu.BlocksWorldInput && !opening.TryBeginDive(),"Old click-anywhere path bypasses button");
        var w=opening.workshop;
        Need(!w.enabled && w.brush.GetComponentInChildren<Renderer>().forceRenderingOff,"Scenery/gameplay not hidden");
        var ground=Object.FindObjectsByType<Reefkeeper.Corals.GroundcoverScatter>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        Need(ground.All(g=>!g.enabled),"Instanced vegetation leaks into welcome");
        var texts=welcome.Panel.GetComponentsInChildren<Text>().Select(t=>t.text).ToArray();
        Need(texts.Contains("This game is best played with hand tracking.") && texts.Contains("For the best experience, set down your controllers and play with your hands.") && texts.Contains("Progress is saved automatically.") && texts.Contains("Pinch to begin"),"Approved copy missing");
        Need(texts.Count(t=>t=="Lucky Dive Co.")==1 && RenderSettings.skybox.shader.name=="Reefkeeper/UnderWater/Skybox","Title or reef skybox mismatch");
        var title=welcome.Panel.GetComponentsInChildren<Text>().Single(t=>t.name=="Pacifico title");
        Need(title.text=="Lucky Dive Co." && title.font==opening.earlyAccessTitleFont && title.font.name.Contains("Pacifico"),"Pacifico title missing");
        var stamp=welcome.Panel.GetComponentsInChildren<RawImage>().Single(t=>t.name=="Lucky white stamp");
        Need(stamp.name=="Lucky white stamp" && stamp.texture && stamp.texture.name=="LuckyStampWhite","User stamp missing");
        Need(Quaternion.Angle(stamp.transform.localRotation,Quaternion.identity)>5,"Stamp should be tilted");
        var buttonGraphic=welcome.Button.GetComponent<ReefWelcomeShape>();
        Need(buttonGraphic.GetComponent<CanvasRenderer>(),"Button CanvasRenderer missing");
        welcome.SetHighlight(false);var normal=buttonGraphic.color;welcome.SetHighlight(true);
        Need(buttonGraphic.color!=normal && welcome.Highlighted,"Gaze highlight does not change color");welcome.SetHighlight(false);
        var cam=opening.ActiveView;var forward=new Ray(cam.transform.position,(welcome.Button.position-cam.transform.position).normalized);
        Need(welcome.Hit(forward) && !welcome.Hit(new Ray(cam.transform.position,-forward.direction)),"Button ray bounds incorrect");
        var initial=welcome.Panel.transform.rotation;var look=cam.transform.rotation;cam.transform.rotation=Quaternion.Euler(0,25,0)*look;
        Need(Quaternion.Angle(initial,welcome.Panel.transform.rotation)<.01f,"Panel rotates with head");cam.transform.rotation=look;
        var gate=typeof(ReefEAWelcome).GetMethod("AcceptPress",F);
        bool Press(bool pressed,bool held,bool hit,float time)=>(bool)gate.Invoke(welcome,new object[]{pressed,held,hit,time});
        float now=Time.unscaledTime+2;
        Need(!Press(true,true,true,now),"Held startup pinch accepted");
        Need(!Press(false,false,true,now+.1f) && !Press(false,false,true,now+.4f),"Release armed by confirmation");
        Need(!Press(true,true,false,now+.5f),"Off-button pinch accepted");
        Press(false,false,true,now+.6f);Press(false,false,true,now+.9f);
        Need(Press(true,true,true,now+1),"Fresh on-button pinch rejected");
        Canvas.ForceUpdateCanvases();Capture(cam);
        welcome.SetHighlight(true);Canvas.ForceUpdateCanvases();Capture(cam,"highlight.png");welcome.SetHighlight(false);
        Need(welcome.Confirm() && !welcome.Confirm(),"Confirmation not single-shot");
        for(int i=0;i<60 && opening.State!=OpeningDiveSequence.Phase.Swimming;i++)await Task.Delay(100);
        Need(opening.State==OpeningDiveSequence.Phase.Swimming && opening.DiveCount==1 && !ReefEAWelcome.BlocksInput,"Entry did not finish/unlock");
        Need(w.enabled && !w.brush.GetComponentInChildren<Renderer>().forceRenderingOff,"Gameplay visibility not restored");
        Need(ground.Any(g=>g.enabled),"Instanced vegetation was not restored");
        Need(!opening.showSwimLesson && SwimLesson.Practicing,"Water entry did not start the swim tutorial");
        var journal=DiveCardMock.Instance;
        Need(journal && journal.CanToggleJournal,"Tutorial controls unavailable");
        journal.SetOpen(true);
        Need(journal.IsOpen && !journal.ToggleTutorial() && !SwimLesson.Running && !journal.IsOpen,"Close Tutorial did not return to the dive");
        Need(journal.ToggleTutorial() && SwimLesson.Practicing,"Start Tutorial did not replay the lesson");
        Need(ReefSaveSlots.PhotoFolder.EndsWith("ReefPhotos") && ReefSaveSlots.Key("Reefkeeper.V4.Habitat.1")=="Reefkeeper.V4.Habitat.1","EA changed existing autosave paths");
        return "PASS: welcome, single water entry, scene restoration, automatic swim tutorial, journal close/replay and existing autosave paths.";
    }
    static void Capture(Camera cam,string filename="preview.png")
    {
        Directory.CreateDirectory("../artifacts/ea-opening");var rt=RenderTexture.GetTemporary(1440,1000,24);var old=RenderTexture.active;
        var t=new Texture2D(1440,1000,TextureFormat.RGB24,false);
        try{RenderPipeline.SubmitRenderRequest(cam,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;t.ReadPixels(new Rect(0,0,1440,1000),0,0);t.Apply();File.WriteAllBytes("../artifacts/ea-opening/"+filename,t.EncodeToPNG());}
        finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.Destroy(t);}
    }
}
