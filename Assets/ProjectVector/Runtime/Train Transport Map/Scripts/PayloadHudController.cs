using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 화물 열차 운송 모드의 인게임 HUD, 타이머, 진행도 바, 결과 패널을 제어합니다.
/// </summary>
public class PayloadHudController : MonoBehaviour
{
    private enum MatchPhase
    {
        Prep,
        Playing,
        Overtime,
        Finished
    }

    [Header("Train Reference")]
    [SerializeField] private PayloadTrainController trainController;

    [Header("Match Rules (Seconds)")]
    [SerializeField] private float prepDuration = 10f;
    [SerializeField] private float matchDuration = 900f;
    [SerializeField] private float overtimeLossGrace = 5f;
    [SerializeField] private float announcementDuration = 3f;

    [Header("Top Timer HUD")]
    [SerializeField] private TMP_Text phaseLabelText;
    [SerializeField] private TMP_Text timerText;

    [Header("Team Progress HUD")]
    [SerializeField] private TMP_Text teamAProgressText;
    [SerializeField] private TMP_Text teamBProgressText;

    [Header("Payload Track Bar")]
    [SerializeField] private float trackHalfWidth = 438f;
    [SerializeField] private RectTransform trainMarker;
    [SerializeField] private RectTransform teamAFill;
    [SerializeField] private RectTransform teamBFill;

    [Header("Train Status Badge")]
    [SerializeField] private TMP_Text trainStatusText;
    [SerializeField] private Image statusAccentImage;

    [Header("Announcements & Overtime")]
    [SerializeField] private TMP_Text phaseAnnouncementText;
    [SerializeField] private GameObject overtimeBanner;
    [SerializeField] private RectTransform overtimeTimerBar;
    [SerializeField] private float overtimeBarMaxWidth = 300f;

    [Header("Prep & Result Panels")]
    [SerializeField] private GameObject prepCountdownPanel;
    [SerializeField] private TMP_Text prepCountdownText;
    [SerializeField] private GameObject matchResultPanel;
    [SerializeField] private TMP_Text resultTitleText;
    [SerializeField] private TMP_Text resultReasonText;
    [SerializeField] private TMP_Text resultDetailText;

    [SerializeField] private FreightFinishGraphic finishGraphic;
    [SerializeField] private GameObject liveHud;
    [SerializeField] private TMP_Text overtimeHint;
    public bool InOvertime => phase==MatchPhase.Overtime;
    public bool Finished => phase==MatchPhase.Finished;
    public float Remaining => phaseTimer;
    public float BestA => bestTeamAProgress;
    public float BestB => bestTeamBProgress;
    private bool playedExtraTime;

    private static readonly Color CyanColor = new Color(0.431f, 0.816f, 0.855f, 1f);
    private static readonly Color RedColor = new Color(0.902f, 0.490f, 0.463f, 1f);
    private static readonly Color AmberColor = new Color(0.965f, 0.820f, 0.435f, 1f);
    private static readonly Color NeutralColor = new Color(0.770f, 0.830f, 0.890f, 1f);

    private MatchPhase phase = MatchPhase.Prep;
    private float phaseTimer;
    private float overtimeGraceTimer;
    private float announcementTimer;
    private float bestTeamAProgress; // A팀이 기록한 최대 호송 비율 (0~1)
    private float bestTeamBProgress; // B팀이 기록한 최대 호송 비율 (0~1)
    private PayloadTrainController.PushState lastTrainState = PayloadTrainController.PushState.Idle;

    private void Start()
    {
        if (trainController == null)
        {
            trainController = FindFirstObjectByType<PayloadTrainController>();
        }

        if(sequence!=0)return;
        phase = prepDuration > 0f ? MatchPhase.Prep : MatchPhase.Playing;
        phaseTimer = prepDuration > 0f ? prepDuration : matchDuration;
        overtimeGraceTimer = overtimeLossGrace;

        SetActiveSafe(prepCountdownPanel, !trainController.Online && phase == MatchPhase.Prep);
        SetActiveSafe(overtimeBanner, false);
        SetActiveSafe(matchResultPanel, false);
        SetTextSafe(phaseAnnouncementText, string.Empty);

        RefreshTrainVisuals();
        RefreshTimerVisuals();
    }

