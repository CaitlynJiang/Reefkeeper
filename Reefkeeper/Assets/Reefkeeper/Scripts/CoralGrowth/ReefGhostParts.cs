using System;
using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Props the player keeps bumping while shopping (the stall's coral cart, the basket barrel, the hanging roof
    /// decorations): they have no collider, and when the player's head comes close to one it fades to a ghost so it
    /// never fills the view, like the observation-sub poster. Each part fades on its own; its islands (the separate
    /// pieces of its mesh, in the part's own space) decide what "close" means.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReefGhostParts : MonoBehaviour
    {
        [Serializable]
        public sealed class Part
        {
            public MeshRenderer renderer;
            public Bounds[] islands = new Bounds[0];
            [NonSerialized] public float ghost;
            [NonSerialized] public Material[] solid, faded;
        }

        [Tooltip("See-through material (URP Unlit, transparent).")] public Material ghostTemplate;
        [Tooltip("A part fades when the head is this close to it (m).")] public float ghostDistance = .4f;
        [Range(0, 1)] public float ghostAlpha = .2f;
        public List<Part> parts = new List<Part>();

        void LateUpdate()
        {
            var view = Camera.main;
            if (!view || !ghostTemplate) return;
            var head = view.transform.position;
            foreach (var p in parts)
            {
                if (!p.renderer) continue;
                var local = p.renderer.transform.InverseTransformPoint(head);
                float reach = ghostDistance / Mathf.Max(.01f, p.renderer.transform.lossyScale.x);
                bool near = false;
                foreach (var b in p.islands) if (b.SqrDistance(local) < reach * reach) { near = true; break; }
                float target = near ? 1 : 0;
                if (Mathf.Approximately(p.ghost, target)) continue;
                p.ghost = Mathf.MoveTowards(p.ghost, target, Time.deltaTime * 4);
                if (p.ghost > 0 && p.faded == null) Fade(p);
                if (p.faded != null)
                    for (int i = 0; i < p.faded.Length; i++)
                    {
                        bool outline = p.solid[i] && p.solid[i].name.Contains("Outline");
                        var c = p.faded[i].GetColor("_BaseColor");
                        c.a = outline ? Mathf.Lerp(1, 0, p.ghost * 3) : Mathf.Lerp(1, ghostAlpha, p.ghost);   // the outline shell goes first
                        p.faded[i].SetColor("_BaseColor", c);
                    }
                if (p.ghost <= 0) Restore(p);
            }
        }

        void Fade(Part p)
        {
            p.solid = p.renderer.sharedMaterials;
            p.faded = new Material[p.solid.Length];
            for (int i = 0; i < p.solid.Length; i++)
            {
                var src = p.solid[i];
                var m = new Material(ghostTemplate);
                if (src && src.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                m.SetColor("_BaseColor", src && src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                p.faded[i] = m;
            }
            p.renderer.sharedMaterials = p.faded;
        }

        static void Restore(Part p)
        {
            if (p.faded == null) return;
            if (p.renderer) p.renderer.sharedMaterials = p.solid;
            foreach (var m in p.faded) Destroy(m);
            p.faded = null;
        }

        void OnDisable() { foreach (var p in parts) { Restore(p); p.ghost = 0; } }
    }
}
