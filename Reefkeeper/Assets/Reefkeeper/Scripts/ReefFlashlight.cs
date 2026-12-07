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
    /// The dive torch. Pinch to pick it up (bare hands) or grip (controllers). It shines while held
    /// and while it hangs on the scooter's front mount, and is off on its home hook beside the worktable.
    /// Lighting cost is one spot light without shadows for URP/Lit objects, plus one global spot term
    /// in the reef shaders (UnderwaterCommon.hlsl), which ignore Unity's additional lights.
    /// Spawned automatically into any scene with a <see cref="ReefWorkshop"/>; no scene edits needed.
    /// </summary>
    [DefaultExecutionOrder(1150)]
    public sealed class ReefFlashlight : XRGrabInteractable
    {
        // Home hook, in the worktable's local space: hanging lens-down off the table's right end.
        public static Vector3 HomeOnTable = new Vector3(.80f, .80f, -.15f);
        // Front mount, in the scooter root's local space: under the crossbar, beam forward and a little down.
        public static Vector3 ScooterMount = new Vector3(0f, -.08f, .14f);
        public static float ScooterMountPitch = 10f;

        public const float Length = .20f;
        public Light Beam { get; private set; }
        public ReefFlashlightHook Hook { get; private set; }
        public ReefFlashlightHook Home { get; private set; }
        public bool IsOn { get; private set; }

        static readonly int TorchId = Shader.PropertyToID("_UW_Torch");
        static readonly int TorchDirId = Shader.PropertyToID("_UW_TorchDir");
        static readonly int TorchColorId = Shader.PropertyToID("_UW_TorchColor");
        static ReefFlashlight shining;
        static readonly Dictionary<Color, Material> paints = new Dictionary<Color, Material>();

        public Material outlineMaterial;
        Rigidbody body;
        Renderer beamCone;
        Material lens;
        readonly List<Renderer> outlines = new List<Renderer>();
        readonly ReefScooterContacts contacts = new ReefScooterContacts();
        static readonly Color LensOff = new Color(.20f, .22f, .24f), LensOn = new Color(1f, .95f, .78f);
        static readonly Color LightColor = new Color(1f, .93f, .78f);
        const float Range = 7f, OuterAngle = 52f, InnerAngle = 28f;

        // ------------------------------------------------------------------ spawning

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shining = null; paints.Clear(); ClearGlobals(); }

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
            // Forward (the beam) points down; the clip pad (hook -Y) faces the table's end.
            var home = ReefFlashlightHook.Create(table, "Flashlight home hook", HomeOnTable,
                Quaternion.LookRotation(Vector3.down, Vector3.right), false);

            foreach (var scooter in Object.FindObjectsByType<ReefScooterPrototype>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (scooter.gameObject.scene != scene || scooter.GetComponentInChildren<ReefFlashlightHook>(true)) continue;
                ReefFlashlightHook.Create(scooter.transform, "Flashlight mount", ScooterMount,
                    Quaternion.Euler(ScooterMountPitch, 0, 0), true);
            }

            var go = new GameObject("Dive torch");
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.mass = .3f;
            var size = BuildModel(go.transform);
            var box = go.AddComponent<BoxCollider>();
            // NearFarInteractor ignores triggers while looking for something to pinch.
            box.size = size + Vector3.one * .01f;

            var torch = go.AddComponent<ReefFlashlight>();
            torch.body = body;
            torch.Home = home;
            torch.outlineMaterial = outline;   // the same pickup outline as the brush
            torch.movementType = MovementType.Instantaneous;
            torch.throwOnDetach = false;
            torch.attachEaseInTime = 0f;
            torch.useDynamicAttach = true;
            torch.matchAttachPosition = torch.matchAttachRotation = true;
            torch.snapToColliderVolume = false;
            torch.BuildLight(size.z);
            go.SetActive(true);
            torch.HangOn(home);
        }

        /// <summary>Loads the CC0 model, points its lens along +Z and scales it to <see cref="Length"/>.
        /// Falls back to a simple cylinder if the model is missing. Returns the collider size.</summary>
        static Vector3 BuildModel(Transform root)
        {
            var pivot = new GameObject("Model").transform;
            pivot.SetParent(root, false);
            var source = Resources.Load<GameObject>("Flashlight/Flashlight");
            var body = Paint(new Color(1f, .78f, .18f), false);      // safety yellow, like the scooter
            if (!source)
            {
                var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(tube.GetComponent<Collider>());
                tube.transform.SetParent(pivot, false);
                tube.transform.localRotation = Quaternion.Euler(90, 0, 0);
                tube.transform.localScale = new Vector3(.045f, Length * .5f, .045f);
                tube.GetComponent<MeshRenderer>().sharedMaterial = body;
                return new Vector3(.045f, .045f, Length);
            }

            var model = Object.Instantiate(source, pivot, false);
            model.name = "Quaternius flashlight";
            Bounds all = default, glass = default;
            bool any = false, anyGlass = false;
            Material lensMaterial = null;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!mesh || !renderer) continue;
                var m = filter.transform.localToWorldMatrix;
                var materials = new Material[mesh.subMeshCount];
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    // The OBJ lists "Black" (the body) first and "Glass" (the lens) second.
                    bool isLens = s == 1;
                    if (isLens && !lensMaterial) lensMaterial = new Material(Paint(LensOff, true)) { name = "Torch lens" };
                    materials[s] = isLens ? lensMaterial : body;
                    var b = mesh.GetSubMesh(s).bounds;
                    foreach (var corner in Corners(b))
                    {
                        var p = m.MultiplyPoint3x4(corner);
                        if (!any) { all = new Bounds(p, Vector3.zero); any = true; } else all.Encapsulate(p);
                        if (!isLens) continue;
                        if (!anyGlass) { glass = new Bounds(p, Vector3.zero); anyGlass = true; } else glass.Encapsulate(p);
                    }
                }
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (!any) return new Vector3(.05f, .05f, Length);

            // The lens sits at one end of the longest axis; turn that end to +Z.
            Vector3 toLens = anyGlass ? glass.center - all.center : Vector3.right;
            Vector3 axis = Dominant(toLens);
            float extent = Mathf.Abs(Vector3.Dot(all.size, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z))));
            float scale = Length / Mathf.Max(.001f, extent);
            var turn = Quaternion.FromToRotation(axis, Vector3.forward);
            pivot.localRotation = turn;
            pivot.localScale = Vector3.one * scale;
            pivot.localPosition = -(turn * (all.center * scale));
            var size = turn * (all.size * scale);
            return new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        }

        static Vector3 Dominant(Vector3 v)
        {
            var a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector3(Mathf.Sign(v.x), 0, 0);
            if (a.y >= a.z) return new Vector3(0, Mathf.Sign(v.y), 0);
            return new Vector3(0, 0, Mathf.Sign(v.z));
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        internal static Material Paint(Color color, bool unlit)
        {
            var key = new Color(color.r, color.g, color.b, unlit ? 0 : 1);
            if (paints.TryGetValue(key, out var cached) && cached) return cached;
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = unlit ? "Torch unlit" : "Torch paint" };
            material.SetColor("_BaseColor", color);
            material.color = color;
            if (!unlit && material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .45f);
            paints[key] = material;
            return material;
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
                if (mesh.GetComponentInParent<ReefFlashlightHook>() || mesh.name == "Beam cone") continue;
                var shell = new GameObject("Torch pickup outline");
                shell.transform.SetParent(mesh.transform, false);
                shell.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var r = shell.AddComponent<MeshRenderer>();
                var mats = new Material[mesh.sharedMesh ? mesh.sharedMesh.subMeshCount : 1];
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
            Unhook();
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
            if (!args.isCanceled && !isSelected)
            {
                // Hang it on a free hook in reach; otherwise it stays where it was let go, like the corals.
                var hook = ReefFlashlightHook.FindNear(transform.position);
                if (hook) HangOn(hook);
            }
            RefreshOutline();
        }

        public void HangOn(ReefFlashlightHook hook)
        {
            if (!hook || hook.Occupant && hook.Occupant != this) return;
            Unhook();
            Hook = hook;
            hook.Occupant = this;
            contacts.Capture(transform);
            Follow();
        }

        internal void Unhook()
        {
            contacts.Restore();
            if (Hook && Hook.Occupant == this) Hook.Occupant = null;
            Hook = null;
        }

        /// <summary>Puts the torch back on its worktable hook (the tool recall button uses this).</summary>
        public void ReturnHome()
        {
            if (isSelected && interactionManager) interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            if (Home) HangOn(Home);
        }

        public static void ReturnAllHome()
        {
            foreach (var torch in FindObjectsByType<ReefFlashlight>(FindObjectsSortMode.None)) torch.ReturnHome();
        }

        void Follow()
        {
            if (!Hook) return;
            transform.SetPositionAndRotation(Hook.transform.position, Hook.transform.rotation);
            if (body) { body.position = transform.position; body.rotation = transform.rotation; }
        }

        void LateUpdate()
        {
            if (Hook && isSelected) Unhook();
            Follow();
            SetOn(isSelected || Hook && Hook.lightWhileHung);
            if (IsOn) PushGlobals();
        }

        void SetOn(bool on)
        {
            if (on == IsOn) return;
            IsOn = on;
            if (Beam) Beam.enabled = on;
            if (beamCone) beamCone.enabled = on;
            if (lensMaterialCache == null) foreach (var r in GetComponentsInChildren<MeshRenderer>())
                foreach (var m in r.sharedMaterials) if (m && m.name == "Torch lens") lensMaterialCache = m;
            if (lensMaterialCache) { lensMaterialCache.SetColor("_BaseColor", on ? LensOn : LensOff); lensMaterialCache.color = on ? LensOn : LensOff; }
            if (on) shining = this;
            else if (shining == this) { shining = null; ClearGlobals(); }
        }
        Material lensMaterialCache;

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
            Unhook();
            if (shining == this) { shining = null; ClearGlobals(); }
            IsOn = false;
            base.OnDisable();
        }
    }
}
