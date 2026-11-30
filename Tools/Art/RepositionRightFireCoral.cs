// Edit-time placement only. The resulting transforms remain editable in the scene.
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class RepositionRightFireCoral
{
 static MeshCollider tree; static float castRadius;
 public static string Main()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  tree=Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(c=>c.name.StartsWith("RackBase_Hanging"));
  var group=tree.transform.Find("Right trunk fire coral");
  var pads=group.GetComponentsInChildren<RackDirtPatch>().OrderBy(p=>p.name).ToArray();
  if(pads.Length!=3)throw new Exception("Expected three existing colonies");
  // Horizontal branch, hidden rear trunk, low front trunk.
  Place(pads[0],new Vector3(.34f,.858f,.14f),new Vector3(1,.23f,.17f).normalized,new Vector3(0,.65f,-1).normalized,.095f,8,0);
  Place(pads[1],new Vector3(0,1.29f,0),Vector3.up,Vector3.forward,.085f,8,1);
  Place(pads[2],new Vector3(0,.55f,0),Vector3.up,Vector3.back,.09f,8,2);
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
  return string.Join("\n",pads.Select(p=>p.name+" "+p.transform.position));
 }
 public static string HorizontalOnly()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  tree=Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(c=>c.name.StartsWith("RackBase_Hanging"));
  var pad=tree.transform.Find("Right trunk fire coral").GetComponentsInChildren<RackDirtPatch>().Single(p=>p.name=="Right trunk colony 1");
  Place(pad,new Vector3(.34f,.858f,.14f),new Vector3(1,.23f,.17f).normalized,new Vector3(0,.65f,-1).normalized,.095f,8,0);
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
  return "Horizontal colony now follows the length of the branch; other two placements preserved.";
 }
 public static string VerticalOnly()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  tree=Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(c=>c.name.StartsWith("RackBase_Hanging"));
  var pads=tree.transform.Find("Right trunk fire coral").GetComponentsInChildren<RackDirtPatch>();
  Place(pads.Single(p=>p.name=="Right trunk colony 2"),new Vector3(0,1.29f,0),Vector3.up,Vector3.forward,.085f,8,1);
  Place(pads.Single(p=>p.name=="Right trunk colony 3"),new Vector3(0,.55f,0),Vector3.up,Vector3.back,.09f,8,2);
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
  return "Rear and lower colonies follow the trunk vertically; horizontal branch colony preserved.";
 }
 static RaycastHit Hit(Vector3 c,Vector3 axis,Vector3 normal,float length,float angle)
 {
  var radial=Quaternion.AngleAxis(angle,axis)*normal;
  var center=tree.transform.TransformPoint(c+axis*length);
  if(!tree.Raycast(new Ray(center+radial*castRadius,-radial),out var h,castRadius*1.1f))throw new Exception("No bark at angle "+angle);
  if(Vector3.Dot(h.normal,radial)<.01f)throw new Exception("Unexpected surface at "+h.point);
  return h;
 }
 static void Place(RackDirtPatch pad,Vector3 c,Vector3 axis,Vector3 normal,float halfLength,float angle,int variant)
 {
  castRadius=variant==2?.34f:.22f; normal=Vector3.ProjectOnPlane(normal,axis).normalized;
  var mid=Hit(c,axis,normal,0,0);
  Undo.RegisterFullObjectHierarchyUndo(pad.gameObject,"Space out right tree coral");
  pad.transform.SetPositionAndRotation(mid.point+normal*.003f,Quaternion.LookRotation(axis,normal));pad.transform.localScale=Vector3.one*.25f;
  var filter=pad.dirtVisual.GetComponent<MeshFilter>();
  var vertices=new List<Vector3>();var tris=new List<int>();const int along=4,around=32;
  for(int j=0;j<=along;j++)for(int i=0;i<=around;i++){
   // Long axis follows the branch/trunk; the narrow cross-section only conforms to bark.
   float taper=Mathf.Lerp(.22f,1f,Mathf.Sin(Mathf.PI*i/around));
   float l=Mathf.Lerp(-halfLength,halfLength,i/(float)around);
   float a=Mathf.Lerp(-angle,angle,j/(float)along)*taper+Mathf.Sin(i/(float)around*Mathf.PI*2)*1.5f;
   var h=Hit(c,axis,normal,l,a);vertices.Add(filter.transform.InverseTransformPoint(h.point+h.normal*.0018f));
  }
  for(int j=0;j<along;j++)for(int i=0;i<around;i++){
   int a=j*(around+1)+i,b=a+around+1;
   Add(tris,vertices,a,b,a+1,filter.transform,normal);Add(tris,vertices,a+1,b,b+1,filter.transform,normal);
  }
  var mesh=filter.sharedMesh;mesh.Clear();mesh.SetVertices(vertices);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
  var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Generated/V3/FireCoralPad.prefab").GetComponent<RackDirtPatch>();
  for(int i=0;i<pad.growth.Length;i++){
   float l=Mathf.Lerp(-halfLength*.88f,halfLength*.88f,i/8f);
   float a=Mathf.Sin(i/8f*Mathf.PI*2)*1.5f;
   if(variant==0&&i==6)l-=.006f;
   var h=Hit(c,axis,normal,l,a);var branch=pad.growth[i];
   var up=(h.normal*.45f+Vector3.up*.8f).normalized;
   var fwd=Vector3.ProjectOnPlane(h.normal,up).normalized;
   if(fwd.sqrMagnitude<.1f)fwd=Vector3.ProjectOnPlane(Vector3.right,up).normalized;
   branch.SetPositionAndRotation(h.point+h.normal*.0025f,Quaternion.LookRotation(fwd,up));
   branch.localScale=source.growth[i].localScale*(variant==0?.85f:1f);
   PrefabUtility.RecordPrefabInstancePropertyModifications(branch);
  }
  var box=pad.GetComponent<BoxCollider>();var bounds=mesh.bounds;bounds.Expand(new Vector3(.10f,.20f,.10f));box.center=bounds.center+Vector3.up*.05f;box.size=bounds.size;
  PrefabUtility.RecordPrefabInstancePropertyModifications(box);PrefabUtility.RecordPrefabInstancePropertyModifications(pad.transform);
 }
 static void Add(List<int> tris,List<Vector3> v,int a,int b,int c,Transform t,Vector3 normal){
  var n=t.TransformDirection(Vector3.Cross(v[b]-v[a],v[c]-v[a]));
  if(Vector3.Dot(n,normal)<0)tris.AddRange(new[]{a,c,b});else tris.AddRange(new[]{a,b,c});
 }
}
