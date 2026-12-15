using UnityEngine;
using UnityEngine.UI;

// A single directional pass. Light lives outside the headline's safe area.
public sealed class RoundRadiance : MaskableGraphic
{
    float time;
    bool clutch,ace;
    public bool award;
    public void Trigger(bool won,bool lastStanding,bool sweep=false)
    {
        enabled=won;
        ace=sweep;
        clutch=lastStanding||ace;
        time=0;
        SetVerticesDirty();
    }
    void Update()
    {
        if(time>=1.85f)return;
        float dt=Time.unscaledDeltaTime;
#if VECTOR_VIEW_CHECK
        if(Time.captureDeltaTime>0)dt=Time.captureDeltaTime;
#endif
        time=Mathf.Min(1.85f,time+dt);
        SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Color tint=clutch?new Color32(255,200,91,255):new Color32(105,248,234,255);
        Color lit=Color.Lerp(tint,Color.white,.78f);
        Color Fade(Color c,float a){c.a=Mathf.Clamp01(a);return c;}
        void Streak(float x,float y,float length,float dy,float h,Color a,Color b)
        {
            int i=vh.currentVertCount;
            vh.AddVert(new Vector2(x,y-h),a,Vector2.zero);
            vh.AddVert(new Vector2(x,y+h),a,Vector2.zero);
            vh.AddVert(new Vector2(x+length,y+dy+h*.12f),b,Vector2.zero);
            vh.AddVert(new Vector2(x+length,y+dy-h*.12f),b,Vector2.zero);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
        float reveal=1-Mathf.Pow(1-Mathf.Clamp01(time/.62f),4);
        if(!award)for(int sign=-1;sign<=1;sign+=2){
            float x=sign*(165+26*reveal);
            float pulse=Mathf.Exp(-4*time);
            float edge=.11f+pulse*.24f;
            Streak(x,0,-sign*120,0,22,Fade(tint,edge),Fade(tint,0));
            Streak(x,0,sign*265*reveal,0,22,Fade(tint,edge),Fade(tint,0));
            Streak(x,0,sign*216*reveal,0,1.7f,lit,Fade(tint,0));
            Streak(x+sign*16,sign*6,sign*138*reveal,0,1,Fade(tint,.84f),Fade(tint,0));
        }
        if(time>=1.85f)return;
        for(int j=0;j<(award?56:ace?42:clutch?28:15);j++){
            float t=Mathf.Clamp01((time-.017f*j)/(award?1.25f:.85f));
            if(t<=0||t>=1)continue;
            float u=1-Mathf.Pow(1-t,3);
            float a=Mathf.Sin(t*Mathf.PI);
            float z=Mathf.Repeat(.618034f*j,1);
            int side=j%2==0?1:-1;
            float x=award ? -565+z*1050+u*126 : side*(195+(90+z*225)*u);
            float y=award ? -530+(j*283%965)+u*218 : (j*61%141-70)*u;
            float dx=award?4f:side*(2+(1-u)*118);
            Streak(x,y,dx,award?8f:0,1+j%3*.63f,Fade(lit,a),Fade(tint,0));
        }
    }
}
