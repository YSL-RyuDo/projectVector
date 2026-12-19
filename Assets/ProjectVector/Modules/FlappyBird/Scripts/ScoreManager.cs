using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance { get; private set; }

    private const string BestScoreKey = "FlappyShooter_BestScore";

    [Header("생존/거리 점수")]
    [SerializeField] private float scrollSpeed = 3f;      // 파이프 이동 속도와 동일하게
    [SerializeField] private float pointsPerUnit = 1f;

    [Header("처치 점수")]
    [SerializeField] private int enemyKillScore = 10;
    [SerializeField] private int obstacleDestroyScore = 5;
    [SerializeField] private int bossKillScore = 100;

    [Header("UI")]
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text bestText;
    [SerializeField] private GameObject startPanel;

    [Header("시작 연출")]
    [SerializeField] private float cameraStartHeight = 10f;   // 게임 위치보다 얼마나 위에서 시작할지
    [SerializeField] private float cameraMoveTime = 1.2f;

    public int Score => Mathf.FloorToInt(distance * pointsPerUnit) + bonusScore;
    public int BestScore { get; private set; }

    private float distance;
    private int bonusScore;
    private bool isPlaying;
    private bool isStarting;
    private Transform cam;
    private Vector3 camGamePos;
    private int lastScore = -1;

    private void Awake()
    {
        Instance = this;
        BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
        RefreshUI();
    }

    private void Start()
    {
        // 시작 전 대기
        Time.timeScale = 0f;
        if (startPanel) startPanel.SetActive(true);

        cam = Camera.main.transform;
        camGamePos = cam.position;
        cam.position = camGamePos + Vector3.up * cameraStartHeight;
    }

    private void Update()
    {
        if (!isPlaying)
        {
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                StartGame();
            return;
        }

        distance += scrollSpeed * PipeMove.SpeedMultiplier * Time.deltaTime;
        RefreshUI();
    }

    // Start 버튼 OnClick에 연결
    public void StartGame()
    {
        if (isPlaying || isStarting) return;
        StartCoroutine(StartRoutine());
    }

    // 패널 끄고 카메라 내려온 다음 시작
    private IEnumerator StartRoutine()
    {
        isStarting = true;
        if (startPanel) startPanel.SetActive(false);

        Vector3 from = cam.position;
        float t = 0f;

        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / cameraMoveTime;
            float ease = 1f - Mathf.Pow(1f - Mathf.Clamp01(t), 3f);
            cam.position = Vector3.Lerp(from, camGamePos, ease);
            yield return null;
        }

        cam.position = camGamePos;
        isStarting = false;
        isPlaying = true;
        Time.timeScale = 1f;
    }

    public void AddEnemyKill() => AddBonus(enemyKillScore);
    public void AddObstacleDestroy() => AddBonus(obstacleDestroyScore);
    public void AddBossKill() => AddBonus(bossKillScore);

    private void AddBonus(int amount)
    {
        if (!isPlaying) return;
        bonusScore += amount;
        RefreshUI();
    }

    // 게임오버 생기면 거기서 호출
    public void EndGame()
    {
        isPlaying = false;
        SaveBestScore();
    }

    // 점수 바뀔 때만 UI 갱신
    private void RefreshUI()
    {
        int s = Score;
        if (s == lastScore) return;
        lastScore = s;

        if (s > BestScore) BestScore = s;

        if (scoreText) scoreText.text = s.ToString();
        if (bestText) bestText.text = $"BEST {BestScore}";
    }

    private void SaveBestScore()
    {
        if (BestScore <= PlayerPrefs.GetInt(BestScoreKey, 0)) return;
        PlayerPrefs.SetInt(BestScoreKey, BestScore);
        PlayerPrefs.Save();
    }

    // 플레이 모드 종료, 씬 전환 시 저장
    private void OnDisable() => SaveBestScore();

    [ContextMenu("최고기록 초기화")]
    private void ResetBestScore()
    {
        PlayerPrefs.DeleteKey(BestScoreKey);
        BestScore = 0;
        lastScore = -1;
        RefreshUI();
    }
}