using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace Reefkeeper.Editor
{
    // Explicit authoring pass. No runtime rebuild: every anchor remains editable in the scene.
    public static class ReefScooterVisualRefinement
    {
        const string Folder="Assets/Reefkeeper/Generated/ScooterPrototype/MintBasket";
        const string Prefab="Assets/Reefkeeper/Generated/ScooterPrototype/ScooterPrototype.prefab";
        public static string Build()
        {
            if(Application.isPlaying)throw new Exception("Stop Play before authoring");
            var orange=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Interaction orange.mat");
            // Set the initial palette only when creating it. Inspector edits are authoritative.
            if(!orange){orange=new Material(AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Pale mint.mat"));orange.name="Interaction orange";orange.SetColor("_BaseColor",new Color(.91f,.61f,.39f));AssetDatabase.CreateAsset(orange,Folder+"/Interaction orange.mat");}
            var root=PrefabUtility.LoadPrefabContents(Prefab);
            try{Apply(root.transform,orange);PrefabUtility.SaveAsPrefabAsset(root,Prefab);}
            finally{PrefabUtility.UnloadPrefabContents(root);}
            foreach(var s in Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(s=>s.GetComponent<ReefScooterPresentation>()))
            {
                Apply(s.transform,orange);
                foreach(var dock in s.GetComponentsInChildren<ReefCargoDock>(true))Cargo(dock,orange);
                foreach(var t in s.GetComponentsInChildren<Transform>(true))PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                foreach(var r in s.GetComponentsInChildren<Renderer>(true))PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                EditorSceneManager.MarkSceneDirty(s.gameObject.scene);EditorSceneManager.SaveScene(s.gameObject.scene);
            }
            AssetDatabase.SaveAssets();return "Refined mint scooter visuals and scene cargo; motor, grab colliders and basket links preserved.";
        }
        static void Apply(Transform root,Material orange)
        {
            ReefScooterGripRefinement.Apply(root,orange);
            var cream=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Warm cream.mat");
            var hub=root.Find("Hub");
            var temp=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.GetComponent<MeshFilter>().sharedMesh=temp.GetComponent<MeshFilter>().sharedMesh;Object.DestroyImmediate(temp);
            hub.localScale=new Vector3(.14f,.038f,.14f);hub.localRotation=Quaternion.Euler(90,0,0);hub.GetComponent<Renderer>().sharedMaterial=cream;
            var stamp=Node(root,"Lucky hub stamp");stamp.localPosition=new Vector3(0,0,-.0395f);stamp.localRotation=Quaternion.identity;stamp.localScale=new Vector3(.071f,.095f,1);
            var decal=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Lucky blue decal.mat");
            if(!decal)
            {
                decal=new Material(Shader.Find("Universal Render Pipeline/Unlit"));decal.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Reefkeeper/Resources/EAWelcome/LuckyStampBlue.png"));
                decal.SetFloat("_AlphaClip",1);decal.SetFloat("_Cutoff",.2f);decal.EnableKeyword("_ALPHATEST_ON");decal.SetFloat("_Cull",0);decal.renderQueue=2450;
                AssetDatabase.CreateAsset(decal,Folder+"/Lucky blue decal.mat");
            }
            temp=GameObject.CreatePrimitive(PrimitiveType.Quad);Mesh(stamp,temp.GetComponent<MeshFilter>().sharedMesh,decal);Object.DestroyImmediate(temp);
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if(r.name=="Leather pinch tab" || r.name=="Existing red photo clip")r.sharedMaterials=Enumerable.Repeat(orange,r.sharedMaterials.Length).ToArray();
        }
        static void Cargo(ReefCargoDock dock,Material orange)
        {
            // The newer hanging-net authoring supersedes the old retracting tray.
            if(dock.GetComponent<ReefCoralNet>())return;
            foreach(string name in new[]{"Cargo seat","Cargo support"}){var old=dock.transform.Find(name);if(old)Object.DestroyImmediate(old.gameObject);}
            bool coral=dock.kind==ReefCargoDock.Kind.Coral;
            dock.transform.localPosition=coral?new Vector3(.30f,-.35f,.15f):new Vector3(-.30f,-.54f,.15f);
            dock.transform.localRotation=coral?Quaternion.identity:Quaternion.Euler(0,90,0);
            var group=coral?Node(dock.transform,"Retracting tray"):dock.transform;
            if(coral){group.localPosition=Vector3.zero;group.localRotation=Quaternion.identity;group.localScale=Vector3.one;group.gameObject.SetActive(true);}
            string visualName=coral?"Orange coral cradle":"Orange fertilizer hook";
            var previous=dock.transform.Find(visualName);if(coral && previous)previous.SetParent(group,false);
            var visual=Node(group,visualName);
            var shape=coral?Tube(new[]{new Vector3(-.09f,.07f,0),new Vector3(-.065f,-.015f,0),new Vector3(.055f,-.015f,0),new Vector3(.066f,.018f,0)},.010f):FertilizerHookMesh(dock.transform);
            Mesh(visual,SaveMesh(shape,coral?"Coral cradle curved":"Fertilizer hook curved"),orange);
            if(coral)
            {
                var white=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Cargo support white.mat");
                if(!white){white=new Material(orange);white.name="Cargo support white";white.SetColor("_BaseColor",new Color(.94f,.95f,.92f));AssetDatabase.CreateAsset(white,Folder+"/Cargo support white.mat");}
                visual.GetComponent<MeshRenderer>().sharedMaterial=white;
                var previousSeat=dock.transform.Find("Coral cradle seat");if(previousSeat)previousSeat.SetParent(group,false);
                var seat=Node(group,"Coral cradle seat");var temp=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Mesh(seat,temp.GetComponent<MeshFilter>().sharedMesh,orange);Object.DestroyImmediate(temp);
                seat.localPosition=new Vector3(0,-.007f,0);seat.localScale=new Vector3(.112f,.007f,.112f);
                var tray=dock.GetComponent<ReefCargoTrayVisual>();if(!tray)tray=dock.gameObject.AddComponent<ReefCargoTrayVisual>();
                tray.dock=dock;tray.visuals=group;tray.deployedLocalPosition=Vector3.zero;tray.stowedLocalPosition=new Vector3(-.10f,0,0);tray.transitionSeconds=.18f;
                EditorUtility.SetDirty(tray);
            }
            EditorUtility.SetDirty(dock);
        }
        // Mesh-only update: preserve all hand-authored anchors, rotations and material colors.
        public static string UpdateFertilizerHookMesh()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Stop Play before authoring.");
            var dock=Object.FindObjectsByType<ReefCargoDock>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .First(d=>d.kind==ReefCargoDock.Kind.Fertilizer && d.GetComponentInParent<ReefScooterPresentation>());
            var mesh=SaveMesh(FertilizerHookMesh(dock.transform),"Fertilizer hook curved");
            AssetDatabase.SaveAssetIfDirty(mesh);
            return "Updated flat over-rim hook mesh only; anchor, snapping and palette unchanged.";
        }
        static Mesh FertilizerHookMesh(Transform dock)
        {
            // Flat strap in one plane: rounded over-rim bend and a smooth J-shaped return.
            // A fixed cross-section frame avoids the twisting seen with the previous tube.
            var path=new List<Vector2>{new Vector2(-.194f,-.204f),new Vector2(-.194f,-.188f)};
            void Arc(Vector2 center,float radius,float from,float to,int steps)
            {
                for(int i=1;i<=steps;i++){float a=Mathf.Lerp(from,to,i/(float)steps)*Mathf.Deg2Rad;path.Add(center+radius*new Vector2(Mathf.Cos(a),Mathf.Sin(a)));}
            }
            Arc(new Vector2(-.204f,-.188f),.010f,0,90,6);
            path.Add(new Vector2(-.230f,-.178f));
            Arc(new Vector2(-.230f,-.188f),.010f,90,180,6);
            path.Add(new Vector2(-.240f,-.254f));
            Arc(new Vector2(-.265f,-.254f),.025f,0,-180,14);
            path.Add(new Vector2(-.290f,-.228f));
            var cross=new[]{new Vector2(-.0025f,-.014f),new Vector2(.0025f,-.014f),new Vector2(.0035f,-.013f),new Vector2(.0035f,.013f),new Vector2(.0025f,.014f),new Vector2(-.0025f,.014f),new Vector2(-.0035f,.013f),new Vector2(-.0035f,-.013f)};
            var vertices=new List<Vector3>();var triangles=new List<int>();
            var toLocal=Matrix4x4.TRS(dock.localPosition,dock.localRotation,dock.localScale).inverse;
            for(int i=0;i<path.Count;i++)
            {
                var tangent=(path[Mathf.Min(i+1,path.Count-1)]-path[Mathf.Max(i-1,0)]).normalized;
                var normal=new Vector2(-tangent.y,tangent.x);
                foreach(var c in cross){var p=path[i]+normal*c.x;vertices.Add(toLocal.MultiplyPoint3x4(new Vector3(p.x,p.y,.15f+c.y)));}
                if(i==0)continue;
                for(int j=0;j<cross.Length;j++)
                {
                    int a=(i-1)*cross.Length+j,b=(i-1)*cross.Length+(j+1)%cross.Length,c=i*cross.Length+j,d=i*cross.Length+(j+1)%cross.Length;
                    triangles.AddRange(new[]{a,b,c,b,d,c});
                }
            }
            for(int j=1;j<cross.Length-1;j++){triangles.AddRange(new[]{0,j+1,j});int end=(path.Count-1)*cross.Length;triangles.AddRange(new[]{end,end+j,end+j+1});}
            var mesh=new Mesh{name="Flat over-rim fertilizer hook"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        static Transform Node(Transform root,string name){var t=root.Find(name);if(!t){t=new GameObject(name).transform;t.SetParent(root,false);}return t;}
        static void Mesh(Transform t,Mesh mesh,Material mat){var mf=t.GetComponent<MeshFilter>();if(!mf)mf=t.gameObject.AddComponent<MeshFilter>();mf.sharedMesh=mesh;var mr=t.GetComponent<MeshRenderer>();if(!mr)mr=t.gameObject.AddComponent<MeshRenderer>();mr.sharedMaterial=mat;mr.shadowCastingMode=ShadowCastingMode.Off;}
        static Mesh SaveMesh(Mesh mesh,string name)
        {
            string path=Folder+"/"+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old)
            {
                // Mesh setters refresh the renderer buffers as well as serialized data.
                old.Clear();old.vertices=mesh.vertices;old.normals=mesh.normals;old.triangles=mesh.triangles;old.bounds=mesh.bounds;
                old.name=name;old.UploadMeshData(false);Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);return old;
            }
            mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static Mesh Tube(Vector3[] points,float radius)
        {
            var v=new List<Vector3>();var tr=new List<int>();const int n=10;
            for(int i=0;i<points.Length;i++)
            {
                var direction=(points[Mathf.Min(i+1,points.Length-1)]-points[Mathf.Max(0,i-1)]).normalized;
                var axis=Vector3.Cross(direction,Mathf.Abs(Vector3.Dot(direction,Vector3.forward))>.9f?Vector3.up:Vector3.forward).normalized;var other=Vector3.Cross(direction,axis);
                for(int j=0;j<n;j++){float a=j*Mathf.PI*2/n;v.Add(points[i]+radius*(axis*Mathf.Cos(a)+other*Mathf.Sin(a)));}
                if(i>0)for(int j=0;j<n;j++){int a=(i-1)*n+j,b=(i-1)*n+(j+1)%n,c=i*n+j,d=i*n+(j+1)%n;tr.AddRange(new[]{a,c,b,b,c,d});}
            }
            for(int j=1;j<n-1;j++){tr.AddRange(new[]{0,j,j+1});int k=(points.Length-1)*n;tr.AddRange(new[]{k,k+j+1,k+j});}
            var mesh=new Mesh();mesh.SetVertices(v);mesh.SetTriangles(tr,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
    }
}
