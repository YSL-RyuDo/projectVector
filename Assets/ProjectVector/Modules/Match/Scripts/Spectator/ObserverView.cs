using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One fixed seat per private-room slot. Death, reconnects and side swaps never renumber the feed.
public sealed class ObserverView : MonoBehaviour
{
    [System.Serializable]
    public sealed class Seat
    {
        public Image art, portrait, health, focus;
        public TMP_Text pickName, hero, status, nickname, hp, stats;
        public CanvasGroup row;
        [System.NonSerialized] public PlayerIdentity actor;
        [System.NonSerialized] public PlayerHP vitals;
        [System.NonSerialized] public PlayerDeathController death;
        public bool Alive => actor && actor.gameObject.activeInHierarchy &&
            (!vitals || !vitals.IsDead) && (!death || !death.IsDead);
    }

    public static ObserverView Instance { get; private set; }
    public Seat[] Seats;
    public GameObject pick, live;
    public TMP_Text map, clock, subject, detail, shortcuts;
    public TMP_Text[] teamStatus, alive, roles, boardLabels;
    public Image stripe;
    public Color[] colors;
    public RawImage panorama;
    public Texture[] maps;
    public CanvasGroup feed;
    float next;
    uint previous;
    bool timerReceived;
    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public void Draft(PickStateData state, PickManager picker)
    {
        if (!pick.activeSelf)
        {
            pick.SetActive(true);
            map.text = state.mapName=="Train"?"열차 호송":state.mapName.ToUpperInvariant();
            int region = state.mapName switch { "City"=>1, "Construction"=>2, "Desert"=>3, "Train"=>4, _=>0 };
            panorama.texture = maps[region];
        }
        if (!timerReceived) clock.text = state.remainingSeconds.ToString("00");
        int a = 0, b = 0;
        foreach (var member in state.members)
        {
            int i = member.slotIndex;
            if (i >= Seats.Length) continue;
            var seat = Seats[i];
            seat.pickName.text = member.nickname;
            var hero = picker.GetCharacterData(member.isLocked ? member.lockedCharacterId : member.hoverCharacterId);
            seat.art.enabled = hero != null;
            seat.art.sprite = hero?.characterImage;
            seat.art.color = member.isLocked ? Color.white : new Color(1,1,1,.65f);
            seat.hero.text = hero == null ? "선택 대기" : hero.characterName;
            seat.status.text = member.isLocked ? "확정" : hero == null ? "대기" : "선택 중";
            seat.status.color = member.isLocked ? colors[i/3] : Color.white;
            if (member.isLocked) { if (i < 3) a++; else b++; }
        }
        teamStatus[0].text = $"확정   {a} / 3";
        teamStatus[1].text = $"확정   {b} / 3";
    }

    public void Timer(PickPhase phase, ushort seconds)
    {
        timerReceived = true;
        clock.text = phase == PickPhase.PICKING ? seconds.ToString("00") : "준비";
    }
    public void EndDraft() => pick.SetActive(false);

    public void Register(PlayerIdentity actor)
    {
        if (actor.Team > 1 || actor.SlotIndex >= 3) return;
        var seat = Seats[actor.Team * 3 + actor.SlotIndex];
        seat.actor = actor;
        seat.vitals = actor.GetComponentInChildren<PlayerHP>(true);
        seat.death = actor.GetComponentInChildren<PlayerDeathController>(true);
        seat.nickname.text = actor.Nickname;
        seat.portrait.sprite = MatchManager.Instance.GetCharacterSpriteForUI(actor.CharacterId);
        seat.portrait.enabled = seat.portrait.sprite;
    }

    public void SetRoles(bool aAttacks)
    {
        if(MatchManager.Instance && MatchManager.Instance.TrainHud)
        {
            roles[0].text="A팀";
            roles[1].text="B팀";
            return;
        }
        roles[0].text = aAttacks ? "공격" : "수비";
        roles[1].text = aAttacks ? "수비" : "공격";
    }

    public void Begin()
    {
        EndDraft();
        InGameUIManager.Instance?.EnterObserverMode();
        for (int i=0; i<boardLabels.Length; i++)
            boardLabels[i].text = i%2==0 ? "A팀" : "B팀";
        if(MatchManager.Instance && MatchManager.Instance.TrainHud)SetRoles(false);
        live.SetActive(true);
        previous = 0;
        next = 0;
    }

    void LateUpdate()
    {
        if (!live.activeSelf || !SpectatorManager.Instance) return;
        var director=SpectatorManager.Instance;
        InGameUIManager.Instance?.ShowObserverSubject(!director.FreeView && director.CurrentTargetPlayerId!=0 && !director.CleanFeed);
        feed.alpha = director.CleanFeed || ReportUI.OverlayBlocked || (MiniMapCamera.Instance && MiniMapCamera.Instance.IsOverlayMode) ? 0 : 1;
        uint id = SpectatorManager.Instance.CurrentTargetPlayerId;
        if (previous == id && Time.unscaledTime < next) return;
        previous = id;
        next = Time.unscaledTime + .1f;
        var board = NetworkManager.Instance.CurrentScoreboard;
        int a = 0, b = 0;
        for (int i = 0; i < Seats.Length; i++)
        {
            var seat = Seats[i];
            bool up = seat.Alive;
            bool active = up && id == seat.actor.PlayerId;
            if (up) { if (i < 3) a++; else b++; }
            seat.row.alpha = up ? 1 : .62f;
            seat.focus.enabled = active;
            int hp = up && seat.vitals ? seat.vitals.CurrentHP : 0;
            seat.health.fillAmount = hp / (float)Mathf.Max(1, seat.vitals ? seat.vitals.MaxHP : 100);
            seat.hp.text = up ? hp.ToString() : "OUT";
            if (!seat.actor) continue;
            ScoreboardMemberData member = null;
            if (board != null)
                foreach (var row in board.members)
                    if (row.playerId == seat.actor.PlayerId) { member = row; break; }
            if (member != null) seat.stats.text = $"{member.kills} / {member.deaths} / {member.assists}     {member.credits:N0} C";
            if (!active) continue;
            stripe.color = colors[i/3];
            subject.text = $"{(i < 3 ? "A" : "B")}  {i+1}     {seat.actor.Nickname}";
            var hero = PickManager.Instance?.GetCharacterData(seat.actor.CharacterId);
            detail.text = SpectatorManager.Instance.IsDroneView ? "드론 시점" : hero?.characterName ?? "";
        }
        alive[0].text = $"생존   {a} / 3";
        alive[1].text = $"생존   {b} / 3";
        if (id == 0) { subject.text = "다음 라운드 대기"; detail.text = ""; }
        if (director.FreeView)
        {
            stripe.color=new Color32(102,231,216,255);
            subject.text="자유 카메라";
            detail.text="LIVE";
        }
        if(!string.IsNullOrEmpty(director.DirectorStatus)) detail.text=director.DirectorStatus;
        if(shortcuts)shortcuts.text=director.FreeView ?
            "WASD 이동   Q/E 높이   휠 줌   Ctrl+7–9 저장   7–9 불러오기   F 복귀   V 패널" :
            director.AutoFollow ? "자동 중계 중    G 해제    1–6 선수    Space 팀 전환    F 자유 시점    V 패널" :
            "1–6 선수    Space 팀 전환    좌우 클릭    G 자동 중계    F 자유 시점    V 패널";
    }
}
