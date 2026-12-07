using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    public sealed class ReefCoralCapsuleShell : MonoBehaviour
    {
        public const float Radius = .075f;
        const float OpenSeconds = .32f;

        static Mesh stickerPatch, sphere;
        static Dictionary<string, Mesh> parts;
        static Material red, pink, cream, outline, stickerMaterial;
        static readonly List<Object> owned = new List<Object>();
        static int users;
        Transform lid, baseShell;
        bool ownsAssets;

        public static ReefCoralCapsuleShell Create(Transform parent, Texture2D icon)
        {
            var root = new GameObject("Coral capsule shell");
            root.transform.SetParent(parent, false);
            var shell = root.AddComponent<ReefCoralCapsuleShell>();
            if (users == 0) BuildAssets();
            users++;
            shell.ownsAssets = true;
            // Speckled coral lid; pale base with the wavy cream seam and the scallop clasp (Blender:
            // Editor/CoralGrowth/Blender/coral_capsule.py). The lid flies off when it opens.
            shell.lid = Group("Coral lid", root.transform);
            shell.baseShell = Group("Pink base", root.transform);
            AddParts(shell.lid, ("Lid_Red", red), ("Lid_Specks", pink), ("Lid_Outline", outline));
            AddParts(shell.baseShell, ("Base_Pink", pink), ("Base_Lip", cream), ("Base_Outline", outline),
                ("Clasp_Back", outline), ("Clasp_Shell", cream), ("Clasp_Knob", red), ("Clasp_KnobOutline", outline));
            if (icon)
            {
                var sticker = Part("Species sticker", shell.lid, stickerPatch, stickerMaterial);
                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_MainTex", icon);
                sticker.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
            }
            return shell;
        }

        public IEnumerator Open()
        {
            var bubbles = new Transform[6];
            var destinations = new Vector3[bubbles.Length];
            for (int i = 0; i < bubbles.Length; i++)
            {
                float angle = i * 2.4f;
                destinations[i] = new Vector3(Mathf.Cos(angle) * .09f, .09f + .035f * (i % 3), Mathf.Sin(angle) * .09f);
                bubbles[i] = Part("Bubble", transform, sphere, i % 2 == 0 ? cream : pink);
                bubbles[i].localScale = Vector3.zero;
            }

            float elapsed = 0;
            while (elapsed < OpenSeconds)
            {
                float t = Mathf.Clamp01(elapsed / OpenSeconds);
                float burst = 1 - (1 - t) * (1 - t);
                float shrink = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, 1, t));
                lid.localPosition = new Vector3(-.04f, .09f, 0) * burst;
                baseShell.localPosition = new Vector3(.045f, -.01f, 0) * burst;
                lid.localRotation = Quaternion.Euler(-35 * burst, 0, 55 * burst);
                baseShell.localRotation = Quaternion.Euler(15 * burst, 0, -48 * burst);
                lid.localScale = baseShell.localScale = Vector3.one * shrink;
                for (int i = 0; i < bubbles.Length; i++)
                {
                    bubbles[i].localPosition = destinations[i] * burst;
                    bubbles[i].localScale = Vector3.one * ((.005f + .0025f * (i % 3)) * Mathf.Sin(t * Mathf.PI));
                }
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            gameObject.SetActive(false);
        }

        public IEnumerator Appear()
        {
            var bubbles = new Transform[10];
            for (int i = 0; i < bubbles.Length; i++)
                bubbles[i] = Part("Harvest sparkle", transform, sphere, i % 2 == 0 ? cream : pink);
            float elapsed = 0;
            while (elapsed < .4f)
            {
                float t = elapsed / .4f;
                transform.localScale = Vector3.one * Mathf.SmoothStep(.05f, 1, Mathf.Clamp01(t * 2));
                for (int i = 0; i < bubbles.Length; i++)
                {
                    float angle = i * 2.4f;
                    bubbles[i].localPosition = new Vector3(Mathf.Cos(angle), (i % 3 - 1) * .7f, Mathf.Sin(angle)) * (.09f + t * .12f);
                    bubbles[i].localScale = Vector3.one * (.012f * Mathf.Sin(t * Mathf.PI));
                }
                elapsed += Time.deltaTime;
                yield return null;
            }
            transform.localScale = Vector3.one;
            foreach (var bubble in bubbles) if (bubble) Destroy(bubble.gameObject);
        }

        static Transform Group(string groupName, Transform parent)
        {
            var group = new GameObject(groupName).transform;
            group.SetParent(parent, false);
            return group;
        }

        static void AddParts(Transform parent, params (string mesh, Material material)[] list)
        {
            foreach (var (mesh, material) in list)
                if (parts.TryGetValue(mesh, out var m)) Part(mesh, parent, m, material);
        }

        static Transform Part(string partName, Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(partName, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        static void BuildAssets()
        {
            parts = LoadParts("CoralCapsule/CapsuleMeshes");
            stickerPatch = MakeStickerPatch();
            sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var toon = Shader.Find("Reefkeeper/UnderWater/Toon") ?? Shader.Find("Universal Render Pipeline/Lit");
            red = Tint(toon, "Capsule coral red", new Color32(0xD9, 0x70, 0x5E, 0xFF));
            pink = Tint(toon, "Capsule pale pink", new Color32(0xE8, 0xC3, 0xB9, 0xFF));
            cream = Tint(toon, "Capsule cream", new Color32(0xF6, 0xE6, 0xDC, 0xFF));
            var line = Shader.Find("Reefkeeper/UnderWater/Outline") ?? Shader.Find("Universal Render Pipeline/Unlit");
            outline = Tint(line, "Capsule outline", new Color32(0x4A, 0x2C, 0x24, 0xFF));
            stickerMaterial = new Material(Resources.Load<Shader>("ScallopReward/WorldSprite"));
            owned.Add(stickerPatch);
            owned.AddRange(new Object[] { red, pink, cream, outline, stickerMaterial });
        }

        // Parts written by coral_capsule.py: name, vertices (position + normal), uint16 triangles.
        static Dictionary<string, Mesh> LoadParts(string resource)
        {
            var result = new Dictionary<string, Mesh>();
            var data = Resources.Load<TextAsset>(resource);
            if (!data) { Debug.LogError("[CoralCapsule] Missing Resources/" + resource); return result; }
            using (var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(data.bytes)))
            {
                int count = reader.ReadInt32();
                for (int p = 0; p < count; p++)
                {
                    string name = System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                    int vertexCount = reader.ReadInt32();
                    var vertices = new Vector3[vertexCount];
                    var normals = new Vector3[vertexCount];
                    for (int i = 0; i < vertexCount; i++)
                    {
                        vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                        normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    }
                    var indices = new int[reader.ReadInt32()];
                    for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadUInt16();
                    var mesh = new Mesh { name = "Coral capsule " + name, vertices = vertices, normals = normals };
                    mesh.SetTriangles(indices, 0);
                    mesh.RecalculateBounds();
                    result[name] = mesh;
                    owned.Add(mesh);
                }
            }
            Resources.UnloadAsset(data);
            return result;
        }

        static Material Tint(Shader shader, string label, Color color)
        {
            var material = new Material(shader) { name = label };
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            return material;
        }

        // Project a square onto the lid's upper front so the whole sticker travels with the lid.
        static Mesh MakeStickerPatch()
        {
            const int steps = 8, stride = steps + 1;
            var vertices = new Vector3[stride * stride];
            var uv = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            var indices = new List<int>();
            var center = new Vector3(0, .9f, -.44f).normalized;
            var upward = Vector3.Cross(Vector3.right, center);
            for (int y = 0; y <= steps; y++)
            for (int x = 0; x <= steps; x++)
            {
                int i = y * stride + x;
                uv[i] = new Vector2(x / (float)steps, y / (float)steps);
                var offset = ((uv[i].x - .5f) * Vector3.right + (uv[i].y - .5f) * upward) * .95f;
                vertices[i] = (center + offset).normalized * (Radius + .0005f);
                colors[i] = new Color32(255, 255, 255, 255);
                if (x < steps && y < steps)
                    indices.AddRange(new[] { i, i + stride, i + 1, i + 1, i + stride, i + stride + 1 });
            }
            var mesh = new Mesh { name = "Curved species sticker", vertices = vertices, uv = uv, colors32 = colors };
            mesh.SetTriangles(indices, 0);
            return mesh;
        }

        void OnDestroy()
        {
            if (!ownsAssets || --users != 0) return;
            foreach (var asset in owned) Release(asset);
            owned.Clear();
            parts = null;
        }

        static void Release(Object asset)
        {
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }
    }
}
