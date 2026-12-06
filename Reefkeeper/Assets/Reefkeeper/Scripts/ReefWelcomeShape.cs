using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper
{
    // Capsule button mesh: no texture dependency, border or post-processing.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ReefWelcomeShape : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=GetPixelAdjustedRect();var center=r.center;
            vh.AddVert(center,color,Vector2.zero);
            const int steps=64;
            for(int i=0;i<=steps;i++)
            {
                float a=i*Mathf.PI*2/steps;
                float radius=r.height*.5f;
                Vector2 p=center+new Vector2(Mathf.Cos(a)*radius+Mathf.Sign(Mathf.Cos(a))*(r.width*.5f-radius),Mathf.Sin(a)*radius);
                vh.AddVert(p,color,Vector2.zero);
                if(i>0)vh.AddTriangle(0,i,i+1);
            }
        }
    }
}
