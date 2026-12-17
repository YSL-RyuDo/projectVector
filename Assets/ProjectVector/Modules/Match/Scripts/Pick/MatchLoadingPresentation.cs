using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MatchLoadingPresentation : MonoBehaviour
{
    public TMP_Text mapTitle, status, teamALabel, teamBLabel;
    public MatchIdentityCard[] cards;
    public Image[] portraits;
    public TMP_Text[] roles;
    [Header("2D Character Illustrations (character ID order)")]
    public Sprite[] characterArt;
    [Header("Optional transparent versions; original pick artwork remains unchanged")]
    public Sprite[] portraitOverrides;
    public RawImage teamEnvironment, soloEnvironment;
    public Texture2D testMap, city, construction, desert, train;
    public string MapLabel { get; private set; }

    void SelectBackdrop(string key, bool solo)
    {
        Texture2D image=key switch
        {
            "Train"=>train, "City"=>city, "Construction"=>construction, "Desert"=>desert, "TestMap"=>testMap, _=>null
        };
        MapLabel=key=="Train"?"열차 호송":key=="TestMap" ? "TEST MAP" : key?.ToUpperInvariant();
        var backdrop=solo ? soloEnvironment : teamEnvironment;
        if(!backdrop)return;
        backdrop.texture=image;
        backdrop.enabled=image!=null;
    }

    public void Present(MatchLoadingInfoData data, MatchLoadingPanelUI table)
    {
        var net=NetworkManager.Instance;
        bool solo = ClientMatchContext.Presentation.FreeForAll;
        var intro=FindFirstObjectByType<MapIntroPresentation>(FindObjectsInactive.Include);
        var key=!string.IsNullOrEmpty(net?.CurrentMatchMap) ? net.CurrentMatchMap : intro?.MapName;
        var dm=DeathmatchView.Instance;
        SelectBackdrop(key,solo && dm);
        if (solo && dm) { dm.ShowLoading(data,this,table); return; }
        if(dm)
        {
            dm.loadingRoot.SetActive(false);
            dm.normalLoadingRoot.SetActive(true);
        }
        bool freight=key=="Train";
        if(teamALabel)teamALabel.text=freight?"A팀":"선 공격";
        if(teamBLabel)teamBLabel.text=freight?"B팀":"선 수비";
        mapTitle.text=key=="Train" ? "열차 호송  /  3 대 3" : (string.IsNullOrEmpty(MapLabel) ? "" : MapLabel+"  /  ")+ClientMatchContext.Presentation.ModeLabel;
        var roster = solo ? data.attackMembers.Concat(data.defenseMembers)
            .OrderByDescending(p => net != null && p.playerId == net.MyPlayerId).ToArray() : null;
        status.text="전투 정보 확인 중";
        for(int i=0;i<cards.Length;i++)
        {
            var team=i<3?data.attackMembers:data.defenseMembers; int slot=i%3;
            var member=solo ? (i<roster.Length?roster[i]:null) : slot<team.Count?team[slot]:null;
            MatchAppearanceData appearance=null;
            if(member!=null && net!=null) net.ReadyCardAppearances.TryGetValue(member.playerId,out appearance);
            cards[i].Present(member?.nickname??"",appearance,true,member!=null && net!=null && member.playerId==net.MyPlayerId);
            // Custom rooms/old servers may have no cosmetics snapshot. Never invent one.
            cards[i].nickname.text=member?.nickname??"빈 자리";
            cards[i].caption.text=member==null?"":freight?(i<3?"A팀":"B팀"):ClientMatchContext.Presentation.Role(net!=null && member.playerId==net.MyPlayerId, i<3);
            cards[i].concealed.SetActive(false);
            int id=member?.characterId??-1;
            portraits[i].sprite=id>=0&&id<characterArt.Length?characterArt[id]:null;
            if(id>=0 && portraitOverrides!=null && id<portraitOverrides.Length && portraitOverrides[id]!=null)
                portraits[i].sprite=portraitOverrides[id];
            portraits[i].enabled=portraits[i].sprite!=null;
            roles[i].text=table.CharacterName(id);
        }
    }
}
