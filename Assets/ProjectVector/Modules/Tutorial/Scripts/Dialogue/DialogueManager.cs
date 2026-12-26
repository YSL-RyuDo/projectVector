using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    // Inspector에서 직접 등록하는 캐릭터 정보
    [System.Serializable]
    public class CharacterEntry
    {
        public string characterName;      // CSV의 Speaker 이름과 일치
        public int characterId;           // 서버 캐릭터 ID (NetworkManager와 매핑)
        public Sprite icon;               // 캐릭터 아이콘 Sprite
        public DialogueData dialogueData; // 이 캐릭터의 DialogueData 에셋
    }

    [Header("캐릭터 설정")]
    [SerializeField] private CharacterEntry[] characters;   // 4명
    [SerializeField] private string myName = "학생";

    [Header("왼쪽 캐릭터 목록")]
    [SerializeField] private Transform characterListParent; // 캐릭터 버튼들의 부모
    [SerializeField] private GameObject characterButtonPrefab; // 기존 씬의 프리팹 참조 유지

    [Header("오른쪽 채팅창")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private RectTransform contentRect;    // Content (Vertical Layout Group)

    [Header("말풍선 프리팹")]
    [SerializeField] private GameObject leftBubblePrefab;  // 상대방 (좌)
    [SerializeField] private GameObject rightBubblePrefab; // 나 (우)

    [Header("선택지 패널")]
    [SerializeField] private GameObject choicePanel;
    [SerializeField] private Button choiceButton1;
    [SerializeField] private Button choiceButton2;
    [SerializeField] private Button choiceButton3;
    [SerializeField] private TMP_Text choiceText1;
    [SerializeField] private TMP_Text choiceText2;
    [SerializeField] private TMP_Text choiceText3;

    [Header("새 톡 알림 UI")]
    [SerializeField] private GameObject lobbyBadge;
    [SerializeField] private GameObject[] newBadges;

    [Header("설정")]
    [SerializeField] private float lineInterval = 1f;

    public static DialogueManager Instance;

    private sealed class CharacterState
    {
        public readonly List<GameObject> bubbles = new List<GameObject>();
        public DialogueProgress progress;
        public int unlocked;
        public int playedThrough = -1;
        public bool unread;
        public bool playing;
        public DialogueEntry pending;
    }

    private readonly Dictionary<CharacterEntry, CharacterState> states = new Dictionary<CharacterEntry, CharacterState>();
    private CharacterEntry currentCharacter;
    private string account;
    private bool panelOpen;
    private bool scrollPending;

    private static string CurrentAccount => NetworkManager.Instance == null ? "" : NetworkManager.Instance.MyUserId;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (account == null) BeginSession();
        for (int i = 0; i < characters.Length; i++)
        {
            var character = characters[i];
            if (character == null) continue;
            if (i >= characterListParent.childCount)
            {
                Debug.LogError($"[Dialogue] {character.characterName} 캐릭터 버튼이 씬에 없습니다.", this);
                continue;
            }
            var item = characterListParent.GetChild(i);
            item.Find("NameText").GetComponent<TMP_Text>().text = character.characterName;
            var icon = item.Find("IconImage").GetComponent<Image>();
            icon.sprite = character.icon;
            icon.gameObject.SetActive(character.icon != null);
            item.GetComponentInChildren<Button>(true).onClick.AddListener(() => SelectCharacter(character));
        }
        choiceButton1.onClick.AddListener(() => Choose(1));
        choiceButton2.onClick.AddListener(() => Choose(2));
        choiceButton3.onClick.AddListener(() => Choose(3));
    }

    // 로비 응답이 Start보다 먼저 도착해도 초기화 시 덮어쓰지 않는다.
    private void BeginSession()
    {
        StopAllCoroutines();
        scrollPending = panelOpen = false;
        foreach (var old in states.Values)
            foreach (var bubble in old.bubbles)
                if (bubble != null) Destroy(bubble);
        states.Clear();
        currentCharacter = null;
        account = CurrentAccount;
        choicePanel.SetActive(false);
        foreach (var character in characters)
        {
            if (character == null || character.dialogueData == null) continue;
            var progress = new DialogueProgress(account, character);
            states.Add(character, new CharacterState
            {
                progress = progress,
                unlocked = progress.OfflineLevel,
                unread = progress.HasUnread(progress.OfflineLevel)
            });
            if (currentCharacter == null) currentCharacter = character;
        }
        UpdateBadges();
    }

    public void OnRecvFavorLevels(Dictionary<int, int> levels)
    {
        if (account != CurrentAccount) BeginSession();
        foreach (var pair in states)
        {
            if (!levels.TryGetValue(pair.Key.characterId, out int level)) continue;
            var state = pair.Value;
            state.unlocked = Mathf.Clamp(level, 0, 5);
            state.unread = state.progress.HasUnread(state.unlocked);
        }
        UpdateBadges();
        PlayIfNeeded();
    }

    private void Update()
    {
        if (account != CurrentAccount) BeginSession();
        bool visible = characterListParent.gameObject.activeInHierarchy;
        if (visible == panelOpen) return;
        panelOpen = visible;
        if (visible) SelectCharacter(currentCharacter);
        else
        {
            choicePanel.SetActive(false);
            if (currentCharacter != null)
            {
                var state = states[currentCharacter];
                state.unread = state.progress.HasUnread(state.unlocked);
            }
            UpdateBadges();
        }
    }

    private bool IsViewing(CharacterEntry character) =>
        panelOpen && currentCharacter == character && characterListParent.gameObject.activeInHierarchy &&
        account == CurrentAccount;

    private void UpdateBadges()
    {
        bool any = false;
        for (int i = 0; i < characters.Length; i++)
        {
            var character = characters[i];
            bool show = character != null && states.TryGetValue(character, out var state) &&
                        state.unread && !IsViewing(character);
            if (i < newBadges.Length && newBadges[i] != null) newBadges[i].SetActive(show);
            any |= show;
        }
        if (lobbyBadge != null) lobbyBadge.SetActive(any);
    }

    public void SelectCharacter(CharacterEntry character)
    {
        if (character == null || !states.TryGetValue(character, out var state)) return;
        if (currentCharacter != null && currentCharacter != character)
        {
            var previous = states[currentCharacter];
            previous.unread = previous.progress.HasUnread(previous.unlocked);
            foreach (var bubble in previous.bubbles) bubble.SetActive(false);
        }
        currentCharacter = character;
        foreach (var bubble in state.bubbles) bubble.SetActive(true);
        ShowChoices(state.pending);
        UpdateBadges();
        PlayIfNeeded();
        RequestScroll();
    }

    private void PlayIfNeeded()
    {
        if (currentCharacter == null || !IsViewing(currentCharacter)) return;
        var state = states[currentCharacter];
        if (state.playing || state.playedThrough >= state.unlocked) return;
        StartCoroutine(Play(currentCharacter, state));
    }

    // 복원과 신규 재생 모두 같은 경로를 따라가며 이미 읽은 줄에만 대기 시간을 생략한다.
    private IEnumerator Play(CharacterEntry character, CharacterState state)
    {
        state.playing = true;
        var progress = state.progress;
        var delay = new WaitForSecondsRealtime(lineInterval);
        var visible = new WaitUntil(() => IsViewing(character));
        while (state.playedThrough < state.unlocked)
        {
            int level = state.playedThrough + 1;
            foreach (var block in progress.Route(level))
            {
                var last = block[block.Count - 1];
                int read = progress.ReadCount(last, block.Count);
                for (int i = 0; i < block.Count; i++)
                {
                    if (!IsViewing(character)) yield return visible;
                    var line = block[i];
                    AppendBubble(character, state, line.speaker, line.text);
                    if (i < read) continue;
                    progress.MarkRead(line.dialogueId, i + 1);
                    yield return delay;
                }

                if (!last.HasChoices) continue;
                if (!IsViewing(character)) yield return visible;
                var selected = progress.Selected(last);
                bool restored = selected != null;
                if (!restored)
                {
                    state.pending = last;
                    ShowChoices(last);
                    yield return new WaitUntil(() => state.pending == null && IsViewing(character));
                    selected = progress.Selected(last);
                }
                AppendBubble(character, state, myName, selected.text);
                if (!restored) yield return delay;
            }
            state.playedThrough = level;
        }
        state.playing = false;
        state.unread = false;
        UpdateBadges();
    }

    private void ShowChoices(DialogueEntry entry)
    {
        choicePanel.SetActive(entry != null);
        if (entry == null) return;
        SetupChoice(choiceButton1, choiceText1, entry.choice1);
        SetupChoice(choiceButton2, choiceText2, entry.choice2);
        SetupChoice(choiceButton3, choiceText3, entry.choice3);
    }

    private static void SetupChoice(Button button, TMP_Text label, DialogueChoice choice)
    {
        bool valid = !string.IsNullOrEmpty(choice?.text);
        button.gameObject.SetActive(valid);
        if (valid) label.text = choice.text;
    }

    private void Choose(int index)
    {
        if (currentCharacter == null || !IsViewing(currentCharacter)) return;
        var state = states[currentCharacter];
        var entry = state.pending;
        if (entry == null) return;
        var choice = index == 1 ? entry.choice1 : index == 2 ? entry.choice2 : entry.choice3;
        if (string.IsNullOrEmpty(choice?.nextDialogueId)) return;
        state.progress.Select(entry.dialogueId, choice.nextDialogueId);
        state.pending = null;
        choicePanel.SetActive(false);
    }

    private void AppendBubble(CharacterEntry character, CharacterState state, string speaker, string text)
    {
        var bubble = CreateBubbleObject(character, speaker, text);
        if (bubble == null) return;
        state.bubbles.Add(bubble);
        RequestScroll();
    }

    private void RequestScroll()
    {
        if (scrollPending) return;
        scrollPending = true;
        StartCoroutine(ScrollToBottom());
    }

    private IEnumerator ScrollToBottom()
    {
        yield return new WaitForEndOfFrame();
        scrollPending = false;
        scrollRect.verticalNormalizedPosition = 0f;
    }

    private GameObject CreateBubbleObject(CharacterEntry character, string speaker, string text)
    {
        bool isMine = speaker == myName;
        GameObject prefab = isMine ? rightBubblePrefab : leftBubblePrefab;
        if (prefab == null) return null;

        GameObject bubble = Instantiate(prefab, contentRect);

        TMP_Text[] texts = bubble.GetComponentsInChildren<TMP_Text>(true);
        foreach (var t in texts)
        {
            string n = t.gameObject.name.ToLower();
            if (n.Contains("name") || n.Contains("speaker"))
                t.text = speaker;
            else
                t.text = text;
        }

        if (!isMine)
        {
            Image[] images = bubble.GetComponentsInChildren<Image>(true);
            foreach (var img in images)
            {
                if (img.gameObject.name.ToLower().Contains("icon"))
                {
                    img.sprite = character.icon != null ? character.icon : null;
                    img.gameObject.SetActive(character.icon != null);
                    break;
                }
            }
        }

        return bubble;
    }
}

