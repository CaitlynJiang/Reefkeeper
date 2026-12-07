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
        readonly List<Renderer> parts = new List<Renderer>();
        const float DissolveSeconds = .6f;
        // About 1.4 cm noise features at full size, with finer octaves in the shader down to ~2 mm.
        const float NoiseCellsPerMetre = 70;
        static Material moteMaterial;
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
                    Vector3 s = source.transform.lossyScale;
                    material.SetFloat("_NoiseScale", Mathf.Max(.01f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z))) * NoiseCellsPerMetre);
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
                root.parts.Add(renderer);
            }
            return root;
        }

        public IEnumerator Dissolve()
        {
            var motes = CreateMotes();
            float elapsed = 0, emitted = 0;
            while (elapsed < DissolveSeconds)
            {
                float t = elapsed / DissolveSeconds;
                foreach (var material in materials) material.SetFloat("_Dissolve", t);
                transform.localScale = Vector3.one * Mathf.Lerp(1, .8f, t * t);
                // Front-loaded, fine glowing motes lift off the coral as it dissolves.
                if (motes)
                {
                    float target = 90 * Mathf.Sqrt(Mathf.Clamp01(t + Time.deltaTime / DissolveSeconds));
                    for (; emitted < target; emitted++) EmitMote(motes);
                }
                elapsed += Time.deltaTime;
                yield return null;
            }
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        ParticleSystem CreateMotes()
        {
            if (parts.Count == 0) return null;
            if (!moteMaterial)
            {
                var shader = Resources.Load<Shader>("CoralHarvest/Mote");
                if (!shader) return null;
                moteMaterial = new Material(shader) { name = "Coral harvest mote" };
            }
            // Not parented: motes keep drifting after the carried copy is destroyed.
            var go = new GameObject("Coral harvest motes");
            go.transform.position = transform.position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.duration = DissolveSeconds;
            main.maxParticles = 128; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0; main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .4f), new Keyframe(.15f, 1), new Keyframe(1, 0)));
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.8f, .5f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var noise = ps.noise; noise.enabled = true; noise.strength = .03f; noise.frequency = 2.5f; noise.quality = ParticleSystemNoiseQuality.Low;
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 1.6f; drag.limit = 10;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = moteMaterial; renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void EmitMote(ParticleSystem ps)
        {
            var part = parts[Random.Range(0, parts.Count)];
            if (!part) return;
            Bounds b = part.bounds;
            Vector3 offset = Vector3.Scale(new Vector3(Random.value - .5f, Random.value - .5f, Random.value - .5f), b.size * .8f);
            Vector3 outward = offset.sqrMagnitude > 1e-6f ? offset.normalized : Random.onUnitSphere;
            ps.Emit(new ParticleSystem.EmitParams
            {
                position = b.center + offset,
                velocity = outward * Random.Range(.03f, .09f) + Vector3.up * Random.Range(.04f, .1f),
                startSize = Random.Range(.004f, .009f),
                startLifetime = Random.Range(.6f, 1.15f),
                startColor = Color.Lerp(new Color(.7f, 1f, .85f, 1), new Color(1f, 1f, .92f, 1), Random.value * .6f)
            }, 1);
        }

        void OnDestroy() { foreach (var material in materials) if (material) Destroy(material); }
    }
}
