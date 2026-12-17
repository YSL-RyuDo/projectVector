using UnityEngine;
using UnityEngine.UI;

// Only the perimeter is painted. The central view and crosshair stay clear.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class VitalEdge : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var rect=rectTransform.rect;
        var size=rect.size*.5f;
        for(int j=0;j<=64;j++)
        {
            float a=j*Mathf.PI/32;
            Vector2 d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            float edge=1/Mathf.Max(Mathf.Abs(d.x),Mathf.Abs(d.y));
            var p=Vector2.Scale(d,size);
            vh.AddVert(rect.center+p*.84f,Color.clear,Vector2.zero);
            vh.AddVert(rect.center+p*edge,color,Vector2.zero);
            if(j==0)continue;
            int k=2*j;
            vh.AddTriangle(k-2,k-1,k+1);
            vh.AddTriangle(k-2,k+1,k);
        }
    }
}
