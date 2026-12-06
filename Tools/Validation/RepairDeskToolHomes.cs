using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
using Reefkeeper.Editor;
using Object=UnityEngine.Object;
public static class RepairDeskToolHomes
{
    public static string Main()
    {
        if(Application.isPlaying)throw new Exception("Stop Play before authoring");
        var trial=Object.FindFirstObjectByType<ReefDeskTrial>();var root=trial.transform;var w=trial.workshop;
        var table=root.Find("Single tabletop");
        float top=table.localPosition.y+table.localScale.y/2;
        float front=table.localPosition.z-table.localScale.z/2;
        var samples=trial.GetComponentsInChildren<RackDirtPatch>();
        var algae=Array.Find(samples,p=>p.surfaceKind==ReefSurfaceKind.Algae).transform;
        var coral=Array.Find(samples,p=>p.surfaceKind==ReefSurfaceKind.FireCoral).transform;
        var reset=trial.GetComponentInChildren<ReefToolResetButton>().transform;
        Undo.RecordObject(w,"Use new table tool homes");
        Undo.RecordObject(trial.brushHome,"Align brush spawn");Undo.RecordObject(trial.scraperHome,"Align scraper spawn");
        foreach(var pair in new[]{(w.brush,trial.brushHome,algae,reset),(w.scraper,trial.scraperHome,reset,coral)})
        {
            var tool=pair.Item1.transform;var home=pair.Item2;
            Undo.SetTransformParent(tool,home,"Move tool under its authored home");
            Undo.RecordObject(tool,"Seat tool on new table");tool.SetPositionAndRotation(home.position,home.rotation);
            var b=ReefDeskTrialBuilder.LocalBounds(tool,root);
            float left=ReefDeskTrialBuilder.LocalBounds(pair.Item3,root).max.x;
            float right=ReefDeskTrialBuilder.LocalBounds(pair.Item4,root).min.x;
            if(right-left < b.size.x+.06f)throw new Exception("No clear tool column; spacing needs review");
            float targetX=(left+right)/2;
            float targetZ=Mathf.Min(-.10f,.18f-b.extents.z);
            if(targetZ-b.extents.z < front+.015f)throw new Exception("Tool too long for table depth");
            home.position+=root.TransformVector(new Vector3(targetX-b.center.x,top+.005f-b.min.y,targetZ-b.center.z));
            tool.SetPositionAndRotation(home.position,home.rotation);
            var body=tool.GetComponent<Rigidbody>();body.position=tool.position;body.rotation=tool.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(home);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tool);
        }
        w.brushHome=trial.brushHome;w.scraperHome=trial.scraperHome;
        PrefabUtility.RecordPrefabInstancePropertyModifications(w);EditorUtility.SetDirty(w);
        Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(root.gameObject.scene);EditorSceneManager.SaveScene(root.gameObject.scene);
        return "Workshop spawn/reset references now match visible tools under the new desk homes. Tools are seated within tabletop and between samples/reset. Table and sample transforms preserved.";
    }
}
