// One-time scene authoring. Preserve the approved left trunk colonies.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;
public static class ArrangeFireCoralColonies
{
 const string Folder="Assets/Reefkeeper/Generated/FireCoralPlacement";
 const string Group="Right trunk fire coral";
 public static string Main()
 {
  var scene=SceneManager.GetActiveScene();
  if(Application.isPlaying||scene.isDirty||!scene.path.EndsWith("ImmersiveOpening.unity"))throw new Exception("Saved opening scene required in Edit mode.");
  if(Directory.Exists(Folder))throw new Exception("Already authored; preserve scene edits.");
  Directory.CreateDirectory("../artifacts/fire-coral");File.Copy(scene.path,"../artifacts/fire-coral/Before_placement.unity",false);
  Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
  var workshop=Object.FindFirstObjectByType<ReefWorkshop>();var tree=Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(c=>c.name.StartsWith("RackBase_Hanging"));
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Generated/V3/FireCoralPad.prefab");
  var group=new GameObject(Group);Undo.RegisterCreatedObjectUndo(group,"Add right trunk colonies");group.transform.SetParent(tree.transform,false);
  var added=new List<RackDirtPatch>();int index=0;
  foreach(float y in new[]{.65f,.90f,1.40f})
  {
   var ray=new Ray(tree.transform.TransformPoint(new Vector3(0,y,-1)),tree.transform.forward);
   if(!tree.Raycast(ray,out var hit,5)||Mathf.Abs(hit.normal.y)>.45f)throw new Exception("Missing upright bark surface");
   var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,group.transform);Undo.RegisterCreatedObjectUndo(go,"Attach fire coral");var pad=go.GetComponent<RackDirtPatch>();go.name="Right trunk colony "+(++index);
   var along=Vector3.ProjectOnPlane(Vector3.up,hit.normal).normalized;
   pad.transform.SetPositionAndRotation(hit.point+hit.normal*.004f,Quaternion.LookRotation(Vector3.Cross(along,hit.normal),hit.normal));
   var scale=group.transform.lossyScale;float size=.46f+index*.02f;pad.transform.localScale=new Vector3(size/scale.x,size/scale.y,size/scale.z);PrefabUtility.RecordPrefabInstancePropertyModifications(pad.transform);
   var filter=pad.dirtVisual.GetComponent<MeshFilter>();var mesh=Object.Instantiate(filter.sharedMesh);mesh.name="Right bark coating "+index;var vertices=mesh.vertices;
   for(int v=0;v<vertices.Length;v++){var h=Seat(tree,pad.transform,filter.transform.TransformPoint(vertices[v]));vertices[v]=filter.transform.InverseTransformPoint(h.point+pad.transform.up*.002f);}
   mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"/RightTrunk_"+index+".asset");filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
   foreach(var branch in pad.growth){var h=Seat(tree,pad.transform,branch.position);var bend=branch.localRotation;var up=(Vector3.up*.8f+h.normal*.45f).normalized;var forward=Vector3.ProjectOnPlane(h.normal,up).normalized;branch.SetPositionAndRotation(h.point+pad.transform.up*.002f,Quaternion.LookRotation(forward,up)*bend);PrefabUtility.RecordPrefabInstancePropertyModifications(branch);}
   added.Add(pad);
  }
  // Workshop reset knows the new targets; normal scraper/reward events are reused.
  Undo.RecordObject(workshop,"Register right trunk cleaning targets");workshop.patches=workshop.patches.Concat(added).Distinct().ToArray();EditorUtility.SetDirty(workshop);
  var sockets=Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Table&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.FireCoral).OrderBy(s=>s.name).ToArray();
  for(int i=0;i<sockets.Length;i++)Ring(sockets[i],i);
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  return "Added "+added.Count+" resettable right-trunk colonies; arranged "+sockets.Length+" existing platform patches into supported rings. Left trunk and practice sample unchanged.";
 }
 static RaycastHit Seat(MeshCollider tree,Transform pad,Vector3 point)
 {for(int i=0;i<8;i++){if(tree.Raycast(new Ray(point+pad.up*.20f,-pad.up),out var h,.50f))return h;point=Vector3.Lerp(point,pad.position,.25f);}throw new Exception("Could not seat coral on bark");}
 static Vector3 Dir(float angle)=>new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
 static bool Surface(MeshCollider c,Vector3 center,Vector3 p,out RaycastHit hit)=>c.Raycast(new Ray(new Vector3(p.x,center.y+.12f,p.z),Vector3.down),out hit,.22f)&&hit.normal.y>.65f;
 static void Ring(RackSocket socket,int index)
 {
  var pad=socket.moss;var center=socket.transform.position;var surface=socket.GetComponentInParent<MeshCollider>();var filter=pad.dirtVisual.GetComponent<MeshFilter>();const int sectors=48;var radius=new float[sectors];
  for(int a=0;a<sectors;a++){float limit=0;for(float r=0;r<.32f;r+=.003f){if(!Surface(surface,center,center+Dir(a*Mathf.PI*2/sectors)*r,out var h))break;limit=r;}if(limit<.09f)throw new Exception("Platform too narrow for a coral ring");radius[a]=limit-.022f;}
  var v=new List<Vector3>();var t=new List<int>();var source=surface.sharedMesh;var points=source.vertices.Select(p=>surface.transform.TransformPoint(p)).ToArray();var faces=source.triangles;
  for(int i=0;i<faces.Length;i+=3)
  {
   var a=points[faces[i]];var b=points[faces[i+1]];var c=points[faces[i+2]];
   if(Vector3.Cross(b-a,c-a).normalized.y<.65f||Mathf.Min(a.y,Mathf.Min(b.y,c.y))>center.y+.08f||Mathf.Max(a.y,Mathf.Max(b.y,c.y))<center.y-.08f)continue;
   if(Mathf.Min(a.x,Mathf.Min(b.x,c.x))>center.x+.32f||Mathf.Max(a.x,Mathf.Max(b.x,c.x))<center.x-.32f||Mathf.Min(a.z,Mathf.Min(b.z,c.z))>center.z+.32f||Mathf.Max(a.z,Mathf.Max(b.z,c.z))<center.z-.32f)continue;
   for(int n=0;n<sectors;n++)
   {
    var d=Dir(n*Mathf.PI*2/sectors);var e=Dir((n+1)*Mathf.PI*2/sectors);var outer=center+d*radius[n];var next=center+e*radius[(n+1)%sectors];var inner=center+d*radius[n]*.60f;var innerNext=center+e*radius[(n+1)%sectors]*.60f;
    var poly=new List<Vector3>{a,b,c};poly=Clip(poly,inner,outer);poly=Clip(poly,outer,next);poly=Clip(poly,next,innerNext);poly=Clip(poly,innerNext,inner);if(poly.Count<3)continue;
    int start=v.Count;v.AddRange(poly.Select(p=>filter.transform.InverseTransformPoint(p+Vector3.up*.003f)));for(int j=1;j<poly.Count-1;j++)if(Vector3.Cross(poly[j]-poly[0],poly[j+1]-poly[0]).sqrMagnitude>1e-14f)t.AddRange(new[]{start,start+j,start+j+1});
   }
  }
  if(t.Count==0)throw new Exception("Ring coating missed surface");
  var mesh=new Mesh{name="Surface fitted coral ring "+index};mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"/PlatformRing_"+index+".asset");Undo.RecordObject(filter,"Fit coral ring");filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
  for(int i=0;i<pad.growth.Length;i++)
  {var branch=pad.growth[i];float angle=i*Mathf.PI*2/pad.growth.Length+index*.3f;int n=Mathf.RoundToInt(angle/(Mathf.PI*2)*sectors)%sectors;var p=center+Dir(angle)*radius[n]*.77f;if(!Surface(surface,center,p,out var h))throw new Exception("Ring root unsupported");Undo.RecordObject(branch,"Arrange coral around platform");branch.SetPositionAndRotation(h.point+Vector3.up*.003f,Quaternion.LookRotation(Dir(angle),Vector3.up));PrefabUtility.RecordPrefabInstancePropertyModifications(branch);}
  var box=pad.GetComponent<BoxCollider>();Undo.RecordObject(box,"Cover ring cleaning area");var bounds=mesh.bounds;box.center=new Vector3(bounds.center.x,.16f,bounds.center.z);box.size=new Vector3(bounds.size.x+.04f,.36f,bounds.size.z+.04f);PrefabUtility.RecordPrefabInstancePropertyModifications(box);
 }
 static List<Vector3> Clip(List<Vector3> poly,Vector3 a,Vector3 b)
 {var output=new List<Vector3>();if(poly.Count==0)return output;Func<Vector3,float> side=p=>(b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);var previous=poly[poly.Count-1];float pd=side(previous);foreach(var current in poly){float cd=side(current);if((cd>=0)!=(pd>=0))output.Add(Vector3.Lerp(previous,current,pd/(pd-cd)));if(cd>=0)output.Add(current);previous=current;pd=cd;}return output;}
}
