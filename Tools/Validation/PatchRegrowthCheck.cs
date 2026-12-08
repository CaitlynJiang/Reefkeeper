// To run: temporarily copy into Assets/Reefkeeper/Editor and invoke Reefkeeper.Editor.PatchRegrowthCheck.Run in Unity batch mode. Uses a disposable scene.
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;
namespace Reefkeeper.Editor {
public static class PatchRegrowthCheck {
 static int checks;
 static void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
 public static void Run() {
  try {
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var manager=new GameObject("Regrowth test").AddComponent<ReefOvergrowth>();
   var advance=typeof(ReefOvergrowth).GetMethod("AdvanceRegrowth",BindingFlags.Instance|BindingFlags.NonPublic);
   void Tick(float seconds,bool allowed=true)=>advance.Invoke(manager,new object[]{seconds,allowed});
   RackDirtPatch Patch(string name, ReefSurfaceKind kind, float wait) {
    var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;
    var p=go.AddComponent<RackDirtPatch>();p.surfaceKind=kind;p.regrowSeconds=Vector2.one*wait;p.requiredTravel=1;
    p.dirtVisual=go.GetComponent<Renderer>();p.dirtVisual.sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"));
    p.SendMessage("Awake");return p;
   }
   void Clean(RackDirtPatch p)=>p.ApplyStroke(100,p.RequiredTool);
   var algae=Patch("Independent algae",ReefSurfaceKind.Algae,2);
   var fire=Patch("Independent fire",ReefSurfaceKind.FireCoral,5);
   var never=Patch("No regrowth",ReefSurfaceKind.Algae,1);never.regrows=false;
   Clean(algae);Clean(fire);Clean(never);Tick(0);Tick(1);
   Check(algae.Complete&&fire.Complete,"Regrew before each configured delay");
   Tick(1);Check(!algae.Complete&&fire.Complete,"Independent algae timing failed");
   Tick(3);Check(!fire.Complete&&never.Complete,"Fire or disabled regrowth failed");
   algae.ApplyStroke(.2f);Tick(100);Check(Mathf.Approximately(algae.Cleaned,.2f),"Partial cleaning was reset");
   Clean(algae);Tick(0);Tick(1);algae.ResetDirt();Clean(algae);Tick(0);Tick(1);
   Check(algae.Complete,"Manual reset reused stale countdown");Tick(1);Check(!algae.Complete,"New cleaning cycle did not regrow");
   Clean(algae);Tick(0);Tick(1);algae.regrows=false;Tick(100);Check(algae.Complete,"Disabled mid-countdown still regrew");
   algae.regrows=true;Tick(0);Tick(1);Check(algae.Complete,"Re-enable reused countdown");Tick(1);Check(!algae.Complete,"Re-enable did not start new countdown");
   Clean(algae);Tick(100,false);Check(algae.Complete,"Tutorial protection ignored");Tick(0);Tick(1);Check(algae.Complete,"Tutorial waiting consumed delay");Tick(1);Check(!algae.Complete,"Tutorial release did not resume");
   Clean(algae);Tick(0);Tick(1);algae.regrowSeconds=Vector2.one*4;Tick(0);Tick(3);Check(algae.Complete,"Inspector duration edit used old delay");Tick(1);Check(!algae.Complete,"Edited delay ignored");
   Clean(algae);Tick(0);algae.enabled=false;Tick(100);Check(algae.Complete,"Disabled component regrew");algae.enabled=true;Tick(0);Tick(4);Check(!algae.Complete,"Reactivated point not managed");
   var late=Patch("Late added algae",ReefSurfaceKind.Algae,1);Clean(late);Tick(0);Tick(0);Check(late.Complete,"Zero elapsed advances countdown");Tick(1);Check(!late.Complete,"Late point not discovered");
   Clean(late);Tick(0);Object.DestroyImmediate(late.gameObject);Tick(10);Check(true,"Destroyed point cleanup");
   never.ResetDirt();Check(!never.Complete,"Manual reset must ignore automatic-regrowth switch");
   algae.regrowSeconds=new Vector2(5,2);Check(algae.RegrowthDelay==new Vector2(2,5),"Reversed range not normalized");
   algae.regrowSeconds=new Vector2(float.NaN,-5);Check(algae.RegrowthDelay.x>0&&!float.IsNaN(algae.RegrowthDelay.y),"Invalid range not safe");
   Check(typeof(CoralNurture).GetField("mossReturnSeconds")==null,"Old nurture timer still public");
   Check(typeof(CoralPlanting).GetField("mossReturnSeconds")==null,"Old planting timer still public");
   // Verify the production gate, not just the scheduler's allowed argument.
   var planting=new GameObject("Tutorial gate").AddComponent<CoralPlanting>();
   typeof(ReefOvergrowth).GetField("planting",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(manager,planting);
   var scan=typeof(ReefOvergrowth).GetMethod("Scan",BindingFlags.Instance|BindingFlags.NonPublic);
   algae.regrowSeconds=Vector2.one;Clean(algae);scan.Invoke(manager,new object[]{100f});Check(algae.Complete,"Production tutorial gate failed");
   typeof(CoralPlanting).GetField("cleanedThree",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(planting,true);
   scan.Invoke(manager,new object[]{0f});scan.Invoke(manager,new object[]{1f});Check(!algae.Complete,"Production gate never opens");
   Debug.Log("PATCH REGROWTH CHECK PASSED: "+checks+" checks");
   EditorApplication.Exit(0);
  }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
 }
}}
