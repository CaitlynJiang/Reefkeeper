using System.Collections.Generic;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>
    /// The dive torch, a third tool beside the brush and the fire-coral file. It lies on the worktable with
    /// them and shares the scooter's two tool slots (<see cref="ReefToolDock"/>), so the player chooses which
    /// two tools to carry. Pinch to pick it up (bare hands) or grip (controllers). It shines while held and
    /// while it sits in a scooter slot; on the table it is off.
    /// Lighting cost is one spot light without shadows for URP/Lit objects, plus one global spot term in the
    /// reef shaders (UnderwaterCommon.hlsl), which ignore Unity's additional lights.
    /// Spawned automatically into any scene with a <see cref="ReefWorkshop"/>; no scene edits needed.
    /// </summary>
    [DefaultExecutionOrder(1150)]
    public sealed class ReefFlashlight : XRGrabInteractable, IReefToolDockable
    {
        public enum Look
        {
            GreyDiveTorch,     // Robert Ramsay's "Flashlight" (CC-BY 3.0), grey body, black head
            YellowCylinders,   // built here from cylinders, scooter safety yellow
        }

        /// <summary>Which model to build. In the Editor: menu Reefkeeper/Dive torch look.</summary>
        public static Look Style = Look.GreyDiveTorch;
        public const string StylePref = "Reefkeeper.DiveTorchLook";

        // Where it lies on the worktable, in the table's local space: front edge, between brush and file.
        public static Vector3 TablePosition = new Vector3(.03f, 1.005f, -.27f);
        public static Vector3 TableEuler = new Vector3(0f, 90f, 0f);

        public const float Length = .22f;
        public Material outlineMaterial;
        public Light Beam { get; private set; }
        public Transform Home { get; private set; }
        public ReefToolDock Dock { get; set; }
        public bool IsOn { get; private set; }

        static readonly int TorchId = Shader.PropertyToID("_UW_Torch");
        static readonly int TorchDirId = Shader.PropertyToID("_UW_TorchDir");
        static readonly int TorchColorId = Shader.PropertyToID("_UW_TorchColor");
        static ReefFlashlight shining;

        Rigidbody body;
        Renderer beamCone;
        Material lens;
        readonly List<Renderer> outlines = new List<Renderer>();
        static readonly Color LightColor = new Color(1f, .93f, .78f);
        static readonly Color LensOff = new Color(.55f, .57f, .58f), LensOn = new Color(1f, .96f, .82f);
        const float Range = 7f, OuterAngle = 52f, InnerAngle = 28f;

        // ------------------------------------------------------------------ spawning

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            shining = null;
            ClearGlobals();
#if UNITY_EDITOR
            Style = (Look)UnityEditor.EditorPrefs.GetInt(StylePref, (int)Look.GreyDiveTorch);
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) SpawnInto(SceneManager.GetSceneAt(i));
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => SpawnInto(scene);

        static void SpawnInto(Scene scene)
        {
            if (!scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<ReefFlashlight>(true)) return;
                var workshop = root.GetComponentInChildren<ReefWorkshop>(true);
                var table = workshop && workshop.brushHome ? workshop.brushHome.parent : null;
                if (!table) continue;
                var brush = workshop.brush ? workshop.brush.GetComponent<ReefBrushInteractable>() : null;
                Spawn(scene, table, brush ? brush.outlineMaterial : null);
                return;
            }
        }

        static void Spawn(Scene scene, Transform table, Material outline)
        {
            var home = new GameObject("Torch home - editable").transform;
            home.SetParent(table, false);
            home.localPosition = TablePosition;
            home.localEulerAngles = TableEuler;

            var go = new GameObject("Dive torch");
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.mass = .3f;
            var size = BuildModel(go.transform, out var lens);
            var box = go.AddComponent<BoxCollider>();
            // NearFarInteractor ignores triggers while looking for something to pinch.
            box.size = size + Vector3.one * .01f;

            var torch = go.AddComponent<ReefFlashlight>();
            torch.body = body;
            torch.Home = home;
            torch.lens = lens;
            torch.outlineMaterial = outline;   // the same pickup outline as the brush
            torch.movementType = MovementType.Instantaneous;
            torch.throwOnDetach = false;
            torch.attachEaseInTime = 0f;
            torch.useDynamicAttach = true;
            torch.matchAttachPosition = torch.matchAttachRotation = true;
            torch.snapToColliderVolume = false;
            torch.BuildLight(size.z);
            go.SetActive(true);
            torch.ReturnHome();
        }

        static Material Paint(Color color, bool unlit, string name)
        {
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.color = color;
            if (!unlit && material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .4f);
            return material;
        }

        /// <summary>Builds the chosen model with its lens along +Z, <see cref="Length"/> long and centred.
        /// Returns the collider size and the lens material (brightened while the torch is on).</summary>
        static Vector3 BuildModel(Transform root, out Material lens)
        {
            var pivot = new GameObject("Model").transform;
            pivot.SetParent(root, false);
            lens = Paint(LensOff, true, "Torch lens");
            var source = Style == Look.GreyDiveTorch ? Resources.Load<GameObject>("Flashlight/DiveTorch") : null;
            if (!source) return BuildCylinders(pivot, lens);

            // DiveTorch.obj sub-meshes, in file order: head (black), body (grey), lens.
            var paints = new[]
            {
                Paint(new Color(.10f, .11f, .12f), false, "Torch head"),
                Paint(new Color(.46f, .49f, .51f), false, "Torch body"),
                lens,
            };
            var model = Object.Instantiate(source, pivot, false);
            model.name = "Robert Ramsay flashlight";
            Bounds all = default;
            bool any = false, anyLens = false;
            Bounds lensBounds = default;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!mesh || !renderer) continue;
                var mats = new Material[mesh.subMeshCount];
                var m = filter.transform.localToWorldMatrix;
                for (int i = 0; i < mats.Length; i++)
                {
                    mats[i] = paints[Mathf.Min(i, paints.Length - 1)];
                    var b = mesh.GetSubMesh(i).bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        var p = m.MultiplyPoint3x4(corner);
                        if (!any) { all = new Bounds(p, Vector3.zero); any = true; } else all.Encapsulate(p);
                        if (i != 2) continue;
                        if (!anyLens) { lensBounds = new Bounds(p, Vector3.zero); anyLens = true; } else lensBounds.Encapsulate(p);
                    }
                }
                renderer.sharedMaterials = mats;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (!any) return BuildCylinders(pivot, lens);

            // The long axis is the largest extent; the lens sits at one end of it.
            Vector3 axis = all.size.x >= all.size.y && all.size.x >= all.size.z ? Vector3.right
                : all.size.y >= all.size.z ? Vector3.up : Vector3.forward;
            if (anyLens && Vector3.Dot(lensBounds.center - all.center, axis) < 0) axis = -axis;
            float extent = Mathf.Abs(Vector3.Dot(all.size, axis));
            float scale = Length / Mathf.Max(.001f, extent);
            var turn = Quaternion.FromToRotation(axis, Vector3.forward);
            pivot.localRotation = turn;
            pivot.localScale = Vector3.one * scale;
            pivot.localPosition = -(turn * (all.center * scale));
            var size = turn * (all.size * scale);
            return new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        }

        /// <summary>A slim torch from cylinders: yellow body, charcoal head and tail, grip rings.</summary>
        static Vector3 BuildCylinders(Transform pivot, Material lens)
        {
            var yellow = Paint(new Color(1f, .78f, .18f), false, "Torch body");
            var dark = Paint(new Color(.22f, .24f, .26f), false, "Torch head");
            float half = Length * .5f;
            Part(pivot, yellow, .036f, .15f, -.01f);                // body
            Part(pivot, dark, .046f, .045f, half - .0225f - .004f); // head
            Part(pivot, lens, .042f, .004f, half - .002f);          // lens
            Part(pivot, dark, .039f, .02f, -half + .01f);           // tail cap
            for (int i = 0; i < 4; i++) Part(pivot, dark, .040f, .004f, -.06f + i * .012f);   // grip rings
            return new Vector3(.046f, .046f, Length);
        }

        static void Part(Transform parent, Material material, float diameter, float length, float z)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = material.name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 0, z);
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            go.transform.localScale = new Vector3(diameter, length * .5f, diameter);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void BuildLight(float length)
        {
            var front = new GameObject("Beam").transform;
            front.SetParent(transform, false);
            front.localPosition = new Vector3(0, 0, length * .5f + .005f);
            Beam = front.gameObject.AddComponent<Light>();
            Beam.type = LightType.Spot;
            Beam.range = Range;
            Beam.spotAngle = OuterAngle;
            Beam.innerSpotAngle = InnerAngle;
            Beam.color = LightColor;
            Beam.intensity = 2.5f;
            Beam.shadows = LightShadows.None;
            Beam.renderMode = LightRenderMode.Auto;
            Beam.enabled = false;

            var shader = Resources.Load<Shader>("Flashlight/FlashlightBeam");
            if (!shader) return;
            var cone = new GameObject("Beam cone");
            cone.transform.SetParent(front, false);
            cone.AddComponent<MeshFilter>().sharedMesh = ConeMesh(2.4f, Mathf.Tan(OuterAngle * .5f * Mathf.Deg2Rad) * .7f);
            beamCone = cone.AddComponent<MeshRenderer>();
            beamCone.sharedMaterial = new Material(shader) { name = "Torch beam" };
            beamCone.shadowCastingMode = ShadowCastingMode.Off;
            beamCone.receiveShadows = false;
            beamCone.enabled = false;
        }

        /// <summary>An open cone from the lens along +Z; uv.y runs 0 (lens) to 1 (far end).</summary>
        static Mesh ConeMesh(float length, float slope)
        {
            const int sides = 14;
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float start = .02f;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                var normal = new Vector3(dir.x, dir.y, -slope).normalized;
                vertices.Add(dir * start); normals.Add(normal); uvs.Add(new Vector2(i / (float)sides, 0));
                vertices.Add(dir * (start + slope * length) + Vector3.forward * length); normals.Add(normal); uvs.Add(new Vector2(i / (float)sides, 1));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2;
                triangles.Add(a); triangles.Add(a + 1); triangles.Add(a + 3);
                triangles.Add(a); triangles.Add(a + 3); triangles.Add(a + 2);
            }
            var mesh = new Mesh { name = "Torch beam cone" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.forward * length * .5f, new Vector3(2, 2, 0) * (start + slope * length) + Vector3.forward * length);
            return mesh;
        }

        // ------------------------------------------------------------------ interaction

        protected override void Awake()
        {
            base.Awake();
            if (!body) body = GetComponent<Rigidbody>();
            var outline = outlineMaterial;
            if (!outline) return;
            foreach (var mesh in GetComponentsInChildren<MeshFilter>())
            {
                if (mesh.name == "Beam cone" || !mesh.sharedMesh) continue;
                var shell = new GameObject("Torch pickup outline");
                shell.transform.SetParent(mesh.transform, false);
                shell.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var r = shell.AddComponent<MeshRenderer>();
                var mats = new Material[mesh.sharedMesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = outline;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
                outlines.Add(r);
            }
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            // Pinch only, like the cleaning tools; checked while held too, so opening the pinch drops it.
            (!ReefInput.TryGetBareHand(interactor, out int hand) || ReefHands.Get(hand).Pinch) &&
            (!ReefToolMenu.BlocksWorldInput || isSelected) && !Photos.ReefPhotoMode.OwnsHands &&
            base.IsSelectableBy(interactor);

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            !ReefToolMenu.BlocksWorldInput && base.IsHoverableBy(interactor);

        protected override void OnHoverEntered(HoverEnterEventArgs args) { base.OnHoverEntered(args); RefreshOutline(); }
        protected override void OnHoverExited(HoverExitEventArgs args) { base.OnHoverExited(args); RefreshOutline(); }

        void RefreshOutline()
        {
            bool on = isHovered && !isSelected;
            foreach (var r in outlines) if (r) r.enabled = on;
        }

        protected override void OnSelectEntering(SelectEnterEventArgs args)
        {
            if (Dock) Dock.Release();
            base.OnSelectEntering(args);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            foreach (var c in colliders) c.isTrigger = true;   // a held torch doesn't shove fish or corals
            RefreshOutline();
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            foreach (var c in colliders) c.isTrigger = false;
            // Released at a free scooter tool slot: it goes in, like the brush and the file.
            // Anywhere else it stays where it was let go.
            if (!args.isCanceled && !isSelected) ReefToolDock.TryStoreReleased(this);
            RefreshOutline();
        }

        /// <summary>Puts the torch back on the worktable (the tool recall button uses this).</summary>
        public void ReturnHome()
        {
            if (Dock) Dock.Release();
            if (isSelected && interactionManager) interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            if (!Home) return;
            transform.SetPositionAndRotation(Home.position, Home.rotation);
            if (body) { body.position = Home.position; body.rotation = Home.rotation; }
        }

        public static void ReturnAllHome()
        {
            foreach (var torch in FindObjectsByType<ReefFlashlight>(FindObjectsSortMode.None)) torch.ReturnHome();
        }

        void LateUpdate()
        {
            SetOn(isSelected || Dock);
            if (IsOn) PushGlobals();
        }

        void SetOn(bool on)
        {
            if (on == IsOn) return;
            IsOn = on;
            if (Beam) Beam.enabled = on;
            if (beamCone) beamCone.enabled = on;
            if (lens) { lens.SetColor("_BaseColor", on ? LensOn : LensOff); lens.color = on ? LensOn : LensOff; }
            if (on) shining = this;
            else if (shining == this) { shining = null; ClearGlobals(); }
        }

        void PushGlobals()
        {
            if (shining != this || !Beam) return;
            var t = Beam.transform;
            float cosOuter = Mathf.Cos(OuterAngle * .5f * Mathf.Deg2Rad);
            float cosInner = Mathf.Cos(InnerAngle * .5f * Mathf.Deg2Rad);
            var c = LightColor.linear * 1.6f;
            Shader.SetGlobalVector(TorchId, new Vector4(t.position.x, t.position.y, t.position.z, 1f / Range));
            Shader.SetGlobalVector(TorchDirId, new Vector4(t.forward.x, t.forward.y, t.forward.z, cosOuter));
            Shader.SetGlobalVector(TorchColorId, new Vector4(c.r, c.g, c.b, 1f / Mathf.Max(1e-3f, cosInner - cosOuter)));
        }

        static void ClearGlobals() => Shader.SetGlobalVector(TorchId, Vector4.zero);

        protected override void OnDisable()
        {
            if (Dock) Dock.Release();
            if (shining == this) { shining = null; ClearGlobals(); }
            IsOn = false;
            base.OnDisable();
        }
    }
}
