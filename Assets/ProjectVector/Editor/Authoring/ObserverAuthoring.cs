#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;
using System.Linq;

public static class ObserverAuthoring
{
    const string Root = "Assets/ProjectVector/";
    static TMP_FontAsset regular, bold;
    static Color ink = new Color32(11,20,34,239), pale = new Color32(203,217,231,255);
    static RectTransform Node(Transform parent,string name,float x,float y,float w,float h)
    {
        var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer=5;
        rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
        rect.anchoredPosition=new Vector2(x,y);
        rect.sizeDelta=new Vector2(w,h);
        return rect;
    }
    static Image Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {
        var box=Node(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
        box.raycastTarget=false;
        box.color=color;
        return box;
    }
    static TMP_Text Text(Transform parent,string value,float x,float y,float w,int size,Color color,
        bool heavy=false,TextAlignmentOptions align=TextAlignmentOptions.Center)
    {
        var t=Node(parent,value,x,y,w,size*1.55f).gameObject.AddComponent<TextMeshProUGUI>();
        t.font=heavy?bold:regular;
        t.text=value;
        t.fontSize=size;
        t.alignment=align;
        t.color=color;
        t.richText=false;
        t.raycastTarget=false;
        t.textWrappingMode=TextWrappingModes.NoWrap;
        t.overflowMode=TextOverflowModes.Ellipsis;
        return t;
    }

    public static void AlignLobbyAndBuild()
    {
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Lobby/Scenes/Lobby.unity");
        var room=Object.FindFirstObjectByType<RoomPanelUI>(FindObjectsInactive.Include);
        var serialized=new SerializedObject(room);
        for (int team=0; team<2; team++)
        {
            var header=room.transform.Find(team==0?"ATeamImage":"BTeamImage").GetComponent<Image>();
            var filename=team==0?"OurTeamList":"EnemyTeamList";
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Match/UI/Sprites/"+filename+".png");
            if (!sprite) sprite=AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Match/UI/MatchAuthored/"+filename+".png");
            if (!sprite) throw new System.Exception(filename);
            header.sprite=sprite;
            var rows=serialized.FindProperty(team==0?"aTeamSlots":"bTeamSlots");
            for (int i=0;i<rows.arraySize;i++)
            {
                var row=(RoomPlayerSlotUI)rows.GetArrayElementAtIndex(i).objectReferenceValue;
                var stripe=row.transform.Find("SeatTrim/TeamStripe").GetComponent<Image>();
                stripe.color=team==0?new Color32(85,138,215,255):new Color32(206,64,79,255);
            }
        }
        if(!EditorSceneManager.SaveScene(scene)) throw new System.Exception("Lobby save failed");
        ViewCheckBuild.Build();
    }

    public static void InstallAndBuild()
    {
        Install();
        ViewCheckBuild.Build();
    }

    public static void Install()
    {
        regular=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Root+"Shared/UI/Settings/SettingsFont.asset");
        bold=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/Pretendard-Black SDF.asset");
        if(!regular || !bold) throw new System.Exception("Observer fonts missing");
        var solid=AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Modules/Match/UI/Sprites/HUD/SolidFill.png");
        if (!solid) throw new System.Exception("Missing solid HUD fill");
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var old=Object.FindFirstObjectByType<ObserverView>(FindObjectsInactive.Include);
        if(old) Object.DestroyImmediate(old.gameObject);
        var go=new GameObject("Private Room Observer",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        go.layer=5;
        var canvas=go.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=215;
        var scale=go.GetComponent<CanvasScaler>();
        scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scale.referenceResolution=new Vector2(1920,1080);
        scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        var v=go.AddComponent<ObserverView>();
        v.roles=new TMP_Text[2];
        var board=Object.FindFirstObjectByType<InGameScoreboardUI>(FindObjectsInactive.Include);
        var labels=((GameObject)new SerializedObject(board).FindProperty("rootPanel").objectReferenceValue).GetComponentsInChildren<TMP_Text>(true);
        v.boardLabels=new[]{"AllyHeading","EnemyHeading","ScoreOurLabel","ScoreEnemyLabel"}
            .Select(name=>labels.Single(t=>t.name==name)).ToArray();
        v.colors=new Color[]{new Color32(102,231,248,255),new Color32(255,139,112,255)};
        v.Seats=new ObserverView.Seat[6];
        v.teamStatus=new TMP_Text[2];
        v.alive=new TMP_Text[2];
        var draft=Node(go.transform,"Draft",0,0,0,0);
        draft.anchorMin=Vector2.zero; draft.anchorMax=Vector2.one;
        v.pick=draft.gameObject;
        var sceneArt=Node(draft,"Map panorama",0,0,0,0);
        sceneArt.anchorMin=Vector2.zero; sceneArt.anchorMax=Vector2.one;
        v.panorama=sceneArt.gameObject.AddComponent<RawImage>();
        v.panorama.raycastTarget=true;
        v.panorama.color=new Color(.39f,.45f,.55f,1);
        var dim=Box(draft,"Shade",0,0,0,0,new Color32(7,16,31,127));
        dim.rectTransform.anchorMin=Vector2.zero; dim.rectTransform.anchorMax=Vector2.one;
        v.maps=new Texture[4];
        int index=0;
        foreach (string key in new[]{"TestMap","City","Construction","Desert"})
        {
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"Shared/Maps/Art/Regions/"+key+" Briefing.jpg");
            if(!tex) throw new System.Exception(key);
            v.maps[index++]=tex;
        }
        Text(draft,"OBSERVER",0,446,440,21,v.colors[0],true).characterSpacing=24;
        Text(draft,"캐릭터 선택",0,380,520,54,Color.white,true);
        v.map=Text(draft,"MAP",-815,445,360,24,pale,true,TextAlignmentOptions.MidlineLeft);
        v.map.rectTransform.anchoredPosition=new Vector2(-682,445);
        Text(draft,"사설방   /   관전 중",702,445,320,23,pale,false,TextAlignmentOptions.MidlineRight);
        v.clock=Text(draft,"20",0,295,132,40,Color.white,true);
        Text(draft,"양 팀의 선택이 끝나면 관전을 시작합니다",0,-434,950,24,pale);
        var live=Node(go.transform,"Observer HUD",0,0,1920,1080);
        v.live=live.gameObject;
        v.feed=v.live.AddComponent<CanvasGroup>();
        v.feed.blocksRaycasts=false;
        for(int team=0;team<2;team++)
        {
            int dir=team==0?-1:1;
            Color accent=v.colors[team];
            string title=team==0?"A TEAM":"B TEAM";
            var group=Node(draft,title,dir*463,0,798,720);
            Box(group,"Rule",0,224,798,4,accent);
            Text(group,title,-282,264,234,34,accent,true,TextAlignmentOptions.MidlineLeft);
            Text(group,team==0?"선공":"선수비",-185,260,95,22,pale);
            v.teamStatus[team]=Text(group,"확정   0 / 3",283,262,232,24,Color.white,false,TextAlignmentOptions.MidlineRight);
            var side=Node(live,title,dir*808,-37,272,300);
            var head=Box(side,"Status",0,136,272,37,ink).transform;
            Text(head,title,-76,0,86,18,accent,true,TextAlignmentOptions.MidlineLeft);
            v.roles[team]=Text(head,"공격",-16,0,52,16,accent);
            v.alive[team]=Text(head,"생존   3 / 3",61,0,121,17,Color.white,false,TextAlignmentOptions.MidlineRight);
            for(int j=0;j<3;j++)
            {
                int id=team*3+j;
                var seat=v.Seats[id]=new ObserverView.Seat();
                string number=(id+1).ToString();
                var card=Box(group,"Seat "+number,(j-1)*270,-62,258,536,ink).transform;
                Box(card,"Colour",0,77,258,382,team==0?new Color32(31,64,85,255):new Color32(81,48,59,255));
                Text(card,"0"+number,0,70,254,100,new Color(1,1,1,.1f),true);
                seat.art=Box(card,"Character",0,17,258,258,Color.white);
                seat.art.preserveAspect=true;
                seat.art.enabled=false;
                Text(card,"0"+number,-88,232,64,22,accent,true);
                seat.status=Text(card,"대기",36,232,135,21,pale,false,TextAlignmentOptions.MidlineRight);
                Box(card,"Edge",0,-114,258,4,accent);
                seat.hero=Text(card,"선택 대기",0,-163,244,30,Color.white,true);
                seat.pickName=Text(card,"Player",0,-218,230,23,accent);
                var row=Box(side,"Seat "+number,0,73-j*85,272,78,ink).transform;
                seat.row=row.gameObject.AddComponent<CanvasGroup>();
                seat.focus=Box(row,"Current",0,0,272,78,new Color(accent.r,accent.g,accent.b,.30f));
                var key=Box(row,"Key",-120,0,32,78,accent).transform;
                Text(key,number,0,0,30,20,ink,true);
                seat.portrait=Box(row,"Portrait",-73,3,56,56,Color.white);
                seat.nickname=Text(row,"Player",14,14,111,19,Color.white,true,TextAlignmentOptions.MidlineLeft);
                seat.hp=Text(row,"100",96,14,53,20,accent,true,TextAlignmentOptions.MidlineRight);
                seat.stats=Text(row,"0 / 0 / 0",-1,-13,165,16,pale,false,TextAlignmentOptions.MidlineRight);
                seat.stats.rectTransform.anchoredPosition=new Vector2(40,-13);
                // The 32 px seat number and 240 px health strip share an exact edge.
                var track=Box(row,"HP Track",16,-36,240,6,new Color32(36,48,63,255));
                seat.health=Box(track.transform,"HP",0,0,240,6,accent);
                seat.health.sprite=solid;
                seat.health.preserveAspect=false;
                seat.health.type=Image.Type.Filled;
                seat.health.fillMethod=Image.FillMethod.Horizontal;
                seat.health.fillOrigin=0;
            }
        }
        var bar=Box(live,"Player feed",0,-447,590,104,ink).transform;
        v.stripe=Box(bar,"Accent",0,51,590,3,v.colors[0]);
        Text(bar,"관전",-244,18,88,19,pale,true);
        v.subject=Text(bar,"Player",0,18,392,24,Color.white,true);
        v.detail=Text(bar,"캐릭터",237,18,98,19,pale);
        Text(bar,"1–6   선수 선택       Space   팀 전환       좌우 클릭   다음 / 이전",0,-23,570,17,pale);
        v.pick.SetActive(false);
        v.live.SetActive(false);
        if(!EditorSceneManager.SaveScene(scene)) throw new System.Exception("Observer scene save failed");
    }
}
#endif
