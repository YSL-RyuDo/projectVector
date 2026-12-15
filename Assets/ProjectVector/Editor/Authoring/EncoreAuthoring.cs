#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Object=UnityEngine.Object;

public static class EncoreAuthoring
{
    const string Root="Assets/ProjectVector/";
    const string Lobby=Root+"Modules/Lobby/Scenes/Lobby.unity";
    const string Match=Root+"Modules/Match/Scenes/Game_TestVersion.unity";
    static T[] All<T>()where T:Component=>Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None);
    static readonly string[] Roles={"Initiator","Controller","Sentinel","Duelist"};
    static readonly string[] names=new[]{"한별","세린","하은","도희"};
    static readonly string[] jobs=new[]{"이니시에이터","컨트롤러","센티널","엔트리"};
    const string Preview=Root+"Modules/Lobby/Preview/";
    const string Pack="Assets/ThirdParty/Sci-Fi Styled Modular Pack/";
    static readonly float[] FaceX={.755f,.472f,.466f,.377f};
    static readonly float[] FaceY={.830f,.789f,.795f,.78f};
    static Sprite Art(int id)
    {
        string path=Preview+Roles[id]+"Illustration.png";
        var imp=(TextureImporter)AssetImporter.GetAtPath(path);
        if(imp.textureType!=TextureImporterType.Sprite || imp.spriteImportMode!=SpriteImportMode.Single || imp.maxTextureSize!=2048 || !imp.alphaIsTransparency)
        {
            imp.textureType=TextureImporterType.Sprite;
            imp.spriteImportMode=SpriteImportMode.Single;
            imp.maxTextureSize=2048;
            imp.alphaIsTransparency=true;
            imp.mipmapEnabled=true;
            imp.textureCompression=TextureImporterCompression.CompressedHQ;
            imp.wrapMode=TextureWrapMode.Clamp;
            var settings=new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            settings.spriteMeshType=SpriteMeshType.FullRect;
            imp.SetTextureSettings(settings);
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    public static Sprite Crop(Sprite source,int role,bool face,bool tall=false)
    {
        var tex=source.texture;
        string key=face?"Head":tall?"Loading":"Card";
        string stem=Roles[role]+"Illustration";
        float width=(face?new[]{.28f,.195f,.18f,.32f}:new[]{.59f,.63f,.59f,.69f})[role]*tex.width;
        float x=FaceX[role]*tex.width;
        float y=FaceY[role]*tex.height;
        if(!face){x+=new[]{-.105f,.012f,.014f,.105f}[role]*tex.width;y-=width*.21f;}
        float height=width;
        if(tall)
        {
            height=tex.height*new[]{.63f,.55f,.56f,.63f}[role];
            width=height*214/400;
            x=tex.width*new[]{.72f,.479f,.484f,.431f}[role];
            y=tex.height*new[]{.685f,.627f,.645f,.685f}[role];
        }
        var rect=new Rect(Mathf.Clamp(x-width/2,0,tex.width-width),Mathf.Clamp(y-height/2,0,tex.height-height),width,height);
        return SaveSprite(tex,rect,stem+key);
    }

    static Sprite SaveSprite(Texture2D tex,Rect rect,string name)
    {
        var path=Preview+name+".asset";
        var saved=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if(saved && saved.texture==tex && saved.rect==rect)return saved;
        var sprite=Sprite.Create(tex,rect,Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        sprite.name=name;
        if(!saved){AssetDatabase.CreateAsset(sprite,path);return sprite;}
        EditorUtility.CopySerialized(sprite,saved);
        Object.DestroyImmediate(sprite);
        EditorUtility.SetDirty(saved);
        return saved;
    }

    public static void Cards(MatchLoadingPresentation loading)
    {
        var dm=All<DeathmatchView>().Single();
        loading.portraitOverrides=Enumerable.Range(0,4).Select(i=>Crop(Art(i),i,false,true)).ToArray();
        foreach(var card in loading.cards.Concat(dm.loadingCards).Select((c,i)=>(c,i)))
        {
            var number=card.c.transform.Find("Serial").GetComponent<TMP_Text>();
            number.text=(card.i%6+1).ToString("00");
            number.alignment=TextAlignmentOptions.Center;
            number.fontSize=20;
            number.rectTransform.anchoredPosition=new Vector2(0,260);
            var window=card.c.transform.Find("PortraitWindow");
            var portrait=window.Find("CharacterPortrait").GetComponent<Image>();
            portrait.rectTransform.anchoredPosition=Vector2.zero;
            portrait.rectTransform.sizeDelta=new Vector2(214,400);
            portrait.preserveAspect=false;
            portrait.sprite=null;
            window.GetComponent<Image>().color=new Color(.065f,.124f,.195f);
        }
        var m=All<CombatMoments>().Single();
        var parent=((GameObject)new SerializedObject(All<CombatFeedbackUI>().Single()).FindProperty("roundResultPanel").objectReferenceValue).transform;
        var tr=parent.Find("Radiance");
        if(!tr){
            tr=new GameObject("Radiance",typeof(RectTransform),typeof(RoundRadiance)).transform;
            tr.SetParent(parent,false);
            tr.gameObject.layer=parent.gameObject.layer;
        }
        m.radiance=tr.GetComponent<RoundRadiance>();
        m.radiance.rectTransform.sizeDelta=new Vector2(1080,580);
        m.radiance.raycastTarget=false;
        tr.SetAsFirstSibling();
        var title=parent.Find("ResultTitleText").GetComponent<TMP_Text>();
        title.fontSize=39;
        title.rectTransform.anchoredPosition=new Vector2(0,24);
        title.rectTransform.sizeDelta=new Vector2(306,52);
        title.alignment=TextAlignmentOptions.Center;
        parent.Find("ResultRule").GetComponent<Image>().color=new Color(.68f,.95f,1,.4f);
    }

    public static Sprite Picker(int id)
    {
        var tex=Art(id).texture;
        float side=tex.width*new[]{.38f,.22f,.216f,.38f}[id];
        float cx=tex.width*new[]{.786f,.47f,.535f,.39f}[id];
        float cy=tex.height*new[]{.831f,.791f,.794f,.79f}[id];
        var bounds=new Rect(Mathf.Clamp(cx-side/2,0,tex.width-side),Mathf.Clamp(cy-side/2,0,tex.height-side),side,side);
        return SaveSprite(tex,bounds,Roles[id]+"Picker");
    }

    public static void MatchCharacters(Sprite[] portraits)
    {
        var selection=new SerializedObject(All<PickManager>().Single());
        var characters=selection.FindProperty("characters");
        var slots=new SerializedObject(All<MatchLoadingPanelUI>().Single());
        var entries=slots.FindProperty("characterTable");
        var caption=All<PickSelectionPresentation>().Single().roleCaption;
        selection.FindProperty("characterRoleText").objectReferenceValue=caption;
        var logo=(Image)selection.FindProperty("characterRoleImage").objectReferenceValue;
        StyleRoleLogo(logo);
        for(int i=0;i<characters.arraySize;i++)
        {
            var row=characters.GetArrayElementAtIndex(i);
            int id=row.FindPropertyRelative("characterId").intValue;
            var button=(PickCharacterButtonUI)selection.FindProperty("characterButtons").GetArrayElementAtIndex(i).objectReferenceValue;
            button.transform.Find("CharacterLabel").GetComponent<TMP_Text>().text=names[id];
            var data=AssetDatabase.LoadAssetAtPath<CharacterPickSO>(Root+"Modules/Match/Data/Characters/"+Roles[id]+".asset");
            if(!data)throw new Exception("Missing pick data for "+Roles[id]);
            var asset=new SerializedObject(data);
            row.FindPropertyRelative("characterName").stringValue=asset.FindProperty("characterName").stringValue=names[id];
            row.FindPropertyRelative("roleName").stringValue=jobs[id];
            row.FindPropertyRelative("characterImage").objectReferenceValue=asset.FindProperty("characterIcon").objectReferenceValue=portraits[id];
            row.FindPropertyRelative("roleImage").objectReferenceValue=asset.FindProperty("characterRoleIcon").objectReferenceValue=Symbol(id,"Logo");
            foreach(char key in CharacterPanelController.SkillKeys)
            {
                var skill=row.FindPropertyRelative(char.ToLowerInvariant(key)+"Skill");
                if(skill.FindPropertyRelative("skillKey").stringValue!=key.ToString())throw new Exception("Unexpected skill slot "+key);
                var icon=Symbol(id,key.ToString());
                skill.FindPropertyRelative("skillIcon").objectReferenceValue=icon;
                asset.FindProperty("skill"+key).FindPropertyRelative("skillIcon").objectReferenceValue=icon;
            }
            asset.ApplyModifiedPropertiesWithoutUndo();
        }
        for(int i=0;i<entries.arraySize;i++)
        {
            var row=entries.GetArrayElementAtIndex(i);
            int id=row.FindPropertyRelative("characterId").intValue;
            row.FindPropertyRelative("characterName").stringValue=names[id];
            row.FindPropertyRelative("characterSprite").objectReferenceValue=portraits[id];
        }
        slots.ApplyModifiedPropertiesWithoutUndo();
        selection.ApplyModifiedPropertiesWithoutUndo();
        foreach(var store in All<StoreSkillButton>())
            ((Image)new SerializedObject(store).FindProperty("skillIcon").objectReferenceValue).preserveAspect=true;
        var hud=new SerializedObject(All<InGameUIManager>().Single());
        foreach(char key in "cqex")
            ((Image)hud.FindProperty(key+"SkillImage").objectReferenceValue).preserveAspect=true;
        hud.FindProperty("lockedSkillColor").colorValue=new Color(.68f,.73f,.79f,1);
        hud.FindProperty("usedSkillColor").colorValue=new Color(.38f,.42f,.46f,1);
        hud.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void StyleRoleLogo(Image logo)
    {
        // The original dark emblems need a light backing on the pick panel.
        var parent=logo.transform.parent;
        var backing=parent.Find("Role Backing");
        if(!backing)
        {
            backing=new GameObject("Role Backing",typeof(RectTransform),typeof(Image)).transform;
            backing.SetParent(parent,false);
            backing.gameObject.layer=logo.gameObject.layer;
            backing.SetSiblingIndex(logo.transform.GetSiblingIndex());
        }
        var surface=backing.GetComponent<Image>();
        surface.color=new Color32(232,228,214,255);
        surface.raycastTarget=false;
        var rect=surface.rectTransform;
        rect.pivot=rect.anchorMin=rect.anchorMax=Vector2.up;
        rect.anchoredPosition=new Vector2(126,-15);
        rect.sizeDelta=new Vector2(32,36);
        logo.color=Color.white;
        logo.preserveAspect=true;
        logo.raycastTarget=false;
        logo.rectTransform.anchoredPosition=new Vector2(129,-18);
        logo.rectTransform.sizeDelta=new Vector2(26,30);
    }

    static Sprite Illustration(Sprite source,int id)
    {
        // Visible bounds in the original PNGs, measured from the top left.
        // Keep the original texture and include a small guard for mip filtering.
        if(id!=1 && id!=2)return source;
        var tex=source.texture;
        var box=id==1 ? Rect.MinMaxRect(277,832,3403,5589) : Rect.MinMaxRect(426,583,3352,5688);
        float sx=tex.width/4000f, sy=tex.height/(id==1?7000f:6500f);
        var rect=Rect.MinMaxRect(Mathf.Floor(box.xMin*sx)-1,tex.height-Mathf.Ceil(box.yMax*sy)-1,
            Mathf.Ceil(box.xMax*sx)+1,tex.height-Mathf.Floor(box.yMin*sy)+1);
        return SaveSprite(tex,rect,Roles[id]+"IllustrationFull");
    }

    static Sprite Symbol(int id,string key)
    {
        string path=Preview+"Skills/"+Roles[id]+"_"+key+".png";
        var imp=AssetImporter.GetAtPath(path) as TextureImporter;
        if(!imp)throw new Exception("Missing character symbol "+path);
        if(imp.textureType!=TextureImporterType.Sprite || imp.spriteImportMode!=SpriteImportMode.Single ||
           !imp.alphaIsTransparency || imp.mipmapEnabled || imp.textureCompression!=TextureImporterCompression.Uncompressed)
        {
            imp.textureType=TextureImporterType.Sprite;
            imp.spriteImportMode=SpriteImportMode.Single;
            imp.alphaIsTransparency=true;
            imp.mipmapEnabled=false;
            imp.maxTextureSize=512;
            imp.textureCompression=TextureImporterCompression.Uncompressed;
            imp.wrapMode=TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path) ?? throw new Exception(path);
    }

    static Image SkillImage(Button button)
    {
        var key=button.GetComponentInChildren<TMP_Text>(true);
        var label=key.rectTransform;
        label.anchorMin=label.anchorMax=label.pivot=Vector2.one*.5f;
        label.sizeDelta=new Vector2(64,20);
        label.anchoredPosition=new Vector2(0,-31);
        key.enableAutoSizing=false;
        key.fontSize=15;
        key.alignment=TextAlignmentOptions.Center;
        key.raycastTarget=false;
        button.image.color=new Color(.105f,.16f,.22f);
        var child=button.transform.Find("Skill Icon");
        if(!child)
        {
            child=new GameObject("Skill Icon",typeof(RectTransform),typeof(Image)).transform;
            child.SetParent(button.transform,false);
            child.gameObject.layer=button.gameObject.layer;
        }
        var icon=child.GetComponent<Image>();
        icon.rectTransform.sizeDelta=new Vector2(56,56);
        icon.rectTransform.anchoredPosition=new Vector2(0,10);
        icon.raycastTarget=false;
        icon.preserveAspect=true;
        return icon;
    }

    public static void ApplyCharacterPanel()
    {
        var scene=EditorSceneManager.OpenScene(Lobby);
        Roster();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Could not save Lobby");
        AssetDatabase.SaveAssets();
        Debug.Log("Character panel saved");
    }

    public static void Roster()
    {
        var library=All<CharacterPanelController>().Single();
        var so=new SerializedObject(library);
        var panel=(GameObject)so.FindProperty("characterPanel").objectReferenceValue;
        var old=panel.transform.Find("Roster");
        if(old)Object.DestroyImmediate(old.gameObject);
        ((GameObject)so.FindProperty("detail").objectReferenceValue).SetActive(true);
        var preview=(Image)so.FindProperty("preview2DImage").objectReferenceValue;
        preview.preserveAspect=true;
        preview.raycastTarget=false;
        preview.rectTransform.sizeDelta=new Vector2(720,590);
        preview.rectTransform.anchoredPosition=new Vector2(0,20);
        var toggle=preview.transform.parent.Find("Preview Change Button");
        var caption=toggle.GetComponentInChildren<TMP_Text>(true);
        so.FindProperty("dimensionCaption").objectReferenceValue=caption;
        var name=(TMP_Text)so.FindProperty("characterNameText").objectReferenceValue;
        name.fontStyle=FontStyles.Normal;
        var info=name.transform.parent;
        var portrait=info.Find("Job Image").GetComponent<Image>();
        portrait.preserveAspect=true;
        portrait.raycastTarget=false;
        if(portrait.TryGetComponent<Outline>(out var border))border.enabled=false;
        so.FindProperty("jobPortrait").objectReferenceValue=portrait;
        var line=(RectTransform)info.Find("OutLine");
        line.anchoredPosition=new Vector2(42,282);
        line.sizeDelta=new Vector2(296,3);
        var job=info.Find("Job").GetComponent<Image>();
        job.rectTransform.anchoredPosition=new Vector2(-38,264);
        job.rectTransform.sizeDelta=new Vector2(134,24);
        job.color=new Color(.055f,.15f,.23f);
        var label=job.GetComponentInChildren<TMP_Text>(true);
        label.rectTransform.sizeDelta=job.rectTransform.sizeDelta;
        label.fontStyle=FontStyles.Normal;
        if(job.TryGetComponent<Outline>(out var frame))frame.enabled=false;
        label.alignment=TextAlignmentOptions.Center;
        so.FindProperty("roleLabel").objectReferenceValue=label;
        var buttons=info.Find("Character Skill/Skill Button List").GetComponentsInChildren<Button>(true);
        const string keys=CharacterPanelController.SkillKeys;
        var images=so.FindProperty("skillImages");
        images.arraySize=keys.Length;
        for(int k=0;k<keys.Length;k++)
        {
            var button=buttons.Single(b=>b.GetComponentInChildren<TMP_Text>(true).text==keys[k].ToString());
            images.GetArrayElementAtIndex(k).objectReferenceValue=SkillImage(button);
        }

        var characters=so.FindProperty("characters");
        for(int i=0;i<characters.arraySize;i++)
        {
            var entry=characters.GetArrayElementAtIndex(i);
            int id=entry.FindPropertyRelative("characterId").intValue;
            var raw=Art(id);
            var illustration=Illustration(raw,id);
            var logo=Symbol(id,"Logo");
            entry.FindPropertyRelative("characterSprite").objectReferenceValue=illustration;
            entry.FindPropertyRelative("characterName").stringValue=names[id];
            entry.FindPropertyRelative("roleName").stringValue=jobs[id];
            entry.FindPropertyRelative("roleLogo").objectReferenceValue=logo;
            var icons=entry.FindPropertyRelative("skillIcons");
            icons.arraySize=keys.Length;
            for(int k=0;k<keys.Length;k++)
            {
                var icon=Symbol(id,keys[k].ToString());
                icons.GetArrayElementAtIndex(k).objectReferenceValue=icon;
                if(i==0)((Image)images.GetArrayElementAtIndex(k).objectReferenceValue).sprite=icon;
            }
            var button=(Button)entry.FindPropertyRelative("selectButton").objectReferenceValue;
            var head=button.transform.Find("Character Image").GetComponent<Image>();
            var grid=button.GetComponentInParent<GridLayoutGroup>(true);
            if(i==0)
            {
                grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount=characters.arraySize;
                grid.cellSize=new Vector2(86,86);
                grid.spacing=new Vector2(12,12);
            }
            head.rectTransform.sizeDelta=grid.cellSize;
            var padlock=(GameObject)entry.FindPropertyRelative("lockImage").objectReferenceValue;
            if(padlock)((RectTransform)padlock.transform).sizeDelta=grid.cellSize;
            head.sprite=Picker(id);
            button.image.color=new Color(.065f,.124f,.195f);
            if(i==0)
            {
                portrait.sprite=logo;
                name.text=names[id];
                label.text=jobs[id];
                preview.sprite=illustration;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
    static Material Mat(string name,string shader)
    {
        string path=Preview+name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find(shader));AssetDatabase.CreateAsset(m,path);}
        EditorUtility.SetDirty(m);
        return m;
    }
    static Material Leaf(string name,string texture,Color tint)
    {
        var mat=Mat(name,"Universal Render Pipeline/Unlit");
        var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Pack+"Textures/"+texture+".png");
        if(!tex)throw new Exception(texture);
        mat.SetTexture("_BaseMap",tex);
        mat.SetColor("_BaseColor",tint);
        mat.SetFloat("_Cull",0);
        mat.SetFloat("_AlphaClip",1);
        mat.SetFloat("_Cutoff",.38f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetOverrideTag("RenderType","TransparentCutout");
        mat.renderQueue=2450;
        return mat;
    }

    public static void Lounge()
    {
        var plant=Leaf("Atrium foliage","bush",new Color(.94f,1.65f,1.52f));
        var leaf=Leaf("Atrium leaves","nature_leaves",new Color(.84f,1.46f,1.34f));
        var mulch=Mat("Atrium soil","Universal Render Pipeline/Lit");
        mulch.SetColor("_BaseColor",new Color(.19f,.112f,.1f));
        var screen=Mat("Station display","Universal Render Pipeline/Unlit");
        screen.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Shared/Maps/Art/Regions/City Briefing.jpg"));
        screen.SetColor("_BaseColor",new Color(.45f,.95f,1));
        int changed=0;
        var room=GameObject.Find("Map").transform;
        foreach(var r in room.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mats=r.sharedMaterials;
            bool dirty=false;
            for(int i=0;i<mats.Length;i++)
            {
                if(!mats[i])continue;
                var next=mats[i].name switch{
                    "nature_bush"=>plant,
                    "nature_leaves"=>leaf,
                    "nature_root" or "nature_ground"=>mulch,
                    "screen"=>screen,
                    _=>null
                };
                if(next){mats[i]=next;dirty=true;}
            }
            if(dirty)
            {
                r.sharedMaterials=mats;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                changed++;
            }
        }
        var sky=Mat("Sunset over the district","Vector/Sky/Alpine");
        sky.SetColor("_Zenith",new Color(.18f,.36f,.64f));
        sky.SetColor("_Horizon",new Color(1,.73f,.53f));
        sky.SetColor("_Ridge",new Color(.34f,.36f,.54f));
        sky.SetColor("_Snow",new Color(1,.92f,.77f));
        RenderSettings.skybox=sky;
        var district=room.Find("Evening district");
        if(!district)
        {
            district=new GameObject("Evening district",typeof(MeshFilter),typeof(MeshRenderer)).transform;
            district.SetParent(room,false);
        }
        district.position=new Vector3(-5,-16,-6);
        var f=district.GetComponent<MeshFilter>();
        f.sharedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(Root+"Shared/Maps/Art/Regions/City Horizon.asset");
        var mr=district.GetComponent<MeshRenderer>();
        mr.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Root+"Shared/Maps/Art/TestMap/Facility.mat");
        mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        if(!mr.sharedMaterial || !f.sharedMesh)throw new Exception("Missing skyline");
        // Borrow only decorative geometry from the project's existing modular pack.
        var planter=room.GetComponentsInChildren<MeshRenderer>().First(x=>x.name=="decorative_plant_desk");
        for(int i=0;i<4;i++)
        {
            string id="Console planting "+i;
            var t=room.Find(id);
            if(!t)
            {
                t=Object.Instantiate(planter.gameObject,room).transform;
                t.name=id;
            }
            t.position=new Vector3(new[]{-3.99f,-.66f,.46f,3.76f}[i],1.235f,2.09f);
            t.localRotation=Quaternion.Euler(0,i*71,0);
            t.localScale=planter.transform.localScale*1.18f;
            var renderer=t.GetComponent<MeshRenderer>();
            t.position+=Vector3.up*(1.23f-renderer.bounds.min.y);
        }
        Debug.Log("ENCORE lounge surfaces "+changed);
    }
}
#endif
