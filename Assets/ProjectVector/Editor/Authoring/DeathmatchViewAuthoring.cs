#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public static class DeathmatchViewAuthoring
{
    static TMP_FontAsset font;
    static T Ref<T>(Object o,string n) where T:Object => new SerializedObject(o).FindProperty(n).objectReferenceValue as T;
    static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
    {
        var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.gameObject.layer=5;r.SetParent(parent,false);
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);return r;
    }
    static Image Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {var image=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=false;return image;}
    static TMP_Text Text(Transform parent,string name,string text,float x,float y,float w,float h,int size,TextAlignmentOptions align=TextAlignmentOptions.Center)
    {
        var label=Rect(parent,name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();label.font=font;label.text=text;label.fontSize=size;
        label.color=Color.white;label.raycastTarget=false;label.alignment=align;label.textWrappingMode=TextWrappingModes.NoWrap;return label;
    }
    public static void BuildPlaytest() { Run(); DeathmatchIntegrationVerification.Run(); DeathmatchIntegrationVerification.BuildPlaytest(); }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new Exception("Use explicit batch authoring only");
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        var loading=Object.FindFirstObjectByType<MatchLoadingPresentation>(FindObjectsInactive.Include);
        var top=Object.FindFirstObjectByType<TopInfoUI>(FindObjectsInactive.Include);
        var board=Object.FindFirstObjectByType<InGameScoreboardUI>(FindObjectsInactive.Include);
        var canvas=top.GetComponentInParent<Canvas>().rootCanvas;
        font=loading.mapTitle.font;
        var previous=Object.FindFirstObjectByType<DeathmatchView>(FindObjectsInactive.Include);
        if(previous){Object.DestroyImmediate(previous.loadingRoot);Object.DestroyImmediate(previous.hudRoot);Object.DestroyImmediate(previous.boardRoot);Object.DestroyImmediate(previous.gameObject);}
        var host=Rect(canvas.transform,"DeathmatchPresentation",0,0,1920,1080);
        var view=host.gameObject.AddComponent<DeathmatchView>();
        view.normalHudVisuals=new[]{"GameDescription","Timer","OurTeamList","OurTeamScoreImage","EnemyTeamList","EnemyTeamScoreImage","OurTeamListRoot","OurTeamRoleText","EnemyTeamListRoot","EnemyTeamRoleText","PhaseAnnouncement"}.Select(name=>top.transform.Find(name).gameObject).ToArray();
        view.normalBoardHost=board.gameObject;
        view.normalLoadingRoot=loading.transform.Find("AuthoredVersus").gameObject;
        var load=Box(loading.transform,"DeathmatchSixParticipants",0,0,1920,1080,new Color(.065f,.08f,.1f));view.loadingRoot=load.gameObject;
        view.loadingTitle=Text(load.transform,"Title","데스매치 · 6인 개인전",0,420,1600,70,42);
        Text(load.transform,"Rules","각자 전투 · 30킬 또는 5분 · 캐릭터 무작위 배정",0,340,1600,52,26);
        Text(load.transform,"Preparing","전투 준비 중",0,-390,1600,52,26);
        view.loadingCards=new MatchIdentityCard[6];view.loadingPortraits=new Image[6];view.loadingRoles=new TMP_Text[6];
        for(int i=0;i<6;i++)
        {
            var card=Object.Instantiate(loading.cards[0],load.transform);card.name="Participant"+(i+1);
            foreach(var label in card.GetComponentsInChildren<TMP_Text>(true))if(label.text=="01")label.text=(i+1).ToString("00");
            var r=(RectTransform)card.transform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=new Vector2((i-2.5f)*296,-10);r.localScale=Vector3.one;
            view.loadingCards[i]=card;view.loadingPortraits[i]=card.GetComponentsInChildren<Image>(true).Single(x=>x.name=="CharacterPortrait");view.loadingRoles[i]=card.GetComponentsInChildren<TMP_Text>(true).Single(x=>x.name=="Role");
        }
        view.characterPortraits=loading.characterArt;
        var hud=Rect(canvas.transform,"DeathmatchHud",0,0,620,205);hud.anchorMin=hud.anchorMax=new Vector2(.5f,1);hud.pivot=new Vector2(.5f,1);hud.anchoredPosition=new Vector2(0,-12);view.hudRoot=hud.gameObject;
        var plate=Box(hud,"ClockAndKills",0,-40,360,80,new Color(.07f,.09f,.12f,.92f));
        view.clock=Text(plate.transform,"Clock","05:00",0,-3,130,58,38);
        Text(plate.transform,"Mode","데스매치",0,29,130,22,16);
        view.ownScore=Text(plate.transform,"OwnKills","내 킬\n0",-118,0,110,76,34);view.ownScore.color=new Color(.65f,.9f,1);
        view.leaderScore=Text(plate.transform,"LeaderKills","최다 킬\n0",118,0,110,76,34);
        view.status=Text(hud,"Status","30킬 목표 · TAB 순위표",0,-182,620,30,22);
        view.hudPortraits=new Image[6];view.hudKills=new TMP_Text[6];
        for(int i=0;i<6;i++)
        {
            var slot=Box(hud,"Combatant"+i,(i-2.5f)*70,-122,64,72,new Color(.07f,.09f,.12f,.9f));
            view.hudPortraits[i]=Box(slot.transform,"Portrait",0,8,48,48,Color.white);view.hudPortraits[i].preserveAspect=true;
            view.hudKills[i]=Text(slot.transform,"Kills","0",0,-23,60,25,21);
        }
        CombatHudAuthoring.ApplyHudType(hud);
        var table=Box(canvas.transform,"DeathmatchLeaderboard",0,0,1080,580,new Color(.045f,.06f,.08f,.96f));view.boardRoot=table.gameObject;
        Text(table.transform,"Title","데스매치 · 6인 개인전",0,236,980,58,35);
        Text(table.transform,"RankHeader","순위",-462,169,80,35,23);Text(table.transform,"PlayerHeader","플레이어",-190,169,380,35,23,TextAlignmentOptions.MidlineLeft);
        Text(table.transform,"KillsHeader","킬",160,169,100,35,23);Text(table.transform,"DeathsHeader","데스",280,169,100,35,23);Text(table.transform,"StateHeader","상태",425,169,160,35,23);
        view.rowRanks=new TMP_Text[6];view.rowNames=new TMP_Text[6];view.rowKills=new TMP_Text[6];view.rowDeaths=new TMP_Text[6];view.rowStates=new TMP_Text[6];view.rowPortraits=new Image[6];view.rowBackgrounds=new Image[6];
        for(int i=0;i<6;i++)
        {
            var row=Box(table.transform,"Rank"+(i+1),0,112-i*64,1020,58,new Color(.12f,.14f,.17f));view.rowBackgrounds[i]=row;
            view.rowRanks[i]=Text(row.transform,"Rank",(i+1).ToString(),-462,0,80,50,28);
            view.rowPortraits[i]=Box(row.transform,"Portrait",-384,0,44,50,Color.white);view.rowPortraits[i].preserveAspect=true;
            view.rowNames[i]=Text(row.transform,"Name","",-158,0,380,50,28,TextAlignmentOptions.MidlineLeft);
            view.rowKills[i]=Text(row.transform,"Kills","0",160,0,100,50,30);view.rowDeaths[i]=Text(row.transform,"Deaths","0",280,0,100,50,28);
            view.rowStates[i]=Text(row.transform,"State","생존",425,0,160,50,23);
        }
        Text(table.transform,"Hint","킬 수 기준 순위 · 동률 공동 순위 · TAB 놓으면 닫기",0,-250,1000,32,21);
        foreach(RectTransform child in hud) child.anchorMin=child.anchorMax=new Vector2(.5f,1);
        view.loadingRoot.SetActive(false);view.hudRoot.SetActive(false);view.boardRoot.SetActive(false);
        EditorUtility.SetDirty(view);EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new Exception("Scene save failed");AssetDatabase.SaveAssets();
        Debug.Log("DEATHMATCH_VIEW_AUTHOR_PASS: saved six-person loading, compact HUD and single ranked Tab table");
    }
}
#endif
