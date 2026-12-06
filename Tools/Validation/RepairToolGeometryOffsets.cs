using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class RepairToolGeometryOffsets
{
    public static string Main()
    {
        if(Application.isPlaying)throw new Exception("Stop Play first");
        var w=Object.FindFirstObjectByType<ReefWorkshop>();
        Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Align tool geometry and interaction roots");
        foreach(var tool in new[]{w.brush,w.scraper})
        {
            var root=tool.transform;var home=tool==w.brush?w.brushHome:w.scraperHome;
            var reference=root.Find(tool==w.brush?"Wooden handle":"Ergonomic file handle");
            if(!reference || root.parent!=home)throw new Exception("Unexpected tool hierarchy");
            var offset=reference.localPosition-(tool==w.brush?new Vector3(0,0,.02f):Vector3.zero);
            if(offset.sqrMagnitude<1e-8f)continue;
            // Preserve the user's visible placement. Move the invisible home/root to the
            // model, then remove the shared translation from visual children only.
            var visuals=root.Cast<Transform>().Where(t=>t.GetComponent<Renderer>()).ToArray();
            var before=visuals.Select(t=>t.position).ToArray();
            Undo.RecordObject(home,"Align tool home");home.position+=root.TransformVector(offset);
            foreach(var visual in visuals)
            {Undo.RecordObject(visual,"Restore local tool geometry");visual.localPosition-=offset;PrefabUtility.RecordPrefabInstancePropertyModifications(visual);}
            var body=tool.GetComponent<Rigidbody>();Undo.RecordObject(body,"Sync tool body");body.position=root.position;body.rotation=root.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(home);PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            for(int i=0;i<visuals.Length;i++)if(Vector3.Distance(before[i],visuals[i].position)>.001f)throw new Exception("Visible placement changed");
        }
        Undo.CollapseUndoOperations(group);Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(w.gameObject.scene);EditorSceneManager.SaveScene(w.gameObject.scene);
        return "Aligned both tool homes/grips/tips/colliders to their visible geometry; preserved all visible placement.";
    }
}
