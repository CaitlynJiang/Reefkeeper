using System;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper.Editor
{
    public static class ReefFeedBuilder
    {
        const string Art = "Assets/Reefkeeper/Art/Fertilizer";
        const string Output = "Assets/Reefkeeper/Generated/Fertilizer";
        [Serializable] class Palette { public Entry[] materials; }
        [Serializable] class Entry { public string name; public float[] color; public bool textured; }

        [MenuItem("Reefkeeper/Fertilizer/Install feed prototype")]
        public static void Build()
        {
            var scene = SceneManager.GetActiveScene();
            if (Application.isPlaying || !scene.path.EndsWith("ImmersiveOpening.unity") || scene.isDirty)
                throw new InvalidOperationException("Open the saved ImmersiveOpening scene in Edit mode.");
            if (UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>()) throw new InvalidOperationException("Feed prototype already installed; edit its scene objects directly.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "/Feed_Box.fbx");
            if (!source) throw new InvalidOperationException("Convert the source using Tools/Art/ImportFertilizer.py first.");
            var shop = UnityEngine.Object.FindFirstObjectByType<CoralShop>();
            var workshop = UnityEngine.Object.FindFirstObjectByType<ReefWorkshop>();
            Directory.CreateDirectory(Output); AssetDatabase.Refresh();
            var backup = Path.GetFullPath("../artifacts/fertilizer/ImmersiveOpening.before-feed.unity");
            Directory.CreateDirectory(Path.GetDirectoryName(backup)); if (!File.Exists(backup)) File.Copy(scene.path, backup);
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText(Art + "/palette.json"));
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Feed_Atlas.png");
            var shader = Shader.Find("Reefkeeper/UnderWater/Toon");
            var materials = palette.materials.ToDictionary(e => e.name, e =>
            {
                var c = new Color(e.color[0], e.color[1], e.color[2], e.color[3]).gamma;
                var m = Mat(e.name, shader, e.textured ? Color.white : c);
                if (e.textured) m.SetTexture("_BaseMap", texture);
                return m;
            });
            var normalizedModel = ReefFeedModelBuilder.BuildBox(source, materials);
            var root = new GameObject("Fertilizer refill - 5 scallops");
            Undo.RegisterCreatedObjectUndo(root, "Install fertilizer prototype");
            // Keep editable axes independent of the artist's tilted stall transform.
            var facing = Vector3.ProjectOnPlane(shop.cat.transform.position - shop.counterSpot.position, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, facing).normalized;
            root.transform.SetPositionAndRotation(shop.counterSpot.position + right * .73f,
                Quaternion.LookRotation(facing, Vector3.up));
            var station = root.AddComponent<ReefFeedRefill>();
            station.wallet = workshop.GetComponent<ReefScallopReward>();
            // The wallet is installed by ReefWorkshop.Awake in older authored scenes.
            if (!station.wallet) station.wallet = workshop.gameObject.AddComponent<ReefScallopReward>();
            var seat = new GameObject("Feed seat").transform; seat.SetParent(root.transform, false);
            seat.localPosition = Vector3.up * .006f; station.seat = seat;
            var rim = Mat("Refill frame", shader, new Color(.68f, .79f, .36f));
            var frame = (GameObject)PrefabUtility.InstantiatePrefab(ReefFeedModelBuilder.BuildFrame(rim), root.transform);
            frame.GetComponent<MeshRenderer>().enabled = false;
            station.placementRing = CreateRefillHologram(frame.transform);
            seat.SetParent(frame.transform, true);
            var item = new GameObject("Feed box");
            item.SetActive(false); item.transform.SetParent(root.transform, false); item.transform.localPosition = seat.localPosition;
            item.transform.localScale = Vector3.one * .6f;
            var visual = new GameObject("Feed visual").transform; visual.SetParent(item.transform, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(normalizedModel, visual);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            var rb = item.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            var collider = item.AddComponent<BoxCollider>(); collider.center = new Vector3(0, .145f, 0); collider.size = new Vector3(.20f, .29f, .16f);
            var feed = item.AddComponent<ReefFeedDispenser>();
            feed.workshop = workshop; feed.refill = station; feed.planting = workshop.GetComponent<CoralPlanting>();
            feed.visual = visual;
            feed.nozzle = model.GetComponentsInChildren<Transform>().Single(t => t.name == "Feed_Box_Socket");
            feed.flap = model.GetComponentsInChildren<Transform>().Single(t => t.name == "Feed_Box_Spout");
            feed.pelletMaterial = Mat("Feed pellet", shader, new Color(.85f, .68f, .40f));
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            feed.pelletMesh = sphere.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(sphere);
            feed.meterMaterial = Mat("Feed meter", Resources.Load<Shader>("DiveCards/JournalOverlay"), Color.white);
            var attach = new GameObject("Feed grip").transform; attach.SetParent(item.transform, false);
            attach.localPosition = new Vector3(-.013f, .3835f, .0156f); feed.attachTransform = attach;
            ReefFeedModelBuilder.FitGrabCollider(feed);
            feed.interactionManager = shop.corals.hand.interactionManager;
            feed.movementType = XRGrabInteractable.MovementType.Instantaneous;
            feed.throwOnDetach = false; feed.colliders.Add(collider);
            station.dispenser = feed;
            feed.planting.requireFertilizerTool = true;
            EditorUtility.SetDirty(feed.planting);
            var flash = new GameObject("Refill sparkle"); flash.transform.SetParent(frame.transform, false); flash.transform.localPosition = new Vector3(0, .15f, 0);
            var fx = flash.AddComponent<ParticleSystem>();
            var main = fx.main; main.playOnAwake = false; main.loop = false; main.duration = .5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .5f); main.startSpeed = new ParticleSystem.MinMaxCurve(.15f, .4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.012f, .035f); main.startColor = new Color(1, .9f, .57f);
            main.maxParticles = 28; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = fx.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, 24) });
            var shape = fx.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .08f;
            var fade = fx.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1, .8f, .35f), 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) }); fade.color = gradient;
            var sparkMaterial = Mat("Refill flash", Shader.Find("Universal Render Pipeline/Particles/Unlit"), Color.white);
            sparkMaterial.SetFloat("_Surface", 1); sparkMaterial.SetFloat("_SrcBlend", (int)BlendMode.SrcAlpha);
            sparkMaterial.SetFloat("_DstBlend", (int)BlendMode.One); sparkMaterial.SetFloat("_ZWrite", 0);
            sparkMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); sparkMaterial.renderQueue = 3000;
            fx.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMaterial;
            fx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); station.sparkle = fx;
            item.SetActive(true);
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("FEED_INSTALLED seat=" + seat.position + " nozzleUp=" + feed.nozzle.forward + " frame=" + root.transform.position);
        }

        public static MeshRenderer CreateRefillHologram(Transform frame)
        {
            var mesh = ReefFeedModelBuilder.BuildHologramFrame();
            var material = ReefFeedModelBuilder.HologramBaseMaterial();
            if (!mesh || !material) throw new InvalidOperationException("Missing record player placement hologram.");
            var go = new GameObject("Placement hologram frame", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(frame, false);
            go.transform.localPosition = Vector3.up * .007f;
            go.transform.localScale = Vector3.one;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { material, ReefFeedModelBuilder.HologramProjectionMaterial(material) };
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return renderer;
        }

        static Material Mat(string name, Shader shader, Color color)
        {
            string path = Output + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader) { name = name, enableInstancing = true }; AssetDatabase.CreateAsset(m, path); }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            return m;
        }
        static void Cube(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
