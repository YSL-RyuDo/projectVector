using UnityEngine;
using UnityEngine.UI;

// Six seconds, ten samples per second. Keep only the local route ending in the
// three strongest highlights. Never record camera frames, chat or hidden enemy positions.
public static class MomentTrail
{
    public struct SamplePoint { public Vector2 uv; public float yaw, time; public bool elimination, fired, damaged; }
    const int Max=61;
    static readonly SamplePoint[] recent=new SamplePoint[Max];
    public static readonly SamplePoint[] Best=new SamplePoint[Max];
    static int next,size;
    static float due;
    public static int Count {get;private set;}
    public static int Chain {get;private set;}
    public static uint Owner {get;private set;}
    public static Texture2D Plan {get;private set;}
    // Up to three non-overlapping chains; no recording of other players.
    sealed class Clip
    {
        public int life, count, chain;
        public readonly SamplePoint[] points=new SamplePoint[Max];
    }
    static readonly Clip[] clips={new(),new(),new()};
    static int life;
    public static int Available {get;private set;}
    public static int Selection {get;private set;}
    public static void Select(int index)
    {
        if(Available==0)return;
        Selection=(index%Available+Available)%Available;
        var clip=clips[Selection];
        Chain=clip.chain;
        Count=clip.count;
        System.Array.Copy(clip.points,Best,Count);
    }
    public static void ClearMatch(){Plan=null;Owner=0;Available=Selection=Count=Chain=0;ResetLife();}
    public static void ResetLife(){life++;size=next=0;due=0;}
    public static void Sample(Vector3 position,float yaw)
    {
        var camera=MiniMapCamera.Instance;
        float now=Time.unscaledTime;
        if(!camera||!camera.TacticalPlan||now<due)return;
        var p=position-camera.PlanCenter;
        var uv=new Vector2(p.x,p.z)/(2*camera.PlanRadius)+Vector2.one*.5f;
        recent[next]=new SamplePoint{uv=uv,yaw=yaw,time=now};
        next=(next+1)%Max;
        size=Mathf.Min(size+1,Max);
        due=now+.1f;
    }
    public static void MarkCombat(bool fired)
    {
        if(size==0)return;
        ref var point=ref recent[(next+Max-1)%Max];
        if(Time.unscaledTime-point.time>.25f)return;
        if(fired)point.fired=true;
        else point.damaged=true;
    }
    public static void Save(int chain,uint owner)
    {
        if(size==0 || !MiniMapCamera.Instance || !MiniMapCamera.Instance.TacticalPlan)return;
        // Record the shooter's last sampled location, never the victim's coordinates.
        int last=(next+Max-1)%Max;
        if(Time.unscaledTime-recent[last].time>.5f)return;
        recent[last].elimination=true;
        if(size<2 || owner==0 || (Owner!=0 && Owner!=owner))return;
        int valid=0;
        while(valid<size && Time.unscaledTime-recent[(last-valid+Max)%Max].time<=6.1f)valid++;
        if(valid<2)return;
        Plan=MiniMapCamera.Instance.TacticalPlan;
        Owner=owner;
        int slot=0;
        while(slot<Available && clips[slot].life!=life)slot++;
        if(slot==clips.Length)
        {
            if(chain<clips[slot-1].chain)return;
            slot--;
        }
        else if(slot==Available)Available++;
        var clip=clips[slot];
        clip.life=life;
        clip.count=valid;
        clip.chain=chain;
        for(int i=0;i<valid;i++)clip.points[i]=recent[(next-valid+i+Max)%Max];
        while(slot>0 && clips[slot-1].chain<=chain)
        {
            clips[slot]=clips[slot-1];
            slot--;
        }
        clips[slot]=clip;
        Select(0);
    }
}

