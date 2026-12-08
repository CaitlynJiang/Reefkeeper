using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    // Editor-only authoring: no InitializeOnLoad, runtime regeneration, or scene auto-save.
    public sealed class CleaningPatchPlacement : EditorWindow
    {
        public enum Art { Algae, HangingAlgae, FireCoral }
        public enum Layout { Strip, Patch, Ring }
        [Serializable] public sealed class Settings
        {
            public Art art;
            public Layout layout;
            public float length = .30f, width = .12f, height = .20f, thickness = .025f;
            public float projectionDepth = .10f, ringInner = .65f, heading;
            public int count = 12, seed = 1;
            public float requiredTravel = 1.4f;
            public bool regrows = true;
            public Vector2 regrowSeconds = new Vector2(30f, 60f);
        }
        [SerializeField] Settings settings = new Settings();
        [SerializeField] Collider surface;
        [SerializeField] ReefWorkshop workshop;
        Preview preview;
        bool placing, dragging, located;
        Vector3 point, normal, axis;
        string error;
        [SerializeField] bool showAdvanced;
        Vector2 scroll;

        [MenuItem("Reefkeeper/Art/Cleaning patch placement")]
        public static void Open() => GetWindow<CleaningPatchPlacement>("Cleaning patches");
        void OnEnable()
        {
            SceneView.duringSceneGui += SceneGUI;
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            EditorApplication.playModeStateChanged += PlayChanged;
        }
        void OnDisable()
        {
            SceneView.duringSceneGui -= SceneGUI;
            AssemblyReloadEvents.beforeAssemblyReload -= Cancel;
            EditorApplication.playModeStateChanged -= PlayChanged;
            Cancel();
        }
        void PlayChanged(PlayModeStateChange state) { Cancel(); }
        void Cancel()
        {
            if (dragging) GUIUtility.hotControl = 0;
            preview?.Dispose(); preview = null; placing = dragging = located = false;
            SceneView.RepaintAll();
        }
        void OnGUI()
        {
            float previousLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(245f, position.width * .48f);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox("Select the coral nursery tree's trunk or platform collider. Click Start placement, then click and drag on the tree surface in the Scene view. Adjust the preview below, then confirm. Save the scene manually; confirmed placements support Undo.", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                EditorGUI.BeginChangeCheck();
                var next = (Collider)EditorGUILayout.ObjectField(new GUIContent("Coral nursery tree", "Select the tree trunk or platform collider, not an existing algae or fire coral patch. For example: RackBase_Ribs 2-2."), surface, typeof(Collider), true);
                if (next != surface) { Cancel(); surface = next; }
                if (GUILayout.Button("Use selected tree collider"))
                {
                    Cancel(); surface = Selection.activeGameObject ? Selection.activeGameObject.GetComponent<Collider>() : null;
                }
                if (!workshop && surface) workshop = Object.FindObjectsByType<ReefWorkshop>(FindObjectsSortMode.None).FirstOrDefault(w => w.gameObject.scene == surface.gameObject.scene);
                EditorGUILayout.Space(10);
                using (new EditorGUI.DisabledScope(!ValidTarget()))
                    if (GUILayout.Button(located ? "Restart placement" : "Start placement", GUILayout.Height(30))) { Cancel(); placing = true; error = null; SceneView.RepaintAll(); }
                if (placing && !located)
                    EditorGUILayout.HelpBox("Click and drag on the tree surface in the Scene view to set the placement area.", MessageType.Info);
                EditorGUILayout.Space(10);
                var previousArt = settings.art;
                settings.art = (Art)EditorGUILayout.EnumPopup("Growth type", settings.art);
                var oldDefault = previousArt == Art.FireCoral ? new Vector2(60f,120f) : new Vector2(30f,60f);
                if (settings.art != previousArt && settings.regrowSeconds == oldDefault)
                    settings.regrowSeconds = settings.art == Art.FireCoral ? new Vector2(60f,120f) : new Vector2(30f,60f);
                settings.layout = (Layout)EditorGUILayout.EnumPopup("Distribution", settings.layout);
                settings.length = EditorGUILayout.Slider("Length / ring diameter (m)", settings.length, .06f, 1.5f);
                settings.width = EditorGUILayout.Slider("Width (m)", settings.width, .03f, 1f);
                settings.heading = EditorGUILayout.Slider("Surface rotation (degrees)", settings.heading, -180, 180);
                settings.height = EditorGUILayout.Slider("Leaf / branch height (m)", settings.height, .03f, .6f);
                settings.thickness = EditorGUILayout.Slider("Base thickness (m)", settings.thickness, .003f, .08f);
                settings.count = EditorGUILayout.IntSlider("Leaf / branch count", settings.count, 1, 60);
                using (new EditorGUILayout.HorizontalScope())
                {
                    settings.seed = EditorGUILayout.IntField("Random seed", settings.seed);
                    if (GUILayout.Button("Shuffle", GUILayout.Width(68))) { settings.seed++; GUI.changed = true; }
                }
                settings.projectionDepth = EditorGUILayout.Slider("Surface projection depth (m)", settings.projectionDepth, .02f, .25f);
                if (settings.layout == Layout.Ring) settings.ringInner = EditorGUILayout.Slider("Ring inner diameter ratio", settings.ringInner, .2f, .85f);
                settings.requiredTravel = Mathf.Max(.05f, EditorGUILayout.FloatField(new GUIContent("Required cleaning travel (m)", "Total effective brush or file movement needed to clean this patch. Back-and-forth strokes accumulate; a smaller value makes cleaning faster."), settings.requiredTravel));
                settings.regrows = EditorGUILayout.Toggle("Automatic regrowth", settings.regrows);
                using (new EditorGUI.DisabledScope(!settings.regrows))
                    settings.regrowSeconds = EditorGUILayout.Vector2Field("Regrowth delay (seconds, min / max)", settings.regrowSeconds);
                showAdvanced = EditorGUILayout.Foldout(showAdvanced, "Advanced settings", true);
                if (showAdvanced)
                {
                    workshop = (ReefWorkshop)EditorGUILayout.ObjectField("Workshop manager", workshop, typeof(ReefWorkshop), true);
                    EditorGUILayout.HelpBox("Automatically linked to a ReefWorkshop in this scene. This registers the patch for cleaning progress and workshop resets; it does not choose a physical table.", MessageType.Info);
                }
                if (EditorGUI.EndChangeCheck() && located) Rebuild();
                EditorGUILayout.Space(10);
                using (new EditorGUI.DisabledScope(preview == null || !workshop))
                    if (GUILayout.Button("Confirm placement"))
                    {
                        try { var added = Commit(preview, surface, workshop, settings); preview = null; placing = located = dragging = false; Selection.activeGameObject = added.gameObject; }
                        catch (Exception e) { error = e.Message; }
                    }
                using (new EditorGUI.DisabledScope(!placing && preview == null))
                    if (GUILayout.Button(new GUIContent("Discard placement", "Discard the unconfirmed preview and exit placement. Existing confirmed patches are unchanged."))) Cancel();
                if (preview != null) EditorGUILayout.HelpBox($"{preview.growth.Count} leaves / branches in preview. Areas without surface support are skipped.", MessageType.None);
                if (!ValidTarget()) EditorGUILayout.HelpBox("Select an enabled, non-trigger collider on the coral nursery tree's trunk or platform in this scene, not an existing cleaning patch.", MessageType.Warning);
                if (ValidTarget() && !workshop) EditorGUILayout.HelpBox("No workshop manager found. Assign one in Advanced settings before confirming.", MessageType.Warning);
                if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            }
            EditorGUILayout.EndScrollView();
            EditorGUIUtility.labelWidth = previousLabelWidth;
        }
        bool ValidTarget() => surface && surface.enabled && surface.gameObject.activeInHierarchy && !surface.isTrigger && !EditorUtility.IsPersistent(surface) && !surface.GetComponentInParent<RackDirtPatch>();
        void SceneGUI(SceneView view)
        {
            if (!placing || !ValidTarget() || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var e = Event.current;
            if (e.keyCode == KeyCode.Escape && e.type == EventType.KeyDown) { Cancel(); e.Use(); Repaint(); return; }
            if (e.alt) return;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            Physics.SyncTransforms();
            bool hit = surface.Raycast(HandleUtility.GUIPointToWorldRay(e.mousePosition), out var h, 1000);
            if (hit) { Handles.color = Color.cyan; Handles.DrawWireDisc(h.point, h.normal, .015f); }
            if (e.type == EventType.MouseDown && e.button == 0 && hit)
            {
                GUIUtility.hotControl = control; dragging = located = true; point = h.point; normal = h.normal;
                axis = Vector3.ProjectOnPlane(view.camera.transform.right, normal).normalized;
                if (axis.sqrMagnitude < .5f) axis = Vector3.Cross(normal, Vector3.forward).normalized;
                Rebuild(); e.Use();
            }
            if (e.type == EventType.MouseDrag && dragging && hit)
            {
                var delta = Vector3.ProjectOnPlane(h.point - point, normal);
                if (delta.magnitude > .025f) { axis = delta.normalized; settings.length = Mathf.Clamp(delta.magnitude * 2, .06f, 1.5f); if (settings.layout != Layout.Strip) settings.width = settings.length; Rebuild(); }
                e.Use();
            }
            if (e.type == EventType.MouseUp && e.button == 0 && dragging) { GUIUtility.hotControl = 0; dragging = false; e.Use(); }
            if (located) { Handles.color = Color.yellow; Handles.DrawLine(point, point + axis * settings.length * .5f); }
            view.Repaint();
        }
        void Rebuild()
        {
            preview?.Dispose(); preview = null; error = null;
            try { preview = Build(surface, point, normal, Quaternion.AngleAxis(settings.heading, normal) * axis, settings); }
            catch (Exception e) { error = e.Message; }
            Repaint(); SceneView.RepaintAll();
        }

        public sealed class Preview : IDisposable
        {
            public GameObject root;
            public Mesh mesh;
            public Renderer coating;
            public readonly List<Transform> growth = new List<Transform>();
            public void Dispose() { if (root) Object.DestroyImmediate(root); if (mesh && !EditorUtility.IsPersistent(mesh)) Object.DestroyImmediate(mesh); root = null; mesh = null; }
        }
        const string V3 = "Assets/Reefkeeper/Generated/V3/";
        const string Folder = "Assets/Reefkeeper/Generated/CleaningPatches";
        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new InvalidOperationException("Missing asset: " + path);
            return asset;
        }
        public static Preview Build(Collider target, Vector3 point, Vector3 normal, Vector3 axis, Settings s)
        {
            if (!target || target.isTrigger || !target.enabled) throw new InvalidOperationException("Select a solid surface collider.");
            if (s.length <= 0 || s.width <= 0 || s.height <= 0 || s.projectionDepth <= 0 || s.count < 1) throw new InvalidOperationException("Placement dimensions must be positive.");
            var result = new Preview();
            try
            {
                normal.Normalize(); axis = Vector3.ProjectOnPlane(axis, normal).normalized;
                if (axis.sqrMagnitude < .5f) throw new InvalidOperationException("Choose a direction along the surface.");
                var side = Vector3.Cross(axis, normal).normalized;
                result.root = new GameObject("Preview cleaning patch") { hideFlags = HideFlags.HideAndDontSave };
                result.root.transform.SetPositionAndRotation(point, Quaternion.LookRotation(side, normal));
                var random = new System.Random(s.seed);
                var verts = new List<Vector3>(); var bases = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
                const int steps = 32;
                var valid = new bool[(steps + 1) * (steps + 1)];
                float Shape(float x, float z)
                {
                    float nx = x / (s.length * .5f), nz = z / (s.width * .5f);
                    float r = Mathf.Sqrt(nx * nx + nz * nz);
                    if (s.layout == Layout.Strip) return Mathf.Abs(nx) <= 1 && Mathf.Abs(nz) <= .82f + .12f * Mathf.Sin(nx * 7 + s.seed) ? 1 : 0;
                    if (s.layout == Layout.Ring) return r >= s.ringInner && r <= 1 ? 1 : 0;
                    return r <= .88f + .08f * Mathf.Sin(Mathf.Atan2(nz,nx) * 5 + s.seed) ? 1 : 0;
                }
                bool Seat(float x, float z, out RaycastHit hit)
                {
                    var flat = point + axis * x + side * z;
                    return target.Raycast(new Ray(flat + normal * s.projectionDepth, -normal), out hit, s.projectionDepth * 2)
                        && Vector3.Dot(hit.normal, normal) > .25f;
                }
                float Lift(float x, float z)
                {
                    if (s.art == Art.FireCoral) return .003f + s.thickness * .25f;
                    // Overlapping broad bumps give the algae base volume without rectangular pads.
                    float h = .20f;
                    for (int n = 0; n < 6; n++)
                    {
                        float a = n * 2.39996f + s.seed;
                        float dx = x / s.length - Mathf.Cos(a) * .27f, dz = z / s.width - Mathf.Sin(a) * .27f;
                        h = Mathf.Max(h, Mathf.Exp(-(dx*dx+dz*dz)*26));
                    }
                    return .003f + s.thickness * h;
                }
                for (int iz=0; iz<=steps; iz++) for (int ix=0; ix<=steps; ix++)
                {
                    float x=(ix/(float)steps-.5f)*s.length, z=(iz/(float)steps-.5f)*s.width;
                    int i=verts.Count;
                    bool supported=Seat(x,z,out var hit);
                    valid[i]=supported && Shape(x,z)>0;
                    verts.Add(result.root.transform.InverseTransformPoint(supported ? hit.point + hit.normal*Lift(x,z) : point));
                    bases.Add(result.root.transform.InverseTransformPoint(supported ? hit.point + hit.normal*.001f : point));
                    uv.Add(new Vector2(ix/(float)steps,iz/(float)steps));
                }
                for(int z=0;z<steps;z++) for(int x=0;x<steps;x++)
                {
                    int a=z*(steps+1)+x,b=a+1,c=a+steps+1,d=c+1;
                    // Skip the whole cell at unsupported edges: never bridge a platform lip.
                    if(valid[a]&&valid[b]&&valid[c]&&valid[d]) {tris.AddRange(new[]{a,c,b,b,c,d});}
                }
                if(tris.Count==0) throw new InvalidOperationException("范围没有足够的表面支撑；缩小范围或调整贴合深度。");
                // Close exposed outer/inner edges down to the sampled surface. Duplicate the
                // side vertices so the coating keeps soft top normals and a definite thickness.
                var edges=new Dictionary<(int,int),(int a,int b,int count)>();
                for(int i=0;i<tris.Count;i+=3) for(int e=0;e<3;e++)
                {
                    int a=tris[i+e],b=tris[i+(e+1)%3];var key=(Mathf.Min(a,b),Mathf.Max(a,b));
                    if(edges.TryGetValue(key,out var edge))edges[key]=(edge.a,edge.b,edge.count+1);
                    else edges[key]=(a,b,1);
                }
                foreach(var edge in edges.Values.Where(e=>e.count==1))
                {
                    int n=verts.Count,a=edge.a,b=edge.b;
                    verts.AddRange(new[]{verts[a],verts[b],bases[a],bases[b]});
                    uv.AddRange(new[]{uv[a],uv[b],uv[a],uv[b]});
                    tris.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});
                }
                result.mesh = new Mesh { name = "Surface fitted cleaning patch", hideFlags = HideFlags.HideAndDontSave };
                // Keep only vertices used by the supported cells (bounds must exclude rejected samples).
                var used=tris.Distinct().OrderBy(i=>i).ToArray(); var remap=new Dictionary<int,int>();
                for(int i=0;i<used.Length;i++)remap[used[i]]=i;
                result.mesh.SetVertices(used.Select(i=>verts[i]).ToList()); result.mesh.SetUVs(0,used.Select(i=>uv[i]).ToList());
                result.mesh.SetTriangles(tris.Select(i=>remap[i]).ToArray(),0); result.mesh.RecalculateNormals(); result.mesh.RecalculateBounds();
                var coat=new GameObject("Surface coating"); coat.transform.SetParent(result.root.transform,false);
                coat.AddComponent<MeshFilter>().sharedMesh=result.mesh;
                result.coating=coat.AddComponent<MeshRenderer>();
                result.coating.sharedMaterial=Load<Material>(s.art==Art.FireCoral ? V3+"FireCoralCoating.mat" : "Assets/Reefkeeper/Generated/PlatformAlgae/TexturedCoating.mat");
                Mesh[] meshes; Material[] materials;
                if(s.art==Art.FireCoral)
                {
                    meshes=Enumerable.Range(0,3).Select(i=>Load<Mesh>(V3+"FireCoralSpine"+i+".asset")).ToArray();
                    materials=new[]{Load<Material>(V3+"FireCoralAmber.mat")};
                }
                else if(s.art==Art.HangingAlgae)
                {
                    meshes=Enumerable.Range(0,3).Select(i=>Load<Mesh>("Assets/Reefkeeper/Generated/HangingAlgae/Ribbon_0_"+i+".asset")).ToArray();
                    materials=new[]{Load<Material>("Assets/Reefkeeper/Generated/HangingAlgae/Olive.mat")};
                }
                else
                {
                    var sample=Load<GameObject>("Assets/Reefkeeper/Prefabs/CoralGrowth/MossPad.prefab").GetComponent<RackDirtPatch>();
                    meshes=sample.growth.Select(t=>t.GetComponent<MeshFilter>().sharedMesh).Distinct().ToArray();
                    materials=sample.growth[0].GetComponent<Renderer>().sharedMaterials;
                }
                for(int attempt=0;result.growth.Count<s.count && attempt<s.count*50;attempt++)
                {
                    float x=((float)random.NextDouble()-.5f)*s.length*.95f,z=((float)random.NextDouble()-.5f)*s.width*.95f;
                    if(Shape(x,z)==0 || !Seat(x,z,out var hit))continue;
                    var mesh=meshes[result.growth.Count%meshes.Length]; var bounds=mesh.bounds;
                    float size=s.height*(.8f+(float)random.NextDouble()*.4f)/Mathf.Max(.001f,bounds.size.y);
                    var tuft=new GameObject(s.art+" "+(result.growth.Count+1)).transform; tuft.SetParent(result.root.transform,false);
                    tuft.position=hit.point+hit.normal*Lift(x,z);
                    var up=s.art==Art.HangingAlgae ? Vector3.up : (hit.normal*.8f+Vector3.up*.2f).normalized;
                    var forward=Vector3.ProjectOnPlane(side,up).normalized;
                    if(forward.sqrMagnitude<.1f)forward=Vector3.ProjectOnPlane(axis,up).normalized;
                    tuft.rotation=Quaternion.AngleAxis((float)random.NextDouble()*360,up)*Quaternion.LookRotation(forward,up);
                    var art=new GameObject("Mesh"); art.transform.SetParent(tuft,false);
                    art.transform.localScale=Vector3.one*size;
                    art.transform.localPosition=-new Vector3(bounds.center.x,s.art==Art.HangingAlgae?bounds.max.y:bounds.min.y,bounds.center.z)*size;
                    art.AddComponent<MeshFilter>().sharedMesh=mesh;art.AddComponent<MeshRenderer>().sharedMaterials=materials;
                    result.growth.Add(tuft);
                }
                foreach(var t in result.root.GetComponentsInChildren<Transform>()) t.gameObject.hideFlags=HideFlags.HideAndDontSave;
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        public static RackDirtPatch Commit(Preview preview, Collider target, ReefWorkshop workshop, Settings settings)
        {
            if(preview?.root==null || !target || !workshop || target.gameObject.scene!=workshop.gameObject.scene)
                throw new InvalidOperationException("Preview, target and workshop must belong to the same scene.");
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Reefkeeper/Generated","CleaningPatches");
            string path=AssetDatabase.GenerateUniqueAssetPath(Folder+"/"+settings.art+"_"+settings.layout+".asset");
            preview.mesh.hideFlags=HideFlags.None;
            AssetDatabase.CreateAsset(preview.mesh,path);
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Place cleaning patch");
            var root=preview.root;root.name=settings.art+" / "+settings.layout;
            foreach(var t in root.GetComponentsInChildren<Transform>())t.gameObject.hideFlags=HideFlags.None;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,target.gameObject.scene);
            // Keep a unit-scale frame: parenting a rotated patch below nonuniform scale
            // shears it. Use the nearest uniform ancestor instead in that case.
            Transform parent=target.transform;
            while(parent && (Mathf.Abs(parent.lossyScale.x-parent.lossyScale.y)>.001f || Mathf.Abs(parent.lossyScale.x-parent.lossyScale.z)>.001f)) parent=parent.parent;
            root.transform.SetParent(parent,true);
            var patch=root.AddComponent<RackDirtPatch>();patch.surfaceKind=settings.art==Art.FireCoral?ReefSurfaceKind.FireCoral:ReefSurfaceKind.Algae;
            patch.requiredTravel=settings.requiredTravel;patch.dirtVisual=preview.coating;patch.growth=preview.growth.ToArray();
            patch.regrows=settings.regrows;patch.regrowSeconds=settings.regrowSeconds;patch.regrowSeconds=patch.RegrowthDelay;
            var box=root.AddComponent<BoxCollider>();box.isTrigger=true;
            var bounds=preview.mesh.bounds;
            foreach(var r in root.GetComponentsInChildren<Renderer>())
            {
                var b=r.localBounds;
                for(int i=0;i<8;i++)bounds.Encapsulate(root.transform.InverseTransformPoint(r.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)))));
            }
            box.center=bounds.center;box.size=bounds.size+Vector3.one*.025f;
            Undo.RegisterCreatedObjectUndo(root,"Place cleaning patch");Undo.RecordObject(workshop,"Register cleaning patch");
            workshop.patches=(workshop.patches??Array.Empty<RackDirtPatch>()).Concat(new[]{patch}).ToArray();
            EditorUtility.SetDirty(workshop);PrefabUtility.RecordPrefabInstancePropertyModifications(workshop);
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);Undo.CollapseUndoOperations(group);
            preview.root=null;preview.mesh=null;
            return patch;
        }
    }
}
