using UnityEngine;
using UnityEngine.UI;

// Authored Graphic. All geometry scales with the card, including the large detail view.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CareerMedal : MaskableGraphic
{
    [SerializeField] int index;
    [SerializeField] bool lifetime, earned;
    [SerializeField] int series;
    [SerializeField] int specialist = -1;
    public void Display(int id, bool account, bool complete, int group, int character = -1)
    {
        gameObject.SetActive(true);
        if (index == id && lifetime == account && earned == complete && series == group && specialist == character) return;
        specialist = character;
        series = group;
        index = id;
        lifetime = account;
        earned = complete;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float scale = Mathf.Min(rect.width / 120, rect.height / 100);
        Color32 metal = earned ? new Color32(245,176,53,255) : new Color32(98,140,167,255);
        Color32 shine = earned ? new Color32(255,242,169,255) : new Color32(186,226,238,255);
        if (specialist >= 0 && specialist < 4)
        {
            Color accent = OutfitPalette.Swatches[specialist];
            metal = Color.Lerp(metal,accent,earned ? .36f : .86f);
            if (!earned) shine = Color.Lerp(Color.white,accent,.56f);
        }
        Color32 dark = new Color32(22,36,55,255);
        Color32 white = earned ? new Color32(255,252,225,255) : new Color32(229,243,249,255);
        Vector2 V(float x, float y) => new Vector2(x,y);
        void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 ink)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(rect.center + a*scale,ink,Vector2.zero);
            mesh.AddVert(rect.center + b*scale,ink,Vector2.zero);
            mesh.AddVert(rect.center + c*scale,ink,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
        }
        void Line(float x, float y, float u, float v, float width, Color32 ink)
        {
            Vector2 a = V(x,y), b = V(u,v), d = V(y-v,u-x).normalized * (.5f*width);
            Tri(a+d,b+d,b-d,ink);
            Tri(a+d,b-d,a-d,ink);
        }
        Vector2 Point(int k, int count, float radius)
        {
            float angle = 2*Mathf.PI*k/count;
            return V(Mathf.Sin(angle), Mathf.Cos(angle))*radius;
        }
        void Disc(int sides, float radius, Color32 ink, Color32 light)
        {
            for (int i=0; i<sides; ++i)
                Tri(Vector2.zero,Point(i,sides,radius),Point(i+1,sides,radius),i < sides/2 ? ink : light);
        }
        foreach (int side in new[]{-1,1})
        {
            for (int j=0; j<3; ++j)
            {
                float y=17-12*j;
                Tri(V(side*30,y-15),V(side*(60-4*j),y+4),V(side*30,y+4),dark);
                Tri(V(side*33,y-10),V(side*(55-4*j),y+2),V(side*33,y+2),j==0?shine:metal);
            }
        }
        int sides = lifetime ? 6 : 8;
        Disc(sides,49,dark,dark);
        Disc(sides,45,metal,shine);
        Disc(sides,38,dark,dark);
        Disc(sides,33,metal,metal);
        Disc(sides,31,dark,dark);
        for (int j=0;j<series;j++)
        {
            float x = (j-(series-1)*.5f)*6;
            Line(x,-39,x,-34,3,white);
        }
        switch (lifetime ? index : index+8)
        {
            case 0: case 8:
                Line(-11,-17,-11,17,5,white);
                Tri(V(-10,17),V(18,9),V(-10,0),white);
                if (!lifetime) Line(-4,-11,11,-11,4,metal);
                break;
            case 1: case 11:
                Tri(V(-18,12),V(-12,-9),V(0,-9),white);
                Tri(V(18,12),V(12,-9),V(0,-9),white);
                Tri(V(-12,-9),V(0,17),V(12,-9),white);
                Line(-12,-14,12,-14,4,shine);
                break;
            case 2: case 12: case 13:
                for(int j=-1;j<=1;j+=2) Line(-13,14*j,13,-14*j,6,white);
                if (index!=4) Disc(4,8,metal,shine);
                break;
            case 3:
                Line(-17,0,17,0,10,white); Line(0,-17,0,17,10,white); break;
            case 4:
                Disc(4,21,white,shine); Disc(4,12,dark,dark); Disc(4,6,metal,metal); break;
            case 5: case 10:
                Line(-16,0,-4,-12,7,white); Line(-8,-12,17,13,7,white); break;
            case 6:
                Disc(32,16,white,white); Disc(32,12,dark,dark); Disc(16,4,shine,shine);
                for (int j=-1;j<=1;j+=2) { Line(0,j*9,0,j*21,4,white); Line(j*9,0,j*21,0,4,white); }
                break;
            case 7: case 15:
                for (int j=0; j<5; ++j) Tri(Point(j,5,21),Point(j+2,5,21),Vector2.zero,white);
                break;
            case 9:
                for (int j=-1; j<=1; ++j) Line(j*11,-14,j*11,8+j*7,7,white);
                break;
            case 14:
                Tri(V(9,22),V(-15,-3),V(3,-3),white);
                Tri(V(-9,-22),V(15,3),V(-3,3),white); break;
        }
    }
}
