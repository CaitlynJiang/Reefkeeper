using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
namespace Reefkeeper.Editor {
public static class CleaningPlacementCheck {
 const string Scene="Assets/Reefkeeper/Scenes/__CleaningPlacementSmoke.unity";
 static void Assert(bool ok,string message){if(!ok)throw new Exception(message);}
 public static void Run() {
  string asset=null;
  bool hadFolder=AssetDatabase.IsValidFolder("Assets/Reefkeeper/Generated/CleaningPatches");
  try {
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var surface=GameObject.CreatePrimitive(PrimitiveType.Cube);
   surface.name="Test surface";surface.transform.localScale=new Vector3(.5f,.1f,.5f);
   var collider=surface.GetComponent<Collider>();
   var workshop=new GameObject("Test reset registration").AddComponent<ReefWorkshop>();
   workshop.patches=Array.Empty<RackDirtPatch>();
   Physics.SyncTransforms();
   int original=Object.FindObjectsByType<RackDirtPatch>(FindObjectsSortMode.None).Length;
   foreach(CleaningPatchPlacement.Art art in Enum.GetValues(typeof(CleaningPatchPlacement.Art)))
   foreach(CleaningPatchPlacement.Layout layout in Enum.GetValues(typeof(CleaningPatchPlacement.Layout))) {
    var settings=new CleaningPatchPlacement.Settings{art=art,layout=layout,length=.8f,width=.6f,count=9};
    using(var preview=CleaningPatchPlacement.Build(collider,new Vector3(0,.05f,0),Vector3.up,Vector3.right,settings)) {
     Assert(preview.root.GetComponentsInChildren<Collider>().Length==0,"Preview has collision");
     Assert(preview.root.GetComponentsInChildren<RackDirtPatch>().Length==0,"Preview registered as gameplay");
     Assert(!EditorUtility.IsPersistent(preview.mesh),"Preview wrote mesh asset");
     Assert(preview.growth.Count>0,"No growth generated: "+art+layout);
     foreach(var v in preview.mesh.vertices) {
      var w=preview.root.transform.TransformPoint(v);
      Assert(Mathf.Abs(w.x)<=.2501f&&Mathf.Abs(w.z)<=.2501f,"Unsupported geometry escaped platform edge");
     }
    }
    Assert(Object.FindObjectsByType<RackDirtPatch>(FindObjectsSortMode.None).Length==original,"Cancel left gameplay objects");
    Debug.Log("PLACEMENT PASS "+art+" "+layout);
   }
   // Curved surface, including rotated and nonuniformly scaled targets.
   Object.DestroyImmediate(surface);
   surface=GameObject.CreatePrimitive(PrimitiveType.Sphere);surface.name="Curved surface";
   surface.transform.localScale=new Vector3(1,.8f,.7f);surface.transform.rotation=Quaternion.Euler(12,20,4);
   collider=surface.GetComponent<Collider>();Physics.SyncTransforms();
   Assert(collider.Raycast(new Ray(new Vector3(0,0,-2),Vector3.forward),out var hit,4),"Missing test surface");
   var config=new CleaningPatchPlacement.Settings{art=CleaningPatchPlacement.Art.FireCoral,length=.22f,width=.09f,regrows=false,regrowSeconds=new Vector2(3,7)};
   var p=CleaningPatchPlacement.Build(collider,hit.point,hit.normal,Vector3.up,config);
   var world=p.mesh.vertices.Select(v=>p.root.transform.TransformPoint(v)).ToArray();
   var patch=CleaningPatchPlacement.Commit(p,collider,workshop,config);
   asset=AssetDatabase.GetAssetPath(patch.dirtVisual.GetComponent<MeshFilter>().sharedMesh);
   Assert(workshop.patches.Length==1&&workshop.patches[0]==patch,"Reset registration failed");
   Assert(patch.GetComponent<Collider>().isTrigger,"Physical blocking collider created");
   var transformed=patch.dirtVisual.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v=>patch.dirtVisual.transform.TransformPoint(v)).ToArray();
   Assert(world.Zip(transformed,(a,b)=>Vector3.Distance(a,b)).Max()<.0001f,"Commit moved fitted vertices");
   Undo.FlushUndoRecordObjects();Undo.PerformUndo();
   Assert(workshop.patches.Length==0&&!patch,"Undo did not remove registration and patch together");
   Undo.PerformRedo();patch=workshop.patches[0];Assert(patch&&patch.dirtVisual,"Redo lost patch");
   EditorSceneManager.SaveScene(scene,Scene);
   EditorSceneManager.OpenScene(Scene);
   workshop=Object.FindFirstObjectByType<ReefWorkshop>();patch=workshop.patches[0];
   Assert(patch&&patch.dirtVisual&&patch.dirtVisual.GetComponent<MeshFilter>().sharedMesh,"Save/reload lost mesh reference");
   Assert(!patch.regrows && patch.regrowSeconds==new Vector2(3,7),"Placement lost per-point regrowth settings");
   patch.SendMessage("Awake");
   patch.ApplyStroke(10,CleaningToolKind.Brush);Assert(!patch.Complete,"Wrong tool cleaned fire coral");
   patch.ApplyStroke(10,CleaningToolKind.Scraper);Assert(patch.Complete&&!patch.dirtVisual.enabled,"Correct tool did not clean");
   patch.ResetDirt();Assert(!patch.Complete&&patch.dirtVisual.enabled&&patch.growth.All(g=>g.gameObject.activeSelf),"Reset failed");
   Debug.Log("CLEANING PLACEMENT CHECK PASSED: 9 style/layout combinations, bounded surface, cancel, curved fit, commit, undo/redo, save/reload, clean/reset");
  } catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);return;}
  finally {
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   if(asset!=null)AssetDatabase.DeleteAsset(asset);
   if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene))AssetDatabase.DeleteAsset(Scene);
   if(!hadFolder&&AssetDatabase.IsValidFolder("Assets/Reefkeeper/Generated/CleaningPatches"))AssetDatabase.DeleteAsset("Assets/Reefkeeper/Generated/CleaningPatches");
  }
  EditorApplication.Exit(0);
 }
}}
