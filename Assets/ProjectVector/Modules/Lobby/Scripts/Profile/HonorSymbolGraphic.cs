using UnityEngine;
using UnityEngine.UI;

// Simple vector pictograms stay sharp at every Canvas scale and need no font fallback.
public sealed class HonorSymbolGraphic : MaskableGraphic
{
    public enum Symbol { Room, Trophy, Microphone, Rank, Shirt, Medal, Case, Target, Damage, Matches, Eliminations, Wins, Firepower, Mvp, StarRate, Precision, RoundKills, Assist, Impact, Headshot, Collection, Weapon, Plant, Defuse }
    [SerializeField] private Symbol symbol;
    public Symbol Kind { get => symbol; set { symbol = value; SetVerticesDirty(); } }
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if ((int)symbol >= (int)Symbol.Matches)
        {
            DrawCareerMark(mesh);
            return;
        }
        switch (symbol)
        {
            case Symbol.Target:
                Ring(mesh,.5f,.5f,.32f,.06f);
                Line(mesh,.5f,.04f,.5f,.32f,.06f);
                Line(mesh,.5f,.68f,.5f,.96f,.06f);
                Line(mesh,.04f,.5f,.32f,.5f,.06f);
                Line(mesh,.68f,.5f,.96f,.5f,.06f);
                Oval(mesh,.5f,.5f,.065f,.065f);
                break;
            case Symbol.Damage:
                Poly(mesh,.55f,.96f,.18f,.41f,.48f,.41f,.37f,.04f,.83f,.61f,.53f,.61f,.72f,.96f);
                break;
            case Symbol.Microphone:
                Oval(mesh,.5f,.62f,.15f,.25f);
                Line(mesh,.26f,.65f,.26f,.36f,.055f);
                Line(mesh,.74f,.65f,.74f,.36f,.055f);
                Line(mesh,.26f,.36f,.5f,.23f,.055f);
                Line(mesh,.74f,.36f,.5f,.23f,.055f);
                Line(mesh,.5f,.23f,.5f,.10f,.055f);
                Line(mesh,.32f,.10f,.68f,.10f,.055f);
                break;
            case Symbol.Shirt:
                Poly(mesh,.16f,.88f,.36f,.94f,.43f,.85f,.57f,.85f,.64f,.94f,.84f,.88f,
                    .98f,.62f,.77f,.53f,.71f,.65f,.71f,.13f,.29f,.13f,.29f,.65f,.23f,.53f,.02f,.62f);
                break;
            case Symbol.Case:
                Frame(mesh,.22f,.04f,.78f,.95f,.05f);
                Line(mesh,.30f,.84f,.70f,.84f,.025f);
                Line(mesh,.30f,.14f,.70f,.14f,.025f);
                break;
            case Symbol.Trophy:
                Poly(mesh,.28f,.91f,.72f,.91f,.66f,.55f,.5f,.37f,.34f,.55f);
                Line(mesh,.5f,.37f,.5f,.12f,.08f);
                Line(mesh,.30f,.12f,.70f,.12f,.09f);
                Line(mesh,.28f,.81f,.12f,.81f,.05f);
                Line(mesh,.12f,.81f,.19f,.50f,.05f);
                Line(mesh,.19f,.50f,.40f,.41f,.05f);
                Line(mesh,.72f,.81f,.88f,.81f,.05f);
                Line(mesh,.88f,.81f,.81f,.50f,.05f);
                Line(mesh,.81f,.50f,.60f,.41f,.05f);
                break;
            case Symbol.Medal:
                Poly(mesh,.28f,.48f,.49f,.41f,.32f,.03f,.22f,.19f,.09f,.12f);
                Poly(mesh,.72f,.48f,.51f,.41f,.68f,.03f,.78f,.19f,.91f,.12f);
                Ring(mesh,.5f,.64f,.30f,.045f);
                Ring(mesh,.5f,.64f,.22f,.025f);
                Poly(mesh,.5f,.82f,.56f,.68f,.71f,.64f,.56f,.59f,.5f,.45f,.44f,.59f,.29f,.64f,.44f,.68f);
                break;
            case Symbol.Rank:
                for (int i = 0; i < 8; ++i)
                {
                    float angle = i * Mathf.PI / 4;
                    Vector2 a = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Line(mesh,.5f + a.x * .28f,.5f + a.y * .28f,.5f + a.x * .43f,.5f + a.y * .43f,.085f);
                }
                Ring(mesh,.5f,.5f,.24f,.035f);
                Oval(mesh,.5f,.5f,.15f,.15f);
                break;
            default:
                for (int i = 0; i < 3; ++i)
                {
                    float x = .26f + i * .24f, y = i == 1 ? .60f : .36f;
                    Line(mesh,x,y+.2f,x+.18f,y,.05f); Line(mesh,x+.18f,y,x,y-.2f,.05f);
                    Line(mesh,x,y-.2f,x-.18f,y,.05f); Line(mesh,x-.18f,y,x,y+.2f,.05f);
                }
                break;
        }
    }
    private void DrawCareerMark(VertexHelper m)
    {
        // Draw the disc and rim behind the foreground in a single UI mesh.
        Oval(m,.5f,.5f,.49f,.49f);
        var vertex = UIVertex.simpleVert;
        for (int i = 0; i < m.currentVertCount; ++i)
        {
            m.PopulateUIVertex(ref vertex,i);
            vertex.color = new Color32(17,38,55,255);
            m.SetUIVertex(vertex,i);
        }
        switch (symbol)
        {
            case Symbol.Collection:
                // Stacked swatch cards.
                Frame(m,.37f,.22f,.77f,.63f,.065f);
                Line(m,.24f,.78f,.64f,.78f,.06f);
                Line(m,.25f,.8f,.25f,.36f,.06f);
                Poly(m,.43f,.28f,.70f,.28f,.70f,.56f);
                break;
            case Symbol.Weapon:
                Poly(m,.15f,.65f,.81f,.65f,.81f,.51f,.15f,.51f);
                Poly(m,.20f,.52f,.36f,.52f,.29f,.28f,.14f,.28f);
                Poly(m,.43f,.52f,.57f,.52f,.67f,.31f,.54f,.28f);
                Line(m,.74f,.58f,.91f,.58f,.06f);
                Line(m,.35f,.70f,.53f,.70f,.06f);
                break;
            case Symbol.Plant:
            case Symbol.Defuse:
                Frame(m,.23f,.21f,.77f,.48f,.06f);
                Line(m,.32f,.345f,.48f,.345f,.052f);
                Oval(m,.65f,.345f,.05f,.05f);
                if (symbol == Symbol.Plant)
                {
                    Line(m,.5f,.86f,.5f,.60f,.08f);
                    Poly(m,.32f,.70f,.68f,.70f,.5f,.51f);
                }
                else
                {
                    Line(m,.29f,.71f,.44f,.565f,.08f);
                    Line(m,.415f,.565f,.70f,.84f,.08f);
                }
                break;
            case Symbol.Headshot:
                Oval(m,.5f,.59f,.145f,.17f);
                Poly(m,.23f,.25f,.32f,.38f,.68f,.38f,.77f,.25f);
                Line(m,.15f,.61f,.30f,.61f,.06f);
                Line(m,.70f,.61f,.85f,.61f,.06f);
                Line(m,.5f,.78f,.5f,.88f,.055f);
                break;
            case Symbol.Precision:
                Ring(m,.5f,.5f,.29f,.05f);
                Line(m,.37f,.35f,.63f,.65f,.06f);
                Oval(m,.39f,.60f,.05f,.05f);
                Oval(m,.61f,.40f,.05f,.05f);
                break;
            case Symbol.Assist:
                Oval(m,.38f,.62f,.13f,.135f);
                Poly(m,.14f,.29f,.22f,.43f,.54f,.43f,.62f,.29f);
                Line(m,.59f,.54f,.85f,.54f,.072f);
                Line(m,.72f,.41f,.72f,.67f,.072f);
                break;
            case Symbol.Impact:
                Poly(m,.53f,.85f,.23f,.43f,.52f,.43f,.69f,.85f);
                Poly(m,.47f,.57f,.77f,.57f,.37f,.14f);
                break;
            case Symbol.RoundKills:
                Ring(m,.50f,.5f,.28f,.05f);
                Line(m,.35f,.35f,.65f,.65f,.07f);
                Line(m,.35f,.65f,.65f,.35f,.07f);
                break;
            case Symbol.StarRate:
                for (int j=0;j<5;j++)
                {
                    float angle = j*Mathf.PI*.4f;
                    Poly(m,.5f,.5f,
                        .5f+.16f*Mathf.Sin(angle-.628f),.5f+.16f*Mathf.Cos(angle-.628f),
                        .5f+.34f*Mathf.Sin(angle),.5f+.34f*Mathf.Cos(angle),
                        .5f+.16f*Mathf.Sin(angle+.628f),.5f+.16f*Mathf.Cos(angle+.628f));
                }
                break;
            case Symbol.Matches:
                // Shield with a double rank chevron.
                Line(m,.24f,.75f,.76f,.75f,.055f);
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = .5f + s*.245f;
                    Line(m,x,.75f,x,.39f,.055f);
                    Line(m,x,.40f,.5f,.20f,.055f);
                    for (int j=0;j<2;j++)
                        Line(m,.5f+s*.15f,.54f-j*.13f,.5f,.63f-j*.13f,.055f);
                }
                break;
            case Symbol.Eliminations:
                Ring(m,.5f,.5f,.235f,.05f);
                Oval(m,.5f,.5f,.065f,.065f);
                foreach (float d in new[] { -.32f,.32f })
                {
                    Line(m,.5f+d,.5f,.5f+d*.5f,.5f,.052f);
                    Line(m,.5f,.5f+d,.5f,.5f+d*.5f,.052f);
                }
                break;
            case Symbol.Wins:
                Poly(m,.33f,.75f,.67f,.75f,.64f,.52f,.5f,.39f,.36f,.52f);
                foreach (float d in new[] { -.27f,.27f })
                {
                    Line(m,.5f+d*.5f,.68f,.5f+d,.68f,.05f);
                    Line(m,.5f+d,.70f,.5f+d*.88f,.53f,.05f);
                    Line(m,.5f+d*.88f,.53f,.5f+d*.38f,.47f,.05f);
                }
                Line(m,.5f,.44f,.5f,.27f,.065f);
                Line(m,.34f,.26f,.66f,.26f,.065f);
                break;
            case Symbol.Firepower:
                for (int i=0;i<3;i++)
                {
                    float x=.30f+.20f*i, y=i==1 ? .80f : .68f;
                    Poly(m,x-.067f,.36f,x-.067f,y-.14f,x,y,x+.067f,y-.14f,x+.067f,.36f);
                    Line(m,x-.07f,.28f,x+.07f,.28f,.066f);
                }
                break;
            case Symbol.Mvp:
                Poly(m,.26f,.4f,.18f,.70f,.43f,.52f);
                Poly(m,.31f,.4f,.5f,.79f,.69f,.4f);
                Poly(m,.74f,.4f,.82f,.70f,.57f,.52f);
                Line(m,.26f,.425f,.74f,.425f,.10f);
                Line(m,.28f,.29f,.72f,.29f,.07f);
                break;
        }
    }

    private void Frame(VertexHelper m, float x, float y, float xx, float yy, float w)
    { Line(m,x,y,xx,y,w); Line(m,xx,y,xx,yy,w); Line(m,xx,yy,x,yy,w); Line(m,x,yy,x,y,w); }
    private void Ring(VertexHelper m, float x, float y, float r, float w)
    {
        for (int i=0;i<32;i++)
        { float a=i*Mathf.PI/16, b=(i+1)*Mathf.PI/16; Line(m,x+Mathf.Cos(a)*r,y+Mathf.Sin(a)*r,x+Mathf.Cos(b)*r,y+Mathf.Sin(b)*r,w); }
    }
    private void Oval(VertexHelper m,float x,float y,float rx,float ry)
    {
        float[] p=new float[64];
        for(int i=0;i<32;i++) { p[2*i]=x+Mathf.Cos(i*Mathf.PI/16)*rx; p[2*i+1]=y+Mathf.Sin(i*Mathf.PI/16)*ry; }
        Poly(m,p);
    }
    private void Line(VertexHelper m,float x,float y,float xx,float yy,float w)
    {
        Vector2 n=new Vector2(y-yy,xx-x).normalized*w*.5f;
        Poly(m,x+n.x,y+n.y,xx+n.x,yy+n.y,xx-n.x,yy-n.y,x-n.x,y-n.y);
    }
    private void Poly(VertexHelper m, params float[] p)
    {
        Rect r=GetPixelAdjustedRect(); int start=m.currentVertCount;
        for(int i=0;i<p.Length;i+=2) m.AddVert(new Vector3(r.x+p[i]*r.width,r.y+p[i+1]*r.height),color,Vector2.zero);
        for(int i=1;i<p.Length/2-1;i++) m.AddTriangle(start,start+i,start+i+1);
    }
}
