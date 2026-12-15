using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Every visual is saved in Game_TestVersion. Runtime only binds data/visibility.
public sealed class DeathmatchView : MonoBehaviour
{
    public static DeathmatchView Instance;
    public GameObject loadingRoot, normalLoadingRoot, hudRoot, boardRoot, normalBoardHost;
    public GameObject[] normalHudVisuals;
    public TMP_Text loadingTitle, clock, ownScore, leaderScore, status;
    public MatchIdentityCard[] loadingCards;
    public Image[] loadingPortraits, hudPortraits, rowPortraits, rowBackgrounds;
    public TMP_Text[] loadingRoles, hudKills, rowRanks, rowNames, rowKills, rowDeaths, rowStates;
    public Sprite[] characterPortraits;
    public bool BoardVisible => boardRoot && boardRoot.activeInHierarchy;
    public bool LoadingVisible => loadingRoot && loadingRoot.activeInHierarchy;
    public int VisibleRowCount { get; private set; }
    void Awake() { Instance=this; hudRoot.SetActive(false);boardRoot.SetActive(false); }
    void OnDestroy() { if(Instance==this)Instance=null; }

    public void ShowLoading(MatchLoadingInfoData data, MatchLoadingPresentation source, MatchLoadingPanelUI table)
    {
        normalLoadingRoot.SetActive(false);loadingRoot.SetActive(true);
        var net=NetworkManager.Instance;
        loadingTitle.text=(string.IsNullOrEmpty(source.MapLabel)?"":source.MapLabel+"  /  ")+"데스매치 · 6인 개인전";
        var players=data.attackMembers.Concat(data.defenseMembers).OrderByDescending(p=>net && p.playerId==net.MyPlayerId).ThenBy(p=>p.playerId).ToArray();
        for(int i=0;i<loadingCards.Length;i++)
        {
            var p=i<players.Length?players[i]:null;bool mine=p!=null && net && p.playerId==net.MyPlayerId;
            MatchAppearanceData appearance=null;
            if(p!=null && net)net.ReadyCardAppearances.TryGetValue(p.playerId,out appearance);
            loadingCards[i].Present(p?.nickname??"",appearance,true,mine);
            loadingCards[i].nickname.text=p?.nickname??"접속 중";
            loadingCards[i].concealed.SetActive(false);
            loadingCards[i].caption.gameObject.SetActive(false);
            int id=p?.characterId??-1;
            var art=id>=0&&id<source.characterArt.Length?source.characterArt[id]:null;
            if(id>=0 && source.portraitOverrides!=null && id<source.portraitOverrides.Length && source.portraitOverrides[id])art=source.portraitOverrides[id];
            loadingPortraits[i].sprite=art;loadingPortraits[i].enabled=art;
            var name=table.CharacterName(id);
            var relation=mine?"나":"상대";
            loadingRoles[i].text=p==null?"":string.IsNullOrEmpty(name)?relation:relation+"  ·  "+name;
            loadingRoles[i].color=mine?new Color(.6f,.9f,1):Color.white;
        }
    }

    // A mode change can reuse the same scene. Restore only the HUD elements
    // that were visible when the individual match took over.
    bool[] savedTeamVisibility;
    bool savedBoardVisibility;
    void SetSoloPresentation(bool solo)
    {
        if(solo)
        {
            if(savedTeamVisibility==null)
            {
                savedTeamVisibility=normalHudVisuals.Select(v=>v.activeSelf).ToArray();
                savedBoardVisibility=normalBoardHost.activeSelf;
            }
            foreach(var visual in normalHudVisuals)if(visual.activeSelf)visual.SetActive(false);
            if(normalBoardHost.activeSelf)normalBoardHost.SetActive(false);
        }
        else if(savedTeamVisibility!=null)
        {
            for(int i=0;i<normalHudVisuals.Length;i++)normalHudVisuals[i].SetActive(savedTeamVisibility[i]);
            normalBoardHost.SetActive(savedBoardVisibility);
            savedTeamVisibility=null;
        }
    }

    void Update()
    {
        var net=NetworkManager.Instance;bool dm=ClientMatchContext.Presentation.FreeForAll;
        SetSoloPresentation(dm);
        bool playing=dm && net && net.MyPlayer && MatchManager.Instance && MatchManager.Instance.IsGameplayVisible;
        hudRoot.SetActive(playing);
        bool tab=playing && Keyboard.current!=null && Keyboard.current.tabKey.isPressed && !VectorSettingsPanel.BlocksInput &&
            !InGameChatUI.IsChatOpen && !InGameChatUI.WasTabConsumedThisFrame && !(StorePanelUI.Instance && StorePanelUI.Instance.IsOpen());
        boardRoot.SetActive(tab);VisibleRowCount=0;
        if(!playing)return;
        var rows=net.GetDeathmatchStandings();
        var me=rows.Find(p=>p.playerId==net.MyPlayerId);int own=me?.kills??0,leader=rows.Count>0?rows[0].kills:0;
        int seconds=Mathf.CeilToInt(net.DeathmatchSecondsRemaining);
        clock.text=$"{seconds/60:00}:{seconds%60:00}";
        ownScore.text=$"<size=20>내 킬</size>\n{own}";
        leaderScore.text=$"<size=20>최다 킬</size>\n{leader}";
        int place=1+rows.Count(p=>p.kills>own);
        float respawn=net.DeathmatchRespawnRemaining;
        status.text=ClientMatchContext.State.Phase==ClientMatchPhase.Preparing?"무기 준비 · B 장비 선택":respawn>0?$"{respawn:0.0}초 후 부활 · B 장비 선택":$"현재 {place}위 · 30킬 목표 · TAB 순위표";
        for(int i=0;i<6;i++)
        {
            bool present=i<rows.Count;rowNames[i].transform.parent.gameObject.SetActive(present);
            if(!present)continue;
            var p=rows[i];bool mine=p.playerId==net.MyPlayerId;
            var portrait=p.characterId>=0&&p.characterId<characterPortraits.Length?characterPortraits[p.characterId]:null;
            hudPortraits[i].sprite=portrait;hudPortraits[i].enabled=portrait;
            hudPortraits[i].color=p.equipmentAlive?Color.white:new Color(.4f,.4f,.4f);
            hudKills[i].text=p.kills.ToString();hudKills[i].color=mine?new Color(1,.84f,.35f):Color.white;
            rowPortraits[i].sprite=portrait;rowPortraits[i].enabled=portrait;
            rowRanks[i].text=(1+rows.Count(other=>other.kills>p.kills)).ToString();
            rowNames[i].text=p.nickname+(mine?"  [나]":"");rowKills[i].text=p.kills.ToString();rowDeaths[i].text=p.deaths.ToString();
            rowStates[i].text=p.equipmentAlive?"생존":"부활 대기";
            rowBackgrounds[i].color=mine?new Color(.16f,.31f,.38f,.97f):new Color(.12f,.14f,.17f,.97f);
            if(tab)VisibleRowCount++;
        }
    }
}
