using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
using Object=UnityEngine.Object;
public static class SetupScooterHooks
{
 public static string Main()
 {
  if(Application.isPlaying)throw new Exception("Stop Play");
  var path="Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
  if(!scene.IsValid()||!scene.isLoaded)scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
  var cargo=Object.FindFirstObjectByType<ReefScooterCargo>(FindObjectsInactive.Include);var coral=cargo.coralDock;var feed=cargo.fertilizerDock;var root=cargo.transform;
  Transform Target(ReefCargoDock dock,Vector3 position){var t=dock.transform.Find("Hook snap point");if(!t){t=new GameObject("Hook snap point").transform;t.SetParent(dock.transform,false);}t.position=root.TransformPoint(position);dock.snapTarget=t;return t;}
  var feedTarget=Target(feed,new Vector3(-.29f,-.25f,.15f));
  var old=coral.GetComponent<ReefCargoTrayVisual>();if(old)Object.DestroyImmediate(old);
  foreach(var name in new[]{"Retracting tray","Orange coral cradle","Coral cradle seat"}){var t=coral.transform.Find(name);if(t)Object.DestroyImmediate(t.gameObject);}
  coral.transform.localPosition=new Vector3(.39f,-.49f,.15f);
  var target=Target(coral,new Vector3(.29f,-.25f,.15f));
  target.rotation=root.rotation*Quaternion.Euler(0,-90f,0);
  var source=feed.transform.Find("Orange fertilizer hook").GetComponent<MeshFilter>();var sourceMesh=source.sharedMesh;
  var mesh=new Mesh{name="Coral hook"};mesh.vertices=sourceMesh.vertices.Select(p=>{var q=root.InverseTransformPoint(source.transform.TransformPoint(p));q.x=-q.x;return coral.transform.InverseTransformPoint(root.TransformPoint(q));}).ToArray();
  var triangles=sourceMesh.triangles;for(int i=0;i<triangles.Length;i+=3){int a=triangles[i];triangles[i]=triangles[i+2];triangles[i+2]=a;}mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();
  string meshPath="Assets/Reefkeeper/Generated/ScooterPrototype/MintBasket/Coral hook.asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
  if(saved){saved.Clear();saved.vertices=mesh.vertices;saved.triangles=mesh.triangles;saved.normals=mesh.normals;saved.RecalculateBounds();Object.DestroyImmediate(mesh);EditorUtility.SetDirty(saved);}else{saved=mesh;AssetDatabase.CreateAsset(saved,meshPath);}
  var hook=coral.transform.Find("Orange coral hook");if(!hook){hook=new GameObject("Orange coral hook").transform;hook.SetParent(coral.transform,false);hook.gameObject.AddComponent<MeshFilter>();hook.gameObject.AddComponent<MeshRenderer>();}hook.GetComponent<MeshFilter>().sharedMesh=saved;hook.GetComponent<MeshRenderer>().sharedMaterial=source.GetComponent<MeshRenderer>().sharedMaterial;
  var netMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/ScooterPrototype/MintBasket/Cargo support white.mat");
  void SetNet(ReefCargoDock dock,Transform anchor)
  {
   var net=dock.GetComponent<ReefCoralNet>();if(!net)net=dock.gameObject.AddComponent<ReefCoralNet>();
   net.dock=dock;net.hook=anchor;net.material=netMaterial;EditorUtility.SetDirty(net);
  }
  SetNet(coral,target);SetNet(feed,feedTarget);
  EditorUtility.SetDirty(feed);EditorUtility.SetDirty(coral);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssetIfDirty(saved);
  return "Double hooks, visible snap targets and coral net authored";
 }
}
