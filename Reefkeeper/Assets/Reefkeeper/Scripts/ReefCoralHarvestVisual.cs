using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper
{
    // Copy only the visible meshes: never carry nursery sockets, growth scripts or physics.
    public sealed class ReefCoralHarvestVisual : MonoBehaviour
    {
        readonly List<Material> materials = new List<Material>();
        public static ReefCoralHarvestVisual Capture(Transform mature, Transform parent)
        {
            var root = new GameObject("Carried mature coral").AddComponent<ReefCoralHarvestVisual>();
            root.transform.SetParent(parent, false);
            var shader = Resources.Load<Shader>("CoralHarvest/Dissolve");
            foreach (var source in mature.GetComponentsInChildren<MeshRenderer>())
            {
                if (!source.enabled || !source.TryGetComponent<MeshFilter>(out var mesh) || !mesh.sharedMesh) continue;
                var part = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                part.transform.localScale = source.transform.lossyScale;
                part.transform.SetParent(root.transform, true);
                part.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var copies = new Material[source.sharedMaterials.Length];
                for (int i = 0; i < copies.Length; i++)
                {
                    var original = source.sharedMaterials[i];
                    var material = new Material(shader);
                    if (original)
                    {
                        string color = original.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                        string map = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                        if (original.HasProperty(color)) material.SetColor("_BaseColor", original.GetColor(color));
                        if (original.HasProperty(map))
                        {
                            material.SetTexture("_BaseMap", original.GetTexture(map));
                            material.SetTextureScale("_BaseMap", original.GetTextureScale(map));
                            material.SetTextureOffset("_BaseMap", original.GetTextureOffset(map));
                        }
                    }
                    copies[i] = material; root.materials.Add(material);
                }
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = copies;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return root;
        }

        public IEnumerator Dissolve()
        {
            float elapsed = 0;
            while (elapsed < .45f)
            {
                float t = elapsed / .45f;
                foreach (var material in materials) material.SetFloat("_Dissolve", t);
                transform.localScale = Vector3.one * Mathf.Lerp(1, .65f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy() { foreach (var material in materials) if (material) Destroy(material); }
    }
}
