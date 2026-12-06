// One-time, surface-fitted scene art. No runtime generation or gameplay changes.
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
public static class BuildPlatformAlgae
{
 const string Folder="Assets/Reefkeeper/Generated/PlatformAlgae";
 const int Sides=40;
 static Material material;
 static float Rand(System.Random r,float a,float b)=>Mathf.Lerp(a,b,(float)r.NextDouble());
 static RackSocket[] Sockets()=>Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Table&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae).OrderBy(s=>s.transform.parent.parent.name).ThenBy(s=>s.name).ToArray();
 public static string Main()
 {
  var scene=SceneManager.GetActiveScene();
  if(Application.isPlaying||scene.isDirty||!scene.path.EndsWith("ImmersiveOpening.unity"))throw new Exception("Saved opening scene in Edit mode required.");
  if(Directory.Exists(Folder))throw new Exception("Art already exists; preserve artist edits.");
  var sockets=Sockets();if(sockets.Length!=3)throw new Exception("Review unexpected platform count.");
  Directory.CreateDirectory("../artifacts/platform-algae");File.Copy(scene.path,"../artifacts/platform-algae/Before.unity",false);
  Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
  var palette=new Texture2D(4,1,TextureFormat.RGBA32,false){name="Soft algae greens",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
  palette.SetPixels(new[]{new Color(.12f,.21f,.055f),new Color(.20f,.29f,.075f),new Color(.27f,.34f,.095f),new Color(.33f,.40f,.14f)});palette.Apply();AssetDatabase.CreateAsset(palette,Folder+"/Palette.asset");
  material=new Material(Shader.Find("Universal Render Pipeline/Simple Lit")){name="Soft platform algae",enableInstancing=true};material.SetTexture("_BaseMap",palette);material.SetColor("_BaseColor",Color.white);material.SetColor("_SpecColor",new Color(.025f,.025f,.025f));material.SetFloat("_Smoothness",.05f);AssetDatabase.CreateAsset(material,Folder+"/Algae.mat");
  int total=0;
  for(int index=0;index<sockets.Length;index++)
  {
   var socket=sockets[index];var patch=socket.moss;var surface=socket.GetComponentInParent<MeshCollider>();var center=socket.transform.position;
   var rng=new System.Random(291129+index*97);float[] edge=new float[Sides];
   // Stop at the first missing/steep surface, then inset. Never bridge a gap to another shelf.
   for(int a=0;a<Sides;a++)
   {var direction=Direction(a*Mathf.PI*2/Sides);float limit=0;for(float r=0;r<=.32f;r+=.003f){if(!Sample(surface,center,center+direction*r,out var p))break;limit=r;}if(limit<.025f)throw new Exception("Unsupported center: "+socket.name);
    edge[a]=Mathf.Max(.014f,limit-.018f)*(.94f+.045f*Mathf.Sin(a*.73f+index)+.015f*Mathf.Cos(a*1.6f));}
   Conform(surface,center,edge,out var vertices,out var uv,out var triangles);
   var coat=MeshAsset("Coating_"+index,vertices,uv,triangles);total+=triangles.Count/3;
   if(PrefabUtility.GetNearestPrefabInstanceRoot(patch.gameObject)==patch.gameObject)PrefabUtility.UnpackPrefabInstance(patch.gameObject,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
   Undo.RecordObject(patch,"Replace platform algae art");var old=new HashSet<GameObject>(patch.growth.Where(t=>t).Select(t=>t.gameObject));old.Add(patch.dirtVisual.gameObject);foreach(var o in old)Undo.DestroyObjectImmediate(o);
   var root=new GameObject("Surface fitted algae");Undo.RegisterCreatedObjectUndo(root,"Attach platform algae");root.transform.SetParent(patch.transform,false);root.transform.position=center;root.transform.rotation=Quaternion.identity;var scale=patch.transform.lossyScale;root.transform.localScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
   patch.dirtVisual=Part(root.transform,"Thin irregular coating",coat).GetComponent<Renderer>();
   var growth=new List<Transform>();int count=index==0?6:8;
   for(int leaf=0;leaf<count;leaf++)
   {float angle=leaf*2.39996f+index;int a=Mathf.RoundToInt(Mathf.Repeat(angle,Mathf.PI*2)/(Mathf.PI*2)*Sides)%Sides;float radius=edge[a]*Rand(rng,.20f,.65f);var p=center+Direction(angle)*radius;Sample(surface,center,p,out var hit);
    var mesh=Leaf(index,leaf,rng);total+=mesh.triangles.Length/3;var go=Part(root.transform,"Curved algae leaf "+(leaf+1),mesh);go.transform.position=hit+Vector3.up*.003f;go.transform.localRotation=Quaternion.Euler(0,angle*Mathf.Rad2Deg+Rand(rng,-55,55),0);growth.Add(go.transform);}
   patch.growth=growth.ToArray();EditorUtility.SetDirty(patch);
  }
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
  return "Replaced "+sockets.Length+" platform patches; cleaning components and colliders preserved. "+RefineCoatings();
 }
 static Vector3 Direction(float angle)=>new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
 public static string RestoreProminence()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  var palette=AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/Palette.asset");
  palette.SetPixels(new[]{new Color(.12f,.21f,.055f),new Color(.20f,.29f,.075f),new Color(.27f,.34f,.095f),new Color(.33f,.40f,.14f)});palette.Apply();EditorUtility.SetDirty(palette);
  int index=0,total=0;
  foreach(var socket in Sockets())
  {
   var rng=new System.Random(291129+index*97);int count=index==0?6:8;
   for(int leaf=0;leaf<count;leaf++){Rand(rng,.20f,.65f);var m=Leaf(index,leaf,rng);total+=m.triangles.Length/3;Rand(rng,-55,55);}index++;
  }
  AssetDatabase.SaveAssets();return "Restored dark greens and original 13.5-20 cm height; 3 curved blades per clump, "+total+" foliage triangles.";
 }
 public static string RefineCoatings()
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  var coatingMaterial=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/TexturedCoating.mat");
  if(!coatingMaterial){coatingMaterial=new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/AttachedAlgae.mat")){name="Surface fitted textured algae",enableInstancing=true};AssetDatabase.CreateAsset(coatingMaterial,Folder+"/TexturedCoating.mat");}
  int index=0,total=0;
  foreach(var socket in Sockets())
  {
   var surface=socket.GetComponentInParent<MeshCollider>();var center=socket.transform.position;var edge=new float[Sides];
   for(int a=0;a<Sides;a++){float angle=a*Mathf.PI*2/Sides;float limit=0;for(float r=0;r<=.32f;r+=.003f){if(!Sample(surface,center,center+Direction(angle)*r,out var h))break;limit=r;}edge[a]=Mathf.Max(.014f,limit-.018f)*(.84f+.09f*Mathf.Sin(angle*5+index)+.055f*Mathf.Cos(angle*9+index*.4f));}
   Conform(surface,center,edge,out var v,out var uv,out var t);
   for(int i=0;i<uv.Count;i++)uv[i]=TextureUV(v[i]);
   var rng=new System.Random(391129+index*61);
   for(int bump=0;bump<4;bump++){float angle=.8f+bump*1.6f+index*.3f;int a=Mathf.RoundToInt(Mathf.Repeat(angle,Mathf.PI*2)/(Mathf.PI*2)*Sides)%Sides;var pos=center+Direction(angle)*edge[a]*.61f;AddDome(surface,center,pos,Mathf.Min(Rand(rng,.025f,.037f),edge[a]*.25f),Rand(rng,.009f,.017f),v,uv,t);}
   var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"/Coating_"+index+".asset");mesh.Clear();mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);total+=t.Count/3;
   Undo.RecordObject(socket.moss.dirtVisual,"Use existing moss texture");socket.moss.dirtVisual.sharedMaterial=coatingMaterial;EditorUtility.SetDirty(socket.moss.dirtVisual);index++;
  }
  AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());EditorSceneManager.SaveScene(SceneManager.GetActiveScene());return "Textured scalloped coatings with 4 surface-fitted domes each: "+total+" triangles.";
 }
 static Vector2 TextureUV(Vector3 p)=>new Vector2(p.x/.32f+.5f,p.z/.32f+.5f);
 static void AddDome(MeshCollider surface,Vector3 center,Vector3 position,float radius,float height,List<Vector3> vertices,List<Vector2> uv,List<int> triangles)
 {
  if(radius<.012f)return;
  var points=new List<Vector3>();const int sides=12;
  if(!Sample(surface,center,position,out var top))return;points.Add(top-center+Vector3.up*(height+.002f));
  foreach(float r in new[]{.45f,.80f,1f})for(int i=0;i<sides;i++)
  {var p=position+Direction(i*Mathf.PI*2/sides)*radius*r;if(!Sample(surface,center,p,out var hit))return;points.Add(hit-center+Vector3.up*(.0015f+height*Mathf.Sqrt(1-r*r)));}
  int start=vertices.Count;vertices.AddRange(points);uv.AddRange(points.Select(TextureUV));
  for(int a=0;a<sides;a++)triangles.AddRange(new[]{start,start+1+(a+1)%sides,start+1+a});
  for(int ring=0;ring<2;ring++)for(int a=0;a<sides;a++){int x=start+1+ring*sides+a,y=start+1+ring*sides+(a+1)%sides,z=x+sides,w=y+sides;triangles.AddRange(new[]{x,y,z,z,y,w});}
 }
 // Clip actual rack triangles to a fan of irregular outline wedges. This follows
 // every surface facet exactly, avoiding intersections from a coarse sampled grid.
 static void Conform(MeshCollider surface,Vector3 center,float[] edge,out List<Vector3> vertices,out List<Vector2> uv,out List<int> triangles)
 {
  vertices=new List<Vector3>();uv=new List<Vector2>();triangles=new List<int>();
  var mesh=surface.sharedMesh;var v=mesh.vertices.Select(p=>surface.transform.TransformPoint(p)).ToArray();var t=mesh.triangles;float max=edge.Max()+.01f;
  for(int i=0;i<t.Length;i+=3)
  {
   var a=v[t[i]];var b=v[t[i+1]];var c=v[t[i+2]];
   if(Vector3.Cross(b-a,c-a).normalized.y<.65f||Mathf.Min(a.y,Mathf.Min(b.y,c.y))>center.y+.12f||Mathf.Max(a.y,Mathf.Max(b.y,c.y))<center.y-.09f)continue;
   if(Mathf.Min(a.x,Mathf.Min(b.x,c.x))>center.x+max||Mathf.Max(a.x,Mathf.Max(b.x,c.x))<center.x-max||Mathf.Min(a.z,Mathf.Min(b.z,c.z))>center.z+max||Mathf.Max(a.z,Mathf.Max(b.z,c.z))<center.z-max)continue;
   for(int n=0;n<Sides;n++)
   {
    var p=center+Direction(n*Mathf.PI*2/Sides)*edge[n];var q=center+Direction((n+1)*Mathf.PI*2/Sides)*edge[(n+1)%Sides];
    var poly=new List<Vector3>{a,b,c};poly=Clip(poly,center,p);poly=Clip(poly,p,q);poly=Clip(poly,q,center);if(poly.Count<3)continue;
    int start=vertices.Count;foreach(var point in poly){vertices.Add(point-center+Vector3.up*.0035f);uv.Add(new Vector2(.32f+.25f*Mathf.PerlinNoise(point.x*14+4,point.z*14+2),.5f));}
    for(int j=1;j<poly.Count-1;j++){if(Vector3.Cross(poly[j]-poly[0],poly[j+1]-poly[0]).sqrMagnitude<1e-14f)continue;triangles.AddRange(new[]{start,start+j,start+j+1});}
   }
  }
 }
 static List<Vector3> Clip(List<Vector3> polygon,Vector3 a,Vector3 b)
 {
  var output=new List<Vector3>();if(polygon.Count==0)return output;
  Func<Vector3,float> side=p=>(b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);
  var previous=polygon[polygon.Count-1];float pd=side(previous);
  foreach(var current in polygon){float cd=side(current);if((cd>=0)!=(pd>=0))output.Add(Vector3.Lerp(previous,current,pd/(pd-cd)));if(cd>=0)output.Add(current);previous=current;pd=cd;}return output;
 }
 static bool Sample(MeshCollider surface,Vector3 center,Vector3 point,out Vector3 hit)
 {if(surface.Raycast(new Ray(new Vector3(point.x,center.y+.15f,point.z),Vector3.down),out var h,.24f)&&h.normal.y>.65f){hit=h.point;return true;}hit=default;return false;}
 static GameObject Part(Transform parent,string name,Mesh mesh)
 {var go=new GameObject(name);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;return go;}
 static Mesh Leaf(int index,int leaf,System.Random rng)
 {
  var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();float height=Rand(rng,.17f,.25f),width=Rand(rng,.025f,.042f),lean=Rand(rng,.019f,.035f),phase=Rand(rng,0,6),shade=Rand(rng,.27f,.5f);const int rows=8;
  for(int row=0;row<=rows;row++){float u=row/(float)rows;float half=width*.5f*(.16f+.84f*Mathf.Pow(Mathf.Sin(u*Mathf.PI),.65f));if(row==rows)half=.0006f;var mid=new Vector3(Mathf.Sin(u*4+phase)*.005f*u,height*(u-.20f*u*u*u),lean*u*u);var across=Quaternion.Euler(0,30*Mathf.Sin(u*3+phase),0)*Vector3.right;
   v.Add(mid-across*half);v.Add(mid+Vector3.forward*Mathf.Sin(u*Mathf.PI)*.004f);v.Add(mid+across*half);for(int col=0;col<3;col++)uv.Add(new Vector2(shade+.27f*u+(col==1?.035f:0),.5f));
   if(row>0){int a=(row-1)*3,b=row*3;t.AddRange(new[]{a,b,a+1,a+1,b,b+1,a+1,b+1,a+2,a+2,b+1,b+2});}}
  int n=v.Count;v.AddRange(v.ToArray());uv.AddRange(uv.ToArray());var front=t.ToArray();for(int i=0;i<front.Length;i+=3)t.AddRange(new[]{front[i]+n,front[i+2]+n,front[i+1]+n});
  var blade=v.ToArray();var bladeUV=uv.ToArray();var bladeTriangles=t.ToArray();
  for(int side=0;side<2;side++){int start=v.Count;var rotation=Quaternion.Euler(0,side==0?115:235,0);float size=side==0?.84f:.72f;foreach(var p in blade)v.Add(rotation*(p*size)+new Vector3(side==0?.007f:-.006f,0,.004f));uv.AddRange(bladeUV.Select(u=>new Vector2(u.x-.035f*(side+1),u.y)));t.AddRange(bladeTriangles.Select(x=>x+start));}
  return MeshAsset("Leaf_"+index+"_"+leaf,v,uv,t);
 }
 static Mesh MeshAsset(string name,List<Vector3> v,List<Vector2> uv,List<int> t)
 {string path=Folder+"/"+name+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);bool exists=mesh;if(!exists)mesh=new Mesh{name=name};else mesh.Clear();mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();if(!exists)AssetDatabase.CreateAsset(mesh,path);else EditorUtility.SetDirty(mesh);return mesh;}
}
