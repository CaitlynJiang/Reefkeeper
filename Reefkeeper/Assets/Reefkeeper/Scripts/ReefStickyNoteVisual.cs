using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper
{
    /// <summary>
    /// What a sticky note looks like: coloured paper with a title, a few lines and a footer, lying flat in the
    /// object's XZ plane (text reads from the object's -Z side; its top points to +Z). Rebuilt live in Edit
    /// mode while you change the fields, and never saved into the scene (only these fields are).
    /// 便利贴外观：在 Inspector 改字和颜色，编辑模式下实时预览。
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class ReefStickyNoteVisual : MonoBehaviour
    {
        public string title = "NOTE";
        [TextArea(3, 8)] public string body = "";
        public string footer = "";
        public Color paper = new Color(1f, .90f, .45f);
        public Color ink = new Color(.08f, .12f, .11f);
        [Tooltip("Width and height (m): a rectangular note.\n便利贴宽和高（米）")] public Vector2 size = new Vector2(.28f, .16f);
        [Range(16, 48)] public int bodyFontSize = 30;
        const float Px = 600f;   // canvas units across the width

        const string VisualName = "Sticky note visual";
        GameObject visual;

        void OnEnable() => Rebuild();
        void OnDisable() { if (visual) Kill(visual); visual = null; }

#if UNITY_EDITOR
        void OnValidate() { UnityEditor.EditorApplication.delayCall += () => { if (this) Rebuild(); }; }
#endif

        public void Rebuild()
        {
            // Notes placed with the first, smaller defaults move up to the larger, more readable ones.
            if (Vector2.Distance(size, new Vector2(.20f, .13f)) < .001f && bodyFontSize == 24)
            {
                size = new Vector2(.28f, .16f); bodyFontSize = 30;
                if (ink == new Color(.16f, .22f, .20f)) ink = new Color(.08f, .12f, .11f);
#if UNITY_EDITOR
                if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
            if (visual) Kill(visual);
            foreach (Transform child in transform) if (child.name == VisualName) { Kill(child.gameObject); break; }
            var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
            var font = hud && hud.font ? hud.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var bold = hud && hud.boldFont ? hud.boldFont : font;

            visual = new GameObject(VisualName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            if (!Application.isPlaying) visual.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
            var rect = (RectTransform)visual.transform;
            rect.SetParent(transform, false);
            rect.localPosition = new Vector3(0, .0021f, 0);
            rect.localRotation = Quaternion.Euler(90, 0, 0);   // face up, text top toward +Z
            float w = Px, h = Px * Mathf.Max(.2f, size.y) / Mathf.Max(.05f, size.x), half = h * .5f;
            rect.sizeDelta = new Vector2(w, h);
            rect.localScale = Vector3.one * (Mathf.Max(.05f, size.x) / Px);
            visual.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            visual.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;   // sharper glyphs up close in a headset

            Panel(rect, "Shadow", new Vector2(6, -6), new Vector2(w, h), new Color(0f, 0f, 0f, .18f));
            var sheet = Panel(rect, "Paper", Vector2.zero, new Vector2(w, h), paper).rectTransform;
            Panel(sheet, "Glue strip", new Vector2(0, half - 16), new Vector2(w, 32), Color.Lerp(paper, Color.black, .08f));
            Label(sheet, title, new Vector2(0, half - 62), new Vector2(w - 40, 56), 44, bold, ink, TextAnchor.MiddleLeft);
            Label(sheet, body, new Vector2(0, -16), new Vector2(w - 40, h - 150), bodyFontSize, font, ink, TextAnchor.UpperLeft, 1.12f);
            Label(sheet, footer, new Vector2(0, -half + 26), new Vector2(w - 40, 36), 26, bold, Color.Lerp(ink, paper, .3f), TextAnchor.MiddleRight);
            if (!Application.isPlaying)
                foreach (Transform t in visual.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = visual.hideFlags;

            if (TryGetComponent<BoxCollider>(out var box)) { box.size = new Vector3(size.x, .006f, size.y); box.center = new Vector3(0, .002f, 0); }
        }

        static void Kill(GameObject go) { if (Application.isPlaying) Destroy(go); else DestroyImmediate(go); }

        static Image Panel(RectTransform parent, string name, Vector2 at, Vector2 sizePx, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color; image.raycastTarget = false;
            image.rectTransform.sizeDelta = sizePx; image.rectTransform.anchoredPosition = at;
            return image;
        }

        static void Label(RectTransform parent, string value, Vector2 at, Vector2 sizePx, int pixels, Font f, Color color, TextAnchor anchor, float spacing = 1.05f)
        {
            var text = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(parent, false);
            text.text = value; text.font = f; text.fontSize = pixels; text.color = color; text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = spacing; text.raycastTarget = false;
            text.rectTransform.sizeDelta = sizePx; text.rectTransform.anchoredPosition = at;
        }
    }
}
