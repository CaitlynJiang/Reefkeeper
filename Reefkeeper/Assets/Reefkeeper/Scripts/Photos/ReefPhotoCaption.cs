using UnityEngine;

namespace Reefkeeper.Photos
{
    // Default TextMesh font shaders can draw from both sides and over the paper.
    // Each caption uses a depth-tested, back-face-culled material, retaining its font atlas.
    public sealed class ReefPhotoCaption : MonoBehaviour
    {
        public static readonly Color Ink = new Color(.025f, .03f, .035f);
        TextMesh label;
        Material material;
        Vector2 area;
        string caption;
        float preferredSize;
        Vector3 center;
        public void Bind(TextMesh text)
        {
            label = text;
            material = new Material(Resources.Load<Shader>("Photos/PhotoCaption"));
            material.mainTexture = label.font.material.mainTexture;
            label.GetComponent<MeshRenderer>().sharedMaterial = material;
            Font.textureRebuilt += RefreshAtlas;
        }

        /// <summary>Fit into the paper's reserved margin, in this transform's local units.
        /// Preserve the approved wording; only insert a line break when it improves legibility.</summary>
        public void SetCaption(string text, Vector2 available, float characterSize)
        {
            center = transform.localPosition;
            caption = text;
            area = available;
            preferredSize = characterSize;
            Fit();
        }

        void Fit()
        {
            if (!label || string.IsNullOrEmpty(caption)) return;
            label.color = Ink;
            label.characterSize = preferredSize;
            label.lineSpacing = .9f;
            transform.localScale = Vector3.one;
            transform.localPosition = center;
            label.text = caption;
            label.font.RequestCharactersInTexture(caption, label.fontSize, label.fontStyle);
            var renderer = label.GetComponent<MeshRenderer>();
            var bounds = renderer.localBounds;
            float best = ScaleToFit(bounds.size);
            string chosen = caption;
            // Try word boundaries, rather than chopping names or silently truncating them.
            if (best < .95f && !caption.Contains("\n"))
                for (int i = 1; i < caption.Length - 1; i++)
                    if (caption[i] == ' ')
                    {
                        label.text = caption.Substring(0, i) + "\n" + caption.Substring(i + 1);
                        float scale = ScaleToFit(renderer.localBounds.size);
                        if (scale > best) { best = scale; chosen = label.text; }
                    }
            label.text = chosen;
            bounds = renderer.localBounds;
            best = ScaleToFit(bounds.size);
            transform.localScale = Vector3.one * best;
            // Center the actual glyph bounds, including the font's ascender/descender metrics.
            transform.localPosition = center - transform.localRotation * (bounds.center * best);
        }

        float ScaleToFit(Vector3 size) => Mathf.Min(1,
            area.x / Mathf.Max(.00001f, size.x), area.y / Mathf.Max(.00001f, size.y));

        /// <summary>Project mesh bounds into the caption's plane; handles rotated/scaled cards.</summary>
        public static Bounds BoundsIn(Renderer source, Transform plane)
        {
            var b = source.localBounds;
            var result = new Bounds(plane.InverseTransformPoint(source.transform.TransformPoint(b.center)), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(plane.InverseTransformPoint(source.transform.TransformPoint(p)));
            }
            return result;
        }

        public static Quaternion FacingRotation(Renderer picture, Vector3 boardFront, Vector3 boardUp)
        {
            var t = picture.transform;
            var size = picture.localBounds.size;
            // The imported picture is a flat XZ mesh. Detect its thin axis so this also
            // works with XY cards and keeps the label's baseline parallel to the paper.
            int normalAxis = size.x < size.y && size.x < size.z ? 0 : size.y < size.z ? 1 : 2;
            var axes = new[] { t.right, t.up, t.forward };
            var front = axes[normalAxis];
            if (Vector3.Dot(front, boardFront) < 0) front = -front;
            Vector3 up = Vector3.zero;
            for (int i = 0; i < 3; i++)
                if (i != normalAxis && Mathf.Abs(Vector3.Dot(axes[i], boardUp)) > Mathf.Abs(Vector3.Dot(up, boardUp))) up = axes[i];
            if (Vector3.Dot(up, boardUp) < 0) up = -up;
            return Quaternion.LookRotation(-front, up);
        }
        void RefreshAtlas(Font font)
        { if (label && label.font == font && material) material.mainTexture = font.material.mainTexture; }
        void OnDestroy()
        { Font.textureRebuilt -= RefreshAtlas; if (material) Destroy(material); }
    }
}
