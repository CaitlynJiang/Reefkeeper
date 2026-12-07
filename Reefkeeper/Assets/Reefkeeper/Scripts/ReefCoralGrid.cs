using System;
using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper
{
    // Shared six-cell layout for the journal collection and basket prototype.
    public static class ReefCoralGrid
    {
        public static readonly Color Ink = new Color(.09f,.25f,.30f);
        public static readonly Color Paper = new Color(.77f,.89f,.9f);
        public static readonly Color Yellow = new Color(.98f,.83f,.43f);
        // Muted basket palette: greyed sea-glass tones that sit in the scene instead of glowing.
        public static class Basket
        {
            public static readonly Color Panel = new Color(.86f,.88f,.85f,.96f);
            public static readonly Color Card = new Color(.95f,.93f,.88f);
            public static readonly Color Ink = new Color(.22f,.31f,.33f);
            public static readonly Color Faded = new Color(.22f,.31f,.33f,.55f);
            public static readonly Color Seed = new Color(.73f,.82f,.76f);
            public static readonly Color Grown = new Color(.86f,.79f,.68f);
            public static readonly Color Spent = new Color(.84f,.85f,.84f);
            public static readonly Color Nav = new Color(.78f,.84f,.83f);
            public static readonly Color Shut = new Color(.84f,.76f,.74f);
        }
        const int MaskSize = 66, MaskRadius = 32;
        static Sprite roundedMask;
        // A white 9-sliced rounded square, built once at runtime (no asset needed).
        static Sprite RoundedMask
        {
            get
            {
                if (roundedMask) return roundedMask;
                var texture = new Texture2D(MaskSize, MaskSize, TextureFormat.RGBA32, false)
                    { name = "Rounded UI mask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                var pixels = new Color32[MaskSize * MaskSize];
                for (int y = 0; y < MaskSize; y++)
                for (int x = 0; x < MaskSize; x++)
                {
                    // Distance outside the rounded corner's circle, sampled at the pixel centre.
                    float cx = Mathf.Clamp(x + .5f, MaskRadius, MaskSize - MaskRadius);
                    float cy = Mathf.Clamp(y + .5f, MaskRadius, MaskSize - MaskRadius);
                    float outside = new Vector2(x + .5f - cx, y + .5f - cy).magnitude - MaskRadius;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(.5f - outside) * 255);
                    pixels[y * MaskSize + x] = new Color32(255, 255, 255, alpha);
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                roundedMask = Sprite.Create(texture, new Rect(0, 0, MaskSize, MaskSize), new Vector2(.5f, .5f), 100,
                    0, SpriteMeshType.FullRect, new Vector4(MaskRadius, MaskRadius, MaskRadius, MaskRadius));
                roundedMask.name = "Rounded UI mask";
                roundedMask.hideFlags = HideFlags.DontSave;
                return roundedMask;
            }
        }
        /// <summary>A rounded rectangle with the given corner radius in canvas units.</summary>
        public static Image Rounded(Transform parent,Material material,Vector2 at,Vector2 size,Color tint,float radius)
        {
            var r=Rect(parent,"Rounded panel",at,size);var image=r.gameObject.AddComponent<Image>();
            image.sprite=RoundedMask;image.type=Image.Type.Sliced;image.fillCenter=true;
            image.pixelsPerUnitMultiplier=MaskRadius/Mathf.Max(1f,radius);
            image.material=material;image.color=tint;image.raycastTarget=false;return image;
        }
        public static RectTransform Rect(Transform parent,string name,Vector2 at,Vector2 size)
        {
            var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
            var r=(RectTransform)go.transform;r.anchoredPosition=at;r.sizeDelta=size;return r;
        }
        public static void Label(Transform parent,Material material,Font font,string text,Vector2 at,Vector2 size,int pixels)
        {
            var label=Rect(parent,text,at,size).gameObject.AddComponent<Text>();
            label.material=material;label.font=font;label.text=text;label.fontSize=pixels;
            label.color=Ink;label.alignment=TextAnchor.MiddleCenter;label.raycastTarget=false;
        }
        public static RectTransform Button(Transform parent,Material material,Vector2 at,Vector2 size,Color tint)
        {
            var r=Rect(parent,"Coral grid cell",at,size);var image=r.gameObject.AddComponent<Image>();
            image.material=material;image.color=tint;image.raycastTarget=false;return r;
        }
        public static void Populate(Transform parent,Material material,Font font,int count,int page,
            Func<int,Texture> icon,Func<int,string> label,Func<int,bool> available,
            Action<int> choose,Action<RectTransform,Action> register)
        {
            for(int j=0;j<6 && page*6+j<count;j++)
            {
                int id=page*6+j;float x=-195+(j%3)*195,y=61-(j/3)*107;
                var cell=Button(parent,material,new Vector2(x,y),new Vector2(180,97),available(id)?Yellow:new Color(.66f,.79f,.8f));
                register(cell,()=>{if(available(id))choose(id);});
                var texture=icon(id);
                if(texture)
                {
                    var image=Rect(parent,"Coral sticker",new Vector2(x,y+7),new Vector2(70,70)).gameObject.AddComponent<RawImage>();
                    image.material=material;image.texture=texture;image.raycastTarget=false;
                }
                Label(parent,material,font,label(id),new Vector2(x,y-31),new Vector2(178,26),13);
            }
        }
    }
}
