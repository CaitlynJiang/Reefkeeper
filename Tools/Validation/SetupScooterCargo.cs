using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
public static class SetupScooterCargo
{
    public static string Main()
    {
        if(Application.isPlaying)throw new System.Exception("Stop Play before authoring");
        var source=Object.FindFirstObjectByType<ReefFeedRefill>().sparkle;
        int count=0;
        foreach(var menu in Object.FindObjectsByType<ReefBasketCoralMenu>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            var root=menu.GetComponentInParent<ReefScooterPrototype>().transform;
            var cargo=root.GetComponent<ReefScooterCargo>();if(!cargo)cargo=Undo.AddComponent<ReefScooterCargo>(root.gameObject);
            Undo.RecordObject(cargo,"Set scooter cargo anchors");
            cargo.coralDock=Dock(root,"Cargo left - coral",new Vector3(-.46f,.30f,-.12f),ReefCargoDock.Kind.Coral,source);
            cargo.fertilizerDock=Dock(root,"Cargo right - fertilizer",new Vector3(.46f,.30f,-.12f),ReefCargoDock.Kind.Fertilizer,source);
            var target=menu.transform.Find("Coral return area");
            if(!target){target=new GameObject("Coral return area").transform;Undo.RegisterCreatedObjectUndo(target.gameObject,"Add basket return area");target.SetParent(menu.transform,false);target.localPosition=new Vector3(0,.13f,0);}
            cargo.basketReturn=target;cargo.returnSparkle=Sparkle(target,source);
            Undo.RecordObject(menu,"Link basket cargo");menu.cargo=cargo;
            EditorUtility.SetDirty(menu);EditorUtility.SetDirty(cargo);
            PrefabUtility.RecordPrefabInstancePropertyModifications(menu);PrefabUtility.RecordPrefabInstancePropertyModifications(cargo);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);count++;
        }
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return "Authored "+count+" editable left/right cargo dock pairs and basket return areas.";
    }
    static ReefCargoDock Dock(Transform root,string name,Vector3 at,ReefCargoDock.Kind kind,ParticleSystem source)
    {
        var t=root.Find(name);
        if(!t)
        {
            t=new GameObject(name).transform;Undo.RegisterCreatedObjectUndo(t.gameObject,"Add cargo dock");t.SetParent(root,false);t.localPosition=at;
            var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);pad.name="Cargo seat";pad.transform.SetParent(t,false);
            pad.transform.localPosition=new Vector3(0,-.012f,0);pad.transform.localScale=new Vector3(.13f,.024f,.13f);
            Object.DestroyImmediate(pad.GetComponent<Collider>());
            pad.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/ScooterPrototype/MintBasket/Warm cream.mat");
            pad.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var brace=GameObject.CreatePrimitive(PrimitiveType.Cube);brace.name="Cargo support";brace.transform.SetParent(t,false);
            var end=new Vector3(kind==ReefCargoDock.Kind.Coral?.24f:-.24f,-.14f,.155f);
            brace.transform.localPosition=end*.5f;brace.transform.localRotation=Quaternion.FromToRotation(Vector3.up,end.normalized);
            brace.transform.localScale=new Vector3(.018f,end.magnitude,.018f);Object.DestroyImmediate(brace.GetComponent<Collider>());
            brace.GetComponent<Renderer>().sharedMaterial=pad.GetComponent<Renderer>().sharedMaterial;
        }
        var dock=t.GetComponent<ReefCargoDock>();if(!dock)dock=Undo.AddComponent<ReefCargoDock>(t.gameObject);
        dock.kind=kind;dock.sparkle=Sparkle(t,source);EditorUtility.SetDirty(dock);return dock;
    }
    static ParticleSystem Sparkle(Transform root,ParticleSystem source)
    {
        var existing=root.GetComponentInChildren<ParticleSystem>(true);if(existing)return existing;
        var p=Object.Instantiate(source,root);p.name="Cargo sparkle";p.transform.localPosition=Vector3.zero;p.transform.localRotation=Quaternion.identity;
        var main=p.main;main.playOnAwake=false;main.loop=false;
        p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);return p;
    }
}