    public GameObject[] pickups;
    public byte BoostedSlots { get; private set; }
    uint sequence;
    float onlineFraction=.5f;
    uint lastHidden;

    public void Receive(uint revision,float fraction,float remaining,float bestA,float bestB,byte stage,byte motion,byte winner,uint hidden,byte boosted)
    {
        if(!trainController || !trainController.Online || revision<=sequence || stage>3 || motion>5 ||
            !(fraction>=0 && fraction<=1 && remaining>=0 && remaining<=900 && bestA>=0 && bestA<=1 && bestB>=0 && bestB<=1))return;
        sequence=revision;
        onlineFraction=fraction;
        BoostedSlots=boosted;
        if(lastHidden!=hidden && pickups!=null)
        {
            for(int i=0;i<pickups.Length;i++)
                if(pickups[i])pickups[i].SetActive((hidden&(1u<<i))==0);
            lastHidden=hidden;
        }
        var previous=phase;
        phase=(MatchPhase)stage;
        phaseTimer=remaining;
        bestTeamAProgress=bestA; bestTeamBProgress=bestB;
        trainController.ReceivePosition(fraction,(PayloadTrainController.PushState)motion);
        SetActiveSafe(prepCountdownPanel,phase==MatchPhase.Prep);
        SetActiveSafe(overtimeBanner,phase==MatchPhase.Overtime);
        if(phase==MatchPhase.Prep)SetTextSafe(prepCountdownText,Mathf.CeilToInt(remaining).ToString());
        if(phase==MatchPhase.Overtime && overtimeTimerBar)
            overtimeTimerBar.sizeDelta=new Vector2(overtimeBarMaxWidth*Mathf.Clamp01(remaining/overtimeLossGrace),overtimeTimerBar.sizeDelta.y);
        if(phase==MatchPhase.Overtime)
        {
            playedExtraTime=true;
            if(previous!=phase)SetTextSafe(phaseAnnouncementText,string.Empty);
            SetTextSafe(overtimeHint,remaining<overtimeLossGrace
                ? $"재진입까지   {Mathf.Ceil(remaining*10)*.1f:0.0}초"
                : motion==(byte)PayloadTrainController.PushState.Contested ? "열차 경합 중" : "열차 호송 중");
        }
        if(phase==MatchPhase.Finished)
        {
            SetTextSafe(phaseAnnouncementText,string.Empty);
            RefreshTrainVisuals();
            FinishMatch(winner==0?"A팀 승리":winner==1?"B팀 승리":"무승부",
                motion>=4?"거점 도달 승리":winner==255?"동일 거리 종료":"거리 판정 승리");
            RoundManager.Instance?.OnServerGameOver(winner==0);
        }
        RefreshTimerVisuals();
    }

    private void Update()
    {
        if (phase == MatchPhase.Finished)
            return;

        UpdateAnnouncementTimer();
        RefreshTrainVisuals();
        if(trainController && trainController.Online)return;

        // 열차가 양 팀 거점에 도달했는지 확인하여 즉시 승리 판정
        if (trainController != null)
        {
            if (trainController.State == PayloadTrainController.PushState.ReachedB)
            {
                FinishMatch("A팀 승리", "거점 도달 승리");
                return;
            }
            if (trainController.State == PayloadTrainController.PushState.ReachedA)
            {
                FinishMatch("B팀 승리", "거점 도달 승리");
                return;
            }
        }

        UpdateMatchPhase();
        RefreshTimerVisuals();
    }

