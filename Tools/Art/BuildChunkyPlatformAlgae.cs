// Reuses original algae fronds, with overlapping surface-fitted moss mounds.
// Editor authoring only; no runtime generators or physics components.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;
public static class BuildChunkyPlatformAlgae
{
 const string Folder="Assets/Reefkeeper/Generated/PlatformAlgae";
 static float Rand(System.Random r,float a,float b)=>Mathf.Lerp(a,b,(float)r.NextDouble());
 static bool Hit(MeshCollider collider,Vector3 center,Vector3 p,out Vector3 point)
 {if(collider.Raycast(new Ray(new Vector3(p.x,center.y+.16f,p.z),Vector3.down),out var h,.26f)&&h.normal.y>.6f){point=h.point;return true;}point=default;return false;}
 public static string Main()
 {
  var scene=SceneManager.GetActiveScene();
  if(Application.isPlaying||scene.isDirty||!scene.path.EndsWith("ImmersiveOpening.unity"))throw new Exception("Saved opening scene required in Edit mode.");
  if(AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"/Mounds_0.asset"))throw new Exception("Mounds already authored; preserve artist edits.");
  File.Copy(scene.path,"../artifacts/platform-algae/Before_mounds.unity",false);
  var sockets=Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Table&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae).OrderBy(s=>s.transform.parent.parent.name).ThenBy(s=>s.name).ToArray();
  var original=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Prefabs/CoralGrowth/MossPad.prefab").GetComponent<RackDirtPatch>();
  var coatMaterial=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/TexturedCoating.mat");
  int total=0,moundCount=0;
  for(int index=0;index<sockets.Length;index++)
  {
   var socket=sockets[index];var center=socket.transform.position;var surface=socket.GetComponentInParent<MeshCollider>();var patch=socket.moss;var root=patch.dirtVisual.transform.parent;var rng=new System.Random(291130+index*73);
   var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
   for(int mound=0;mound<7;mound++)
   {
    float angle=(mound-1)*Mathf.PI/3+index*.4f;var offset=mound==0?Vector3.zero:new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*Rand(rng,.068f,.095f);
    // Move candidates inwards if the stone platform has a raised/steep lip.
    for(int attempt=0;attempt<6&&!Hit(surface,center,center+offset,out var p);attempt++)offset*=.7f;
    float radius=mound==0?.10f:Rand(rng,.055f,.078f),height=mound==0?.064f:Rand(rng,.030f,.053f);
    if(Dome(surface,center,center+offset,radius,height,Rand(rng,0,6.28f),v,uv,t))moundCount++;
   }
   if(t.Count==0)throw new Exception("No supported mound geometry");
   var mesh=new Mesh{name="Overlapping moss mounds "+index};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,Folder+"/Mounds_"+index+".asset");total+=t.Count/3;
   Undo.RecordObject(patch.dirtVisual.GetComponent<MeshFilter>(),"Install thick moss base");patch.dirtVisual.GetComponent<MeshFilter>().sharedMesh=mesh;patch.dirtVisual.sharedMaterial=coatMaterial;patch.dirtVisual.name="Overlapping irregular moss mounds";
   Undo.RecordObject(patch,"Restore original algae fronds");foreach(var old in patch.growth)Undo.DestroyObjectImmediate(old.gameObject);
   var growth=new List<Transform>();
   for(int leaf=0;leaf<original.growth.Length;leaf+=2)
   {
    var source=original.growth[leaf];var go=new GameObject("Original algae tuft "+(leaf+1));Undo.RegisterCreatedObjectUndo(go,"Restore original frond mesh");go.transform.SetParent(root,false);
    var p=center+new Vector3(source.localPosition.x,0,source.localPosition.z)*.25f;
    for(int attempt=0;attempt<6&&!Hit(surface,center,p,out var tmp);attempt++)p=Vector3.Lerp(p,center,.35f);
    if(!Hit(surface,center,p,out var hit))throw new Exception("Unsupported tuft");
    go.transform.position=hit+Vector3.up*.025f;go.transform.localRotation=source.localRotation;go.transform.localScale=source.localScale*.5f;
    go.AddComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=source.GetComponent<Renderer>().sharedMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;growth.Add(go.transform);
   }
   patch.growth=growth.ToArray();EditorUtility.SetDirty(patch);EditorUtility.SetDirty(patch.dirtVisual);EditorUtility.SetDirty(patch.dirtVisual.GetComponent<MeshFilter>());
  }
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  return "Restored original 5 tufts per platform at original world scale/material. "+moundCount+" supported overlapping mounds, "+total+" base triangles. Max thickness 6.4 cm. Cleaning references preserved.";
 }
 public static string SpreadAndThin()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  var sockets=Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Table&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae).OrderBy(s=>s.transform.parent.parent.name).ThenBy(s=>s.name).ToArray();
  int index=0,count=0,total=0;
  foreach(var socket in sockets)
  {
   var patch=socket.moss;var center=socket.transform.position;var surface=socket.GetComponentInParent<MeshCollider>();var rng=new System.Random(291130+index*73);
   var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
   for(int mound=0;mound<7;mound++)
   {
    float angle=(mound-1)*Mathf.PI/3+index*.4f;var offset=mound==0?Vector3.zero:new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*Rand(rng,.068f,.095f);
    for(int attempt=0;attempt<6&&!Hit(surface,center,center+offset,out var p);attempt++)offset*=.7f;
    float radius=mound==0?.10f:Rand(rng,.055f,.078f),height=mound==0?.064f:Rand(rng,.030f,.053f);
    if(Dome(surface,center,center+offset,radius,height,Rand(rng,0,6.28f),v,uv,t))count++;
   }
   var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"/Mounds_"+index+".asset");mesh.Clear();mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);total+=t.Count/3;
   if(patch.growth.Length==9){Undo.RecordObject(patch,"Thin algae tufts");var keep=patch.growth.Where((x,i)=>i%2==0).ToArray();foreach(var old in patch.growth.Where((x,i)=>i%2!=0))Undo.DestroyObjectImmediate(old.gameObject);patch.growth=keep;EditorUtility.SetDirty(patch);}
   index++;
  }
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());return "Spread "+count+" mounds; "+total+" triangles. Five original tufts per platform.";
 }
 static bool Dome(MeshCollider surface,Vector3 center,Vector3 position,float radius,float height,float phase,List<Vector3> vertices,List<Vector2> uv,List<int> triangles)
 {
  const int sides=14,rows=5;
  var points=new List<Vector3>();float fitted=radius;
  for(int attempt=0;attempt<10;attempt++)
  {
   points.Clear();bool valid=Hit(surface,center,position,out var top);points.Add(top-center+Vector3.up*height);
   for(int row=1;row<=rows&&valid;row++)for(int a=0;a<sides;a++)
   {
    float angle=a*Mathf.PI*2/sides,phi=row/(float)rows*Mathf.PI*.5f;
    float shape=.93f+.08f*Mathf.Sin(angle*3+phase)+.035f*Mathf.Cos(angle*5-phase);
    var p=position+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)*.86f)*fitted*Mathf.Sin(phi)*shape;
    if(!Hit(surface,center,p,out var h)){valid=false;break;}
    // Also require an outer support margin, keeping the mound off the rim.
    if(row==rows&&!Hit(surface,center,p+(p-position).normalized*.012f,out var margin)){valid=false;break;}
    float rise=height*Mathf.Cos(phi)*(1+.07f*Mathf.Sin(angle*2+phase));points.Add(h-center+Vector3.up*(rise-.002f));
   }
   if(valid)break;fitted*=.83f;
  }
  if(points.Count!=1+sides*rows||fitted<.016f)return false;
  int start=vertices.Count;vertices.AddRange(points);uv.AddRange(points.Select(p=>new Vector2(p.x/.32f+.5f,p.z/.32f+.5f)));
  for(int a=0;a<sides;a++)triangles.AddRange(new[]{start,start+1+(a+1)%sides,start+1+a});
  for(int row=0;row<rows-1;row++)for(int a=0;a<sides;a++){int x=start+1+row*sides+a,y=start+1+row*sides+(a+1)%sides,z=x+sides,w=y+sides;triangles.AddRange(new[]{x,y,z,z,y,w});}
  return true;
 }
}