public sealed class RouteHighlight : MaskableGraphic
{
    public float elapsed;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if(MomentTrail.Count<2)return;
        var r=rectTransform.rect;
        Vector2 At(Vector2 uv)=>r.min+Vector2.Scale(r.size,uv);
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color tint){
            int k=mesh.currentVertCount;
            mesh.AddVert(a,tint,Vector2.zero);mesh.AddVert(b,tint,Vector2.zero);mesh.AddVert(c,tint,Vector2.zero);
            mesh.AddTriangle(k,k+1,k+2);
        }
        var samples=MomentTrail.Best;
        float t=samples[0].time+elapsed;
        var pos=At(samples[0].uv);
        float heading=samples[0].yaw;
        for(int i=1;i<MomentTrail.Count;i++){
            var a=samples[i-1];var b=samples[i];
            float f=Mathf.InverseLerp(a.time,b.time,t);
            var to=At(Vector2.Lerp(a.uv,b.uv,f));
            var n=Vector2.Perpendicular(to-pos).normalized*2;
            Tri(pos-n,pos+n,to+n,color);Tri(pos-n,to+n,to-n,color);
            pos=to;heading=Mathf.LerpAngle(a.yaw,b.yaw,f);
            if(t<b.time)break;
        }
        for(int i=0;i<MomentTrail.Count && samples[i].time<=t;i++)
        {
            var center=At(samples[i].uv);
            if(samples[i].fired && t-samples[i].time<.22f)
            {
                float angle=samples[i].yaw*Mathf.Deg2Rad;
                Vector2 aim=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                Vector2 wing=Vector2.Perpendicular(aim)*2.5f;
                Tri(center-wing,center+wing,center+aim*55,new Color(1,.95f,.72f,.9f));
            }
            if(!samples[i].elimination)continue;
            float radius=12+10*(1-Mathf.Clamp01((t-samples[i].time)*2));
            for(int j=0;j<4;j++)
            {
                var a=j==0?Vector2.right:j==1?Vector2.up:j==2?Vector2.left:Vector2.down;
                var b=Vector2.Perpendicular(a);
                var gold=new Color(1,.8f,.18f);
                Tri(center+a*radius,center+b*radius,center+a*(radius-3),gold);
                Tri(center+a*(radius-3),center+b*radius,center+b*(radius-3),gold);
            }
        }
        var forward=new Vector2(Mathf.Sin(heading*Mathf.Deg2Rad),Mathf.Cos(heading*Mathf.Deg2Rad));
        var right=Vector2.Perpendicular(forward);
        // A subtle view cone shows heading even while the player holds position.
        var fan=new Color(.22f,.91f,1,.19f);
        for(int k=-4;k<4;k++){
            Vector2 Ray(float a)=>pos+52*(Mathf.Cos(a)*forward+Mathf.Sin(a)*right);
            Tri(pos,Ray(.17f*k),Ray(.17f*(k+1)),fan);
        }
        float duration=samples[MomentTrail.Count-1].time-samples[0].time;
        if(duration>.001f){
            Vector2 left=r.min+new Vector2(18,16);
            float width=r.width-36;
            void Rail(float x,float w,float h,Color tint){
                var a=left+Vector2.right*x-Vector2.up*h;
                var b=a+Vector2.right*w;
                var c=b+Vector2.up*2*h;
                var d=a+Vector2.up*2*h;
                Tri(a,b,c,tint);Tri(a,c,d,tint);
            }
            Rail(0,width,2,new Color(.2f,.27f,.35f));
            Rail(0,width*Mathf.Clamp01(elapsed/duration),2,color);
            for(int k=0;k<MomentTrail.Count;k++)
            {
                float x=width*(samples[k].time-samples[0].time)/duration;
                if(samples[k].fired)Rail(x-1,2,4,Color.white);
                if(samples[k].damaged)Rail(x-2,4,6,new Color(1,.27f,.25f));
                if(samples[k].elimination)Rail(x-2,4,9,t>=samples[k].time?new Color(1,.8f,.18f):Color.gray);
            }
        }
        Tri(pos+forward*14,pos-forward*8+right*8,pos-forward*8-right*8,new Color(1,.8f,.18f));
    }
}
