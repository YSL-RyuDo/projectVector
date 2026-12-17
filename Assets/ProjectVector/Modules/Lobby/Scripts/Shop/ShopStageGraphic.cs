using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class ShopStageGraphic : MaskableGraphic
{
    public Sprite[] portraits;
    public bool summary;

    protected override void OnEnable()
    {
        base.OnEnable();
        if (!summary || !Application.isPlaying) return;
        Prepare(-1,Color.white,false);
        instance.SetFloat("_Summary",1);
        Focus(1);
    }
    private Material instance;

    // The two saved surfaces share a shader, never a live material or reward state.
    public void Prepare(int hero, Color accent, bool mythic, bool receipt = false)
    {
        if (!instance)
        {
            instance = new Material(material) { hideFlags = HideFlags.DontSave };
            material = instance;
        }
        var portrait = portraits != null && (uint)hero < portraits.Length ? portraits[hero] : null;
        instance.SetFloat("_Myth", mythic ? 1 : 0);
        instance.SetFloat("_Receipt", receipt ? 1 : 0);
        instance.SetColor("_Accent", accent);
        instance.SetFloat("_Hero", portrait ? 1 : 0);
        // The Duelist looks left from the outer edge of the original card.
        instance.SetFloat("_ArtOffset", hero == 3 ? .056f : 0);
        instance.SetTexture("_Art", portrait ? portrait.texture : null);
        if (portrait)
        {
            var r = portrait.rect;
            float w = portrait.texture.width, h = portrait.texture.height;
            instance.SetVector("_Crop", new Vector4(r.x/w, r.y/h, r.width/w, r.height/h));
        }
        Focus(0);
    }

    public void Focus(float progress)
    {
        if (instance) instance.SetFloat("_Progress", progress);
    }

    protected override void OnDestroy()
    {
        if (instance) Destroy(instance);
        base.OnDestroy();
    }
}
