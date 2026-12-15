#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Shared by the offline map art passes. Coordinates are metres in the authored map.
public abstract class MapSignGeometry
{
    protected const string Art = "Assets/ProjectVector/Shared/Maps/Art/TestMap/";
    readonly List<Vector3> points = new();
    readonly List<int> indices = new();
    readonly List<Color> colors = new();
    protected Transform group;
    protected Material coating;
    Vector3 origin, right, up, front;

    protected static Color Paint(string hex, float reflective = 0)
    {
        if (!ColorUtility.TryParseHtmlString("#" + hex, out var c)) throw new Exception(hex);
        c = c.linear;
        c.a = reflective;
        return c;
    }
    protected static readonly Color Steel = Paint("415467"), Dark = Paint("182b3a"), Porcelain = Paint("d7e0dc"),
        Glass = Paint("32748a"), Beam = Paint("869ba5"), Safety = Paint("fc9936"),
        White = Paint("faffff",1), Azure = Paint("29caff",1), Coral = Paint("ff6549",1),
        Ink = Paint("102030",.8f), Strip = Paint("cefcff",1);

    protected void Frame(Vector3 center, Vector3 x, Vector3 y)
    {
        origin = center; right = x; up = y; front = -Vector3.Cross(x,y);
    }
    protected Vector3 P(float x,float y,float z) => group.InverseTransformPoint(origin+right*x+up*y+front*z);
    protected void Face(Color color,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        int i=points.Count;
        points.Add(a); points.Add(b); points.Add(c); points.Add(d);
        for(int k=0;k<4;k++) colors.Add(color);
        indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        indices.Add(i+2); indices.Add(i+3); indices.Add(i);
    }
    protected void Box(Color color,float x,float y,float z,float w,float h,float depth)
    {
        float l=x-w/2,r=x+w/2,b=y-h/2,t=y+h/2,f=z+depth/2,k=z-depth/2;
        var a=P(l,b,f); var c=P(l,t,f); var d=P(r,t,f); var e=P(r,b,f);
        var aa=P(l,b,k); var cc=P(l,t,k); var dd=P(r,t,k); var ee=P(r,b,k);
        Face(color,a,c,d,e); Face(color,ee,dd,cc,aa);
        Face(color,aa,cc,c,a); Face(color,e,d,dd,ee);
        Face(color,c,cc,dd,d); Face(color,aa,a,e,ee);
    }
    protected void Line(Color color,float x,float y,float x2,float y2,float z,float width)
    {
        Vector2 v=new Vector2(y-y2,x2-x).normalized*(width*.5f);
        Face(color,P(x-v.x,y-v.y,z),P(x+v.x,y+v.y,z),P(x2+v.x,y2+v.y,z),P(x2-v.x,y2-v.y,z));
    }
    protected void Letter(bool a,float x,float y,float z,float scale,Color ink)
    {
        void Stroke(float l,float b,float r,float t,float w=.215f) =>
            Line(ink,x+l*scale,y+b*scale,x+r*scale,y+t*scale,z,w*scale);
        Vector3 At(float h,float v) => P(x+h*scale,y+v*scale,z);
        if(a)
        {
            Face(ink,At(-.54f,-.55f),At(-.13f,.55f),At(.08f,.55f),At(-.32f,-.55f));
            Face(ink,At(.32f,-.55f),At(-.08f,.55f),At(.13f,.55f),At(.54f,-.55f));
            Stroke(-.29f,-.18f,.29f,-.18f,.18f);
        }
        else
        {
            Stroke(-.34f,-.55f,-.34f,.55f);
            for(int j=0;j<2;j++)
            {
                float h=j*.45f, r=j==0?.45f:.41f;
                Stroke(-.35f,h,.22f,h,.20f);
                Stroke(-.35f,h-.45f,.22f,h-.45f,.20f);
                Face(ink,At(.22f,h+.1f),At(r,h-.08f),At(r-.21f,h-.16f),At(.14f,h-.10f));
                Face(ink,At(r,h-.08f),At(r,h-.37f),At(r-.21f,h-.29f),At(r-.21f,h-.16f));
                Face(ink,At(r,h-.37f),At(.22f,h-.55f),At(.14f,h-.35f),At(r-.21f,h-.29f));
            }
        }
    }

    protected void FloorMark(bool a, Vector3 center, Vector3 approach, float size, Color accent, Color edge)
    {
        // All coordinates lie inside the playable zone. Omit connecting lines so that
        // this label cannot be mistaken for the boundary of the objective.
        Frame(center,Vector3.Cross(Vector3.up,approach),approach);
        float outer=size*.48f, inner=size*.29f, w=size*.035f;
        for (int i=-1;i<=1;i+=2)
        for (int j=-1;j<=1;j+=2)
        {
            Line(edge,i*outer,j*outer,i*inner,j*outer,0,w);
            Line(edge,i*outer,j*(outer+w*.5f),i*outer,j*inner,0,w);
            Line(accent,i*(outer-2*w),j*(outer-2*w),i*inner,j*(outer-2*w),0,w*.7f);
        }
        // A narrow dark keyline keeps paint legible on pale sand and concrete.
        float shadow=size*.016f;
        Letter(a,0,-shadow,-.004f,size*.61f,Ink);
        Letter(a,0,0,.001f,size*.61f,accent);
    }

    protected void SaveMesh(string name,bool casts,string folder=Art)
    {
        string path=folder+name+".asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!mesh) { mesh=new Mesh {name=name}; AssetDatabase.CreateAsset(mesh,path); }
        mesh.Clear();
        if(points.Count>65535) mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(points); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        var existing=group.Find(name);
        var part=existing ? existing.gameObject : new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
        part.transform.SetParent(group,false);
        part.GetComponent<MeshFilter>().sharedMesh=mesh;
        var r=part.GetComponent<MeshRenderer>(); r.sharedMaterial=coating;
        r.shadowCastingMode=casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
        r.lightProbeUsage=LightProbeUsage.Off;
        Debug.Log($"RANGE {name} triangles={indices.Count/3}");
        points.Clear(); colors.Clear(); indices.Clear();
    }
}
#endif
