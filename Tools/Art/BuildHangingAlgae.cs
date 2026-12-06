// Author once in Edit mode. Baked variants use stable seeds, shared materials and no runtime generators.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;

public static class BuildHangingAlgae
{
 const string Folder="Assets/Reefkeeper/Generated/HangingAlgae";
 const int Seed=291126;
 static readonly int[] Counts={3,4,5,3,5,4};
 public static string Main()
 {
  var scene=SceneManager.GetActiveScene();
  if(Application.isPlaying || !scene.path.EndsWith("ImmersiveOpening.unity") || scene.isDirty)throw new InvalidOperationException("Use saved opening scene in Edit mode.");
  if(Directory.Exists(Folder))throw new InvalidOperationException("Hanging algae already authored. Edit the existing variants; do not overwrite artist changes.");
  var sockets=Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Hang&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae).OrderBy(s=>s.name,StringComparer.Ordinal).ToArray();
  if(sockets.Length==0)throw new InvalidOperationException("No hanging algae sockets found.");
  var backup=Path.GetFullPath("../artifacts/hanging-algae/ImmersiveOpening.before-algae.unity");Directory.CreateDirectory(Path.GetDirectoryName(backup));if(!File.Exists(backup))File.Copy(scene.path,backup);
  Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
  var mats=new[]{Mat("Olive",new Color(.32f,.43f,.13f)),Mat("Sea green",new Color(.24f,.39f,.19f)),Mat("Young tips",new Color(.42f,.49f,.18f))};
  var coat=Coating();
  var prefabs=new GameObject[6];
  for(int variant=0;variant<6;variant++)
  {
   var rng=new System.Random(Seed+variant*113);
   var root=new GameObject("Hanging algae variant "+(variant+1));
   try
   {
    Part(root.transform,"Anchor coating",coat,mats[0]);
    for(int strip=0;strip<Counts[variant];strip++)
    {
     float angle=strip*Mathf.PI*2/Counts[variant]+Range(rng,-.3f,.3f);
     float radius=Range(rng,.012f,.019f);
     var pos=new Vector3(Mathf.Cos(angle)*radius,Range(rng,.008f,.015f),Mathf.Sin(angle)*radius);
     var mesh=Ribbon(variant,strip,rng,Range(rng,.09f,.18f),Range(rng,.013f,.025f));
     var ribbon=Part(root.transform,"Algae ribbon "+(strip+1),mesh,mats[(strip+variant)%mats.Length]);
     ribbon.transform.localPosition=pos;ribbon.transform.localRotation=Quaternion.Euler(0,angle*Mathf.Rad2Deg,0);
    }
    prefabs[variant]=PrefabUtility.SaveAsPrefabAsset(root,Folder+"/HangingAlgae_"+(variant+1)+".prefab");
   }
   finally {Object.DestroyImmediate(root);}
  }
  Undo.IncrementCurrentGroup();int undo=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Replace hanging grass pads with attached ribbons");
  for(int i=0;i<sockets.Length;i++)
  {
   var patch=sockets[i].moss;
   // Keep the patch component, collider and socket references. Only replace its art.
   if(PrefabUtility.GetNearestPrefabInstanceRoot(patch.gameObject)==patch.gameObject)
    PrefabUtility.UnpackPrefabInstance(patch.gameObject,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
   Undo.RecordObject(patch,"Wire attached algae art");
   var old=new HashSet<GameObject>(patch.growth.Where(t=>t).Select(t=>t.gameObject));old.Add(patch.dirtVisual.gameObject);
   foreach(var go in old)Undo.DestroyObjectImmediate(go);
   var visual=(GameObject)PrefabUtility.InstantiatePrefab(prefabs[(i*5+2)%6],patch.transform);
   Undo.RegisterCreatedObjectUndo(visual,"Attach algae variant");
   var scale=patch.transform.lossyScale;
   visual.transform.localScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
   visual.transform.rotation=Quaternion.Euler(0,i*137.5f%360f,0);
   patch.dirtVisual=visual.transform.Find("Anchor coating").GetComponent<Renderer>();
   patch.growth=visual.transform.Cast<Transform>().Where(t=>t.name.StartsWith("Algae ribbon")).ToArray();
   PrefabUtility.RecordPrefabInstancePropertyModifications(visual.transform);EditorUtility.SetDirty(patch);
  }
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);Undo.CollapseUndoOperations(undo);
  Selection.activeGameObject=sockets.First(s=>s.name=="Socket_Hang_01").gameObject;
  var total=prefabs.Select(p=>p.GetComponentsInChildren<MeshFilter>().Sum(f=>f.sharedMesh.triangles.Length/3)).ToArray();
  return "Replaced art on "+sockets.Length+" hanging sockets only. 6 fixed-seed variants; 3-5 ribbons, 9-18 cm long, 1.3-2.5 cm wide; triangles="+string.Join(",",total)+". Existing patch references/colliders/cleaning retained. No runtime randomization, joints, textures or scripts.";
 }
 static float Range(System.Random r,float a,float b)=>Mathf.Lerp(a,b,(float)r.NextDouble());
 static Material Mat(string name,Color color){var m=new Material(Shader.Find("Universal Render Pipeline/Simple Lit")){name=name,enableInstancing=true};m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",.08f);m.SetColor("_SpecColor",new Color(.04f,.04f,.04f));AssetDatabase.CreateAsset(m,Folder+"/"+name+".mat");return m;}
 static GameObject Part(Transform parent,string name,Mesh mesh,Material mat){var g=new GameObject(name);g.transform.SetParent(parent,false);g.AddComponent<MeshFilter>().sharedMesh=mesh;var r=g.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;return g;}
 static Mesh Coating()
 {
  var v=new List<Vector3>();var t=new List<int>();const int sides=12,rows=4;
  for(int row=0;row<rows;row++)for(int j=0;j<=sides;j++)
  {float a=j*Mathf.PI*2/sides;float phi=Mathf.Lerp(.30f,2.4f+.15f*Mathf.Sin(a*3),row/(float)(rows-1));v.Add(new Vector3(Mathf.Cos(a)*Mathf.Sin(phi),Mathf.Cos(phi),Mathf.Sin(a)*Mathf.Sin(phi))*.027f);}
  for(int row=0;row<rows-1;row++)for(int j=0;j<sides;j++)
  {if(row==2&&(j==1||j==5||j==8))continue;int a=row*(sides+1)+j,b=a+sides+1;t.AddRange(new[]{a,a+1,b,b,a+1,b+1});}
  return Save("Anchor coat",v,t);
 }
 static Mesh Ribbon(int variant,int strip,System.Random rng,float length,float width)
 {
  var v=new List<Vector3>();var t=new List<int>();const int rows=6;float phase=Range(rng,-1,1),curl=Range(rng,-.9f,.9f),drift=Range(rng,.007f,.025f);
  for(int row=0;row<rows;row++)
  {
   float u=row/(float)(rows-1);float half=width*.5f*Mathf.Lerp(.48f,1,Mathf.Sin(u*Mathf.PI))*(1-u*.82f);
   var center=new Vector3(Mathf.Sin(u*5+phase)*.012f*u,-length*u,drift*u*u);
   var across=Quaternion.Euler(0,curl*u*100,0)*Vector3.right;
   v.Add(center-across*half);v.Add(center+Vector3.forward*Mathf.Sin(u*Mathf.PI)*.0025f);v.Add(center+across*half);
   if(row>0){int a=(row-1)*3,b=row*3;t.AddRange(new[]{a,b,a+1,a+1,b,b+1,a+1,b+1,a+2,a+2,b+1,b+2});}
  }
  // Separate back vertices provide correct normals and visibility from either side.
  int n=v.Count;v.AddRange(v.ToArray());var front=t.ToArray();for(int i=0;i<front.Length;i+=3)t.AddRange(new[]{front[i]+n,front[i+2]+n,front[i+1]+n});
  return Save("Ribbon_"+variant+"_"+strip,v,t);
 }
 static Mesh Save(string name,List<Vector3> v,List<int> t){var m=new Mesh{name=name};m.SetVertices(v);m.SetTriangles(t,0);m.RecalculateNormals();m.RecalculateBounds();AssetDatabase.CreateAsset(m,Folder+"/"+name+".asset");return m;}
}
