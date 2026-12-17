using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Batch migration. Existing panel/button identities and persistent actions stay intact.
public static partial class LobbyPolish
{
    const string Base = "Assets/ProjectVector/";
    const string Lobby = Base + "Modules/Lobby/Scenes/Lobby.unity";
    static Sprite Art(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(Base + path)
        ?? throw new InvalidOperationException("Missing artwork " + path);
    static Sprite Region(string name) => Art("Shared/Maps/Art/Regions/" + name + " Still.asset");
    static Sprite Character(string name) => Art("Modules/Lobby/Preview/" + name + ".asset");
    static T Get<T>() where T : Component => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
    static TMP_FontAsset font;
    static Sprite solid;
    static readonly Color Ink = new Color32(22,32,50,255);
    static readonly Color Gold = new Color32(255,206,100,255);

    static void Position(Transform t,float x,float y,float w,float h)
    {
        var r=(RectTransform)t;
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
        r.anchoredPosition=new Vector2(x,-y);
        r.sizeDelta=new Vector2(w,h);
    }
    static T GraphicAt<T>(Transform parent,string name,float x,float y,float w,float h) where T:Graphic
    {
        var t=parent.Find(name);
        if(!t) { t=new GameObject(name,typeof(RectTransform),typeof(T)).transform; t.SetParent(parent,false); }
        Position(t,x,y,w,h);
        var g=t.GetComponent<T>(); g.raycastTarget=false;
        return g;
    }
    static Image ArtAt(Transform parent,string name,Sprite art,Color color,float x,float y,float w,float h,bool fit=false)
    {
        var image=GraphicAt<Image>(parent,name,x,y,w,h);
        image.sprite=art; image.color=color; image.preserveAspect=fit;
        return image;
    }
    static TMP_Text Label(Transform parent,string name,string text,int size,Color color,float x,float y,float w,float h)
    {
        var label=GraphicAt<TextMeshProUGUI>(parent,name,x,y,w,h);
        label.font=font; label.text=text; label.fontSize=size; label.color=color;
        label.alignment=TextAlignmentOptions.MidlineLeft;
        return label;
    }
    public static void Install()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        var scene=EditorSceneManager.OpenScene(Lobby);
        font=Get<VectorEventPass>().levelLabel.font;
        solid=Art("Modules/Match/UI/Sprites/HUD/SolidFill.png");
        Pass(Get<VectorEventPass>());
        Career(Get<CareerTabsPresentation>());
        Store(Get<VectorShopNavigation>());
        BuildInsights();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new IOException(Lobby);
        Verify();
    }
    static void CurrencyDisc(Transform parent,Image icon,float x,float y,float size)
    {
        var outer=ArtAt(parent,"TokenRing",Art("Modules/Match/UI/Sprites/HUD/MinimapCircle.png"),Gold,x,y,size,size);
        var disc=ArtAt(outer.transform,"TokenMask",outer.sprite,Color.white,3,3,size-6,size-6);
        if (!disc.TryGetComponent<Mask>(out var mask)) mask=disc.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic=false;
        icon.transform.SetParent(disc.transform,false);
        Position(icon.transform,-2,-2,size-2,size-2);
        icon.raycastTarget=false;
    }
    static void Pass(VectorEventPass p)
    {
        var root=p.transform;
        p.backdrop=p.GetComponent<Image>();
        p.rewardScene=Region("City"); p.questScene=Region("Construction");
        p.rewardArt=Character("ControllerIllustrationFull");
        p.questArt=Character("SentinelIllustrationFull");
        p.backdrop.sprite=p.rewardScene;
        root.Find("Readability").GetComponent<Image>().color=new Color32(8,19,40,126);
        p.illustration=ArtAt(root,"PassCharacter",p.rewardArt,Color.white,272,121,825,1090,true);
        p.illustration.transform.SetSiblingIndex(root.Find("Readability").GetSiblingIndex()+1);
        var title=root.Find("PassTitle").GetComponent<TMP_Text>();
        title.text="VECTOR 성장 패스"; title.fontSize=76; title.alignment=TextAlignmentOptions.Right;
        Position(title.transform,930,201,917,100);
        var sub=root.Find("PassSubtitle").GetComponent<TMP_Text>();
        sub.text="주간 · 누적 퀘스트로 잠금 해제     /     30단계 무료 보상";
        sub.alignment=TextAlignmentOptions.Right; Position(sub.transform,970,308,870,45);
        ArtAt(root,"PassAccent",solid,Gold,1040,407,820,8);
        p.experience=Label(root,"PassXP","",21,Ink,1300,442,145,48);
        p.experience.alignment=TextAlignmentOptions.Right;
        p.previousPage=p.rewardsPanel.transform.Find("Previous").GetComponent<Button>();
        p.nextPage=p.rewardsPanel.transform.Find("Next").GetComponent<Button>();
        foreach(var fill in p.questProgress) fill.sprite=solid;
        for(int i=0;i<5;i++)
        {
            var b=p.rewardButtons[i]; var colors=b.colors; colors.disabledColor=Color.white; b.colors=colors;
            ArtAt(b.transform,"TierRule",solid,i==4?Gold:new Color32(84,174,211,255),0,0,136,6);
            ArtAt(b.transform,"StateDivider",solid,new Color(0,0,0,.16f),14,277,108,1);
            p.rewardLabels[i].text=i==4?"티켓\n×3":"코인\n×300";
            p.rewardLevels[i].fontSize=24;
            CurrencyDisc(b.transform,p.rewardIcons[i],17,91,102);
        }
        EditorUtility.SetDirty(p);
    }

