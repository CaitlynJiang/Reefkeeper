// Play-mode integration fixture. Uses isolated physics and throw/grab instances, not the player's save or tools.
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Reefkeeper;
using Object = UnityEngine.Object;

public static class CheckToolResetButton
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Need(bool value,string message) { if(!value) throw new Exception(message); }
    static object Call(object target,string name,params object[] args) => target.GetType().GetMethod(name,Private).Invoke(target,args);
    static void Set(object target,string name,object value) => target.GetType().GetField(name,Private).SetValue(target,value);
    static bool Near(Vector3 a,Vector3 b) => Vector3.Distance(a,b)<.0001f;

    public static string Main()
    {
        Need(Application.isPlaying,"Play mode required.");
        Need(!ReefToolMenu.BlocksWorldInput,"Close menus/finish opening before running the fixture.");
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Prefabs/Props/ToolResetButton.prefab");
        Need(prefab,"Build the button prefab first.");
        var scene=SceneManager.CreateScene("Tool reset isolated check",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var roots=new System.Collections.Generic.List<GameObject>();
        ReefToolResetButton button=null;
        try
        {
            var managerGo=new GameObject("Reset fixture interaction manager");roots.Add(managerGo);SceneManager.MoveGameObjectToScene(managerGo,scene);
            var manager=managerGo.AddComponent<XRInteractionManager>();
            var workshopGo=new GameObject("Inactive reset fixture workshop");workshopGo.SetActive(false);roots.Add(workshopGo);
            SceneManager.MoveGameObjectToScene(workshopGo,scene);
            var workshop=workshopGo.AddComponent<ReefWorkshop>(); // Kept inactive so gameplay Awake never runs.
            var tableGo=new GameObject("Tool Table fixture");roots.Add(tableGo);SceneManager.MoveGameObjectToScene(tableGo,scene);
            var table=tableGo.transform;table.position=new Vector3(1000,1000,1000);table.localScale=Vector3.one;
            workshop.brushHome=new GameObject("Brush home").transform;workshop.brushHome.SetParent(table,false);
            workshop.scraperHome=new GameObject("Scraper home").transform;workshop.scraperHome.SetParent(table,false);
            workshop.brushHome.SetPositionAndRotation(new Vector3(1010,1000,1000),Quaternion.Euler(12,38,7));
            workshop.scraperHome.SetPositionAndRotation(new Vector3(1011,1000,1000),Quaternion.Euler(-8,67,11));
            workshop.brush=Tool("Reset fixture brush",new Vector3(1000,1000,1000),scene,roots);
            workshop.scraper=Tool("Reset fixture scraper",new Vector3(1002,1000,1000),scene,roots);
            workshop.brush.transform.SetParent(workshop.brushHome,true);
            workshop.scraper.transform.SetParent(workshop.scraperHome,true);
            var brush=workshop.brush.GetComponent<ReefBrushInteractable>();
            var throwing=brush.GetComponent<ReefUnderwaterThrow>();
            var body=brush.GetComponent<Rigidbody>();
            var buttonGo=Object.Instantiate(prefab);roots.Add(buttonGo);SceneManager.MoveGameObjectToScene(buttonGo,scene);
            button=buttonGo.GetComponent<ReefToolResetButton>();button.workshop=workshop;button.transform.position=new Vector3(1000,1002,1000);
            button.transform.SetParent(table,true);
            Need(brush.gameObject.activeInHierarchy&&workshop.scraper.gameObject.activeInHierarchy&&button.gameObject.activeInHierarchy,"Table children inherited the inactive fixture workshop.");
            var handGo=new GameObject("Reset fixture controller");roots.Add(handGo);SceneManager.MoveGameObjectToScene(handGo,scene);
            handGo.transform.position=brush.transform.position;
            var hand=handGo.AddComponent<XRDirectInteractor>();hand.interactionManager=manager;brush.interactionManager=manager;

            var away=brush.transform.position;
            var scraperAway=workshop.scraper.transform.position;
            workshop.ReleaseHeldTools();
            Need(Near(brush.transform.position,away)&&Near(workshop.scraper.transform.position,scraperAway),"Changing activity recalled a dropped tool.");
            Call(throwing,"BeginFlight",Vector3.right*1.5f,Vector3.up);
            for(int i=0;i<240;i++){scene.GetPhysicsScene().Simulate(.02f);Call(throwing,"FixedUpdate");}
            Need(!throwing.Flying&&body.isKinematic,"Throw did not settle.");
            Need(Vector3.Distance(brush.transform.position,away)>.03f&&!Near(brush.transform.position,workshop.brushHome.position),"Thrown tool did not stay away from home.");
            Need(button.Press(),"First physical button command rejected.");
            Need(Near(brush.transform.position,workshop.brushHome.position)&&Near(workshop.scraper.transform.position,workshop.scraperHome.position),"Reset failed to return both tool instances.");
            Need(Quaternion.Angle(brush.transform.rotation,workshop.brushHome.rotation)<.01f,"Reset lost the configured home rotation.");
            Need(!button.Press()&&button.RecallCount==1,"Repeated input double-fired.");

            // XRI detaches a tool from its home when grabbed and restores that parent without snapping on drop.
            brush.transform.position=away;body.position=away;
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)brush);
            Need(brush.isSelected&&brush.transform.parent==null,"XRI grab did not detach the tool from its home anchor.");
            var dropAt=brush.transform.position;var dropRotation=brush.transform.rotation;
            manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)brush);Call(throwing,"LateUpdate");
            Need(!brush.isSelected&&brush.transform.parent==workshop.brushHome&&Near(brush.transform.position,dropAt)
                &&Quaternion.Angle(brush.transform.rotation,dropRotation)<.01f,"XRI drop changed the world pose while restoring the home parent.");

            // Real XRI selection must be canceled; activity changes leave the released tool in place.
            brush.transform.position=away;body.position=away;
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)brush);
            Need(brush.isSelected,"Fixture XRI selection failed.");
            var heldAt=brush.transform.position;
            workshop.ReleaseHeldTools();
            Need(!brush.isSelected&&!hand.hasSelection&&brush.transform.parent==workshop.brushHome&&Near(brush.transform.position,heldAt),"Activity release did not preserve the held tool's position and home parent.");
            manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)brush);
            heldAt=brush.transform.position;var heldRotation=brush.transform.rotation;
            var oldHome=workshop.brushHome.position;var oldHomeRotation=workshop.brushHome.rotation;
            table.SetPositionAndRotation(table.position+new Vector3(.4f,.2f,-.3f),Quaternion.Euler(0,37,0));
            Need(brush.isSelected&&brush.transform.parent==null&&Near(brush.transform.position,heldAt)
                &&Quaternion.Angle(brush.transform.rotation,heldRotation)<.01f,"Moving the table dragged a selected tool.");
            Need(!Near(workshop.brushHome.position,oldHome)&&Quaternion.Angle(workshop.brushHome.rotation,oldHomeRotation)>30f,"Table fixture did not move and rotate the home anchor.");
            Set(button,"nextPress",0f);Need(button.Press(),"Held recall rejected.");
            Need(!brush.isSelected&&!hand.hasSelection&&brush.transform.parent==workshop.brushHome
                &&Near(brush.transform.position,workshop.brushHome.position)&&Near(body.position,workshop.brushHome.position)
                &&Quaternion.Angle(brush.transform.rotation,workshop.brushHome.rotation)<.01f,"Held recall left an XRI selection or used a stale table-relative home pose.");
            Need(workshop.scraper.transform.parent==workshop.scraperHome&&Near(workshop.scraper.transform.position,workshop.scraperHome.position)
                &&Quaternion.Angle(workshop.scraper.transform.rotation,workshop.scraperHome.rotation)<.01f,"Reset missed the moved table's scraper home pose.");
            Set(throwing,"pending",true);Set(throwing,"settlePending",true);Set(throwing,"launch",Vector3.right);
            Set(button,"nextPress",0f);button.Press();Call(throwing,"LateUpdate");
            Need(!throwing.Flying&&body.isKinematic&&Near(brush.transform.position,workshop.brushHome.position),"Deferred launch overrode recall.");

            // Continuous contact cannot re-trigger after cooldown; only withdrawal rearms it.
            var above=button.transform.TransformPoint(new Vector3(0,button.surfaceHeight+.08f,0));
            var touch=button.transform.TransformPoint(new Vector3(0,button.surfaceHeight,0));
            Call(button,"ClearProbes");Call(button,"Probe",0,above,.011f);Call(button,"Probe",0,above,.011f);
            Set(button,"nextPress",0f);int before=button.RecallCount;Call(button,"Probe",0,touch,.011f);
            Need(button.RecallCount==before+1,"Downward finger press did not activate.");
            for(int i=0;i<10;i++){Set(button,"nextPress",0f);Call(button,"Probe",0,touch,.011f);}
            Need(button.RecallCount==before+1,"Holding a finger on the cap repeatedly recalled tools.");
            Call(button,"Probe",0,above,.011f);Set(button,"nextPress",0f);Call(button,"Probe",0,touch,.011f);
            Need(button.RecallCount==before+2,"Withdrawal failed to rearm.");
            Call(button,"ClearProbes");Set(button,"nextPress",0f);before=button.RecallCount;Call(button,"Probe",0,touch,.011f);
            Need(button.RecallCount==before,"New tracking sample inside cap accidentally pressed.");
            Call(button,"ClearProbes");Call(button,"Probe",0,above,.011f);Call(button,"Probe",0,above,.011f);
            var below=button.transform.TransformPoint(new Vector3(0,button.surfaceHeight-.09f,0));
            Call(button,"Probe",0,below,.011f);Call(button,"Probe",0,touch,.011f);
            Need(button.RecallCount==before,"An upward pass through the button activated it.");
            Call(button,"OnApplicationFocus",false);Need(!button.Press(),"Unfocused button accepted input.");
            Need(roots.Count(g=>g&&g.GetComponent<ReefBrush>())==2,"Reset spawned replacement tools.");
            return "PASS: active table/home hierarchy preserves initial tool poses; isolated real throw settles away from home; XRI grab detaches and drop reparents without snapping; normal activity leaves dropped/held tools in place; moving/rotating the table leaves a held tool detached and reset uses both transformed home poses; real XRI-held recall clears selection; queued throw canceled; repeated input debounced; finger press requires withdrawal to rearm; tracking-entry/focus guards. Physical headset reach/feel still needs testing.";
        }
        finally
        {
            foreach(var root in roots)if(root)Object.DestroyImmediate(root);
            SceneManager.UnloadSceneAsync(scene);
        }
    }
    static ReefBrush Tool(string name,Vector3 position,Scene scene,System.Collections.Generic.List<GameObject> roots)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.position=position;go.transform.localScale=Vector3.one*.1f;
        SceneManager.MoveGameObjectToScene(go,scene);roots.Add(go);
        var body=go.AddComponent<Rigidbody>();body.useGravity=false;body.isKinematic=true;
        go.AddComponent<ReefBrushInteractable>();
        var tool=go.AddComponent<ReefBrush>();tool.bristles=go.transform;
        return tool;
    }
}
