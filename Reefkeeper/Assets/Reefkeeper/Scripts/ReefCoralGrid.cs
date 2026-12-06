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
