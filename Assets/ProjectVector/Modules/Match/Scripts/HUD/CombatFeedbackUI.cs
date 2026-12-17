using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CombatFeedbackUI : MonoBehaviour
{
    public static CombatFeedbackUI Instance { get; private set; }

    [Header("Spike Progress")]
    [SerializeField] private GameObject spikeProgressPanel;
    [SerializeField] private Slider spikeProgressSlider;
    [SerializeField] private TMP_Text spikeProgressText;

    [Header("Objective Notice")]
    [SerializeField] private GameObject objectiveNoticePanel;
    [SerializeField] private GameObject objectiveIcon;
    [SerializeField] private TMP_Text objectiveNoticeText;
    [SerializeField] private float objectiveNoticeDuration = 2f;

    private bool keepObjectiveIconVisible;

    public HudShapeGraphic resultVeil;
    [Header("Round Result")]
    [SerializeField] private GameObject roundResultPanel;
    [SerializeField] private TMP_Text resultTitleText;
    [SerializeField] private TMP_Text resultReasonText;
    [SerializeField] private TMP_Text resultScoreText;
    [SerializeField] private float roundResultDuration = 4f;

    [Header("Colors")]
    [SerializeField] private Color victoryColor = new Color(0.2f, 1f, 0.85f, 1f);
    [SerializeField] private Color defeatColor = new Color(1f, 0.25f, 0.25f, 1f);

    private Coroutine objectiveNoticeCoroutine;
    private Coroutine roundResultCoroutine;
    private bool roundResultPending;

    private void LateUpdate()
    {
        if (roundResultPanel == null) return;
        bool visible = roundResultPending &&
            (InGameScoreboardUI.Instance == null || !InGameScoreboardUI.Instance.IsOpen());
        if (roundResultPanel.activeSelf != visible) roundResultPanel.SetActive(visible);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        ResetAll();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void ShowSpikeProgress(string message, float progress)
    {
        if (spikeProgressPanel != null)
        {
            spikeProgressPanel.SetActive(true);
            spikeProgressPanel.transform.SetAsLastSibling();
        }

        if (spikeProgressText != null)
            spikeProgressText.text = message;

        if (spikeProgressSlider != null)
            spikeProgressSlider.value = Mathf.Clamp01(progress);
    }

    public void HideSpikeProgress()
    {
        if (spikeProgressSlider != null)
            spikeProgressSlider.value = 0f;

        if (spikeProgressPanel != null)
            spikeProgressPanel.SetActive(false);
    }

    public void ShowObjectiveNotice(string message, bool keepIcon)
    {
        if (objectiveNoticeCoroutine != null)
        {
            StopCoroutine(objectiveNoticeCoroutine);
            objectiveNoticeCoroutine = null;
        }

        keepObjectiveIconVisible = keepIcon;

        objectiveNoticeCoroutine = StartCoroutine(
            ShowObjectiveNoticeRoutine(message, keepIcon)
        );
    }

    private IEnumerator ShowObjectiveNoticeRoutine(string message, bool keepIcon)
    {
        if (objectiveNoticePanel != null)
        {
            objectiveNoticePanel.SetActive(true);
            objectiveNoticePanel.transform.SetAsLastSibling();
        }

        if (objectiveIcon != null)
            objectiveIcon.SetActive(keepIcon);

        if (objectiveNoticeText != null)
        {
            objectiveNoticeText.gameObject.SetActive(true);
            objectiveNoticeText.text = message;
        }

        yield return new WaitForSecondsRealtime(objectiveNoticeDuration);

        if (objectiveNoticeText != null)
            objectiveNoticeText.gameObject.SetActive(false);

        if (!keepObjectiveIconVisible)
        {
            if (objectiveIcon != null)
                objectiveIcon.SetActive(false);

            if (objectiveNoticePanel != null)
                objectiveNoticePanel.SetActive(false);
        }

        objectiveNoticeCoroutine = null;
    }

    public void ClearObjectiveState()
    {
        keepObjectiveIconVisible = false;

        if (objectiveNoticeCoroutine != null)
        {
            StopCoroutine(objectiveNoticeCoroutine);
            objectiveNoticeCoroutine = null;
        }

        if (objectiveIcon != null)
            objectiveIcon.SetActive(false);

        if (objectiveNoticeText != null)
        {
            objectiveNoticeText.text = string.Empty;
            objectiveNoticeText.gameObject.SetActive(false);
        }

        if (objectiveNoticePanel != null)
            objectiveNoticePanel.SetActive(false);
    }

    public void ShowRoundResult(
        byte localTeam,
        byte winnerTeam,
        RoundWinReason winReason,
        byte scoreA,
        byte scoreB)
    {
        if (roundResultCoroutine != null)
            StopCoroutine(roundResultCoroutine);

        roundResultCoroutine = StartCoroutine(
            ShowRoundResultRoutine(
                localTeam,
                winnerTeam,
                winReason,
                scoreA,
                scoreB
            )
        );
    }

    private IEnumerator ShowRoundResultRoutine(
        byte localTeam,
        byte winnerTeam,
        RoundWinReason winReason,
        byte scoreA,
        byte scoreB)
    {
        HideSpikeProgress();

        if (objectiveNoticePanel != null)
            objectiveNoticePanel.SetActive(false);

        bool observer = ClientMatchContext.IsObserver;
        bool teamKnown = !observer && (localTeam == 0 || localTeam == 1);
        bool victory = teamKnown && localTeam == winnerTeam;
        bool clutch = teamKnown && CombatMoments.Instance && roundResultPanel &&
            CombatMoments.Instance.Round(victory,roundResultPanel.transform,winReason==RoundWinReason.SURRENDER);
        bool ace=victory && CombatMoments.Instance && CombatMoments.Instance.Ace;

        if(resultVeil)
            resultVeil.color=!(observer ? winnerTeam==0 : victory) ? new Color(.21f,.075f,.12f,.93f) :
                ace || clutch ? new Color(.29f,.12f,.048f,.95f) : new Color(.025f,.19f,.25f,.94f);

        if (resultTitleText != null)
        {
            if (!teamKnown)
            {
                resultTitleText.text = observer ? (winnerTeam==0 ? "A팀 승리" : "B팀 승리") : "라운드 종료";
                resultTitleText.color = Color.white;
            }
            else if (victory)
            {
                resultTitleText.text = ace ? "에이스" : clutch ? "클러치 승리" : "라운드 승리";
                resultTitleText.color = ace || clutch ? new Color(1f,.79f,.36f) : victoryColor;
            }
            else
            {
                resultTitleText.text = "라운드 패배";
                resultTitleText.color = defeatColor;
            }
        }

        if (resultReasonText != null)
            resultReasonText.text = ace && clutch ? "클러치 승리  /  상대 전원 처치" : ace ? "상대 전원 처치" : GetRoundReasonText(winReason);

        if (resultScoreText != null)
        {
            byte ourScore;
            byte enemyScore;

            if (observer || localTeam == 0)
            {
                ourScore = scoreA;
                enemyScore = scoreB;
            }
            else if (localTeam == 1)
            {
                ourScore = scoreB;
                enemyScore = scoreA;
            }
            else
            {
                ourScore = scoreA;
                enemyScore = scoreB;
            }

            resultScoreText.text = $"{ourScore} : {enemyScore}";
        }

        roundResultPending = true;
        if (roundResultPanel != null)
        {
            roundResultPanel.SetActive(InGameScoreboardUI.Instance == null || !InGameScoreboardUI.Instance.IsOpen());
            roundResultPanel.transform.SetAsLastSibling();
        }

        yield return new WaitForSecondsRealtime(roundResultDuration);

        roundResultPending = false;
        if (roundResultPanel != null)
            roundResultPanel.SetActive(false);

        roundResultCoroutine = null;
    }

    private string GetRoundReasonText(RoundWinReason reason)
    {
        switch (reason)
        {
            case RoundWinReason.ATTACK_ELIMINATION:
                return "수비팀 전멸";

            case RoundWinReason.ATTACK_SPIKE_EXPLODE:
                return "AI 제어권 탈취 완료";

            case RoundWinReason.DEFENSE_ELIMINATION:
                return "공격팀 전멸";

            case RoundWinReason.DEFENSE_TIME_OUT:
                return "시간 초과";

            case RoundWinReason.SURRENDER: return "항복 투표 가결";
            case RoundWinReason.DEFENSE_SPIKE_DEFUSE:
                return "디바이스 접속 차단";

            default:
                return "라운드 종료";
        }
    }

    public void ResetAll()
    {
        CombatMoments.Instance?.ResetRound();
        roundResultPending = false;
        if (objectiveNoticeCoroutine != null)
        {
            StopCoroutine(objectiveNoticeCoroutine);
            objectiveNoticeCoroutine = null;
        }

        if (roundResultCoroutine != null)
        {
            StopCoroutine(roundResultCoroutine);
            roundResultCoroutine = null;
        }

        if (spikeProgressSlider != null)
            spikeProgressSlider.value = 0f;

        if (spikeProgressPanel != null)
            spikeProgressPanel.SetActive(false);

        ClearObjectiveState();

        if (roundResultPanel != null)
            roundResultPanel.SetActive(false);
    }
}
