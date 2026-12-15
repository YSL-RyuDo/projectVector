#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;
using System.Linq;

public static class MatchToolsAuthoring
{
    const string Root="Assets/ProjectVector/";
    static TMP_FontAsset regular,bold;
    static readonly Color ink=new Color32(14,24,36,248), ice=new Color32(107,230,241,255), muted=new Color32(191,207,221,255);
    static RectTransform Node(Transform parent,string name,float x,float y,float w,float h)
    {
        var child=parent.Find(name);
        var rect=child ? (RectTransform)child : new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer=5;
        rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
        rect.anchoredPosition=new Vector2(x,y);
        rect.sizeDelta=new Vector2(w,h);
        return rect;
    }
    static T Component<T>(Transform t) where T:Component {var old=t.GetComponent<T>();return old ? old : t.gameObject.AddComponent<T>();}
    static Image Box(Transform p,string n,float x,float y,float w,float h,Color c)
    {
        var a=Component<Image>(Node(p,n,x,y,w,h));
        a.color=c;a.raycastTarget=false;return a;
    }
    static Image Icon(Transform p,string n,float x,float y,float w,float h)
    {
        var i=Box(p,n,x,y,w,h,Color.white);i.preserveAspect=true;return i;
    }
    static TMP_Text Label(Transform p,string n,string value,float x,float y,float w,float h,int size,Color color,bool heavy=false,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
    {
        var l=Component<TextMeshProUGUI>(Node(p,n,x,y,w,h));
        l.text=value;l.color=color;l.font=heavy?bold:regular;l.fontSize=size;l.raycastTarget=false;
        l.alignment=align;l.overflowMode=TextOverflowModes.Ellipsis;l.richText=false;
        return l;
    }
    public static void ApplyResults(){LoadFonts();Results();AssetDatabase.SaveAssets();}
    static void LoadFonts()
    {
        regular=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root+"Shared/UI/Settings/SettingsFont.asset");
        bold=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/Pretendard-Black SDF.asset");
        if(!regular || !bold)throw new System.Exception("Font");
    }
    public static void Apply(){
        LoadFonts();Settings();Game();Lobby();Results();
        AssetDatabase.SaveAssets();
        Debug.Log("MATCH TOOLS SAVED");
    }
    static void Settings()
    {
        var path=Root+"Shared/UI/Settings/VectorSettings.prefab";
        var prefab=PrefabUtility.LoadPrefabContents(path);
        try{
            var p=prefab.GetComponentInChildren<VectorSettingsPanel>(true);
            var root=p.settings.transform;
            var action=Component<SurrenderButton>(root);
            var image=Box(root,"Surrender", -23,-483,223,54,new Color32(96,47,57,255));
            image.raycastTarget=true;
            action.button=Component<Button>(image.transform);
            action.button.targetGraphic=image;
            action.label=Label(image.transform,"Caption","항복 투표",0,0,215,49,20,Color.white,true,TextAlignmentOptions.Center);
            var status=p.status.rectTransform;
            status.sizeDelta=new Vector2(729,status.sizeDelta.y);
            image.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(prefab,path);
        }finally{PrefabUtility.UnloadPrefabContents(prefab);}
    }
    static void Game()
    {
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var t=Object.FindFirstObjectByType<MatchTools>(FindObjectsInactive.Include);
        if(!t)t=new GameObject("Match Information",typeof(RectTransform)).AddComponent<MatchTools>();
        var canvas=Component<Canvas>(t.transform);
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=220;
        var scale=Component<CanvasScaler>(t.transform);
        scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1920,1080);
        scale.matchWidthOrHeight=.5f;
        t.catalog=AssetDatabase.LoadAssetAtPath<EquipmentIconCatalog>(EquipmentIconsAuthoring.CatalogPath);
        scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        canvas.sortingOrder=29000;
        var full=Box(t.transform,"Full Screen",0,0,0,0,new Color32(12,21,34,255)).rectTransform;
        full.anchorMin=Vector2.zero;full.anchorMax=Vector2.one;
        var root=Node(full.Find("Field Guide") ? full : t.transform,"Field Guide",0,0,1920,1080);
        root.gameObject.SetActive(true);
        if(root.TryGetComponent<Image>(out var previous))previous.enabled=false;
        root.SetParent(full,false);
        t.brief=full.gameObject;
        Box(root,"Rail",-550,0,820,1080,new Color32(199,222,234,255));
        var art=Node(root,"Artwork",-550,0,820,1080);
        Component<RectMask2D>(art);
        var sky=new Color32(161,198,220,255);
        for(int j=0;j<5;j++){
            var stripe=Box(art,"Diagonal "+j,-200+j*98,-60,j==2?135:2,1760,j==2?sky:new Color(1,1,1,.64f));
            stripe.rectTransform.localRotation=Quaternion.Euler(0,0,-34);
        }
        Box(art,"Edge",0,536,820,8,ice);
        Box(art,"Baseline",0,-499,698,2,new Color(.07f,.16f,.24f,.28f));
        t.face=Icon(art,"Full illustration",0,-49,770,870);
        string[] roles={"Initiator","Controller","Sentinel","Duelist"};
        t.illustrations=roles.Select((role,i)=>AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+role+"Illustration"+(i==1 || i==2?"Full.asset":".png"))).ToArray();
        if(t.illustrations.Any(x=>!x))throw new System.Exception("Missing full illustration");
        t.face.sprite=t.illustrations[0];
        t.role=Icon(art,"Emblem",-302,451,72,72);
        t.identity=Label(art,"Character","한별",-83,450,322,86,62,ink,true);
        t.roleName=Label(art,"Class","이니시에이터",145,444,410,52,27,ink,false,TextAlignmentOptions.MidlineRight);
        foreach(string legacy in new[]{"Portrait","Role","Name","Specialty"})
            if(root.Find(legacy))root.Find(legacy).gameObject.SetActive(false);
        Label(root,"Title","캐릭터 스킬",192,451,540,72,46,Color.white,true);
        Label(root,"Key","F1    놓으면 닫기",727,453,312,52,22,muted,false,TextAlignmentOptions.MidlineRight);
        Box(root,"Rule",403,397,960,2,ice);
        t.names=new TMP_Text[4];t.descriptions=new TMP_Text[4];t.skills=new Image[4];
        for(int i=0;i<4;i++){
            int y=308-i*174;
            var row=Node(root,"CQEX"[i]+" Skill",403,y,960,174);
            Box(row,"Line",0,-85,960,1,new Color(.62f,.81f,.88f,.29f));
            t.skills[i]=Icon(row,"Icon",-416,16,93,93);
            var key=Box(row,"Key",-416,-48,54,30,ice);
            Label(key.transform,"Keycode","CQEX"[i].ToString(),0,0,48,31,21,ink,true,TextAlignmentOptions.Center);
            t.names[i]=Label(row,"Name","",74,49,788,44,29,ice,true);
            var desc=t.descriptions[i]=Label(row,"Detail","",74,-28,788,109,24,new Color32(213,226,235,255),false,TextAlignmentOptions.TopLeft);
            desc.enableAutoSizing=true;desc.fontSizeMin=18;desc.fontSizeMax=24;
        }
        Label(root,"Equipment","보유 장비",83,-350,320,44,25,Color.white,true);
        t.gear=new Image[3];t.equipment=new TMP_Text[3];
        for(int i=0;i<3;i++){
            int x=82+i*321;
            var rule=Box(root,"Line"+i,x-159,-435,1,95,new Color(1,1,1,.2f));
            rule.enabled=i>0;
            t.gear[i]=Icon(root,"Item"+i,x,-413,196,67);
            t.equipment[i]=Label(root,"Equipment"+i,"",x,-477,298,46,23,muted,false,TextAlignmentOptions.Center);
        }
        t.brief.SetActive(false);
        var feedback=Object.FindFirstObjectByType<CombatFeedbackUI>(FindObjectsInactive.Include);
        var result=((GameObject)new SerializedObject(feedback).FindProperty("roundResultPanel").objectReferenceValue).transform;
        result.Find("ResultRule").gameObject.SetActive(false);
        var veil=Node(result,"ResultPlate",0,0,940,176).GetComponent<HudShapeGraphic>();
        veil.shape=HudShapeGraphic.Shape.ResultVeil;
        veil.color=new Color(.045f,.13f,.22f,.94f);
        veil.transform.SetAsFirstSibling();
        feedback.resultVeil=veil;
        EditorUtility.SetDirty(feedback);
        void Place(string name,int y,int width,int height,int size){
            var txt=Node(result,name,0,y,width,height).GetComponent<TMP_Text>();
            txt.font=bold;txt.fontSize=size;txt.enableAutoSizing=false;
            txt.alignment=TextAlignmentOptions.Center;
            txt.textWrappingMode=TextWrappingModes.NoWrap;
        }
        Place("ResultTitleText",1,470,78,56);
        Place("ResultReasonText",-46,548,33,19);
        Place("ScoreText",48,224,31,21);
        var vote=Box(t.transform,"Vote",-746,154,365,122,ink).transform;
        t.ballot=vote.gameObject;
        t.voteTitle=Label(vote,"Motion","항복 투표",-33,32,250,38,22,Color.white,true);
        t.voteClock=Label(vote,"Clock","",116,32,84,38,19,ice,true,TextAlignmentOptions.MidlineRight);
        t.marks=new Image[3];
        for(int i=0;i<3;i++)t.marks[i]=Box(vote,"Vote"+i,(i-1)*107,3,102,5,ice);
        t.voteAction=Label(vote,"Choice","",0,-27,318,34,18,muted);
        t.timer=Box(vote,"Time",0,-59,365,3,ice);
        t.timer.sprite=AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        t.timer.type=Image.Type.Filled;t.timer.fillMethod=Image.FillMethod.Horizontal;
        t.ballot.SetActive(false);
        EditorUtility.SetDirty(t);EditorSceneManager.SaveScene(scene);
    }
    static Sprite Art(string name)
    {
        var path=Root+"Modules/Lobby/Preview/PresetTabs/ui_"+name+".png";
        var imp=(TextureImporter)AssetImporter.GetAtPath(path);
        if(imp.textureType!=TextureImporterType.Sprite || imp.spriteImportMode!=SpriteImportMode.Single || imp.textureCompression!=TextureImporterCompression.Uncompressed){
            imp.textureType=TextureImporterType.Sprite;imp.spriteImportMode=SpriteImportMode.Single;
            imp.mipmapEnabled=false;imp.textureCompression=TextureImporterCompression.Uncompressed;
            imp.alphaIsTransparency=true;imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path) ?? throw new System.Exception(path);
    }
    static void Results()
    {
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Results/Scenes/Result.unity");
        var ui=Object.FindFirstObjectByType<ResultVictorySequence>(FindObjectsInactive.Include);
        var board=ui.mvpSpotlight.transform;
        var gold=new Color32(255,211,108,255);
        var frost=new Color32(232,241,250,255);
        const TextAlignmentOptions center=TextAlignmentOptions.Center;
        TMP_Text Type(Transform p,string n,string v,int x,int y,int w,int h,int size,Color c,bool strong=true)
        {
            var l=Label(p,n,v,x,y,w,h,size,c,strong,center);
            l.fontStyle=FontStyles.Normal;
            l.enableAutoSizing=false;
            l.characterSpacing=0;
            l.textWrappingMode=TextWrappingModes.NoWrap;
            l.margin=Vector4.zero;
            l.rectTransform.localScale=Vector3.one;
            l.transform.SetAsLastSibling();
            return l;
        }
        foreach(var n in new[]{"SpotlightPanel","Honor frame","Honor backing","AwardUnderline"})
            if(board.Find(n))board.Find(n).gameObject.SetActive(false);
        var backing=Component<HonorsBackdrop>(Node(board,"Team print",0,0,1920,1080));
        backing.raycastTarget=false;
        ui.honorBackground=backing;
        ui.honorColors=new Color[]{new Color32(49,197,218,255),new Color32(96,159,230,255),new Color32(169,116,238,255),new Color32(249,145,80,255)};
        backing.color=ui.honorColors[0];
        backing.transform.SetAsFirstSibling();
        ui.heroNames=new[]{"한별","세린","하은","도희"};
        string[] roles={"Initiator","Controller","Sentinel","Duelist"};
        ui.honorFaces=roles.Select((role,i)=>AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+role+"Illustration"+(i==1 || i==2?"Full.asset":".png"))).ToArray();
        ui.featuredArt=new Image[4];
        int[] heights={1650,1870,1800,1510}, xs={-685,-459,-485,-454};
        for(int i=0;i<4;++i){
            var sprite=ui.honorFaces[i];
            int h=heights[i];
            var hero=Icon(board,i==0?"Honor portrait":roles[i]+" portrait",xs[i],486-h/2,h*sprite.rect.width/sprite.rect.height,h);
            hero.sprite=sprite;
            hero.gameObject.SetActive(i==0);
            hero.transform.SetAsLastSibling();
            ui.featuredArt[i]=hero;
        }
        ui.honorPortrait=ui.featuredArt[0];
        RoundRadiance Rays(Transform p,string name,float x,float scale,bool special){
            var rect=Node(p,name,x,0,1100,special?1080:228);
            rect.localScale=new Vector3(scale,scale,1);
            var graphic=Component<RoundRadiance>(rect);
            graphic.award=special;
            graphic.raycastTarget=false;
            rect.SetAsLastSibling();
            return graphic;
        }
        ui.mvpLight=Rays(board,"Award Rays",-470,1,true);
        const int cx=482;
        var meta=Type(board,"Eyebrow","MOST VALUABLE PLAYER",cx,367,680,45,22,gold,false);
        meta.characterSpacing=16;
        var title=ui.honorTitle=Type(board,"Award","MVP",cx-8,208,820,320,208,gold);
        title.fontStyle=FontStyles.Italic;
        title.overflowMode=TextOverflowModes.Overflow;
        ui.next.targetGraphic.color=gold;
        ui.nextLabel.color=new Color32(13,25,40,255);
        title.enableVertexGradient=true;
        title.color=Color.white;
        title.colorGradient=new VertexGradient(new Color32(255,249,205,255),new Color32(255,241,187,255),gold,new Color32(255,177,61,255));
        var name=ui.mvpSpotlightName=Type(board,"PlayerName","",cx,31,680,102,66,Color.white);
        name.enableAutoSizing=true;name.fontSizeMin=26;name.fontSizeMax=66;
        ui.mvpSpotlightCaption=Type(board,"Caption","",cx,-44,640,46,26,muted,false);
        Box(board,"RecordRule",cx,-110,630,1,new Color(.6f,.79f,.93f,.38f));
        Box(board,"GoldRule",cx,-109,50,3,gold);
        ui.statValues=new TMP_Text[3];
        string[] labels={"처치","데스","도움"};
        for(int i=0;i<3;++i){
            int x=cx+(i-1)*210;
            ui.statValues[i]=Type(board,i==0?"Record":"Stat "+i,"0",x,-199,208,96,69,i==0?gold:frost);
            Type(board,i==0?"RecordLabels":"Stat label "+i,labels[i],x,-266,208,49,23,muted,false);
            if(i>0)Box(board,"Divider "+i,x-105,-222,1,94,new Color(1,1,1,.19f));
        }
        ui.mvpSpotlightKda=ui.statValues[0];
        var prompt=ui.overlay.transform.Find("InputHint");
        if(prompt){
            prompt.SetAsLastSibling();
            ((RectTransform)prompt).anchoredPosition=new Vector2(cx,-495);
        }
        ui.next.transform.SetAsLastSibling();
        ((RectTransform)ui.next.transform).anchoredPosition=new Vector2(cx,-435);
        var b=ui.banner.transform;
        foreach(var n in new[]{"Band","AccentTop","AccentBottom"})b.Find(n).gameObject.SetActive(false);
        b.Find("Dim").GetComponent<Image>().color=new Color32(6,19,34,189);
        ui.victoryLight=Rays(b,"Win Rays",0,1.35f,false);
        ui.bannerTitle=Type(b,"Title","승리",0,0,1250,214,128,frost);
        ui.bannerTitle.enableAutoSizing=true;
        ui.bannerTitle.fontSizeMax=128;ui.bannerTitle.fontSizeMin=60;
        EditorUtility.SetDirty(ui);
        EditorSceneManager.SaveScene(scene);
    }
    static void Lobby()
    {
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Lobby/Scenes/Lobby.unity");
        var controller=Object.FindFirstObjectByType<CharacterPanelController>(FindObjectsInactive.Include);
        var so=new SerializedObject(controller);
        string[] fields={"n_SkinButton","n_CustomizationButton","n_BackgroundStoryButton","_skinButton","_primaryWeponButton","_secondaryWeponButton","_meleeWeponButton","_tacticalButton"};
        string[] art={"preset_skin_btn","preset_customization_btn","preset_lore_btn","skin_skin_tab","skin_PrimaryWeapon_tab","skin_SecondaryWeapon_tab","skin_melee_weapon_tab","skin_tactical_item_tab"};
        var preset=((GameObject)so.FindProperty("_presetPanel").objectReferenceValue).transform;
        var preview=((RawImage)so.FindProperty("previewRawImage").objectReferenceValue);
        // Keep the rotation surface below the two rows of tab controls.
        preview.raycastPadding=new Vector4(0,0,0,104);
        var titles=preset.GetComponentsInChildren<TMP_Text>(true).Where(t=>t.name=="Right").ToArray();
        var headings=so.FindProperty("presetHeadings");
        headings.arraySize=titles.Length;
        for(int i=0;i<titles.Length;i++)headings.GetArrayElementAtIndex(i).objectReferenceValue=titles[i];
        var tabs=so.FindProperty("presetTabs");var active=so.FindProperty("activeTabs");
        tabs.arraySize=active.arraySize=8;
        for(int i=0;i<8;i++){
            var b=(Button)so.FindProperty(fields[i]).objectReferenceValue;
            var img=b.GetComponent<Image>();
            b.targetGraphic=img;b.transition=Selectable.Transition.None;
            img.sprite=Art(art[i]+"_default");img.type=Image.Type.Simple;img.color=Color.white;img.preserveAspect=true;
            foreach(var label in b.GetComponentsInChildren<TMP_Text>(true))label.enabled=false;
            if(b.TryGetComponent<Outline>(out var outline))outline.enabled=false;
            var rect=(RectTransform)b.transform;
            rect.sizeDelta=i<3 ? new Vector2(207,63) : new Vector2(154,38);
            tabs.GetArrayElementAtIndex(i).objectReferenceValue=b;
            active.GetArrayElementAtIndex(i).objectReferenceValue=Art(art[i]+"_pressed");
            if(i==0 || i==3){
                var bar=Component<Image>(b.transform.parent);
                bar.sprite=Art(i==0?"preset_panel":"weapon_skin_panel");
                bar.type=Image.Type.Simple;bar.color=new Color(.07f,.12f,.18f,.87f);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene);
    }
}
#endif
