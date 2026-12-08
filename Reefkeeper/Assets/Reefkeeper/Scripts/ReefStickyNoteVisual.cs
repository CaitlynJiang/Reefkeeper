using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper
{
    /// <summary>
    /// What a sticky note looks like: coloured paper with a title, a few lines and a footer. The object lies on
    /// the table (its XZ plane); the note leans back on a small wooden wedge, one solid piece with a lip in
    /// front, reading from the object's -Z side. Note and wedge are picked up together. Every field below is
    /// live in Edit mode; the built visuals are never saved into the scene.
    /// 便利贴外观：所有字段在编辑模式下实时预览（文字、字号、颜色、边距、倾斜角度、支架）。
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class ReefStickyNoteVisual : MonoBehaviour
    {
        [Header("Text 文字")]
        public string title = "NOTE";
        [TextArea(3, 8)] public string body = "";
        public string footer = "";

        [Header("Paper 纸")]
        public Color paper = new Color(1f, .90f, .45f);
        public Color ink = new Color(.08f, .12f, .11f);
        [Tooltip("Width and height (m).\n宽高（米）")] public Vector2 size = new Vector2(.28f, .16f);
        public bool glueStrip = true;

        [Header("Layout 排版 (canvas units: the note is 600 wide)")]
        [Range(8, 80)] public int padding = 30;
        [Range(16, 64)] public int titleFontSize = 42;
        public TextAnchor titleAlignment = TextAnchor.MiddleLeft;
        public bool titleDivider = true;
        [Range(16, 48)] public int bodyFontSize = 28;
        [Range(.8f, 1.6f)] public float bodyLineSpacing = 1.15f;
        public TextAnchor bodyAlignment = TextAnchor.UpperLeft;
        [Range(12, 48)] public int footerFontSize = 30;
        public TextAnchor footerAlignment = TextAnchor.MiddleCenter;
        [Tooltip("Footer colour (teal stands out on both papers).\n底部文字颜色")] public Color footerColor = new Color(.02f, .48f, .52f);
        [Range(0, 120), Tooltip("Gap between the footer and the bottom edge (canvas units).\n底部文字离下边的距离")] public int footerBottomMargin = 40;
        [Tooltip("Optional: replaces the HUD fonts.")] public Font fontOverride, boldFontOverride;

        [Header("Stand 支架")]
        [Range(0f, 90f), Tooltip("0 = flat on the table, 90 = upright.\n倾斜角度：0 平放，90 竖直")] public float tilt = 65f;
        public bool stand = true;
        public Color standColor = new Color(.55f, .40f, .27f);

        const string VisualName = "Sticky note visual", StandName = "Sticky note stand";
        const float Px = 600f, Lift = .008f;
        GameObject visual, standObject;
        Material standMaterial;
        Mesh standMesh;

        void OnEnable() => Rebuild();
        void OnDisable() { Clear(); }
        void OnDestroy() { Clear(); if (standMaterial) Kill(standMaterial); if (standMesh) Kill(standMesh); }

#if UNITY_EDITOR
        void OnValidate() { UnityEditor.EditorApplication.delayCall += () => { if (this && isActiveAndEnabled) Rebuild(); }; }
#endif

        void Clear()
        {
            if (visual) Kill(visual);
            if (standObject) Kill(standObject);
            visual = standObject = null;
        }

        /// <summary>The note's own rotation and centre in the object's space (for holding it up to read).</summary>
        public Quaternion PlateRotation { get { Frame(out _, out _, out _, out var plate); return plate; } }
        public Vector3 LocalCentre { get { Frame(out var hinge, out var up, out _, out _); return hinge + up * (size.y * .5f); } }

        /// <summary>Where the note's bottom edge rests, and its up and back directions, in the object's space.</summary>
        void Frame(out Vector3 hinge, out Vector3 up, out Vector3 back, out Quaternion plate)
        {
            float lift = stand && tilt > 1f ? Lift : .0021f;
            hinge = new Vector3(0, lift, -size.y * .5f);
            plate = Quaternion.Euler(90f - tilt, 0, 0);   // tilt 0: flat, text top toward +Z
            up = plate * Vector3.up;
            back = plate * Vector3.forward;
        }

        public void Rebuild()
        {
            // Notes placed before the teal, centred "Pinch to use tool" footer get it too.
            if (footerFontSize == 22 && footerAlignment == TextAnchor.MiddleRight)
            {
                footerFontSize = 30; footerAlignment = TextAnchor.MiddleCenter;
                if (!string.IsNullOrEmpty(footer) && footer.StartsWith("Tool: ")) footer = "Pinch to use tool: " + footer.Substring(6);
#if UNITY_EDITOR
                if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
            // Notes placed with the first, smaller defaults move up to the larger, more readable ones.
            if (Vector2.Distance(size, new Vector2(.20f, .13f)) < .001f && bodyFontSize == 24)
            {
                size = new Vector2(.28f, .16f); bodyFontSize = 28;
                if (ink == new Color(.16f, .22f, .20f)) ink = new Color(.08f, .12f, .11f);
#if UNITY_EDITOR
                if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
            Clear();
            var stale = new System.Collections.Generic.List<GameObject>();
            foreach (Transform child in transform) if (child.name == VisualName || child.name == StandName) stale.Add(child.gameObject);
            foreach (var go in stale) Kill(go);
            var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
            var font = fontOverride ? fontOverride : hud && hud.font ? hud.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var bold = boldFontOverride ? boldFontOverride : hud && hud.boldFont ? hud.boldFont : font;
            Frame(out var hinge, out var up, out var back, out var plate);

            visual = new GameObject(VisualName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var rect = (RectTransform)visual.transform;
            rect.SetParent(transform, false);
            float w = Px, h = Px * Mathf.Max(.2f, size.y) / Mathf.Max(.05f, size.x), half = h * .5f, inner = w - padding * 2;
            rect.pivot = new Vector2(.5f, 0f);   // hinged at its bottom edge
            rect.localPosition = hinge;
            rect.localRotation = plate;
            rect.sizeDelta = new Vector2(w, h);
            rect.localScale = Vector3.one * (Mathf.Max(.05f, size.x) / Px);
            visual.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            visual.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;   // sharper glyphs up close in a headset

            var sheet = Panel(rect, "Paper", Vector2.zero, new Vector2(w, h), paper).rectTransform;
            float top = half - padding * .5f;
            if (glueStrip) { Panel(sheet, "Glue strip", new Vector2(0, half - 16), new Vector2(w, 32), Color.Lerp(paper, Color.black, .07f)); top = half - 32 - padding * .4f; }
            float titleH = titleFontSize * 1.35f;
            Label(sheet, title, new Vector2(0, top - titleH * .5f), new Vector2(inner, titleH), titleFontSize, bold, ink, titleAlignment, 1f);
            float y = top - titleH - 6;
            if (titleDivider) { Panel(sheet, "Divider", new Vector2(0, y), new Vector2(inner, 3), Color.Lerp(paper, ink, .25f)); y -= 10; }
            float footerH = string.IsNullOrEmpty(footer) ? 0 : footerFontSize * 1.4f;
            float bottom = -half + footerBottomMargin + footerH + 4;
            Label(sheet, body, new Vector2(0, (y + bottom) * .5f), new Vector2(inner, Mathf.Max(10, y - bottom)), bodyFontSize, font, ink, bodyAlignment, bodyLineSpacing);
            if (footerH > 0)
                Label(sheet, footer, new Vector2(0, -half + footerBottomMargin + footerH * .5f), new Vector2(inner, footerH), footerFontSize, bold, footerColor, footerAlignment, 1f, FontStyle.Bold);

            if (stand && tilt > 1f) BuildStand(hinge, up, back);
            var flags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave | HideFlags.NotEditable;
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = flags;
            if (standObject) foreach (var t in standObject.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = flags;

            // A box around the leaning note, for picking it up.
            if (TryGetComponent<BoxCollider>(out var box))
            {
                var tip = hinge + up * size.y;
                box.center = new Vector3(0, (hinge.y + tip.y) * .5f, (hinge.z + tip.z) * .5f);
                box.size = new Vector3(size.x, Mathf.Abs(tip.y - hinge.y) + .012f, Mathf.Abs(tip.z - hinge.z) + .012f);
            }
        }

        // One wooden wedge under the leaning note, with a low lip in front of its bottom edge.
        void BuildStand(Vector3 hinge, Vector3 up, Vector3 back)
        {
            if (!standMaterial)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) shader = Shader.Find("Sprites/Default");
                standMaterial = new Material(shader) { name = "Sticky note stand", hideFlags = HideFlags.DontSave };
            }
            standMaterial.SetColor("_BaseColor", standColor); standMaterial.color = standColor;
            if (standMaterial.HasProperty("_Smoothness")) standMaterial.SetFloat("_Smoothness", .25f);

            float half = size.x * .44f, z0 = hinge.z;
            var top = hinge + up * (size.y * .78f) + back * .002f;   // where the wedge meets the back of the note
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            // Wedge cross-section: front foot, front top (under the note's edge), top (behind the note), back foot.
            Prism(verts, tris, half, new[] { new Vector2(z0, 0f), new Vector2(z0, hinge.y), new Vector2(top.z, top.y), new Vector2(top.z, 0f) });
            // Lip in front of the bottom edge, so the note looks seated in a groove.
            Prism(verts, tris, half, new[] { new Vector2(z0 - .009f, 0f), new Vector2(z0 - .009f, hinge.y + .011f), new Vector2(z0 - .002f, hinge.y + .011f), new Vector2(z0 - .002f, 0f) });

            if (!standMesh) standMesh = new Mesh { name = "Sticky note stand", hideFlags = HideFlags.DontSave };
            standMesh.Clear();
            standMesh.SetVertices(verts);
            standMesh.SetTriangles(tris, 0);
            standMesh.RecalculateNormals();
            standMesh.RecalculateBounds();

            standObject = new GameObject(StandName, typeof(MeshFilter), typeof(MeshRenderer));
            standObject.transform.SetParent(transform, false);
            standObject.GetComponent<MeshFilter>().sharedMesh = standMesh;
            var r = standObject.GetComponent<MeshRenderer>();
            r.sharedMaterial = standMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Extrudes a 4-point (z, y) cross-section across x = -half..half, with flat-shaded faces.
        static void Prism(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<int> t, float half, Vector2[] c)
        {
            void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            Vector3 L(int k) => new Vector3(-half, c[k].y, c[k].x);
            Vector3 R(int k) => new Vector3(half, c[k].y, c[k].x);
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                Quad(L(k), L(n), R(n), R(k));           // the four long faces
                Quad(R(k), R(n), L(n), L(k));           // and their backs, so winding never hides a face
            }
            Quad(L(0), L(3), L(2), L(1)); Quad(L(1), L(2), L(3), L(0));   // left cap, both sides
            Quad(R(0), R(1), R(2), R(3)); Quad(R(3), R(2), R(1), R(0));   // right cap, both sides
        }

        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        static Image Panel(RectTransform parent, string name, Vector2 at, Vector2 sizePx, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color; image.raycastTarget = false;
            image.rectTransform.sizeDelta = sizePx; image.rectTransform.anchoredPosition = at;
            return image;
        }

        static void Label(RectTransform parent, string value, Vector2 at, Vector2 sizePx, int pixels, Font f, Color color, TextAnchor anchor, float spacing, FontStyle style = FontStyle.Normal)
        {
            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.text = value; text.font = f; text.fontSize = pixels; text.color = color; text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = spacing; text.raycastTarget = false; text.fontStyle = style;
            text.rectTransform.sizeDelta = sizePx; text.rectTransform.anchoredPosition = at;
        }
    }
}
