using System;using System.Linq;using UnityEngine;using Reefkeeper;
public static class CheckRightCoralClearance {
 public static string Main(){var t=UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Single(c=>c.name.StartsWith("RackBase_Hanging"));var pads=t.transform.Find("Right trunk fire coral").GetComponentsInChildren<RackDirtPatch>();string s="";int edges=0,crossings=0;
 foreach(var p in pads){int found=0;foreach(var b in p.growth){var f=b.GetComponent<MeshFilter>();var v=f.sharedMesh.vertices.Select(x=>f.transform.TransformPoint(x)).ToArray();var tri=f.sharedMesh.triangles;
 for(int i=0;i<tri.Length;i+=3)for(int e=0;e<3;e++){var a=v[tri[i+e]];var z=v[tri[i+(e+1)%3]];var d=z-a;float length=d.magnitude;if(length<.0001f)continue;edges++;foreach(int direction in new[]{0,1}){var ray=new Ray(direction==0?a:z,direction==0?d:-d);if(t.Raycast(ray,out var hit,length-.0002f)&&Vector3.Distance(hit.point,b.position)>.012f){found++;break;}}}}
 crossings+=found;s+=p.name+": "+found+" bark/rope/ring crossing edges\n";
 if(!UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>().patches.Contains(p))throw new Exception("Missing workshop reset");
 }return s+"Checked "+edges+" mesh edges, total "+crossings; }
}