    static Button Track(Transform root,Button source,string id,string title,float x)
    {
        var t=root.Find(id);
        var b=t?t.GetComponent<Button>():Object.Instantiate(source,root,false);
        b.name=id;
        ((RectTransform)b.transform).anchoredPosition=new Vector2(x,193);
        b.GetComponentInChildren<TMP_Text>(true).text=title;
        return b;
    }
    static Image FrameMedal(Transform parent,Image icon,float y,float edge)
    {
        var rim=ArtAt(parent,"MedalEdge",solid,Gold,0,0,edge,edge);
        var r=rim.rectTransform;
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
        r.anchoredPosition=new Vector2(0,y);
        r.localRotation=Quaternion.Euler(0,0,45);
        var crop=ArtAt(r,"Inset",solid,Color.white,3,3,edge-6,edge-6);
        if(!crop.TryGetComponent<Mask>(out var mask)) mask=crop.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic=false;
        var t=icon.rectTransform;
        t.SetParent(crop.transform,false);
        t.anchorMin=t.anchorMax=t.pivot=new Vector2(.5f,.5f);
        t.localRotation=Quaternion.Euler(0,0,-45);
        t.anchoredPosition=Vector2.zero;
        t.sizeDelta=Vector2.one*(edge-6)*1.49f;
        return rim;
    }