// 유저 ID가 없던 기존 기록은 소유자를 확인할 수 없어 오프라인에서만 읽는다.
internal sealed class DialogueProgress
{
    private readonly DialogueGraph graph;
    private readonly string prefix;
    private readonly string legacy;
    private readonly HashSet<string> legacyResults;
    public int OfflineLevel { get; }

    public DialogueProgress(string account, DialogueManager.CharacterEntry character)
    {
        graph = character.dialogueData.Graph;
        bool offline = string.IsNullOrEmpty(account);
        var user = offline ? "offline" : "user." + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(account));
        prefix = $"DM_v2.{user}.{character.characterId}.";
        if (offline)
        {
            legacy = "DM_seen_" + character.characterName + "_";
            OfflineLevel = Mathf.Clamp(PlayerPrefs.GetInt("DM_favor_" + character.characterName, 0), 0, 5);
            // 구버전은 결과 블록을 읽은 후 질문 ID만 완료 처리했다.
            legacyResults = new HashSet<string>();
            foreach (var entry in character.dialogueData.entries)
            {
                if (entry == null || !entry.HasChoices || PlayerPrefs.GetInt(legacy + entry.dialogueId, 0) != 1)
                    continue;
                string target = PlayerPrefs.GetString(legacy + "choice_" + entry.dialogueId, "");
                if (entry.FindChoice(target) != null) legacyResults.Add(target);
            }
        }
    }

    public void MarkRead(string id, int count)
    {
        PlayerPrefs.SetInt(prefix + "read." + id, count);
        PlayerPrefs.Save();
    }

    public void Select(string id, string next)
    {
        PlayerPrefs.SetString(prefix + "choice." + id, next);
        PlayerPrefs.Save();
    }

    public DialogueChoice Selected(DialogueEntry entry)
    {
        string target = PlayerPrefs.GetString(prefix + "choice." + entry.dialogueId, "");
        if (legacy != null && target.Length == 0)
            target = PlayerPrefs.GetString(legacy + "choice_" + entry.dialogueId, "");
        return entry.FindChoice(target);
    }

    public int ReadCount(DialogueEntry last, int count)
    {
        string id = last.dialogueId;
        if (legacy != null && (legacyResults.Contains(id) || PlayerPrefs.GetInt(legacy + id, 0) == 1)) return count;
        return PlayerPrefs.GetInt(prefix + "read." + id, 0);
    }

    public IEnumerable<IReadOnlyList<DialogueEntry>> Route(int level)
    {
        var ids = graph.Ids(level);
        if (ids.Count == 0) yield break;
        var visited = new HashSet<string>();
        string id = ids[0];
        while (!string.IsNullOrEmpty(id) && visited.Add(id))
        {
            var lines = graph.Lines(id);
            if (lines.Count == 0 || lines[0].favorLevel != level) yield break;
            yield return lines;
            var last = lines[lines.Count - 1];
            id = last.HasChoices ? Selected(last)?.nextDialogueId : graph.Next(id);
        }
    }

    public bool HasUnread(int unlocked)
    {
        for (int level = 0; level <= unlocked; level++)
        {
            foreach (var block in Route(level))
            {
                var last = block[block.Count - 1];
                if (ReadCount(last, block.Count) < block.Count || (last.HasChoices && Selected(last) == null))
                    return true;
            }
        }
        return false;
    }
}
