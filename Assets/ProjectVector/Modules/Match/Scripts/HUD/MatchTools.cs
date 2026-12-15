using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public sealed class MatchTools : MonoBehaviour
{
    public static MatchTools Instance {get;private set;}
    public GameObject brief, ballot;
    public Image face, role, timer;
    public Sprite[] illustrations;
    public Image[] skills, gear, marks;
    public TMP_Text identity, roleName, voteTitle, voteAction, voteClock;
    public TMP_Text[] names, descriptions, equipment;
    public EquipmentIconCatalog catalog;
    PlayerItem inventory;
    uint room;
    byte round, state;
    bool eligible,voted;
    float deadline, pending;
    int second;
    public const int FirstVoteRound=5;
    public bool ShowProposal => Eligible && state==0 && pending==0;
    public bool Unlocked => RoundManager.Instance && RoundManager.Instance.RoundNumber>=FirstVoteRound;
    public bool CanStart => ShowProposal && Unlocked;
    bool Eligible => eligible && room!=0 && ClientMatchContext.Presentation.ShowTeams && RoundManager.Instance &&
        RoundManager.Instance.currentState is RoundManager.RoundState.Preparation or RoundManager.RoundState.MainRound or RoundManager.RoundState.SpikePlanted;

    void Awake(){ Instance=this; }
    void OnDestroy(){ if(Instance==this) Instance=null; }
    public void Bind(GameAllReadyData data,Transform player)
    {
        inventory=player.GetComponentInChildren<PlayerItem>(true);
        var me=player.GetComponentInChildren<PlayerIdentity>(true);
        room=data.roomId;
        eligible=me && me.Team<2 && data.members.FindAll(m=>m.team==0).Count==3 &&
            data.members.FindAll(m=>m.team==1).Count==3 && data.members.Exists(m=>m.playerId==me.PlayerId && m.team==me.Team);
        ResetVote();
    }
    void ResetVote()
    {
        round=RoundManager.Instance ? RoundManager.Instance.RoundNumber : (byte)1;
        ballot.SetActive(false);
        state=0;pending=0;voted=false;
    }
    public void ShowBrief(bool show)
    {
        var character=SkillInventoryState.Character;
        if(!show || character==null){brief.SetActive(false);return;}
        identity.text=character.characterName;
        roleName.text=character.roleName+(ClientMatchContext.Presentation.FreeForAll ? "   /   스킬 사용 불가" : "");
        int id=character.characterId;
        face.sprite=id>=0 && id<illustrations.Length && illustrations[id] ? illustrations[id] : character.characterImage;
        role.sprite=character.roleImage;
        role.enabled=role.sprite;
        for(int i=0;i<4;i++)
        {
            var skill=i switch{0=>character.cSkill,1=>character.qSkill,2=>character.eSkill,_=>character.xSkill};
            skills[i].sprite=skill?.skillIcon;
            skills[i].enabled=skills[i].sprite;
            names[i].text=skill?.skillName;
            descriptions[i].text=skill?.skillDescription;
        }
        RefreshEquipment();
        brief.SetActive(true);
    }
    void RefreshEquipment()
    {
        var items=inventory ? inventory.Items : null;
        for(int i=0;i<3;i++)
        {
            var item=items!=null && i<items.Length ? items[i] : null;
            var data=item ? item.GetComponent<Weapon>()?.Data : null;
            equipment[i].text=data ? data.name : "미장착";
            gear[i].sprite=data ? catalog.Weapon(data.weaponId) ?? data.weaponIcon : null;
            gear[i].enabled=gear[i].sprite;
        }
    }
    public bool Send(byte action)
    {
        if(!Eligible || pending>0 || (action==0 ? !CanStart : state!=1 || voted))return false;
        if(!NetworkManager.Instance || !NetworkManager.Instance.SendSurrender(room,round,action))return false;
        pending=Time.unscaledTime+3;
        return true;
    }
    public void ReceiveVote(byte[] msg)
    {
        if(!Eligible || !Unlocked || msg==null || msg.Length!=9 || System.BitConverter.ToUInt32(msg,0)!=room ||
            msg[4]!=RoundManager.Instance.RoundNumber || msg[5]<1 || msg[5]>5 || msg[6]>3)return;
        round=msg[4]; state=msg[5]; voted=msg[7]!=0; pending=0;
        deadline=Time.unscaledTime+(state==1 ? msg[8] : 3);
        second=-1;
        voteTitle.text=state==1 ? $"항복 투표    {msg[6]} / 3" : state==3 ? "전원 찬성" : "항복 무산";
        voteAction.text=state switch {
            1=>voted ? "찬성 완료   ·   팀원 응답 대기" : "F5   찬성       F6   반대",
            2=>"반대 의견이 있습니다",3=>"경기를 종료합니다",4=>"팀원 연결이 끊겼습니다",_=>"투표 시간이 끝났습니다"};
        for(int i=0;i<marks.Length;i++)marks[i].color=i<msg[6]?new Color(.3f,.86f,.89f):new Color(.25f,.31f,.38f);
        ballot.SetActive(true);
    }
    void Update()
    {
        var kb=Keyboard.current;
        bool free=kb!=null && !InGameChatUI.IsChatOpen && !VectorSettingsPanel.BlocksInput && !VectorVoicePanel.BlocksGameplayInput;
        bool info=free && kb.f1Key.isPressed && inventory && !StorePanelUI.IsBlockingGameplayInput &&
             (!InGameScoreboardUI.Instance || !InGameScoreboardUI.Instance.IsOpen()) && !ReportUI.OverlayBlocked;
        if(info!=brief.activeSelf)ShowBrief(info);
        else if(info)RefreshEquipment();
        if(!RoundManager.Instance)return;
        if(round!=RoundManager.Instance.RoundNumber || !Eligible){if(state!=0 || pending>0 || round!=RoundManager.Instance.RoundNumber)ResetVote();return;}
        if(pending>0 && Time.unscaledTime>pending){
            pending=0;
            TopInfoUI.Instance?.Announce("투표 응답을 받지 못했습니다");
        }
        if(!ballot.activeSelf)return;
        float left=deadline-Time.unscaledTime;
        if(left<=0){
            if(state==1){state=5;voteTitle.text="항복 무산";voteAction.text="투표 시간이 끝났습니다";deadline=Time.unscaledTime+3;}
            else ballot.SetActive(false);
        }
        int seconds=state==1 ? Mathf.CeilToInt(left) : 0;
        if(seconds!=second){second=seconds;voteClock.text=seconds>0 ? seconds+"초" : "";}
        timer.fillAmount=state==1 ? left/20f : 0;
        if(state==1 && !voted && free){
            if(kb.f6Key.wasPressedThisFrame)Send(2);
            else if(kb.f5Key.wasPressedThisFrame)Send(1);
        }
    }
}
