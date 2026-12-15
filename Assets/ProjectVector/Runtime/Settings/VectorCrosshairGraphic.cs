using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class VectorCrosshairGraphic : MaskableGraphic
{
    public bool preview;
    protected override void OnEnable() { base.OnEnable(); raycastTarget=false; VectorSettingsData.Changed+=Refresh; Refresh(); }
    private int spreadFrame = -1;
    private float targetGap, animatedGap;
    private int drawnGap;
    private Color ink;
    private float border, gap, length, thickness, outerGap, outerLength, dotSize;
    private bool visible, top, outer, dot;

    protected override void OnDisable()
    {
        VectorSettingsData.Changed -= Refresh;
        spreadFrame = -1;
        targetGap = animatedGap = drawnGap = 0;
        base.OnDisable();
    }

    // Relative accuracy cue, not a projected impact radius. Keep the user's resting gap.
    public void ShowSpread(float current, float resting)
    {
        if (preview || !visible) return;
        spreadFrame = Time.frameCount;
        float ratio = Mathf.Max(current, .001f) / Mathf.Max(resting, .001f);
        targetGap = ratio > 1f ? Mathf.Min(12f, 4f * Mathf.Log(ratio, 2f)) : 0f;
    }

    void LateUpdate()
    {
        if (spreadFrame != Time.frameCount || preview) targetGap = 0f;
        if (animatedGap == targetGap) return;
        animatedGap = Mathf.MoveTowards(animatedGap, targetGap, 120f * Time.deltaTime);
        int next = Mathf.RoundToInt(animatedGap);
        if (drawnGap == next) return;
        drawnGap = next;
        SetVerticesDirty();
    }

    // Cache profile values so animating the mesh never reads PlayerPrefs per frame.
    void Refresh()
    {
        float G(string k) => VectorSettingsData.Get("Cross" + k);
        visible = G("Enabled") == 1;
        ink = new Color(G("R") / 255f, G("G") / 255f, G("B") / 255f, G("Alpha") / 100f);
        border = G("Outline") == 1 ? G("OutlineSize") : 0;
        gap = G("Gap"); length = G("Length"); thickness = G("Thickness");
        top = G("Top") == 1;
        outer = G("Outer") == 1; outerGap = G("OuterGap"); outerLength = G("OuterLength");
        dot = G("Dot") == 1; dotSize = G("DotSize");
        SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (!visible) return;
        var center=rectTransform.rect.center;
        void Quad(float x,float y,float w,float h,Color c) {
            int i=vh.currentVertCount; var v=UIVertex.simpleVert; v.color=c;
            v.position=new Vector2(x,y)+center;vh.AddVert(v); v.position=new Vector2(x,y+h)+center;vh.AddVert(v);
            v.position=new Vector2(x+w,y+h)+center;vh.AddVert(v);v.position=new Vector2(x+w,y)+center;vh.AddVert(v);
            vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i+2,i+3,i);
        }
        void Bar(float x,float y,float w,float h) { if(w<=0||h<=0)return; if(border>0)Quad(x-border,y-border,w+2*border,h+2*border,new Color(0,0,0,ink.a)); Quad(x,y,w,h,ink); }
        void Lines(float gap,float len,float thick) {
            Bar(gap,-thick/2,len,thick);Bar(-gap-len,-thick/2,len,thick);
            Bar(-thick/2,-gap-len,thick,len);if(top)Bar(-thick/2,gap,thick,len);
        }
        Lines(gap + (outer ? 0 : drawnGap), length, thickness);
        if (outer) Lines(outerGap + drawnGap, outerLength, thickness);
        if (dot) Bar(-dotSize/2, -dotSize/2, dotSize, dotSize);
    }
}

public static class VectorCrosshairCode
{
    static uint Hash(byte[] bytes,int length) { uint h=2166136261; for(int i=0;i<length;i++)h=unchecked((h^bytes[i])*16777619);return h; }
    static VectorSetting[] Fields => Array.FindAll(VectorSettingsData.All,d=>d.tab==3);
    public static string Export()
    {
        using var stream=new MemoryStream(); using var writer=new BinaryWriter(stream);
        writer.Write((byte)1);foreach(var d in Fields)writer.Write((byte)VectorSettingsData.Get(d.key));
        byte[] payload=stream.ToArray();writer.Write(Hash(payload,payload.Length));
        return "PV1-"+Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+','-').Replace('/','_');
    }
    public static bool Import(string code)
    {
        if(string.IsNullOrWhiteSpace(code)||code.Length>160)return false;
        code=code.Trim();if(!code.StartsWith("PV1-",StringComparison.Ordinal))return false;
        try {
            string s=code.Substring(4).Replace('-','+').Replace('_','/');s=s.PadRight((s.Length+3)/4*4,'=');
            byte[] bytes=Convert.FromBase64String(s);var fields=Fields;
            if(bytes.Length!=fields.Length+5||bytes[0]!=1||BitConverter.ToUInt32(bytes,bytes.Length-4)!=Hash(bytes,bytes.Length-4))return false;
            for(int i=0;i<fields.Length;i++)if(bytes[i+1]<fields[i].min||bytes[i+1]>fields[i].max)return false;
            for(int i=0;i<fields.Length;i++)VectorSettingsData.Set(fields[i].key,bytes[i+1]);
            return true;
        } catch(FormatException){return false;}
    }
}