    static void Career(CareerTabsPresentation v)
    {
        var root=v.milestoneSeason.transform.parent;
        root.Find("SectionTitle").GetComponent<TMP_Text>().text="업적";
        root.Find("SectionSubtitle").GetComponent<TMP_Text>().text="시즌 랭크와 계정 누적 기록";
        v.achievementNotice=root.GetComponentsInChildren<TMP_Text>(true).First(t=>t.text.StartsWith("시즌 기록 기준") || t==v.achievementNotice);
        v.rankedTab=Track(root,v.milestoneFilters[0],"RankedTrack","시즌 랭크",0);
        v.accountTab=Track(root,v.milestoneFilters[0],"AccountTrack","계정 누적",158);
        v.accountIcons=new[]{"StatMatches","StatWin","StatKills","StatMvp","StatDamage","StatAverage","StatHeadshot","StatMatches"}
            .Select(id=>Art("Shared/UI/Surfaces/MatchFlow/"+id+".png")).ToArray();
        foreach(var m in v.milestones)
        {
            m.progress.sprite=solid;
            m.medalEdge=FrameMedal(m.button.transform,m.icon,48,66);
        }
        v.detailMedal=FrameMedal(root.Find("MilestoneDetail"),v.milestoneIcon,114,98);
        v.milestoneProgress.sprite=solid;
        v.cityArtwork=Region("City"); v.constructionArtwork=Region("Construction"); v.testArtwork=Region("TestMap");
        root=v.historyEmpty.transform.parent;
        v.friendlyCaption=root.Find("Friendly forces/TeamCaption").GetComponent<TMP_Text>();
        v.opponentCaption=root.Find("Opponent/TeamCaption").GetComponent<TMP_Text>();
        v.scoreGuide=Label(root,"ScoreGuide","",18,Ink,622,938,1156,56);
        v.scoreGuide.alignment=TextAlignmentOptions.Center;
        foreach (var card in v.matchCards) card.artwork.color=new Color(1,1,1,.88f);
        var group=root.Find("Friendly forces") as RectTransform;
        group.anchoredPosition=new Vector2(240,-30);
        var bars=ArtAt(root,"TeamComparison",solid,new Color(1,1,1,.56f),620,604,1160,66);
        v.comparisonPanel=bars.gameObject;
        v.teamShares=new Image[3]; v.teamComparisons=new TMP_Text[3];
        for(int i=0;i<3;i++)
        {
            float x=30+385*i;
            var label=Label(bars.transform,"Totals"+i,"",20,Ink,x,6,330,35);
            label.alignment=TextAlignmentOptions.Center;
            v.teamComparisons[i]=label;
            var track=ArtAt(bars.transform,"Share"+i,solid,v.accent,x,46,330,6);
            var value=ArtAt(track.transform,"Ours",solid,new Color32(56,131,119,255),0,0,330,6);
            value.type=Image.Type.Filled; value.fillMethod=Image.FillMethod.Horizontal;
            value.fillAmount=.5f; v.teamShares[i]=value;
        }
        bars.gameObject.SetActive(false);
        var columns=root.Find("Image (6)");
        foreach(var pair in new[]{("2","공격 점수"),("5","스킬 점수"),("6","협력 점수")})
            columns.Find("Text (TMP) ("+pair.Item1+")").GetComponent<TMP_Text>().text=pair.Item2;
        EditorUtility.SetDirty(v);
    }

