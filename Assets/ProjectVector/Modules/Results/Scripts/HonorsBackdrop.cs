using UnityEngine;
using UnityEngine.UI;

// The large diagonal continues the stroke of the V in the team wordmark.
// Draw once per hero, independent of the stage camera and its exposure.
public sealed class HonorsBackdrop : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Color blue=new Color32(20,33,54,255),ink=new Color32(8,15,28,255);
        Color snow=new Color32(238,250,255,255);
        Color upper=Color.Lerp(color,snow,.38f);
        Color lower=Color.Lerp(color,blue,.18f);
        void Quad(float l,float r,float top,float bottom,float dx,Color a,Color b)
        {
            int i=vh.currentVertCount;
            vh.AddVert(new Vector2(l,top),a,Vector2.zero);
            vh.AddVert(new Vector2(r,top),a,Vector2.zero);
            vh.AddVert(new Vector2(r+dx,bottom),b,Vector2.zero);
            vh.AddVert(new Vector2(l+dx,bottom),b,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
        Color Tint(Color c,float a){c.a=a;return c;}
        Quad(-2200,2200,1080,-1080,0,blue,ink);
        Quad(-1900,360,1080,-1080,-760,upper,lower);
        Quad(-918,-509,540,-540,414,Tint(snow,.52f),Tint(snow,.07f));
        Quad(-460,-237,540,-540,-420,Tint(snow,.28f),Tint(snow,.03f));
        Quad(-215,-210,540,-540,-420,Tint(snow,.85f),Tint(snow,.08f));
        Quad(115,170,540,-540,-380,Tint(snow,.08f),Tint(snow,.82f));
        Quad(193,201,540,-540,-380,snow,color);
        Quad(216,218,540,-540,-380,Tint(color,.48f),Tint(color,0));
        Quad(901,1360,540,-540,-380,Tint(color,.07f),Tint(color,0));
        Quad(881,883,540,-540,-380,Tint(color,.21f),Tint(color,0));
        // Screen-print dot falloff, restricted to the outside margins.
        for(int j=0;j<46;j++)
        for(int i=0;i<41;i++){
            float t=1-i/41f-j/46f;
            if(t<=0)continue;
            float r=4.5f*t, x=-957+16*i+(j%2)*8,y=538-16*j;
            var dot=Tint(blue,.35f*t);
            Quad(x-r,x+r,y+r,y-r,0,dot,dot);
            dot=Tint(color,.36f*t);
            Quad(-x-r,-x+r,-y+r,-y-r,0,dot,dot);
        }
    }
}
