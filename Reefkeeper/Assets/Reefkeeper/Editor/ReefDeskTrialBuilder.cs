using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    public static class ReefDeskTrialBuilder
    {
        const string Name = "WORKTABLE WHITEBOX - single deck";
        static Material wood, paper, metal;
        static Transform Box(string name,Transform parent,Vector3 pos,Vector3 size,Material mat,bool solid=false)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(parent,false);
            g.transform.localPosition=pos;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat;
            if(!solid)Object.DestroyImmediate(g.GetComponent<Collider>());
            return g.transform;
        }
        static Transform Empty(string name,Transform parent,Vector3 pos)
        { var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=pos;return t; }
        public static string Build()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Stop Play before authoring.");
            if(GameObject.Find(Name))return "Trial already exists; edit its Transform in the scene.";
            var w=Object.FindFirstObjectByType<ReefWorkshop>();
            var patches=Object.FindObjectsByType<RackDirtPatch>(FindObjectsSortMode.None).Where(p=>p.name.StartsWith("Practice spot")).ToArray();
            if(!w||patches.Length<2)throw new InvalidOperationException("Open ImmersiveOpening with its practice samples.");
            const string dir="Assets/Reefkeeper/Generated/DeskTrial";
            System.IO.Directory.CreateDirectory(dir);AssetDatabase.Refresh();
            wood=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/MusicCorner/Mc_wood_l.mat");
            paper=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/Whiteboard/BoardArtwork.mat");
            metal=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/Whiteboard/WoodShade.mat");
            var ground=GameObject.Find("Rippling sand seabed").GetComponent<Collider>();
            var at=w.brushHome.position+new Vector3(3.2f,0,-1.5f);
            if(!ground.Raycast(new Ray(at+Vector3.up*20,Vector3.down),out var floor,50))throw new Exception("No seabed under trial.");
            Physics.SyncTransforms();
            var blockers=Physics.OverlapBox(floor.point+Vector3.up*.95f,new Vector3(.85f,.8f,.55f)).Where(c=>!c.isTrigger&&c!=ground).ToArray();
            if(blockers.Length>0)throw new Exception("Trial space occupied: "+string.Join(",",blockers.Select(c=>c.name)));
            var root=new GameObject(Name).transform;Undo.RegisterCreatedObjectUndo(root.gameObject,"Create worktable trial");root.position=floor.point;
            Box("Single tabletop",root,new Vector3(0,.95f,0),new Vector3(1.5f,.055f,.72f),wood,true);
            foreach(float x in new[]{-.66f,.66f})foreach(float z in new[]{-.27f,.27f})Box("Leg",root,new Vector3(x,.46f,z),new Vector3(.065f,.92f,.065f),wood);
            // Only a small rear monitor-style support, no second working surface.
            Box("Small board stand foot",root,new Vector3(0,.995f,.27f),new Vector3(.42f,.035f,.16f),wood);
            Box("Board stand stem",root,new Vector3(0,1.15f,.29f),new Vector3(.06f,.3f,.06f),wood);
            var board=Empty("Dive board - adjust tilt here",root,new Vector3(0,1.43f,.28f));board.localRotation=Quaternion.Euler(18,0,0);
            Box("Backing",board,Vector3.zero,new Vector3(1.04f,.61f,.025f),wood);
            Box("Left fixed sheet",board,new Vector3(-.25f,0,-.025f),new Vector3(.48f,.56f,.008f),paper);
            Box("Right fixed sheet",board,new Vector3(.25f,0,-.025f),new Vector3(.48f,.56f,.008f),paper);
            var hinge=Empty("Ring spine - flip pivot",board,new Vector3(0,0,-.045f));
            var leaf=Box("Pinch or click this page",hinge,new Vector3(.25f,0,0),new Vector3(.48f,.56f,.012f),paper,true);
            var turn=hinge.gameObject.AddComponent<ReefDeskPage>();turn.hinge=hinge;turn.colliders.Add(leaf.GetComponent<Collider>());
            // Reuse the journal's existing ring mesh generator; persist one shared mesh.
            var temp=new GameObject("Temporary ring generator");temp.SetActive(false);
            var card=temp.AddComponent<DiveCardMock>();
            var method=typeof(DiveCardMock).GetMethod("Torus",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var ring=(Mesh)method.Invoke(card,new object[]{.025f,.004f,0f,360f});
            ring.name="Journal binding ring";AssetDatabase.CreateAsset(ring,dir+"/Ring.asset");Object.DestroyImmediate(temp);
            foreach(float y in new[]{-.23f,-.115f,0,.115f,.23f})
            {
                var r=Empty("Binding coil",board,new Vector3(0,y,-.025f));r.localRotation=Quaternion.Euler(0,0,90);
                r.gameObject.AddComponent<MeshFilter>().sharedMesh=ring;r.gameObject.AddComponent<MeshRenderer>().sharedMaterial=metal;
            }
            foreach(var p in patches)
            {
                var clone=Object.Instantiate(p.gameObject,root).transform;clone.name="Trial "+p.SurfaceName;
                clone.localRotation=Quaternion.identity;clone.localPosition=new Vector3(p.surfaceKind==ReefSurfaceKind.Algae?-.39f:.39f,.985f,.03f);
            }
            var trial=root.gameObject.AddComponent<ReefDeskTrial>();trial.workshop=w;
            trial.brushHome=Empty("Brush home - editable",root,new Vector3(-.4f,1.035f,-.24f));trial.brushHome.rotation=w.brushHome.rotation;
            trial.scraperHome=Empty("Scraper home - editable",root,new Vector3(.4f,1.035f,-.24f));trial.scraperHome.rotation=w.scraperHome.rotation;
            var button=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Prefabs/Props/ToolResetButton.prefab"),root);
            button.name="Reset tools";button.transform.localPosition=new Vector3(0,.98f,-.24f);button.GetComponent<ReefToolResetButton>().workshop=w;
            Arrange(trial);
            w.brushHome=trial.brushHome;w.scraperHome=trial.scraperHome;
            w.brush.transform.SetParent(trial.brushHome,true);w.scraper.transform.SetParent(trial.scraperHome,true);
            w.ReturnBrush();EditorUtility.SetDirty(w);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);EditorSceneManager.SaveScene(root.gameObject.scene);AssetDatabase.SaveAssets();Selection.activeGameObject=root.gameObject;
            return "Created single-level whitebox at "+root.position+". Blank ring-bound pages: near pinch / mouse click. Reset recalls existing tools here during Play.";
        }

        // Explicit authoring operation; no runtime placement overrides.
        public static string ArrangeExisting()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Stop Play before authoring.");
            var trial=Object.FindFirstObjectByType<ReefDeskTrial>();
            if(!trial)throw new InvalidOperationException("No worktable trial.");
            Undo.RegisterFullObjectHierarchyUndo(trial.gameObject,"Space worktable props");
            string result=Arrange(trial);
            EditorSceneManager.MarkSceneDirty(trial.gameObject.scene);
            EditorSceneManager.SaveScene(trial.gameObject.scene);
            return result;
        }
        public static Bounds LocalBounds(Transform item,Transform space)
        {
            var bounds=new Bounds();bool first=true;
            foreach(var r in item.GetComponentsInChildren<Renderer>(true))
            {
                if(!r.enabled || !r.gameObject.activeSelf)continue;
                var b=r.localBounds;
                for(int i=0;i<8;i++)
                {
                    var corner=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    var p=space.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
                }
            }
            if(first)throw new Exception("No visible geometry on "+item.name);
            return bounds;
        }
        static string Arrange(ReefDeskTrial trial)
        {
            var root=trial.transform;
            var algae=trial.GetComponentsInChildren<RackDirtPatch>().First(p=>p.surfaceKind==ReefSurfaceKind.Algae).transform;
            var coral=trial.GetComponentsInChildren<RackDirtPatch>().First(p=>p.surfaceKind==ReefSurfaceKind.FireCoral).transform;
            algae.localRotation=coral.localRotation=Quaternion.Euler(0,90,0);
            var button=trial.GetComponentInChildren<ReefToolResetButton>();
            button.resetSamples=trial.GetComponentsInChildren<RackDirtPatch>();
            button.name="Reset samples and tools";
            var brush=Object.Instantiate(trial.workshop.brush.gameObject).transform;
            var scraper=Object.Instantiate(trial.workshop.scraper.gameObject).transform;
            try
            {
                brush.SetParent(root,true);scraper.SetParent(root,true);
                brush.SetPositionAndRotation(trial.brushHome.position,trial.brushHome.rotation);
                scraper.SetPositionAndRotation(trial.scraperHome.position,trial.scraperHome.rotation);
                var items=new[]{algae,brush,button.transform,scraper,coral};
                var widths=items.Select(t=>LocalBounds(t,root).size.x).ToArray();
                const float gap=.085f;
                float total=widths.Sum()+gap*4;
                float x=-total/2;
                float maxDepth=items.Max(t=>LocalBounds(t,root).size.z);
                float rowZ=Mathf.Min(-.06f,.18f-maxDepth/2);
                float front=Mathf.Min(-.36f,rowZ-maxDepth/2-.025f);
                float top=root.Find("Single tabletop").localPosition.y+root.Find("Single tabletop").localScale.y/2;
                foreach(var item in items)
                {
                    var b=LocalBounds(item,root);
                    item.position+=root.TransformVector(new Vector3(x+b.size.x/2-b.center.x,top+.005f-b.min.y,rowZ-b.center.z));
                    x+=b.size.x+gap;
                }
                trial.brushHome.SetPositionAndRotation(brush.position,brush.rotation);
                trial.scraperHome.SetPositionAndRotation(scraper.position,scraper.rotation);
                var table=root.Find("Single tabletop");
                table.localScale=new Vector3(Mathf.Max(1.5f,total+.14f),table.localScale.y,.36f-front);
                table.localPosition=new Vector3(0,table.localPosition.y,(front+.36f)/2);
                var bounds=items.Select(t=>LocalBounds(t,root)).ToArray();
                for(int i=1;i<bounds.Length;i++)
                    if(bounds[i].min.x-bounds[i-1].max.x<.08f)throw new Exception("Layout clearance failed");
                foreach(var b in bounds)
                    if(b.min.z<front+.02f || b.max.z>.20f)throw new Exception("Prop exceeds usable tabletop depth");
                return "Left to right: algae, brush, reset, scraper, fire coral. Renderer bounds have >= 8 cm lateral clearance; samples rotated 90 degrees on tabletop. Reset restores both samples and tools.";
            }
            finally{Object.DestroyImmediate(brush.gameObject);Object.DestroyImmediate(scraper.gameObject);}
        }
    }
}
