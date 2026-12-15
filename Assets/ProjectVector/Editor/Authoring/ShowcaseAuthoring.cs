#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

public static class ShowcaseAuthoring
{
    const string Root="Assets/ProjectVector/";
    const string Maps=Root+"Shared/Maps/";
    const string Frames=Root+"Modules/Match/UI/MatchAuthored/";

    // Keep the existing sprite GUIDs so even inactive cards and prefab variants migrate.
    public static Sprite Frame(string edge)
    {
        string id="ReferenceFrame"+edge;
        string path=Frames+id+".asset";
        var saved=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        string pixels=Frames+"VectorTrim"+edge+".asset";
        if(saved && AssetDatabase.GetAssetPath(saved.texture)==pixels)return saved;
        bool horizontal=edge=="Foot";
        var t=AssetDatabase.LoadAssetAtPath<Texture2D>(pixels);
        if(!t)
        {
            t=new Texture2D(horizontal?256:16,horizontal?16:256,TextureFormat.RGBA32,false);
            t.wrapMode=TextureWrapMode.Clamp;
            for(int x=0;x<256;x++)
            for(int y=0;y<16;y++)
            {
                int d=Math.Min(x,255-x);
                Color32 tint=y<2 || y>13 ? new Color32(19,33,45,255) :
                    y==3 || y==13 ? new Color32(162,191,199,255) : new Color32(56,74,88,255);
                if(d>y+6 && d<y+28 && y>=5 && y<=11)tint=new Color32(106,232,225,255);
                if(horizontal)t.SetPixel(x,y,tint);else t.SetPixel(edge=="Left"?y:15-y,x,tint);
            }
            t.Apply();
            AssetDatabase.CreateAsset(t,pixels);
        }
        var frame=Sprite.Create(t,new Rect(0,0,t.width,t.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        frame.name=id;
        if(!saved){AssetDatabase.CreateAsset(frame,path);return frame;}
        EditorUtility.CopySerialized(frame,saved);
        Object.DestroyImmediate(frame);
        EditorUtility.SetDirty(saved);
        return saved;
    }

    static Texture2D Photograph(string key)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var map=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Maps+"Prefabs/"+key+".prefab"),Vector3.zero,Quaternion.identity);
        map.GetComponent<MapInfo>().ApplyMatchSky();
        var sun=new GameObject("Key").AddComponent<Light>();
        sun.type=LightType.Directional;
        sun.shadows=LightShadows.Soft;
        sun.transform.rotation=Quaternion.Euler(44,-32,0);
        sun.color=new Color(1,.95f,.86f);
        RenderSettings.sun=sun;
        var camera=new GameObject("Site camera").AddComponent<Camera>();
        camera.enabled=false;
        camera.clearFlags=CameraClearFlags.Skybox;
        camera.fieldOfView=61;
        camera.farClipPlane=500;
        var offset=Vector3.up*(key=="Desert"?6.3f:0);
        camera.transform.position=offset+new Vector3(24,12,33);
        float aim=key=="Construction"?9.5f:key=="City"?11:6;
        camera.transform.LookAt(offset+new Vector3(-6,aim,-12));
        string path=Maps+"Art/Regions/"+key+" Briefing.jpg";
        var prev=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(1920,1080,24);
        var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture=rt;
            camera.Render();
            RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            tex.Apply();
            File.WriteAllBytes(path,tex.EncodeToJPG(94));
        }
        finally
        {
            camera.targetTexture=null;
            RenderTexture.active=prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);
        }
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.mipmapEnabled=false;
        importer.wrapMode=TextureWrapMode.Clamp;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static T Layer<T>(Transform root,string name,int index) where T:Graphic
    {
        var tr=root.Find(name);
        if(!tr){
            tr=new GameObject(name,typeof(RectTransform),typeof(T)).transform;
            tr.SetParent(root,false);
        }
        var graphic=tr.GetComponent<T>();
        graphic.raycastTarget=false;
        graphic.rectTransform.sizeDelta=new Vector2(1920,1080);
        tr.SetSiblingIndex(index);
        return graphic;
    }

    static void Bind<T>(string field,Sprite[] icons) where T:MonoBehaviour
    {
        foreach(var item in Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            var so=new SerializedObject(item);
            var entries=so.FindProperty(field);
            if(entries==null || entries.arraySize!=icons.Length)
                throw new Exception(typeof(T).Name+"."+field+" role table changed");
            for(int i=0;i<icons.Length;i++)entries.GetArrayElementAtIndex(i).objectReferenceValue=icons[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    public static Material SkillMaterial()
    {
        const string dir=Root+"Shared/Rendering/";
        string path=dir+"AbilityFlare.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material)
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(dir+"AbilityFlare.shader");
            if(!shader || ShaderUtil.ShaderHasError(shader))throw new Exception("Ability flare shader");
            material=new Material(shader);
            AssetDatabase.CreateAsset(material,path);
        }
        return material;
    }

    static void BindMatch(MatchLoadingPresentation loading)
    {
        var icons=Enumerable.Range(0,4).Select(EncoreAuthoring.Picker).ToArray();
        EncoreAuthoring.MatchCharacters(icons);
        Bind<MatchManager>("characterSprites",icons);
        Bind<InGameScoreboardUI>("characterSprites",icons);
        Bind<MiniMapManager>("_characterSprites",icons);
        Bind<StorePanelUI>("characterSprites",icons);
        Bind<StoreTeamPanelUI>("portraits",icons);
        Bind<SpectatorHUD>("portraits",icons);
        Bind<KillLogManager>("characterSprites",icons);
        Bind<DeathmatchView>("characterPortraits",icons);
        Bind<MatchLoadingPresentation>("characterArt",loading.portraitOverrides);
    }

    public static void ApplyMatchCharacters()
    {
        if(!Application.isBatchMode || Application.isPlaying)throw new InvalidOperationException();
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        BindMatch(Object.FindFirstObjectByType<MatchLoadingPresentation>(FindObjectsInactive.Include));
        Save(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Match characters saved");
    }

    public static void Finish()
    {
        if(!Application.isBatchMode||Application.isPlaying)throw new InvalidOperationException();
        var match=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var loading=Object.FindFirstObjectByType<MatchLoadingPresentation>(FindObjectsInactive.Include);
        EncoreAuthoring.Cards(loading);
        var icons=loading.portraitOverrides.Select((s,i)=>EncoreAuthoring.Crop(s,i,true)).ToArray();
        BindMatch(loading);
        var moments=Object.FindFirstObjectByType<CombatMoments>(FindObjectsInactive.Include);
        foreach(var system in moments.skills)
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial=SkillMaterial();
        var team=loading.teamEnvironment.transform.parent;
        team.Find("Vector crest").GetComponent<RectTransform>().anchoredPosition=new Vector2(-858,468);
        var word=team.Find("Wordmark").GetComponent<TMPro.TMP_Text>();
        word.rectTransform.anchoredPosition=new Vector2(-543,468);
        word.color=Color.white;
        loading.status.color=Color.white;
        Save(match);

        var results=EditorSceneManager.OpenScene(Root+"Modules/Results/Scenes/Result.unity");
        Bind<ResultUI>("characterSprites",icons);
        Bind<MatchResultPresentation>("characters",icons);
        Save(results);

        var lobby=EditorSceneManager.OpenScene(Root+"Modules/Lobby/Scenes/Lobby.unity");
        Bind<LobbyPanelController>("characterSprites",icons);
        Bind<CareerRankPresentation>("characterSprites",icons);
        Bind<CareerTabsPresentation>("portraits",icons);
        EncoreAuthoring.Roster();
        EncoreAuthoring.Lounge();
        Save(lobby);
        AssetDatabase.SaveAssets();
        Debug.Log("SHOWCASE role portraits saved");
    }

    static void Save(UnityEngine.SceneManagement.Scene scene)
    {
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception(scene.path);
    }

    // Edit the saved scene controls in place. No UI construction in the player.
    public static void Honors()
    {
        if(!Application.isBatchMode || Application.isPlaying)throw new InvalidOperationException();
        var faces=new[]{"Initiator","Controller","Sentinel","Duelist"}.Select(key=>
            AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+key+"Picker.asset")).ToArray();
        if(faces.Any(f=>!f))throw new Exception("Team portraits missing");
        RectTransform Place(Transform parent,string id,float x,float y,float w,float h)
        {
            var rect=parent.Find(id) as RectTransform;
            if(!rect){
                rect=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(parent,false);
            }
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.anchoredPosition=new Vector2(x,y);
            rect.sizeDelta=new Vector2(w,h);
            return rect;
        }
        Image Art(RectTransform rect,Color tint)
        {
            var image=rect.GetComponent<Image>()??rect.gameObject.AddComponent<Image>();
            image.color=tint;
            image.raycastTarget=false;
            return image;
        }
        var match=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var m=Object.FindFirstObjectByType<CombatMoments>(FindObjectsInactive.Include);
        m.roster=Object.FindFirstObjectByType<MatchLoadingPanelUI>(FindObjectsInactive.Include);
        if(!m.roster)throw new Exception("No roster");
        m.faces=faces;
        var badge=m.badge.transform;
        var ink=new Color32(9,22,33,244);
        Place(badge,"Strip",0,-91,304,72).GetComponent<HudShapeGraphic>().color=ink;
        Place(badge,m.label.name,34,-77,218,34);
        Place(badge,m.caption.name,34,-105,218,30);
        m.speaker=Art(Place(badge,"Speaker",-107,-91,58,58),Color.white);
        m.speaker.preserveAspect=true;
        Art(Place(badge,"Voice rule",-69,-91,2,44),new Color32(81,181,200,212));
        m.count.fontSize=39;
        m.ring.thickness=6;
        var alert=m.notice.transform;
        Place(alert.parent,alert.name,0,243,388,80);
        Place(alert,m.callout.name,0,14,370,38);
        var line=Place(alert,"Survivor line",0,-18,366,29);
        var subtitle=line.GetComponent<TMPro.TextMeshProUGUI>()??line.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
        subtitle.font=m.callout.font;
        subtitle.fontSize=18;
        subtitle.color=Color.white;
        subtitle.raycastTarget=false;
        subtitle.alignment=TMPro.TextAlignmentOptions.Center;
        subtitle.text="";
        m.survivorLine=subtitle;
        Art(Place(alert,"Top rule",0,39,266,3),new Color32(255,193,89,246));
        foreach(var wing in m.bearing.GetComponentsInChildren<Image>(true))
            wing.rectTransform.sizeDelta=new Vector2(58,8);
        var read=Object.FindFirstObjectByType<CombatHudReadout>(FindObjectsInactive.Include);
        foreach(string key in new[]{"c","q","e","x"}){
            var plate=read.skillGroup.transform.Find(key+"SkillPlate").GetComponent<HudShapeGraphic>();
            plate.color=new Color32(9,22,34,211);
            plate.rectTransform.sizeDelta=new Vector2(122,87);
            read.skillGroup.transform.Find(key+"Key").GetComponent<TMPro.TMP_Text>().fontSize=19;
        }
        Bind<SpectatorHUD>("portraits",faces);
        foreach(var spectator in Object.FindObjectsByType<SpectatorHUD>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            spectator.roster=m.roster;
        Save(match);

        var results=EditorSceneManager.OpenScene(Root+"Modules/Results/Scenes/Result.unity");
        Bind<ResultUI>("characterSprites",faces);
        Bind<MatchResultPresentation>("characters",faces);
        var result=Object.FindFirstObjectByType<ResultVictorySequence>(FindObjectsInactive.Include);
        var board=result.mvpSpotlight.transform;
        result.honorFaces=faces;
        var gold=new Color32(249,202,111,255);
        Art(Place(board,"Honor frame",731,187,206,206),gold);
        Art(Place(board,"Honor backing",731,187,201,201),ink);
        result.honorPortrait=Art(Place(board,"Honor portrait",731,187,196,196),Color.white);
        result.honorPortrait.preserveAspect=true;
        var award=board.Find("Award").GetComponent<TMPro.TMP_Text>();
        Place(board,"Award",445,187,335,175);
        award.fontSize=128;
        award.enableAutoSizing=true;
        award.fontSizeMin=80;
        award.fontSizeMax=128;
        result.mvpSpotlightName.enableAutoSizing=true;
        result.mvpSpotlightName.fontSizeMin=24;
        result.mvpSpotlightName.fontSizeMax=49;
        Save(results);
        AssetDatabase.SaveAssets();
    }

    static Sprite Still(string key)
    {
        string path=Maps+"Art/Regions/"+key+" Still.asset";
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Maps+"Art/Regions/"+key+" Briefing.jpg");
        var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if(sprite && sprite.texture==texture)return sprite;
        if(sprite)throw new InvalidOperationException(path);
        sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        sprite.name=key+" Still";
        AssetDatabase.CreateAsset(sprite,path);
        return sprite;
    }

    public static void Welcome()
    {
        if(!Application.isBatchMode || Application.isPlaying)throw new InvalidOperationException();
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Login/Scenes/Login.unity");
        var ui=Object.FindFirstObjectByType<LoginUI>(FindObjectsInactive.Include);
        var panel=ui.loginImagePanel.transform;
        var backdrop=panel.parent;
        ui.backdrop=backdrop.GetComponent<Image>();
        LoginUI.LoginArtwork Pair(string map,string role,string file,Vector2 size,Vector2 center)
        {
            var hero=Layer<Image>(backdrop,role+" key art",0);
            hero.sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+role+"Illustration"+file);
            if(!hero.sprite)throw new InvalidOperationException("Missing "+role+" art");
            hero.preserveAspect=true;
            hero.rectTransform.sizeDelta=size;
            hero.rectTransform.anchoredPosition=center;
            hero.gameObject.SetActive(role=="Controller");
            return new LoginUI.LoginArtwork {map=Still(map),character=hero};
        }
        // Match eye height and visible head size, accounting for the native framing of each illustration.
        ui.artwork=new[]{
            Pair("City","Controller","Full.asset",new Vector2(1010,1536),new Vector2(397,-300)),
            Pair("Desert","Initiator",".png",new Vector2(1030,1275),new Vector2(237,-183)),
            Pair("Construction","Sentinel","Full.asset",new Vector2(956,1668),new Vector2(383,-348)),
            Pair("TestMap","Duelist",".png",new Vector2(810,1318),new Vector2(505,-181))
        };
        ui.backdrop.sprite=ui.artwork[0].map;
        var banner=Layer<HudShapeGraphic>(panel,"Title backing",0);
        banner.rectTransform.sizeDelta=new Vector2(420,278);
        banner.rectTransform.anchoredPosition=new Vector2(0,401);
        banner.shape=HudShapeGraphic.Shape.CutPanel;
        banner.corner=28;
        banner.color=new Color32(10,29,46,248);
        var accent=Layer<Image>(panel,"Title rule",1);
        accent.color=new Color32(60,207,231,255);
        accent.rectTransform.sizeDelta=new Vector2(326,4);
        accent.rectTransform.anchoredPosition=new Vector2(0,264);
        panel.Find("TitleImage").GetComponent<RectTransform>().anchoredPosition=new Vector2(0,402);
        var title=panel.Find("TitleText").GetComponent<TMPro.TMP_Text>();
        title.gameObject.SetActive(true);
        title.color=new Color32(130,225,249,255);
        title.alignment=TMPro.TextAlignmentOptions.Center;
        title.fontSize=18;
        title.characterSpacing=13;
        title.rectTransform.anchoredPosition=new Vector2(0,311);
        foreach(var field in new[]{ui.idInput,ui.passwordInput,ui.nicknameInput,ui.confirmPasswordInput}){
            var placeholder=(TMPro.TMP_Text)field.placeholder;
            placeholder.fontStyle=TMPro.FontStyles.Normal;
            placeholder.fontSize=25;
            placeholder.color=new Color32(42,53,67,255);
            field.textComponent.fontSize=25;
            field.textComponent.color=new Color32(13,22,33,255);
        }
        Save(scene);
    }

    public static void TeamArtwork()
    {
        if(!Application.isBatchMode || Application.isPlaying)throw new InvalidOperationException();
        foreach(var key in new[]{"City","TestMap","Construction","Desert"})Photograph(key);
        var city=Still("City");
        var desert=Still("Desert");
        var login=EditorSceneManager.OpenScene(Root+"Modules/Login/Scenes/Login.unity");
        var background=Object.FindObjectsByType<Image>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single(img=>img.name=="Background");
        background.sprite=city;
        background.color=new Color32(149,174,197,255);
        Save(login);

        var keys=new[]{"Initiator","Controller","Sentinel","Duelist"};
        var portraits=keys.Select(key=>AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+key+"Picker.asset")).ToArray();
        if(portraits.Any(p=>!p))throw new InvalidOperationException("Missing team portraits");
        Sprite Replace(Sprite sprite){
            if(!sprite)return sprite;
            var path=AssetDatabase.GetAssetPath(sprite);
            if(path==Root+"Modules/Login/UI/Sprites/Wallpaper_Summer_Music_Festival.jpg")return desert;
            if(path.StartsWith(Root+"Shared/Resources/Sprites/") || path.StartsWith(Root+"Shared/Characters/Portraits/")||path.StartsWith(Root+"Development/Legacy/Portraits/")){
                int index=Array.FindIndex(keys,k=>Path.GetFileNameWithoutExtension(path)==k+"Sprite");
                if(index>=0)return portraits[index];
            }
            return sprite;
        }
        void ReplaceImages(GameObject root){
            foreach(var image in root.GetComponentsInChildren<Image>(true)){
                var art=Replace(image.sprite);
                if(art==image.sprite)continue;
                image.sprite=art;
                if(PrefabUtility.IsPartOfPrefabInstance(image))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            }
        }
        var rowPath=Root+"Modules/Lobby/Resources/Career/CareerRankingRow.prefab";
        using(var prefab=new PrefabUtility.EditPrefabContentsScope(rowPath))ReplaceImages(prefab.prefabContentsRoot);
        foreach(string path in new[]{"Modules/Practice/Scenes/WeaponTest.unity","Modules/Lobby/Scenes/Lobby.unity"}){
            var scene=EditorSceneManager.OpenScene(Root+path);
            foreach(var root in scene.GetRootGameObjects())ReplaceImages(root);
            foreach(var career in Object.FindObjectsByType<CareerPanelController>(FindObjectsInactive.Include,FindObjectsSortMode.None)){
                var serialized=new SerializedObject(career);
                var favorites=serialized.FindProperty("_favoriteCharacterIcons");
                for(int i=0;i<favorites.arraySize;i++){
                    var entry=favorites.GetArrayElementAtIndex(i);
                    entry.objectReferenceValue=Replace(entry.objectReferenceValue as Sprite);
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach(var promo in Object.FindObjectsByType<VectorLobbyPromotion>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                promo.banners=promo.banners.Select(Replace).ToArray();
            Save(scene);
        }
        // Keep the original art and GUIDs for legacy scenes, outside the automatic Resources bundle.
        var legacy=Root+"Development/Legacy";
        if(!AssetDatabase.IsValidFolder(legacy+"/Portraits"))AssetDatabase.CreateFolder(legacy,"Portraits");
        foreach(var key in keys){
            string file=key+"Sprite"+(key=="Initiator"||key=="Controller"?".png":".jpg");
            string path=Root+"Shared/Resources/Sprites/"+file;
            if(!File.Exists(path))continue;
            string error=AssetDatabase.MoveAsset(path,legacy+"/Portraits/"+file);
            if(error.Length!=0)throw new InvalidOperationException(error);
        }
        AssetDatabase.SaveAssets();
        var paths=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray();
        var originals=AssetDatabase.GetDependencies(paths).Where(path=>path.Contains("Wallpaper_Summer_Music_Festival")||
            path.Contains("eaf664f7-17d8")||path.EndsWith("StrinovaMatchReference.png")||
            keys.Any(k=>Path.GetFileNameWithoutExtension(path)==k+"Sprite")).ToArray();
        if(originals.Length>0)throw new Exception("Legacy art: "+string.Join(", ",originals));
        Debug.Log("TEAM ART PASS enabled scenes="+paths.Length);
    }

    public static void Run()
    {
        if(!Application.isBatchMode||Application.isPlaying)throw new InvalidOperationException();
        RegionAuthoring.AuthorGround();
        foreach(string edge in new[]{"Left","Right","Foot"}) Frame(edge);
        AssetDatabase.SaveAssets();
        var test=Photograph("TestMap");
        var city=Photograph("City");
        var construction=Photograph("Construction");
        var desert=Photograph("Desert");
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var dm=Object.FindFirstObjectByType<DeathmatchView>(FindObjectsInactive.Include);
        var loading=Object.FindFirstObjectByType<MatchLoadingPresentation>(FindObjectsInactive.Include);
        loading.testMap=test;loading.city=city;loading.construction=construction;loading.desert=desert;
        var team=dm.normalLoadingRoot.transform;
        var solo=dm.loadingRoot.transform;
        loading.teamEnvironment=Layer<RawImage>(team,"SelectedMapBackdrop",0);
        loading.soloEnvironment=Layer<RawImage>(solo,"SelectedMapBackdrop",0);
        loading.soloEnvironment.texture=loading.teamEnvironment.texture=null;
        foreach(var root in new[]{team,solo})
            Layer<Image>(root,"MapBackdropVeil",1).color=new Color(.024f,.052f,.086f,.54f);
        loading.portraitOverrides=new[]{"Initiator","Controller","Sentinel","Duelist"}.Select(key=>
            AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Lobby/Preview/"+key+"Roster.png")).ToArray();
        if(loading.portraitOverrides.Any(x=>!x))throw new Exception("Missing roster art");
        foreach(var image in loading.portraits.Concat(dm.loadingPortraits))
        {
            image.rectTransform.sizeDelta=new Vector2(400,400);
            image.preserveAspect=true;
            image.color=Color.white;
        }
        foreach(var card in loading.cards)card.caption.gameObject.SetActive(false);
        var moments=Object.FindFirstObjectByType<CombatMoments>(FindObjectsInactive.Include);
        moments.wings=Layer<VectorCrest>(moments.badge.transform,"Streak fins",0);
        moments.wings.streak=true;
        moments.wings.rectTransform.sizeDelta=new Vector2(280,84);
        foreach(var root in new[]{team,solo})
        {
            var crest=Layer<VectorCrest>(root,"Vector crest",root.childCount);
            crest.rectTransform.sizeDelta=new Vector2(60,52);
            crest.rectTransform.anchoredPosition=new Vector2(876,462);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception(scene.path);
        var dependencies=AssetDatabase.GetDependencies(new[]{scene.path,Root+"Modules/Lobby/Scenes/Lobby.unity"},true);
        if(dependencies.Any(p=>p.EndsWith("StrinovaMatchReference.png")))throw new Exception("Frame migration incomplete");
        Finish();
        Debug.Log("SHOWCASE 4 views and 12 cards saved, frame sources verified");
    }
}
#endif
