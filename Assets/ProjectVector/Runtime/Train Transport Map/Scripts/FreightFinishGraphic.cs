using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One authored canvas element for the translucent signal, route markings and record bars.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class FreightFinishGraphic : MaskableGraphic
{
    public TMP_Text left, right;
    public CanvasGroup group;
    static readonly Color Blue = new Color32(97,220,255,255);
    static readonly Color Red = new Color32(255,116,106,255);
    float a,b,start;
    Color accent;

    public void Present(float bestA,float bestB,Color tint)
    {
        a=bestA;
        b=bestB;
        accent=tint;
        // Show the deciding digit for close finishes. A non-terminal push cannot read as 100%.
        string fmt=Mathf.Round(a*100)==Mathf.Round(b*100) || a>.99f && a<1 || b>.99f && b<1 ? "0.0" : "0";
        string Percent(float x)=>Mathf.Min(x*100,x<1 ? 99.9f : 100).ToString(fmt)+"%";
        left.text="A팀   "+Percent(a);
        right.text=Percent(b)+"   B팀";
        left.color=Blue;
        right.color=Red;
        start=Time.unscaledTime;
        group.alpha=.15f;
        SetVerticesDirty();
    }

    void Update()
    {
        if(!group || Time.unscaledTime-start>.65f && group.alpha>=1)return;
        group.alpha=Mathf.Clamp01(.15f+(Time.unscaledTime-start)*6);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        float t=Mathf.Clamp01((Time.unscaledTime-start)*2);
        float reveal=1-Mathf.Pow(1-t,3);
        var bounds=rectTransform.rect;
        void Strip(float x,float end,float y,float top,Color l,Color r,float lean=0)
        {
            int i=mesh.currentVertCount;
            void Point(float u,float v,Color c)=>mesh.AddVert(new Vector2(bounds.center.x+u*bounds.width/1200,
                bounds.center.y+v*bounds.height/240),c,Vector2.zero);
            Point(x,y,l); Point(x+lean,top,l); Point(end+lean,top,r); Point(end,y,r);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }
        Color ink=new Color32(8,22,38,232);
        Color edge=new Color32(12,30,48,189);
        foreach(int s in new[]{-1,1})
        {
            Strip(0,s*326,-107,107,ink,edge);
            Strip(s*326,s*595,-107,107,edge,Color.clear);
            Strip(0,s*485*reveal,104,107,accent,Color.clear);
            Strip(0,s*485*reveal,-107,-105,accent,Color.clear);
            Strip(s*114,s*325,64,66,accent,Color.clear);
            for(int j=0;j<3;j++)
            {
                float x=s*(182+j*27+48*(1-reveal));
                Color c=accent; c.a=1-j*.33f;
                Strip(x,x+s*12,7,35,c,c,20*s);
                Strip(x+s*20,x+s*32,-21,7,c,c,-20*s);
            }
            var rail=new Color(1,1,1,.23f);
            Strip(s*87,s*258,-67,-61,rail,rail);
            Color team=s<0 ? Blue : Red;
            float length=(s<0 ? a : b)*171*reveal;
            Strip(s*258,s*(258-length),-67,-61,team,team);
        }
    }
}
