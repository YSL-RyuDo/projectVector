using UnityEngine;
using UnityEngine.UI;

// Authored in the match scene. No texture, animator or per-frame UI objects.
public sealed class VectorCrest : MaskableGraphic
{
    public bool streak;
    int tier=1;
    float reveal=1;

    public void Play(int count, float age, Color tint)
    {
        int next=Mathf.Clamp(count,1,6);
        float phase=Mathf.Clamp01(age/.32f);
        if(next==tier && phase==reveal && color==tint)return;
        tier=next;reveal=phase;color=tint;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var r=rectTransform.rect;
        float scale=streak ? r.width/280 : r.width/80;
        void Plate(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color tint)
        {
            int n=vh.currentVertCount;
            vh.AddVert(r.center+a*scale,tint,Vector2.zero);
            vh.AddVert(r.center+b*scale,tint,Vector2.zero);
            vh.AddVert(r.center+c*scale,tint,Vector2.zero);
            vh.AddVert(r.center+d*scale,tint,Vector2.zero);
            vh.AddTriangle(n,n+1,n+2);
            vh.AddTriangle(n,n+2,n+3);
        }
        for(int s=-1;s<=1;s+=2)
        {
            if(!streak)
            {
                Plate(new(s*40,24),new(s*22,24),new(s*2,-5),new(s*2,-29),color);
                Plate(new(s*18,24),new(s*2,24),new(s*2,7),new(s*9,13),new Color(.24f,.94f,.93f));
                continue;
            }
            float reach=(66+9*tier)*Mathf.SmoothStep(0,1,reveal*1.4f);
            Color shade=new(.024f,.064f,.093f,.87f);
            if(reach>40){
                Plate(new(s*32,-20),new(s*(reach-15),-10),new(s*(reach+7),19),new(s*32,11),shade);
                Plate(new(s*40,11),new(s*reach,19),new(s*reach,21),new(s*40,14),color);
            }
            for(int j=0;j<tier;j++)
            {
                float f=Mathf.SmoothStep(0,1,(reveal-j*.08f)*1.75f);
                float x=49+j*12+(1-f)*17;
                float y=j*2;
                Color tint=color;tint.a*=f*(j==tier-1?1:.72f);
                Plate(new(s*x,y-13),new(s*(x+6),y-8),new(s*(x+17),y+12),new(s*(x+8),y+10),tint);
            }
            for(int k=0;k<6 && reveal<1;k++){
                var dir=new Vector2(s, .17f*k-.32f);
                var p=dir*(44+reveal*(58+8*k));
                var n=Vector2.Perpendicular(dir)*1.45f;
                Color flare=Color.Lerp(color,Color.white,.6f);
                flare.a=1-reveal;
                Plate(p-n,p+n,p+dir*15+n*.25f,p+dir*15-n*.25f,flare);
            }
            float w=66+tier*12;
            Color flash=color;flash.a*=1-reveal;
            Plate(new(s*47,-21),new(s*49,-18),new(s*w,-4),new(s*w,-5),flash);
        }
    }
}
