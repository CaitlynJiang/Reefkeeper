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

        static Mesh hemisphere, stickerPatch, sphere;
        static Material mint, cream, orange, stickerMaterial;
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
            shell.lid = Part("Mint lid", root.transform, hemisphere, mint);
            shell.baseShell = Part("Cream base", root.transform, hemisphere, cream);
            shell.baseShell.localRotation = Quaternion.Euler(0, 0, 180);

            var latch = Part("Coral clasp", shell.lid, sphere, orange);
            latch.localPosition = new Vector3(0, .001f, -Radius);
            latch.localScale = new Vector3(.025f, .019f, .007f);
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
                bubbles[i] = Part("Bubble", transform, sphere, i % 2 == 0 ? cream : mint);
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
                baseShell.localRotation = Quaternion.Euler(15 * burst, 0, 180 - 48 * burst);
                lid.localScale = baseShell.localScale = Vector3.one * shrink;
                for (int i = 0; i < bubbles.Length; i++)
                {
                    bubbles[i].localPosition = destinations[i] * burst;
                    bubbles[i].localScale = Vector3.one * ((.009f + .004f * (i % 3)) * Mathf.Sin(t * Mathf.PI));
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
                bubbles[i] = Part("Harvest sparkle", transform, sphere, i % 2 == 0 ? cream : mint);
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
            hemisphere = MakeHemisphere();
            stickerPatch = MakeStickerPatch();
            sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            mint = Tint(lit, "Mint glaze", new Color(.55f, .86f, .77f));
            cream = Tint(lit, "Cream glaze", new Color(.99f, .92f, .75f));
            orange = Tint(lit, "Apricot clasp", new Color(.97f, .60f, .40f));
            stickerMaterial = new Material(Resources.Load<Shader>("ScallopReward/WorldSprite"));
        }

        static Material Tint(Shader shader, string label, Color color)
        {
            var material = new Material(shader) { name = label };
            material.SetColor("_BaseColor", color);
            return material;
        }

        static Mesh MakeHemisphere()
        {
            const int segments = 24, bands = 8;
            var vertices = new List<Vector3> { Vector3.up * Radius };
            var normals = new List<Vector3> { Vector3.up };
            var indices = new List<int>();
            for (int row = 1; row <= bands; row++)
            {
                float latitude = row * Mathf.PI * .5f / bands;
                for (int col = 0; col < segments; col++)
                {
                    float azimuth = col * Mathf.PI * 2 / segments;
                    var normal = new Vector3(Mathf.Sin(latitude) * Mathf.Cos(azimuth), Mathf.Cos(latitude),
                        Mathf.Sin(latitude) * Mathf.Sin(azimuth));
                    normals.Add(normal);
                    vertices.Add(normal * Radius);
                    int here = 1 + (row - 1) * segments + col;
                    int next = 1 + (row - 1) * segments + (col + 1) % segments;
                    if (row == 1)
                        indices.AddRange(new[] { 0, next, here });
                    else
                        indices.AddRange(new[] { here - segments, next - segments, here, here, next - segments, next });
                }
            }
            int rim = vertices.Count;
            for (int i = 0; i < segments; i++)
            {
                vertices.Add(vertices[rim - segments + i]);
                normals.Add(Vector3.down);
                indices.AddRange(new[] { rim + segments, rim + i, rim + (i + 1) % segments });
            }
            vertices.Add(Vector3.zero);
            normals.Add(Vector3.down);
            var mesh = new Mesh { name = "Coral capsule half" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices, 0);
            return mesh;
        }

        // Project a square onto the front slope so the whole sticker travels with the lid.
        static Mesh MakeStickerPatch()
        {
            const int steps = 8, stride = steps + 1;
            var vertices = new Vector3[stride * stride];
            var uv = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            var indices = new List<int>();
            var center = new Vector3(0, .64f, -.77f).normalized;
            var upward = Vector3.Cross(Vector3.right, center);
            for (int y = 0; y <= steps; y++)
            for (int x = 0; x <= steps; x++)
            {
                int i = y * stride + x;
                uv[i] = new Vector2(x / (float)steps, y / (float)steps);
                var offset = ((uv[i].x - .5f) * Vector3.right + (uv[i].y - .5f) * upward) * 1.23f;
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
            Release(hemisphere);
            Release(stickerPatch);
            Release(mint);
            Release(cream);
            Release(orange);
            Release(stickerMaterial);
        }

        static void Release(Object asset)
        {
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }
    }
}