    // 현재 경기 단계(입장 대기 -> 정규 플레이 -> 오버타임)별 타이머 감소 및 전환 처리
    private void UpdateMatchPhase()
    {
        switch (phase)
        {
            case MatchPhase.Prep:
                phaseTimer -= Time.deltaTime;
                if (prepCountdownText != null)
                {
                    int sec = Mathf.CeilToInt(Mathf.Max(0f, phaseTimer));
                    prepCountdownText.text = sec.ToString();
                }

                if (phaseTimer <= 0f)
                {
                    phase = MatchPhase.Playing;
                    phaseTimer = matchDuration;
                    SetActiveSafe(prepCountdownPanel, false);
                    ShowAnnouncement("스폰 문 개방! 정규 플레이 시작");
                }
                break;

            case MatchPhase.Playing:
                phaseTimer = Mathf.Max(0f, phaseTimer - Time.deltaTime);
                if (phaseTimer <= 0f)
                {
                    if (ShouldTriggerOvertime())
                    {
                        phase = MatchPhase.Overtime;
                        overtimeGraceTimer = overtimeLossGrace;
                        SetActiveSafe(overtimeBanner, true);
                        playedExtraTime=true;
                    }
                    else
                    {
                        ResolveByDistance();
                    }
                }
                break;

            case MatchPhase.Overtime:
                if (IsTrailingTeamActiveOnTrain())
                {
                    overtimeGraceTimer = overtimeLossGrace;
                }
                else
                {
                    overtimeGraceTimer = Mathf.Max(0f, overtimeGraceTimer - Time.deltaTime);
                    if (overtimeGraceTimer <= 0f)
                    {
                        SetActiveSafe(overtimeBanner, false);
                        ResolveByDistance();
                        return;
                    }
                }

                if (overtimeTimerBar != null)
                {
                    float ratio = overtimeLossGrace > 0f ? Mathf.Clamp01(overtimeGraceTimer / overtimeLossGrace) : 0f;
                    Vector2 size = overtimeTimerBar.sizeDelta;
                    size.x = overtimeBarMaxWidth * ratio;
                    overtimeTimerBar.sizeDelta = size;
                }
                break;
        }
    }

    // 열차 진행 위치와 상태에 따라 상단 진행도 바, 마커, 팀별 퍼센트 갱신
    private void RefreshTrainVisuals()
    {
        if (trainController == null)
            return;

        float denom = trainController.StopDistanceB - trainController.StopDistanceA;
        float normalized = Mathf.Abs(denom) > 0.001f
            ? Mathf.Clamp01((trainController.Progress - trainController.StopDistanceA) / denom)
            : 0.5f;

        if(trainController.Online) normalized=onlineFraction;
        float teamAProgress = Mathf.Clamp01((normalized - 0.5f) * 2f);
        float teamBProgress = Mathf.Clamp01((0.5f - normalized) * 2f);

        if (!trainController.Online && teamAProgress > bestTeamAProgress) bestTeamAProgress = teamAProgress;
        if (!trainController.Online && teamBProgress > bestTeamBProgress) bestTeamBProgress = teamBProgress;

        SetTextSafe(teamAProgressText, $"{Mathf.RoundToInt(teamAProgress * 100f)}%");
        SetTextSafe(teamBProgressText, $"{Mathf.RoundToInt(teamBProgress * 100f)}%");

        float markerX = Mathf.Lerp(-trackHalfWidth, trackHalfWidth, normalized);
        if (trainMarker != null)
        {
            Vector2 pos = trainMarker.anchoredPosition;
            pos.x = markerX;
            trainMarker.anchoredPosition = pos;
        }

        if (teamAFill != null)
        {
            float width = Mathf.Max(0f, markerX);
            teamAFill.anchoredPosition = new Vector2(width * 0.5f, teamAFill.anchoredPosition.y);
            teamAFill.sizeDelta = new Vector2(width, teamAFill.sizeDelta.y);
        }

        if (teamBFill != null)
        {
            float width = Mathf.Max(0f, -markerX);
            teamBFill.anchoredPosition = new Vector2(-width * 0.5f, teamBFill.anchoredPosition.y);
            teamBFill.sizeDelta = new Vector2(width, teamBFill.sizeDelta.y);
        }

        PayloadTrainController.PushState state = trainController.State;
        if (state != lastTrainState)
        {
            lastTrainState = state;
        }

        UpdateStatusBadge(state);
    }

    private void UpdateStatusBadge(PayloadTrainController.PushState state)
    {
        string text;
        Color accent;

        switch (state)
        {
            case PayloadTrainController.PushState.MovingToB:
                text = "A팀 호송 중 ▶";
                accent = CyanColor;
                break;
            case PayloadTrainController.PushState.MovingToA:
                text = "◀ B팀 호송 중";
                accent = RedColor;
                break;
            case PayloadTrainController.PushState.Contested:
                text = "경합 중 (정지)";
                accent = AmberColor;
                break;
            case PayloadTrainController.PushState.ReachedB:
                text = "A팀 거점 도달!";
                accent = CyanColor;
                break;
            case PayloadTrainController.PushState.ReachedA:
                text = "B팀 거점 도달!";
                accent = RedColor;
                break;
            default:
                text = "열차 대기 중";
                accent = NeutralColor;
                break;
        }

        SetTextSafe(trainStatusText, text);
        if (statusAccentImage != null)
        {
            statusAccentImage.color = accent;
        }
    }

