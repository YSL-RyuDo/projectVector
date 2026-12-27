using System.Collections.Generic;
using UnityEngine;

// The original texture, UVs and shared materials are immutable. Cache only the
// outfit atlases, shared by preview instances and all six player models.
public static class OutfitPalette
{
    public static readonly string[] Names = {
        "오로라", "로즈 쿼츠", "아메시스트", "체리",
        "딥 시", "로열 바이올렛", "에버그린", "일렉트릭",
        "스칼렛", "앰버", "크림슨", "오키드",
        "문라이트", "제이드", "글레이셔", "선셋"
    };
    public static readonly string[] Heroes = { "한별", "세린", "하은", "도희" };
    public static readonly Color32[] Swatches = {
        new(43,221,183,255), new(240,106,149,255), new(153,90,233,255), new(222,56,88,255),
        new(39,151,252,255), new(150,79,249,255), new(38,183,123,255), new(40,121,254,255),
        new(249,60,57,255), new(253,172,45,255), new(211,42,78,255), new(202,90,248,255),
        new(201,230,255,255), new(48,206,157,255), new(109,208,251,255), new(255,143,42,255)
    };
    static readonly Color32[] Trim = {
        new(165,82,255,255), new(255,177,206,255), new(254,187,246,255), new(91,39,145,255),
        new(19,39,104,255), new(213,175,255,255), new(166,255,194,255), new(57,245,224,255),
        new(63,27,60,255), new(255,223,137,255), new(255,173,166,255), new(61,19,122,255),
        new(79,92,175,255), new(153,255,221,255), new(198,251,255,255), new(195,35,85,255)
    };
    public static int Index(int hero,int style) => (style-1)*4 + hero;
    public static int Item(int hero,int style) => 100 + Index((hero+2)%4,style);
    public static int Character(int item) => item>=100 && item<=115 ? (item-100+2)%4 : -1;
    static readonly Dictionary<(Texture,int),RenderTexture> cache = new();
    static Material dye;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        foreach (var rt in cache.Values) if (rt) { rt.Release(); Object.Destroy(rt); }
        cache.Clear();
        if (dye) Object.Destroy(dye);
        dye = null;
    }

    static bool Clothing(int id, string name) => id switch {
        0 => name == "body_01",
        1 => name=="Character1UV_1_BaseMap" || name=="Character1UV_2_BaseMap",
        2 => name=="T_Centinal_Face",
        3 => name=="pico_chan_chr_pico_00_clothes_c",
        _ => false
    };

    static Texture Palette(Texture source,int index,int atlasHero,bool gloves)
    {
        var key = (source,gloves ? index + Names.Length : index);
        if (cache.TryGetValue(key,out var output) && output && output.IsCreated()) return output;
        if (!dye) dye = new Material(Resources.Load<Shader>("Shop/OutfitDye"));
        dye.SetFloat("_Hero",atlasHero);
        Color primary = Swatches[index], accent = Trim[index];
        dye.SetVector("_Primary",primary);
        dye.SetVector("_Accent",accent);
        dye.SetFloat("_HairAtlas",!gloves && source.name=="Character1UV_2_BaseMap" ? 1 : 0);
        if (!output)
        {
            float scale = Mathf.Min(1f,1024f/Mathf.Max(source.width,source.height));
            output = new RenderTexture(Mathf.RoundToInt(source.width*scale),Mathf.RoundToInt(source.height*scale),
                0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB) {
                name = source.name+"_"+Names[index], useMipMap = true, autoGenerateMips = true,
                filterMode = FilterMode.Trilinear, wrapMode = source.wrapMode
            };
            cache[key] = output;
        }
        var previous = RenderTexture.active;
        try { Graphics.Blit(source,output,dye); }
        finally { RenderTexture.active = previous; }
        return output;
    }

    public static void ApplyLocal(GameObject model,int hero)
    {
        if (NetworkManager.Instance) Apply(model,hero,NetworkManager.Instance.WearingOutfit(hero));
    }

    public static int Apply(GameObject model,int id,int style)
    {
        if (!model || (uint)id >= 4 || (uint)style > 4) return 0;
        int changed = 0;
        var block = new MaterialPropertyBlock();
        // Sentinel shares its clothing atlas between the body and first-person arms.
        var arms = model.GetComponent<PlayerMovement>()?.FirstPersonOutfitRoot;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
            bool firstPerson = arms && renderer.transform.IsChildOf(arms.transform);
            if (firstPerson && id != 2 && renderer.name != "Arm1" && renderer.name != "Arm2") continue;
            int atlasHero = firstPerson && id != 2 ? 1 : id;
            var materials = renderer.sharedMaterials;
            for (int i=0;i<materials.Length;i++)
            {
                var mat = materials[i];
                if (!mat) continue;
                string property = mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (!mat.HasProperty(property)) continue;
                var source = mat.GetTexture(property);
                if (!source || !Clothing(atlasHero,source.name)) continue;
                renderer.GetPropertyBlock(block,i);
                bool gloves = firstPerson && renderer.name == "Arm2";
                block.SetTexture(property,style != 0 ? Palette(source,Index(id,style),atlasHero,gloves) : source);
                renderer.SetPropertyBlock(block,i);
                changed++;
            }
        }
        return changed;
    }
}
