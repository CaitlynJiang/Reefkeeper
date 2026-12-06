using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.CoralGrowthTools
{
    /// <summary>
    /// Glow kelp: giant kelp with glowing seed bulbs (Blender: glow_kelp.py).
    /// The kelp uses the seaweed "Lit Sway" shader; the seed bunch is its own model (glowing cores +
    /// clear shells), put on the "Seed_*" sockets of each kelp with a halo, and sways with its stipe
    /// (GlowKelpSeed).
    /// </summary>
    public static class GlowKelpBuilder
    {
        const string MeshDir = CoralGrowthImport.MeshDir + "GlowKelp/";
        const string TexDir = CoralGrowthImport.TextureDir + "GlowKelp/";
        const string MaterialDir = "Assets/Reefkeeper/Materials/CoralGrowth/GlowKelp";
        const string PrefabDir = "Assets/Reefkeeper/Prefabs/CoralGrowth/GlowKelp";
        const string ScenePath = "Assets/Reefkeeper/Scenes/UnderWater/TestScene_UnderWater.unity";
        const string GroveName = "Glow kelp 发光海藻";

        // name, tip sway (m), height (m), seed bunch scale: long strands lean a long way at the top
        static readonly (string name, float sway, float height, float seedScale)[] Kelps =
        {
            ("GlowKelp_Tall", 0.9f, 10f, 2.2f), ("GlowKelp_Mid", 0.7f, 7f, 2.0f), ("GlowKelp_Young", 0.45f, 4.5f, 1.6f),
        };

        [MenuItem("Reefkeeper/CoralGrowth/13. Build glow kelp - 生成发光海藻")]
        public static void BuildAndPlace()
        {
            var prefabs = BuildPrefabs();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            PlaceGrove(prefabs);
        }

        public static Dictionary<string, GameObject> BuildPrefabs()
        {
            Directory.CreateDirectory(MaterialDir);
            Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh();

            var seedMeshes = AssetDatabase.LoadAllAssetsAtPath(MeshDir + "GlowKelp_Seeds.fbx").OfType<Mesh>().ToArray();
            var seedMesh = seedMeshes.FirstOrDefault(m => m.name == "GlowKelp_Seeds");
            var shellMesh = seedMeshes.FirstOrDefault(m => m.name == "GlowKelp_SeedShells");
            if (!seedMesh || !shellMesh) throw new System.Exception($"Missing meshes in {MeshDir}GlowKelp_Seeds.fbx: run glow_kelp.py in Blender first.");
            var seedMat = MaterialAt("GlowKelp_Seeds", "Reefkeeper/UnderWater/Glow Seed", null);
            var shellMat = MaterialAt("GlowKelp_SeedShells", "Reefkeeper/UnderWater/Glow Seed Shell", null);
            var haloMat = MaterialAt("GlowKelp_Halo", "Reefkeeper/UnderWater/Glow Seed Halo", null);
            ApplySeedLook(seedMat, shellMat, haloMat);
            var haloMesh = HaloMesh();

            var result = new Dictionary<string, GameObject>();
            foreach (var (name, sway, height, seedScale) in Kelps)
            {
                string fbx = MeshDir + name + ".fbx";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var mesh = LoadMesh(fbx);
                if (!model || !mesh) { Debug.LogWarning($"[GlowKelp] Missing {fbx}"); continue; }

                Material KelpMaterial(string matName)
                {
                    var m = MaterialAt(matName, "Reefkeeper/UnderWater/Lit Sway", null);
                    m.SetFloat("_SwayAmount", sway);
                    m.SetFloat("_SwayHeight", height);
                    m.SetFloat("_SwaySpeed", 0.55f);   // tall kelp moves slower than the small seaweed
                    m.SetFloat("_Flutter", 0.04f);
                    m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + matName + ".png"));
                    EditorUtility.SetDirty(m);
                    return m;
                }
                var mat = KelpMaterial(name);

                var root = new GameObject(name);
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var stalk = root.AddComponent<MeshRenderer>();
                stalk.sharedMaterial = mat;
                var near = new List<Renderer> { stalk };
                var far = new List<Renderer>();

                // far version: same strands, a fifth of the leaves, no shadows
                var farMesh = LoadMesh(MeshDir + name + "_LOD1.fbx");
                if (farMesh)
                {
                    var lod1 = new GameObject("LOD1");
                    lod1.transform.SetParent(root.transform, false);
                    lod1.AddComponent<MeshFilter>().sharedMesh = farMesh;
                    var r = lod1.AddComponent<MeshRenderer>();
                    r.sharedMaterial = KelpMaterial(name + "_LOD1");
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    far.Add(r);
                }

                // seed sockets: "Seed_<i>_w<height on stalk>_p<stalk phase>", relative to the stalk mesh
                var meshNode = model.GetComponentsInChildren<MeshFilter>(true).First().transform;
                foreach (var socket in model.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Seed_")))
                {
                    var parts = socket.name.Split('_');
                    float w = float.Parse(parts[2].Substring(1), CultureInfo.InvariantCulture);
                    float p = float.Parse(parts[3].Substring(1), CultureInfo.InvariantCulture);

                    var seeds = new GameObject("Seeds_" + parts[1]);
                    seeds.transform.SetParent(root.transform, false);
                    // the bulbs hang under their weight: the bunch keeps the plant's up, whatever the twig does
                    seeds.transform.localPosition = meshNode.InverseTransformPoint(socket.position);
                    seeds.transform.localRotation = Quaternion.identity;
                    seeds.transform.localScale = Vector3.one * seedScale;
                    seeds.AddComponent<MeshFilter>().sharedMesh = seedMesh;
                    var pods = seeds.AddComponent<MeshRenderer>();
                    pods.sharedMaterial = seedMat;
                    pods.shadowCastingMode = ShadowCastingMode.Off;   // they are the light

                    var shell = new GameObject("Shells");
                    shell.transform.SetParent(seeds.transform, false);   // same origin: swings with the cores
                    shell.AddComponent<MeshFilter>().sharedMesh = shellMesh;
                    var shellR = shell.AddComponent<MeshRenderer>();
                    shellR.sharedMaterial = shellMat;
                    shellR.shadowCastingMode = ShadowCastingMode.Off;
                    shellR.receiveShadows = false;

                    var halo = new GameObject("Halo");
                    halo.transform.SetParent(seeds.transform, false);
                    halo.transform.localPosition = new Vector3(0, -0.1f, 0);
                    halo.AddComponent<MeshFilter>().sharedMesh = haloMesh;
                    var haloR = halo.AddComponent<MeshRenderer>();
                    haloR.sharedMaterial = haloMat;
                    haloR.shadowCastingMode = ShadowCastingMode.Off;
                    haloR.receiveShadows = false;
                    haloR.lightProbeUsage = LightProbeUsage.Off;
                    haloR.reflectionProbeUsage = ReflectionProbeUsage.Off;

                    var glow = seeds.AddComponent<GlowKelpSeed>();
                    glow.stalk = stalk;
                    glow.weight = w;
                    glow.phase = p;
                    glow.renderers = new Renderer[] { pods, shellR, haloR };
                    near.AddRange(glow.renderers);
                    far.Add(pods);                      // far off the cores and halo carry it; skip the clear skins
                    far.Add(haloR);
                }
                if (far.Count > 0)
                {
                    var lods = root.AddComponent<LODGroup>();
                    lods.SetLODs(new[] { new LOD(0.3f, near.ToArray()), new LOD(0.035f, far.ToArray()) });
                    lods.fadeMode = LODFadeMode.None;
                    lods.RecalculateBounds();
                }
                result[name] = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>
        /// A soft amber glow, like a ripe fruit lit from inside, not a lamp: saturated colours, no white-hot
        /// centre or white glass rim, a small faint halo. Applied on every build; tune the materials after.
        /// </summary>
        static void ApplySeedLook(Material seeds, Material shells, Material halo)
        {
            seeds.SetColor("_StalkColor", new Color(0.2f, 0.19f, 0.08f));   // dark plant stem, no glow
            seeds.SetColor("_GlowColor", new Color(0.95f, 0.42f, 0.06f));
            seeds.SetColor("_CoreColor", new Color(1f, 0.7f, 0.22f));
            seeds.SetFloat("_Glow", 0.7f);
            seeds.SetFloat("_NightBoost", 1.35f);
            seeds.SetFloat("_Haze", 0.2f);
            seeds.SetFloat("_Pulse", 0.15f);

            shells.SetColor("_SkinColor", new Color(0.85f, 0.62f, 0.25f));
            shells.SetColor("_RimColor", new Color(1f, 0.7f, 0.3f));
            shells.SetColor("_InnerGlow", new Color(0.95f, 0.48f, 0.1f));
            shells.SetFloat("_Clear", 0.8f);
            shells.SetFloat("_Glint", 0.35f);
            shells.SetFloat("_Glow", 0.6f);
            shells.SetFloat("_NightBoost", 1.35f);

            halo.SetColor("_GlowColor", new Color(1f, 0.55f, 0.12f));
            halo.SetFloat("_Size", 0.28f);
            halo.SetFloat("_Strength", 0.18f);
            halo.SetFloat("_NightBoost", 1.6f);
            foreach (var m in new[] { seeds, shells, halo }) EditorUtility.SetDirty(m);
        }

        /// <summary>A loose grove at the back left of the test scene: tall plants behind, young ones in front.</summary>
        public static void PlaceGrove(Dictionary<string, GameObject> prefabs)
        {
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == GroveName) Object.DestroyImmediate(r);
            var group = new GameObject(GroveName).transform;
            var rng = new System.Random(7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            void Put(string name, Vector3 at, float scale)
            {
                if (!prefabs.TryGetValue(name, out var prefab) || !prefab) return;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                inst.transform.SetPositionAndRotation(Ground(at), Quaternion.Euler(0, R(0, 360), 0));
                inst.transform.localScale = Vector3.one * scale;
            }
            Vector3 centre = new Vector3(-6.5f, 0, 7.5f);
            for (int i = 0; i < 6; i++) Put("GlowKelp_Tall", centre + new Vector3(R(-2.2f, 2.2f), 0, R(0.2f, 2.2f)), R(0.9f, 1.15f));
            for (int i = 0; i < 6; i++) Put("GlowKelp_Mid", centre + new Vector3(R(-2.6f, 2.6f), 0, R(-1.0f, 1.2f)), R(0.9f, 1.1f));
            for (int i = 0; i < 5; i++) Put("GlowKelp_Young", centre + new Vector3(R(-2.8f, 2.8f), 0, R(-2.0f, -0.2f)), R(0.85f, 1.15f));
            EditorSceneManager.MarkSceneDirty(scene);
        }

        const string MainScenePath = "Assets/Reefkeeper/Scenes/ImmersiveOpening.unity";
        const string WreckGroveName = "Glow kelp 发光海藻 · behind the wreck 沉船后";

        [MenuItem("Reefkeeper/CoralGrowth/13b. Place glow kelp in main scene - 主场景放置发光海藻")]
        public static void BuildAndPlaceInMainScene()
        {
            var prefabs = BuildPrefabs();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != MainScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            }
            PlaceBehindWreck(prefabs);
        }

        /// <summary>
        /// Main scene: a kelp forest behind the shipwreck and the rock arch (seen from the workshop, the
        /// tall strands rise over them): tall plants at the back, medium and young ones toward the arch,
        /// a few on either side framing the wreck. Skips the reef rocks; keeps the plants apart.
        /// </summary>
        public static void PlaceBehindWreck(Dictionary<string, GameObject> prefabs)
        {
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == WreckGroveName) Object.DestroyImmediate(r);   // only our own: other kelp in the scene stays
            var group = new GameObject(WreckGroveName).transform;
            var rng = new System.Random(21);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var wreck = new Vector2(1.9f, 14f);
            var placed = new List<Vector3>();

            void Scatter(string name, int count, float x0, float x1, float z0, float z1, float apart, float s0, float s1)
            {
                if (!prefabs.TryGetValue(name, out var prefab) || !prefab) return;
                for (int n = 0, tries = 0; n < count && tries < count * 40; tries++)
                {
                    var p = new Vector3(R(x0, x1), 0, R(z0, z1));
                    if (Vector2.Distance(new Vector2(p.x, p.z), wreck) < 8f) continue;      // keep clear of the wreck
                    if (!Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!hit.collider.name.StartsWith("Rippling sand")) continue;            // only on the sand, not on rocks
                    if (placed.Exists(q => Vector3.Distance(q, hit.point) < apart)) continue;
                    placed.Add(hit.point);
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                    inst.transform.SetPositionAndRotation(hit.point, Quaternion.Euler(0, R(0, 360), 0));
                    inst.transform.localScale = Vector3.one * R(s0, s1);
                    n++;
                }
            }
            // behind the arch: tall at the back, medium in the middle, young toward the arch
            // (dense: a forest, not a few strands)
            Scatter("GlowKelp_Tall", 13, -9f, 11f, 27f, 37f, 1.5f, 0.9f, 1.1f);
            Scatter("GlowKelp_Mid", 13, -8f, 10f, 23.5f, 32f, 1.25f, 0.9f, 1.1f);
            Scatter("GlowKelp_Young", 9, -7f, 9f, 22.5f, 28f, 1.0f, 0.85f, 1.15f);
            // framing the wreck on either side, toward its back
            Scatter("GlowKelp_Mid", 2, -11f, -7f, 16f, 24f, 1.8f, 0.9f, 1.05f);
            Scatter("GlowKelp_Mid", 2, 9f, 13f, 16f, 24f, 1.8f, 0.9f, 1.05f);
            Scatter("GlowKelp_Young", 2, -10f, 12f, 17f, 23f, 1.5f, 0.85f, 1.1f);
            Debug.Log($"[GlowKelp] Placed {group.childCount} glow kelp behind the shipwreck.");
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>Drops a point onto whatever collider is below it (the seabed), else keeps y.</summary>
        static Vector3 Ground(Vector3 p)
        {
            var from = p + Vector3.up * 20f;
            return Physics.Raycast(from, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        static Mesh LoadMesh(string fbx) => AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().FirstOrDefault();

        static Material MaterialAt(string name, string shaderName, System.Action<Material> firstTime)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            var shader = Shader.Find(shaderName);
            if (!shader) throw new System.Exception($"Shader '{shaderName}' not found.");
            mat = new Material(shader);
            firstTime?.Invoke(mat);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>One quad whose vertices all sit at the centre; the halo shader spreads the corners toward the eye.</summary>
        static Mesh HaloMesh()
        {
            string path = MeshDir + "GlowKelp_Halo.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh = !mesh;
            if (fresh) mesh = new Mesh { name = "GlowKelp_Halo" };
            mesh.Clear();
            mesh.vertices = new Vector3[4];
            mesh.uv = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);   // must cover the spread corners and the sway
            if (fresh) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