    private void RefreshTimerVisuals()
    {
        switch (phase)
        {
            case MatchPhase.Prep:
                SetTextSafe(phaseLabelText, trainController.Online ? "구매 단계" : "입장 준비 대기");
                SetTextSafe(timerText, FormatTime(trainController.Online ? phaseTimer : matchDuration));
                break;
            case MatchPhase.Playing:
                SetTextSafe(phaseLabelText, trainController.Online ? "열차 호송" : "정규 플레이");
                SetTextSafe(timerText, FormatTime(phaseTimer));
                break;
            case MatchPhase.Overtime:
                SetTextSafe(phaseLabelText, "연장전");
                SetTextSafe(timerText, trainController.Online ? FormatTime(phaseTimer) : "00 : 00");
                break;
            case MatchPhase.Finished:
                SetTextSafe(phaseLabelText, "경기 종료");
                SetTextSafe(timerText, "00 : 00");
                break;
        }
    }

    private bool ShouldTriggerOvertime()
    {
        return IsTrailingTeamActiveOnTrain();
    }

    private bool IsTrailingTeamActiveOnTrain()
    {
        if (trainController == null)
            return false;

        PayloadTrainController.PushState state = trainController.State;
        if (state == PayloadTrainController.PushState.Contested)
            return true;

        return bestTeamAProgress > bestTeamBProgress && state == PayloadTrainController.PushState.MovingToA
            || bestTeamBProgress > bestTeamAProgress && state == PayloadTrainController.PushState.MovingToB;
    }

    private void ResolveByDistance()
    {
        if (bestTeamAProgress > bestTeamBProgress + 0.001f)
        {
            FinishMatch("A팀 승리", "거리 판정 승리");
        }
        else if (bestTeamBProgress > bestTeamAProgress + 0.001f)
        {
            FinishMatch("B팀 승리", "거리 판정 승리");
        }
        else
        {
            FinishMatch("무승부", "동일 거리 종료");
        }
    }

    // 경기 종료 처리 및 결과 패널 표시
    private void FinishMatch(string title, string reason)
    {
        phase = MatchPhase.Finished;
        SetActiveSafe(overtimeBanner, false);
        SetActiveSafe(prepCountdownPanel, false);
        SetActiveSafe(liveHud,false);
        if(InGameUIManager.Instance)InGameUIManager.Instance.SetCrosshairVisible(false);
        SetActiveSafe(matchResultPanel, true);

        SetTextSafe(resultTitleText, title);
        if(!finishGraphic)
        {
            SetTextSafe(resultReasonText,reason);
            SetTextSafe(resultDetailText,$"A팀 {bestTeamAProgress:P0}   /   B팀 {bestTeamBProgress:P0}");
            return;
        }
        string method=reason.StartsWith("거점") ? "거점 도달" : reason.StartsWith("동일") ? "동일 거리" : "거리 판정";
        SetTextSafe(resultReasonText,(playedExtraTime ? "연장전" : "열차 호송")+"    /    "+method);
        SetTextSafe(resultDetailText,"최대 호송률");
        Color tint=title.StartsWith("A") ? new Color32(98,224,255,255) :
            title.StartsWith("B") ? new Color32(255,128,115,255) : NeutralColor;
        resultReasonText.color=tint;
        finishGraphic.Present(bestTeamAProgress,bestTeamBProgress,tint);
    }

    private void ShowAnnouncement(string message)
    {
        SetTextSafe(phaseAnnouncementText, message);
        announcementTimer = announcementDuration;
    }

    private void UpdateAnnouncementTimer()
    {
        if (announcementTimer <= 0f)
            return;

        announcementTimer -= Time.deltaTime;
        if (announcementTimer <= 0f)
        {
            SetTextSafe(phaseAnnouncementText, string.Empty);
        }
    }

    private static string FormatTime(float seconds)
    {
        int total = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        int min = total / 60;
        int sec = total % 60;
        return $"{min:00} : {sec:00}";
    }

    private static void SetTextSafe(TMP_Text label, string value)
    {
        if (label != null) label.text = value;
    }

    private static void SetActiveSafe(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }
}