    static void Store(VectorShopNavigation nav)
    {
        var content=nav.pages[0].transform.Find("RecommendationScroll/Content");
        nav.recommendationScroll=content.parent.GetComponent<ScrollRect>();
        ((RectTransform)content).anchoredPosition=Vector2.zero;
        nav.recommendationScroll.verticalScrollbar.SetValueWithoutNotify(1f);
        nav.shop.characterCards=new[]{"Sentinel","Duelist","Initiator","Controller"}
            .Select(role=>Character(role+"IllustrationCard")).ToArray();
        EditorUtility.SetDirty(nav.shop);
        var hero=content.Find("Weapon Skin Gacha Button");
        var profile=content.Find("Profile Gacha Button");
        var exchange=content.Find("Exchange Store Button");
        foreach(var banner in new[]{hero,profile,exchange})
        {
            var face=banner.GetComponent<Image>();
            face.sprite=null; face.color=Ink;
            foreach(var child in banner.GetComponentsInChildren<Image>(true))
                if(child!=face && child.name!="CaptionStrip" && child.name!="ExchangePreview" && !child.name.StartsWith("Token") && !child.name.StartsWith("Collection"))
                    child.color=Color.clear;
            if(!banner.GetComponent<RectMask2D>()) banner.gameObject.AddComponent<RectMask2D>();
            var strip=banner.Find("CaptionStrip").GetComponent<Image>();
            strip.color=Ink; strip.transform.SetAsLastSibling();
            foreach(var t in banner.GetComponentsInChildren<TMP_Text>(true)) t.transform.SetAsLastSibling();
        }
        ArtAt(hero,"CollectionBackdrop",Region("City"),new Color(.42f,.56f,.74f),0,0,1040,585).transform.SetAsFirstSibling();
        var item=Character("ControllerIllustrationFull");
        ArtAt(hero,"CollectionModel",item,Color.white,337,10,750,1020,true).transform.SetSiblingIndex(1);
        Label(hero,"CollectionTitle","스킨 컬렉션",57,Color.white,47,48,430,80);
        Label(hero,"CollectionSkin","의상 색상 스킨 · 무기 스킨",26,Gold,51,126,400,44);
        ArtAt(hero,"CollectionRule",solid,Gold,52,37,85,5);
        ArtAt(profile,"CollectionBackdrop",Region("Desert"),new Color(.58f,.38f,.45f),0,-70,665,375).transform.SetAsFirstSibling();
        ArtAt(profile,"CollectionPortrait",Character("InitiatorIllustrationCard"),Color.white,180,-55,490,515,true).transform.SetSiblingIndex(1);
        Label(profile,"CollectionTitle","프로필\n컬렉션",41,Color.white,42,47,265,140);
        ArtAt(exchange,"CollectionBackdrop",Region("TestMap"),new Color(.28f,.44f,.58f),0,-60,665,375).transform.SetAsFirstSibling();
        var token=exchange.Find("ExchangePreview") ?? exchange.Find("TokenRing/TokenMask/ExchangePreview");
        Position(token,452,43,155,155);
        CurrencyDisc(exchange,token.GetComponent<Image>(),449,39,163);
        var heading=exchange.Find("ExchangeHeading").GetComponent<TMP_Text>();
        heading.text="보상 교환\n<size=60%>보유 재화로 직접 선택</size>"; heading.fontSize=38;
        nav.featured=content.Cast<Transform>().Where(t=>t.name.StartsWith("Featured_")).Select(t=>new VectorShopSlot{
            root=t.gameObject, itemId=int.Parse(t.name.Split('_')[1]), label=t.Find("NameAndPrice").GetComponent<TMP_Text>(),
            icon=t.Find("ModelArtwork").GetComponent<Image>(),rarity=t.Find("RarityLine").GetComponent<Image>()
        }).ToArray();
        foreach(var slot in nav.featured.Concat(nav.products))
        {
            var t=slot.root.transform;
            t.GetComponent<Image>().color=Ink;
            t.Find("InnerFrame").GetComponent<Image>().color=new Color32(25,33,47,255);
            if(slot.itemId<1000)
            {
                var icon=slot.icon.rectTransform;
                icon.anchorMin=new Vector2(.12f,.23f); icon.anchorMax=new Vector2(.88f,.99f);
                slot.icon.sprite=nav.shop.characterCards[(slot.itemId-100)%4];
            }
            slot.gradeLabel=Label(t,"Grade","",17,Color.white,14,14,85,27);
            slot.label.fontSize=22;
            slot.label.enableAutoSizing=true; slot.label.fontSizeMax=22; slot.label.fontSizeMin=16;
        }
        EditorUtility.SetDirty(nav);
    }
    static void Check(bool ok,string message)
    {
        if(!ok) throw new InvalidOperationException(message);
    }
    public static void Verify()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        EditorSceneManager.OpenScene(Lobby);
        string dir=Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"Polish");
        Directory.CreateDirectory(dir);
        string FileFor(string name)=>Path.Combine(dir,name+".png");
        void Capture(GameObject source,string name)=>VectorCareerPresentationEditor.Capture(source,FileFor(name),1920,1080,false);
        var p=Get<VectorEventPass>();
        var bytes=new byte[60];
        void Write(int offset,int value)=>BitConverter.GetBytes(value).CopyTo(bytes,offset);
        Write(4,4); Write(8,360); Write(12,3); Write(36,3); Write(40,2); Write(44,2);
        p.ShowRewards(); p.ApplyState(bytes);
        Check(!p.rewardButtons[0].interactable && p.rewardButtons[2].interactable && !p.rewardButtons[4].interactable && !p.previousPage.interactable,"Pass claim gating");
        Capture(p.gameObject,"Pass");
        for(int i=0;i<5;i++) p.Next();
        Check(!p.nextPage.interactable && p.rewardLevels[4].text=="Lv.30","Last page");
        p.ShowQuests();
        Check(p.illustration.sprite==p.questArt && p.questButtons[0].interactable,"Quest art and availability");
        Capture(p.gameObject,"Quests");
        var nav=Get<VectorShopNavigation>();
        Check(nav.featured.Length==4 && nav.products.Length==82,"Product count");
        nav.SelectPage(0);
        var top=Get<NavigationPanelController>();
        top.InitializeLobbyMainNavigation();
        top.SelectLobbyMainMenu(LobbyMainMenu.Store);
        var canvas=top.GetComponentInParent<Canvas>(true).gameObject;
        var catalog=Environment.GetCommandLineArgs().SkipWhile(a=>a!="-polishCatalog").Skip(1).FirstOrDefault();
        if(catalog!=null)
        {
            var state=new VectorShopState();
            foreach(string line in File.ReadLines(catalog).Skip(1))
            {
                var a=line.Split(',');
                state.items.Add(new VectorShopItem{id=int.Parse(a[0]),kind=int.Parse(a[1]),model=int.Parse(a[2]),skin=int.Parse(a[3]),grade=int.Parse(a[4]),price=int.Parse(a[5]),name=a[6]});
            }
            state.owned.Add(1001);
            nav.shop.GetType().GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(nav.shop,null);
            nav.Refresh(state,nav.shop.Icon);
            Capture(canvas,"Shop");
            nav.SelectPage(4);
            nav.Refresh(state,nav.shop.Icon);
            Check(nav.products.Single(i=>i.itemId==1001).label.text.Contains("보유"),"Ownership");
            Capture(canvas,"Catalog");
            nav.Filter(0);
            Check(nav.products.Count(i=>i.root.activeSelf)==16,"Character filter");
        }
        var controller=Get<CareerPanelController>();
        var v=Get<CareerTabsPresentation>();
        controller.GetType().GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(controller,null);
        var stats=new CareerOverviewData{seasonId=1,seasonName="시즌 01",rankedMatches=18,wins=11,kills=124,roundsPlayed=138,totalDamage=14039,mvpCount=5};
        controller.ApplyOverview(stats); controller.OnAchievementsButton();
        Check(!v.accountTab.interactable,"Legacy overview");
        stats.accountAchievements=new[]{24,6,164,42,12,3,19,2};
        controller.ApplyOverview(stats); v.accountTab.onClick.Invoke();
        Check(v.milestoneSummary.text=="달성 11 / 24","Account track");
        v.milestones[6].button.onClick.Invoke();
        VectorCareerPresentationEditor.CaptureFullLobby(controller,FileFor("Achievements"),false);
        v.milestoneFilters[2].onClick.Invoke();
        Check(v.milestones.Count(i=>i.button.gameObject.activeSelf)==8,"Completed filter");
        v.milestones[2].button.onClick.Invoke();
        Check(v.milestoneTitle.text=="작전 개시","Filtered detail");
        v.rankedTab.onClick.Invoke();
        Check(v.milestoneTitle.text=="첫 발걸음","Season reset");
        controller.OnCareerRecordButton();
        var history=Enumerable.Range(0,5).Select(i=>new CareerMatchData{
            matchId=(ulong)(510+i),mapName=new[]{"City","Desert","Construction","TestMap","City"}[i],
            startedAtUnix=1797379200-1800*i,durationSeconds=928,scoreA=9,scoreB=5,myTeam=(byte)(i%2),winnerTeam=0,
            players=Enumerable.Range(0,6).Select(j=>new CareerMatchPlayerData{
                userId="fixture"+j,nickname=new[]{"VECTOR","Wisp","Loop","Rio","Reon","Jun"}[j],characterId=j%4,
                team=(byte)(j/3),kills=15-j,deaths=5+j,assists=4+j,damage=2050-j*145,
                combatScore=1600-j*70,attackScore=3420-j*245,skillScore=280+j*20,teamworkScore=200+j*50,isMvp=j==0
            }).ToList()
        }).ToList();
        controller.ApplyMatchHistory(0,history);
        Check(v.matchArtwork.sprite==v.cityArtwork && v.matchCards.Take(4).All(m=>m.artwork.enabled),"Map binding");
        VectorCareerPresentationEditor.CaptureFullLobby(controller,FileFor("History"),false);
        Debug.Log("LOBBY_POLISH_VERIFIED");
    }
}
