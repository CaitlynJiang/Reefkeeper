using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Reefkeeper.Photos;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Reefkeeper.Editor
{
    /// <summary>Explicit prefab authoring only. All parts remain ordinary editable child Transforms.</summary>
    public static class ReefScooterBasketBuilder
    {
        const string Root = "Assets/Reefkeeper/Generated/ScooterPrototype";
        const string Folder = Root + "/MintBasket";
        const string Prefab = Root + "/ScooterPrototype.prefab";
        static Material mint, cream, grip, dark, brass, bamboo, bambooShade;

        public static string Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before authoring.");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root, "MintBasket");
            mint = Mat("Pale mint", new Color(.54f, .79f, .68f));
            cream = Mat("Warm cream", new Color(.95f, .91f, .77f));
            grip = Mat("Leather brown", new Color(.32f, .19f, .12f));
            dark = Mat("Deep teal", new Color(.10f, .22f, .22f));
            brass = Mat("Warm brass", new Color(.72f, .53f, .27f));
            bamboo = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/MusicCorner/Mc_wood_l.mat");
            bambooShade = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Materials/MusicCorner/Mc_wood.mat");
            if (!bamboo || !bambooShade) throw new InvalidOperationException("Existing wood materials missing.");
            var go = PrefabUtility.LoadPrefabContents(Prefab);
            try
            {
                var root = go.transform;
                // Rebuilding this authoring group is explicit; no editor callbacks rewrite user adjustments.
                foreach (string n in new[] { "Basket", "Turbine left", "Turbine right", "Photo clip", "Mounts" })
                    if (root.Find(n)) Object.DestroyImmediate(root.Find(n).gameObject);
                var motor = go.GetComponent<ReefScooterPrototype>();
                root.Find("Wheel").GetComponent<Renderer>().sharedMaterial = mint;
                root.Find("Crossbar").GetComponent<Renderer>().sharedMaterial = mint;
                root.Find("Hub").GetComponent<Renderer>().sharedMaterial = cream;
                root.Find("Top marker").GetComponent<Renderer>().sharedMaterial = cream;
                foreach (var handle in new[] { motor.leftGrip, motor.rightGrip })
                {
                    if (handle.transform.Find("Rounded grip " + handle.hand)) Object.DestroyImmediate(handle.transform.Find("Rounded grip " + handle.hand).gameObject);
                    handle.transform.Find("Grip visual").GetComponent<Renderer>().sharedMaterial = grip;
                    var gripShape = new MeshParts(); gripShape.Tube(.5f, 0, 1, 12);
                    var baked = NodeMesh(handle.transform, "Rounded grip " + handle.hand, gripShape, grip);
                    // Preserve the acquisition collider and its original world tolerance.
                    baked.localScale = new Vector3(.044f, .052f, .14f);
                    baked.localRotation = Quaternion.Euler(90, 0, 0);
                    handle.transform.Find("Grip visual").gameObject.SetActive(false);
                }
                foreach (var dock in go.GetComponentsInChildren<ReefToolDock>())
                {
                    dock.transform.localPosition = new Vector3(dock.name.Contains("left") ? -.235f : .235f, .18f, .035f);
                    foreach (var r in dock.GetComponentsInChildren<Renderer>()) r.sharedMaterial = r.name.Contains("pad") ? grip : cream;
                }
                var mounts = new MeshParts();
                for (int side = -1; side <= 1; side += 2)
                {
                    mounts.Beam(new Vector3(side * .22f, -.065f, .01f), new Vector3(side * .345f, .045f, .19f), .022f, .026f);
                    mounts.Beam(new Vector3(side * .14f, -.16f, 0), new Vector3(side * .16f, -.37f, .18f), .02f, .025f);
                }
                NodeMesh(root, "Mounts", mounts, cream);
                BuildBasket(root, motor);
                var view = go.GetComponent<ReefScooterPresentation>() ?? go.AddComponent<ReefScooterPresentation>();
                view.scooter = motor;
                var bubbleMaterial = BubbleMaterial();
                BuildTurbine(root, -1, bubbleMaterial, out view.leftRotor, out view.leftBubbles);
                BuildTurbine(root, 1, bubbleMaterial, out view.rightRotor, out view.rightBubbles);
                BuildPhotoClip(root);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                PrefabUtility.SaveAsPrefabAsset(go, Prefab);
                int tris = go.GetComponentsInChildren<MeshFilter>().Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);
                return $"Mint ring authored: {tris} triangles, {go.GetComponentsInChildren<MeshRenderer>().Length} mesh renderers, two 28-particle exhausts; existing grips preserved. Scene not saved.";
            }
            finally { PrefabUtility.UnloadPrefabContents(go); }
        }

        static Material Mat(string name, Color color)
        {
            string path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            material = new Material(Shader.Find("Reefkeeper/UnderWater/Toon"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_SceneLight", .6f);
            material.SetFloat("_CausticsAmount", .2f);
            material.SetFloat("_Emission", .08f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Transform Node(Transform parent, string name, Vector3 position = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false); t.localPosition = position; return t;
        }
        static Transform NodeMesh(Transform parent, string name, MeshParts geometry, Material mat)
        {
            var t = Node(parent, name);
            var mesh = geometry.Mesh(name);
            string path = Folder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); AssetDatabase.SaveAssetIfDirty(existing); }
            else { existing = mesh; AssetDatabase.CreateAsset(existing, path); }
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = existing;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return t;
        }
        static Transform Box(Transform parent, string name, Vector3 at, Vector3 size, Material mat)
        {
            var geo = new MeshParts(); geo.Box(Vector3.zero, size);
            var t = NodeMesh(parent, name, geo, mat); t.localPosition = at; return t;
        }

        static Vector3 Perimeter(int i, int count, float y, float width, float depth)
        {
            // Rounded rectangular cross-section, broad enough for a basket rather than a cylinder.
            float angle = i * Mathf.PI * 2 / count;
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            return new Vector3(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), .42f) * width, y,
                Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), .42f) * depth);
        }

        static void BuildBasket(Transform root, ReefScooterPrototype motor)
        {
            var basket = Node(root, "Basket", new Vector3(0, -.30f, .18f));
            basket.localRotation=Quaternion.Euler(0,180,0);
            var light = new MeshParts(); var shade = new MeshParts();
            const int count = 32;
            // Separate broad bamboo strips. Small alternating offsets imply weave without a dense texture.
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    float a = j / 4f, b = (j + 1) / 4f;
                    Vector3 p = Perimeter(i, count, Mathf.Lerp(-.105f, .105f, a), Mathf.Lerp(.167f, .21f, a), Mathf.Lerp(.10f, .14f, a));
                    Vector3 q = Perimeter(i, count, Mathf.Lerp(-.105f, .105f, b), Mathf.Lerp(.167f, .21f, b), Mathf.Lerp(.10f, .14f, b));
                    (i % 4 == 0 ? shade : light).Beam(p, q, .015f, .006f);
                }
            }
            for (int row = 0; row < 5; row++)
            {
                float f = (row + .3f) / 5f;
                for (int i = 0; i < count; i++)
                {
                    var a = Perimeter(i, count, Mathf.Lerp(-.10f, .10f, f), Mathf.Lerp(.17f, .213f, f), Mathf.Lerp(.103f, .143f, f));
                    var b = Perimeter(i + 1, count, a.y, Mathf.Lerp(.17f, .213f, f), Mathf.Lerp(.103f, .143f, f));
                    var offset = new Vector3(a.x, 0, a.z).normalized * (((i + row) % 2 == 0) ? .0025f : -.0025f);
                    (row % 2 == 0 ? light : shade).Beam(a + offset, b + offset, .006f, .022f);
                }
            }
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < count; i++)
                {
                    float y = ring == 0 ? -.108f : .108f, w = ring == 0 ? .17f : .214f, d = ring == 0 ? .103f : .144f;
                    shade.Beam(Perimeter(i, count, y, w, d), Perimeter(i + 1, count, y, w, d), .016f, .016f);
                }
            for (int i = 0; i < 11; i++) light.Box(new Vector3((i - 5) * .029f, -.108f, 0), new Vector3(.024f, .009f, .19f));
            NodeMesh(basket, "Bamboo weave light", light, bamboo);
            NodeMesh(basket, "Bamboo weave shade", shade, bambooShade);

            var hinge = Node(basket, "Lid hinge", new Vector3(0, .12f, .137f));
            var lidLight = new MeshParts(); var lidDark = new MeshParts();
            for (int i = 0; i < 14; i++)
            {
                float x = (i - 6.5f) * .029f;
                float depth = Mathf.Lerp(.14f, .273f, Mathf.Sqrt(Mathf.Clamp01(1 - Mathf.Pow(Mathf.Abs(x) / .215f, 4))));
                lidLight.Box(new Vector3(x, 0, -.137f), new Vector3(.025f, .007f, depth));
            }
            for (int j = 0; j < 8; j++) lidDark.Box(new Vector3(0, .003f, -.025f - j * .032f), new Vector3(.385f, .006f, .009f));
            for (int i = 0; i < count; i++)
                lidDark.Beam(Perimeter(i, count, 0, .216f, .146f) + Vector3.back * .137f,
                    Perimeter(i + 1, count, 0, .216f, .146f) + Vector3.back * .137f, .014f, .014f);
            NodeMesh(hinge, "Lid bamboo light", lidLight, bamboo);
            NodeMesh(hinge, "Lid bamboo trim", lidDark, bambooShade);
            var tab = Box(hinge, "Leather pinch tab", new Vector3(0, -.018f, -.285f), new Vector3(.045f, .055f, .015f), grip);
            var collider = tab.gameObject.AddComponent<BoxCollider>(); collider.size = new Vector3(.075f, .075f, .06f);
            var lid = basket.gameObject.AddComponent<ReefScooterBasketLid>();
            lid.hinge = hinge; lid.scooter = motor; lid.tab = collider; lid.colliders.Clear(); lid.colliders.Add(collider);
            basket.gameObject.AddComponent<ReefBasketCoralMenu>().lid=lid;
            for (int side = -1; side <= 1; side += 2)
                Box(basket, side < 0 ? "Hinge left" : "Hinge right", new Vector3(side * .115f, .116f, .137f), new Vector3(.035f, .022f, .025f), brass);
        }

        static void BuildTurbine(Transform root, int side, Material bubbles, out Transform rotor, out ParticleSystem exhaust)
        {
            string suffix = side < 0 ? "left" : "right";
            var turbine = Node(root, "Turbine " + suffix, new Vector3(side * .345f, .045f, .18f));
            var shell = new MeshParts(); shell.Tube(.093f, .081f, .21f, 24);
            NodeMesh(turbine, "Turbine shell " + suffix, shell, mint);
            var lip = new MeshParts(); lip.Tube(.096f, .077f, .018f, 24);
            NodeMesh(turbine, "Rear cream rim " + suffix, lip, cream).localPosition = Vector3.back * .105f;
            NodeMesh(turbine, "Front cream rim " + suffix, lip, cream).localPosition = Vector3.forward * .105f;
            var inner = new MeshParts(); inner.Tube(.081f, .078f, .17f, 24);
            NodeMesh(turbine, "Turbine inner " + suffix, inner, dark);
            var blades = new MeshParts();
            for (int i = 0; i < 5; i++)
            {
                var rotation = Quaternion.Euler(0, 0, i * 72);
                blades.Box(rotation * new Vector3(.037f, 0, 0), new Vector3(.068f, .028f, .009f), rotation * Quaternion.Euler(20, 0, 0));
            }
            rotor = NodeMesh(turbine, "Rotor " + suffix, blades, cream); rotor.localPosition = Vector3.back * .075f;
            var hub = new MeshParts(); hub.Tube(.019f, 0, .027f, 12);
            NodeMesh(rotor, "Rotor hub " + suffix, hub, brass);
            var bars = new MeshParts();
            for (int i = 0; i < 3; i++)
            {
                var q = Quaternion.Euler(0, 0, i * 120);
                bars.Beam(q * new Vector3(.014f, 0, -.114f), q * new Vector3(.079f, 0, -.114f), .006f, .008f);
            }
            NodeMesh(turbine, "Rear guard " + suffix, bars, dark);
            var nozzle = Node(turbine, "Bubble exhaust", Vector3.back * .125f);
            nozzle.localRotation = Quaternion.Euler(0, 180, 0); // local +Z emits behind the scooter.
            exhaust = nozzle.gameObject.AddComponent<ParticleSystem>();
            exhaust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = exhaust.main;
            main.playOnAwake = false; main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.22f, .45f);
            main.startSize = new ParticleSystem.MinMaxCurve(.009f, .026f);
            main.startColor = new Color(.76f, .95f, .95f, .7f);
            main.maxParticles = 28; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            var emission = exhaust.emission; emission.rateOverTime = 12; emission.enabled = false;
            var shape = exhaust.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 9; shape.radius = .035f;
            var velocity = exhaust.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0); velocity.y = new ParticleSystem.MinMaxCurve(.055f); velocity.z = new ParticleSystem.MinMaxCurve(0);
            var color = exhaust.colorOverLifetime; color.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.8f, .12f), new GradientAlphaKey(.5f, .65f), new GradientAlphaKey(0, 1) }); color.color = gradient;
            var renderer = exhaust.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = bubbles;
            renderer.renderMode = ParticleSystemRenderMode.Billboard; renderer.receiveShadows = false;
        }

        static Material BubbleMaterial()
        {
            string texturePath = Folder + "/Bubble.png", matPath = Folder + "/Bubble.mat";
            if (!File.Exists(texturePath))
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                    float ring = Mathf.Exp(-Mathf.Pow((r - .79f) / .055f, 2)) * .75f;
                    float glint = Mathf.Exp(-((u + .43f) * (u + .43f) + (v - .5f) * (v - .5f)) / .018f);
                    tex.SetPixel(x, y, new Color(.82f, .99f, 1, Mathf.Clamp01(ring + glint)));
                }
                tex.Apply(); File.WriteAllBytes(texturePath, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texturePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath); importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport();
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent"); mat.renderQueue = (int)RenderQueue.Transparent;
                AssetDatabase.CreateAsset(mat, matPath);
            }
            return mat;
        }

        static void BuildPhotoClip(Transform root)
        {
            var anchor = Node(root, "Photo clip", new Vector3(0, .04f, -.065f));
            anchor.gameObject.AddComponent<ReefScooterPhotoClip>();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Reefkeeper/Resources/Photos/PhotoBoard.prefab")
                .GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == "Pb_Clip_S1_R1");
            var visual = Node(anchor, "Existing red photo clip", new Vector3(0, .10f, -.005f));
            visual.localRotation = Quaternion.Euler(90, 0, 0);
            visual.gameObject.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            visual.gameObject.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
            Box(anchor, "Clip support", new Vector3(0, .09f, .045f), new Vector3(.025f, .035f, .07f), cream);
            Box(anchor, "Clip stem", new Vector3(0, .04f, .065f), new Vector3(.018f, .12f, .018f), cream);
        }

        sealed class MeshParts
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> triangles = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            public void Box(Vector3 p, Vector3 size, Quaternion q = default)
            {
                if (q == default) q = Quaternion.identity;
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = p + q * Vector3.Scale(size * .5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Quad(v[0], v[2], v[3], v[1]); Quad(v[4], v[5], v[7], v[6]);
                Quad(v[0], v[4], v[6], v[2]); Quad(v[1], v[3], v[7], v[5]);
                Quad(v[2], v[6], v[7], v[3]); Quad(v[0], v[1], v[5], v[4]);
            }
            public void Beam(Vector3 a, Vector3 b, float width, float height)
            {
                var dir = b - a;
                var up = Mathf.Abs(Vector3.Dot(dir.normalized, Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
                Box((a + b) * .5f, new Vector3(width, height, dir.magnitude + .001f), Quaternion.LookRotation(dir, up));
            }
            public void Tube(float outer, float inner, float length, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2 / count, b = (i + 1) * Mathf.PI * 2 / count;
                    var ra = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); var rb = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0);
                    var z = Vector3.forward * length * .5f;
                    Quad(ra * outer - z, rb * outer - z, rb * outer + z, ra * outer + z);
                    Quad(rb * inner - z, ra * inner - z, ra * inner + z, rb * inner + z);
                    Quad(ra * inner - z, rb * inner - z, rb * outer - z, ra * outer - z);
                    Quad(ra * outer + z, rb * outer + z, rb * inner + z, ra * inner + z);
                }
            }
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name }; m.SetVertices(vertices); m.SetTriangles(triangles, 0);
                m.RecalculateNormals(); m.RecalculateBounds(); return m;
            }
        }
    }
}
