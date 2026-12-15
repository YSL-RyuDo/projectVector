using UnityEngine;
using UnityEngine.UI;

// Keep the original RawImage rect, marker children and pointer coordinates intact.
// Translate and rotate only the floor plan UVs to match the camera used by pings and markers.
[DefaultExecutionOrder(10010)]
[RequireComponent(typeof(RawImage))]
public sealed class TacticalMapProjection : BaseMeshEffect
{
    [SerializeField] private MiniMapCamera mapCamera;
    [SerializeField] private bool followPlayer;
    private Texture original;
    private Vector2 translation;
    private Vector2 across = Vector2.right, along = Vector2.up;

    protected override void Awake()
    {
        base.Awake();
        original = ((RawImage)graphic).texture;
    }

    private void LateUpdate()
    {
        if (Application.isPlaying) Refresh();
    }

    private void Refresh()
    {
        var image = (RawImage)graphic;
        var plan = mapCamera && mapCamera.IsOverlayMode != followPlayer ? mapCamera.TacticalPlan : null;
        var origin = Vector2.zero;
        image.texture = plan ? plan : original;
        var right = Vector2.right;
        var up = Vector2.up;
        if (plan)
        {
            var cam = mapCamera.Camera;
            float scale = cam.orthographicSize / mapCamera.PlanRadius;
            var t = cam.transform;
            if (followPlayer)
            {
                var relative = t.position - mapCamera.PlanCenter;
                origin = new Vector2(relative.x, relative.z) / (2f * mapCamera.PlanRadius);
            }
            right = new Vector2(t.right.x, t.right.z) * (scale * cam.aspect);
            up = new Vector2(t.up.x, t.up.z) * scale;
        }
        if (right == across && up == along && translation == origin) return;
        translation = origin;
        across = right;
        along = up;
        image.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive()) return;
        var vertex = new UIVertex();
        var center = new Vector2(.5f, .5f);
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            var offset = (Vector2)vertex.uv0 - center;
            vertex.uv0 = center + translation + across * offset.x + along * offset.y;
            mesh.SetUIVertex(vertex, i);
        }
    }
}
