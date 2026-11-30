// One-time authoring pass. Shared imported rack is preserved; only this scene receives the edited mesh.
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
public static class RefineHangingRopeAlgae
{
 const string Folder="Assets/Reefkeeper/Generated/HangingAlgae/RopePatches";
 class Piece {public int[] ids;public Bounds bounds;}
 public static string Inspect()
 {
  var sockets=Sockets();var filter=sockets[0].transform.parent.parent.GetComponent<MeshFilter>();var pieces=Pieces(filter);
  return string.Join("\n",sockets.Select(s=>s.name+" balls="+Balls(pieces,s).Length+" rope="+Rope(pieces,s).bounds.size.ToString("F4")));
 }
 public static string Main()
 {
  var scene=SceneManager.GetActiveScene();
  if(Application.isPlaying||!scene.path.EndsWith("ImmersiveOpening.unity")||scene.isDirty)throw new Exception("Use saved opening scene in Edit mode.");
  if(Directory.Exists(Folder))throw new Exception("Rope art already exists; preserve artist changes.");
  var sockets=Sockets();var filter=sockets[0].transform.parent.parent.GetComponent<MeshFilter>();var pieces=Pieces(filter);
  foreach(var s in sockets){if(Balls(pieces,s).Length!=1)throw new Exception("Ambiguous anchor geometry at "+s.name);Rope(pieces,s);}
  var backup=Path.GetFullPath("../artifacts/hanging-algae/ImmersiveOpening.before-rope-algae.unity");if(!File.Exists(backup))File.Copy(scene.path,backup);
  Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
  var palette=new Texture2D(4,1,TextureFormat.RGBA32,false){name="Rope algae palette",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
  palette.SetPixels(new[]{new Color(.20f,.30f,.13f),new Color(.34f,.43f,.19f),new Color(.47f,.51f,.25f),new Color(.27f,.38f,.24f)});palette.Apply();AssetDatabase.CreateAsset(palette,Folder+"/Palette.asset");
  var material=new Material(Shader.Find("Universal Render Pipeline/Simple Lit")){name="Rope algae camouflage",enableInstancing=true};material.SetTexture("_BaseMap",palette);material.SetColor("_BaseColor",Color.white);material.SetColor("_SpecColor",new Color(.035f,.035f,.035f));material.SetFloat("_Smoothness",.08f);AssetDatabase.CreateAsset(material,Folder+"/Camouflage.mat");
  var edited=Object.Instantiate(filter.sharedMesh);edited.name="Hanging rack anchors 1.5x";var vertices=edited.vertices;
  Undo.RecordObject(filter,"Enlarge hanging anchors");int changed=0,clumps=0,triangles=0;
  for(int index=0;index<sockets.Length;index++)
  {
   var s=sockets[index];var center=filter.transform.InverseTransformPoint(s.transform.position);
   foreach(int id in Balls(pieces,s)[0].ids){vertices[id]=center+(vertices[id]-center)*1.5f;changed++;}
   var patch=s.moss;var visual=patch.dirtVisual.transform.parent;
   Undo.RecordObject(visual,"Scale anchor algae with ball");visual.localScale*=1.5f;PrefabUtility.RecordPrefabInstancePropertyModifications(visual);
   var rope=Rope(pieces,s);float height=rope.bounds.max.y-s.transform.position.y;
   var rng=new System.Random(301126+index*271);
   var growth=patch.growth.ToList();float y=Range(rng,.045f,.075f);int n=0;
   while(y<height-.035f)
   {
    float length=Mathf.Min(Range(rng,.035f,.11f),height-.02f-y);if(length<.015f)break;
    var mesh=Clump(index,n,rng,length);triangles+=mesh.triangles.Length/3;
    var go=new GameObject("Rope algae patch "+(++n));Undo.RegisterCreatedObjectUndo(go,"Attach rope algae");go.transform.SetParent(patch.transform,false);
    go.transform.position=s.transform.position+Vector3.up*(y+length*.5f);
    go.transform.rotation=Quaternion.Euler(0,Range(rng,0,360),0);
    var scale=patch.transform.lossyScale;go.transform.localScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
    go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
    growth.Add(go.transform);clumps++;y+=length+Range(rng,.015f,.08f);
   }
   Undo.RecordObject(patch,"Include rope algae in cleaning");patch.growth=growth.ToArray();EditorUtility.SetDirty(patch);
  }
  edited.vertices=vertices;edited.RecalculateBounds();AssetDatabase.CreateAsset(edited,Folder+"/HangingRackLargeAnchors.asset");filter.sharedMesh=edited;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
  var collider=filter.GetComponent<MeshCollider>();if(collider){Undo.RecordObject(collider,"Match enlarged anchor collision");collider.sharedMesh=edited;PrefabUtility.RecordPrefabInstancePropertyModifications(collider);}
  AssetDatabase.SaveAssets();Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  return sockets.Length+" anchors and existing algae scaled 1.5x; "+changed+" ball vertices edited, other rack/rope vertices unchanged. Added "+clumps+" uneven rope patches, "+triangles+" triangles total, one shared opaque palette material. Rope patches use existing cleaning/regrowth.";
 }
 static RackSocket[] Sockets()=>Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Hang&&s.moss).OrderBy(s=>s.name,StringComparer.Ordinal).ToArray();
 static Piece[] Balls(List<Piece> p,RackSocket s)=>p.Where(g=>g.bounds.size.x>.025f&&g.bounds.size.x<.08f&&g.bounds.size.y<.08f&&g.bounds.size.z>.025f&&(g.bounds.center-s.transform.position).magnitude<.015f).ToArray();
 static Piece Rope(List<Piece> p,RackSocket s)=>p.Where(g=>g.bounds.size.y>.08f&&g.bounds.size.x<.025f&&g.bounds.size.z<.025f&&Vector2.Distance(new Vector2(g.bounds.center.x,g.bounds.center.z),new Vector2(s.transform.position.x,s.transform.position.z))<.012f&&Mathf.Abs(g.bounds.min.y-s.transform.position.y)<.035f).Single();
 static List<Piece> Pieces(MeshFilter f)
 {
  var v=f.sharedMesh.vertices;var t=f.sharedMesh.triangles;var parent=Enumerable.Range(0,v.Length).ToArray();Func<int,int> find=null;find=i=>parent[i]==i?i:parent[i]=find(parent[i]);Action<int,int> join=(a,b)=>parent[find(a)]=find(b);
  var weld=new Dictionary<Vector3Int,int>();for(int i=0;i<v.Length;i++){var p=v[i]*100000;var key=new Vector3Int(Mathf.RoundToInt(p.x),Mathf.RoundToInt(p.y),Mathf.RoundToInt(p.z));if(weld.TryGetValue(key,out int j))join(i,j);else weld[key]=i;}
  for(int i=0;i<t.Length;i+=3){join(t[i],t[i+1]);join(t[i],t[i+2]);}
  return t.Distinct().GroupBy(i=>find(i)).Select(g=>{var ids=g.ToArray();var b=new Bounds(f.transform.TransformPoint(v[ids[0]]),Vector3.zero);foreach(int id in ids)b.Encapsulate(f.transform.TransformPoint(v[id]));return new Piece{ids=ids,bounds=b};}).ToList();
 }
 static float Range(System.Random r,float a,float b)=>Mathf.Lerp(a,b,(float)r.NextDouble());
 static Mesh Clump(int index,int number,System.Random rng,float height)
 {
  var v=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();int sectors=8;
  float start=Range(rng,0,6.28f),arc=Range(rng,3.1f,5.9f),radius=Range(rng,.0077f,.0115f);
  // Broken, lumpy sleeves follow the rope. Uneven end heights avoid repeated rings.
  for(int j=0;j<sectors;j++)
  {
   if(rng.NextDouble()<.10)continue;int a=v.Count;float lo=Range(rng,-.5f,-.24f)*height,hi=Range(rng,.22f,.5f)*height;
   int shade=rng.Next(4);var tex=new Vector2((shade+.5f)/4,.5f);
   for(int row=0;row<3;row++)for(int side=0;side<2;side++)
   {float angle=start+arc*(j+side)/(float)sectors;float r=radius*(row==1?1.12f:.87f);v.Add(new Vector3(Mathf.Cos(angle)*r,Mathf.Lerp(lo,hi,row*.5f),Mathf.Sin(angle)*r));uv.Add(tex);}
   for(int row=0;row<2;row++){int q=a+row*2;triangles.AddRange(new[]{q,q+2,q+1,q+1,q+2,q+3});}
  }
  var m=new Mesh{name="Rope camouflage "+index+" "+number};m.SetVertices(v);m.SetUVs(0,uv);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();AssetDatabase.CreateAsset(m,Folder+"/Rope_"+index+"_"+number+".asset");return m;
 }
}
