using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GamePanelController : MonoBehaviour
{
    [Header("Temp Game Room")]
    [SerializeField] private GameObject tempGameRoomPanel;
    [SerializeField] private TempGamePlayerSlotUI[] tempGamePlayerSlots;
    [SerializeField] private Sprite[] tempRoomIconSprites;
    [SerializeField] private Sprite[] tempRoomBorderSprites;
    [SerializeField] private Sprite[] tempRoomRankSprites;

    [Header("Room List")]
    [SerializeField] private GameObject roomListPanel;
    [SerializeField] private Transform roomListContent;
    [SerializeField] private GameObject roomSlotPrefab;
    [SerializeField] private Button roomRefreshButton;

    [Header("Room Panel")]
    [SerializeField] private RoomPanelUI roomPanelUI;

    [Header("Game Mode Buttons")]
    [SerializeField] private Button normalGameButton;
    [SerializeField] private NormalModeMenu normalModeMenu;
    [SerializeField] private Button rankGameButton;
    [SerializeField] private Button customRoomButton;

    [Header("Room Slot Admin Menu")]
    [SerializeField] private GameObject slotAdminMenuPanel;
    [SerializeField] private TMP_Text slotAdminTargetText;
    [SerializeField] private Button transferLeaderButton;
    [SerializeField] private Button kickButton;

    [Header("Room Slot Swap Popup")]
    [SerializeField] private GameObject slotSwapRequestPanel;
    [SerializeField] private TMP_Text slotSwapRequestText;
    [SerializeField] private Button slotSwapAcceptButton;
    [SerializeField] private Button slotSwapRejectButton;

    [Header("Room Message")]
    [SerializeField] private GameObject roomMessagePanel;
    [SerializeField] private TMP_Text roomMessageText;
    [SerializeField] private float roomMessageDuration = 2.0f;

    [Header("Slot Change Confirm Popup")]
    [SerializeField] private GameObject slotChangeConfirmPanel;
    [SerializeField] private TMP_Text slotChangeConfirmText;
    [SerializeField] private Button slotChangeConfirmButton;
    [SerializeField] private Button slotChangeCancelButton;

    [Header("Game UI Root")]
    [SerializeField] private GameObject gamePanel;

    [Header("Matchmaking")]
    [SerializeField] private Button matchmakingStartButton;
    [SerializeField] private TMP_Text matchmakingStartButtonText;

    [SerializeField] private Color unselectedModeButtonColor = new Color(0.8f, 0.8f, 0.8f, 1f);
    [SerializeField] private Color selectedModeButtonColor = new Color(0.75f, 1f, 0.35f, 1f);

    private readonly List<GameObject> roomSlotObjects = new();

    private RoomSlotTeam pendingSlotChangeTeam;
    private byte pendingSlotChangeIndex;

    private Coroutine roomMessageCoroutine;

    private uint pendingSwapRequesterPlayerId = 0;
    private uint selectedAdminTargetPlayerId = 0;
    private string selectedAdminTargetNickname = "";

    private RoomStateData currentRoomState;
    private ProfilePanelController _profilePanelController;

    private enum AfterRoomLeaveAction
    {
        OpenRoomList,
        EnterNormal,
        EnterDeathmatch,
        EnterRank,
        EnterTrain
    }

    private enum GamePanelView
    {
        None,
        RoomList,
        TempGameRoom,
        RoomPanel
    }

    private enum GameMode
    {
        None,
        Normal,
        Deathmatch,
        Rank,
        Custom,
        Train
    }

    private AfterRoomLeaveAction afterRoomLeaveAction = AfterRoomLeaveAction.OpenRoomList;

    private GamePanelView currentGamePanelView = GamePanelView.None;
    private GameMode currentGameMode = GameMode.Normal;
    private GameMode pendingPartyModeAfterLeave = GameMode.None;
    private bool waitingForPartyQueueCancel;
    private GameMode previousModeBeforeCustom = GameMode.Normal;

    static GameMode FromQueue(int value) => value switch
    {
        1 => GameMode.Rank, 3 => GameMode.Deathmatch, 4 => GameMode.Train, _ => GameMode.Normal
    };
    static byte QueueId(GameMode value) => value switch
    {
        GameMode.Rank => 1, GameMode.Deathmatch => 3, GameMode.Train => 4, _ => 0
    };
    public byte SelectedQueueId => QueueId(currentGameMode);
    public bool IsDeathmatchSelected => currentGameMode==GameMode.Deathmatch;
    public static bool IsMatchmakingActive { get; private set; }

    private bool isMatchmakingQueued;
    private float matchmakingStartedRealtime;
    private bool isMatchmakingCancelConfirmation;
    private bool hasPendingModeAfterMatchmakingCancel;
    private GameMode pendingModeAfterMatchmakingCancel = GameMode.None;

    private void Start()
    {
        NetworkManager.Instance.SetGamePanelController(this);
        _profilePanelController = GetComponent<ProfilePanelController>();
        ClearMatchmakingState();

        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(false);

        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (gamePanel != null)
            gamePanel.SetActive(false);



        if (slotSwapRequestPanel != null)
            slotSwapRequestPanel.SetActive(false);



        if (roomMessagePanel != null)
            roomMessagePanel.SetActive(false);

        if (roomPanelUI != null)
        {
            roomPanelUI.HideRoom();
            roomPanelUI.OnConfirmLeave = OnConfirmRoomLeave;
            roomPanelUI.OnGameStartClicked = OnClickRoomGameStart;
            roomPanelUI.OnMapSelected = OnSelectRoomMap;
            roomPanelUI.OnSlotClicked = OnClickRoomSlot;
            roomPanelUI.OnSlotRightClicked = OnRightClickRoomSlot;
        }

        if (slotSwapAcceptButton != null)
        {
            slotSwapAcceptButton.onClick.RemoveAllListeners();
            slotSwapAcceptButton.onClick.AddListener(OnClickAcceptSlotSwap);
        }

        if (slotSwapRejectButton != null)
        {
            slotSwapRejectButton.onClick.RemoveAllListeners();
            slotSwapRejectButton.onClick.AddListener(OnClickRejectSlotSwap);
        }

        if (slotChangeConfirmPanel != null)
            slotChangeConfirmPanel.SetActive(false);

        if (slotChangeConfirmButton != null)
        {
            slotChangeConfirmButton.onClick.RemoveAllListeners();
            slotChangeConfirmButton.onClick.AddListener(OnClickConfirmSlotChange);
        }

        if (slotChangeCancelButton != null)
        {
            slotChangeCancelButton.onClick.RemoveAllListeners();
            slotChangeCancelButton.onClick.AddListener(OnClickCancelSlotChange);
        }

        if (slotAdminMenuPanel != null)
            slotAdminMenuPanel.SetActive(false);

        if (transferLeaderButton != null)
        {
            transferLeaderButton.onClick.RemoveAllListeners();
            transferLeaderButton.onClick.AddListener(OnClickTransferLeader);
        }

        if (kickButton != null)
        {
            kickButton.onClick.RemoveAllListeners();
            kickButton.onClick.AddListener(OnClickKickMember);
        }

        if (roomRefreshButton != null)
        {
            roomRefreshButton.onClick.RemoveAllListeners();
            roomRefreshButton.onClick.AddListener(
                OnClickRefreshRoomList
            );
        }
        else
        {
            Debug.LogWarning(
                "[ROOM LIST] 방 조회 버튼이 연결되지 않았습니다."
            );
        }

        HideAllTempGameSlots();

        bool returningFromResult =
            NetworkManager.Instance.HasPendingReturnRoom;

        if (returningFromResult)
        {
            SelectGameMode(GameMode.Custom);

            uint roomId =
                NetworkManager.Instance.PendingReturnRoomId;

            NetworkManager.Instance.ClearPendingReturnRoom();

            // 결과 화면에서 돌아올 때는 게임 메뉴 상태를 유지한다.
            GetComponent<NavigationPanelController>().SelectLobbyMainMenu(LobbyMainMenu.Game);

            NetworkManager.Instance.SendRoomStateRequest(roomId);

            Debug.Log(
                $"[LOBBY RETURN FROM RESULT] " +
                $"request room state. roomId={roomId}"
            );
        }
        else if (NetworkManager.Instance.ReturningToParty)
        {
            NetworkManager.Instance.ReturningToParty = false;
            SelectGameMode(FromQueue(NetworkManager.Instance.LastMatchmakingMode));
            OpenPartyLobby();
        }
        else
        {
            SelectGameMode(GameMode.Normal);

            // 최초 로비 입장 시 로비 버튼만 선택 이미지로 표시한다.
            GetComponent<NavigationPanelController>().SelectLobbyMainMenu(LobbyMainMenu.Lobby);
        }
    }

    private void Update()
    {
        UpdateMatchmakingButtonText();

        //if (roomPanelUI != null && roomPanelUI.IsRoomOpen())
        //{
        //    if (roomPanelUI.IsLeaveConfirmOpen())
        //    {
        //        roomPanelUI.HideLeaveConfirmPanel();
        //    }
        //    else
        //    {
        //        afterRoomLeaveAction = AfterRoomLeaveAction.OpenRoomList;
        //        roomPanelUI.ShowLeaveConfirmPanel();
        //    }

        //    return;
        //}
    }

    private void HideAllTempGameSlots()
    {
        if (tempGamePlayerSlots == null)
            return;

        for (int i = 0; i < tempGamePlayerSlots.Length; i++)
        {
            if (tempGamePlayerSlots[i] != null)
                tempGamePlayerSlots[i].Hide();
        }
    }

    private void ShowGamePanel()
    {
        if (gamePanel == null)
            return;

        // 서버 응답이 늦게 도착해도 다른 메인 메뉴 위에 게임 패널을 강제로 띄우지 않는다.
        gamePanel.SetActive(GetComponent<NavigationPanelController>().currentLobbyMainMenu == LobbyMainMenu.Game);
    }

    private void HideGamePanel()
    {
        if (gamePanel != null)
            gamePanel.SetActive(false);
    }

    private void HideAllGameSubPanels()
    {
        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(false);

        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();
    }

    private void ShowRoomListPanel()
    {
        ShowGamePanel();

        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(false);

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();

        HideAllTempGameSlots();

        if (roomListPanel != null)
            roomListPanel.SetActive(true);

        currentGamePanelView = GamePanelView.RoomList;
    }

    private void ShowTempGameRoomPanel()
    {
        ShowGamePanel();

        NetworkManager.Instance?.SetReadyRoomChatContext();

        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();

        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(true);

        currentGamePanelView = GamePanelView.TempGameRoom;
    }

    private void ShowTempGameRoomPanelOnly()
    {
        ShowGamePanel();

        NetworkManager.Instance?.SetReadyRoomChatContext();

        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();

        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(true);

        currentGamePanelView = GamePanelView.TempGameRoom;
    }

    private void FillLocalTempGameSlot0()
    {
        if (tempGamePlayerSlots == null || tempGamePlayerSlots.Length == 0)
            return;

        TempGamePlayerSlotUI slot0 = tempGamePlayerSlots[0];
        if (slot0 == null)
            return;

        Sprite icon = GetTempRoomCardSprite(_profilePanelController.currentplayerIconId);
        Sprite border = GetSafeSprite(tempRoomBorderSprites, _profilePanelController.currentLogoBorderId);
        Sprite rank = GetSafeSprite(tempRoomRankSprites, 0);

        slot0.SetData(icon, border, rank, _profilePanelController.currentNickname);

        for (int i = 1; i < tempGamePlayerSlots.Length; i++)
        {
            if (tempGamePlayerSlots[i] != null)
                tempGamePlayerSlots[i].Hide();
        }
    }

    public void OnClickNormalGameButton()
    {
        normalModeMenu?.Toggle();
    }

    public void SelectNormalVariant(bool deathmatch, bool train=false)
    {
        normalModeMenu?.Close();
        var selected=train ? GameMode.Train : deathmatch ? GameMode.Deathmatch : GameMode.Normal;
        if (RequestPartyLeaveBeforeModeChange(selected)) return;
        if (RequestMatchmakingCancelBeforeModeChange(selected)) return;
        if (IsInCustomRoom())
        { RequestRoomLeave(train ? AfterRoomLeaveAction.EnterTrain : deathmatch ? AfterRoomLeaveAction.EnterDeathmatch : AfterRoomLeaveAction.EnterNormal); return; }
        EnterSelectedGameMode(selected);
    }

    private void EnterTempGameRoom()
    {
        ShowTempGameRoomPanel();
        HideAllTempGameSlots();
        FillLocalTempGameSlot0();
        NetworkManager.Instance.SendTempGameRoomEnter();
    }

    private void ShowRoomPanelOnly()
    {
        ShowGamePanel();

        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(false);

        if (roomPanelUI != null && currentRoomState != null)
            roomPanelUI.OpenRoom(currentRoomState);

        currentGamePanelView = GamePanelView.RoomPanel;
    }

    private void ShowCurrentGamePanelView()
    {
        if (currentGamePanelView == GamePanelView.None)
        {
            SelectGameMode(GameMode.Normal);
            EnterTempGameRoom();
            return;
        }

        if (currentGamePanelView == GamePanelView.TempGameRoom)
        {
            ShowTempGameRoomPanelOnly();
            return;
        }

        if (currentGamePanelView == GamePanelView.RoomList)
        {
            ShowRoomListPanel();
            return;
        }

        if (currentGamePanelView == GamePanelView.RoomPanel)
        {
            ShowRoomPanelOnly();
        }
    }

    public void OpenGamePanel()
    {
        ShowCurrentGamePanelView();
    }

    public void OpenPartyLobby()
    {
        if (IsInCustomRoom()) return;
        SelectGameMode(currentGameMode==GameMode.Deathmatch && NetworkManager.Instance.PartyPlayers.Count<=1 ? GameMode.Deathmatch : FromQueue(NetworkManager.Instance.PartyMode));
        GetComponent<NavigationPanelController>().SelectLobbyMainMenu(LobbyMainMenu.Game);
        ShowTempGameRoomPanel();
        NetworkManager.Instance?.SendTempGameRoomEnter();
    }

    public void OnClickRankGameButton()
    {
        normalModeMenu?.Close();
        Debug.Log("[GAME MODE] RankButton Click");
        if (RequestPartyLeaveBeforeModeChange(GameMode.Rank)) return;

        if (RequestMatchmakingCancelBeforeModeChange(GameMode.Rank))
            return;

        if (currentGameMode == GameMode.Rank)
        {
            Debug.Log("[GAME MODE] already rank");
            return;
        }

        if (IsInCustomRoom())
        {
            RequestRoomLeave(AfterRoomLeaveAction.EnterRank);
            return;
        }

        EnterSelectedGameMode(GameMode.Rank);
    }

    public void OnClickRefreshRoomList()
    {
        Debug.Log("[ROOM LIST] RefreshButton Click");

        if (NetworkManager.Instance == null)
        {
            Debug.LogError(
                "[ROOM LIST] NetworkManager.Instance is null"
            );

            return;
        }

        // 현재 방 안에 들어가 있는 상태라면
        // 방 목록으로 강제로 넘어가지 않는다.
        if (IsInCustomRoom())
        {
            ShowRoomMessage(
                "방에 들어가 있는 동안에는 방 목록을 조회할 수 없습니다."
            );

            return;
        }

        // 메인 게임 메뉴가 닫혀 있어도 방 목록 화면을 열어 준다.
        GetComponent<NavigationPanelController>().SelectLobbyMainMenu(
            LobbyMainMenu.Game
        );

        if (currentGameMode != GameMode.Custom)
        {
            previousModeBeforeCustom =
                currentGameMode;

            SelectGameMode(
                GameMode.Custom
            );
        }

        ShowRoomListPanel();

        // 현재 서버에 존재하는 방 목록을 새로 요청한다.
        NetworkManager.Instance.SendRoomList();

        Debug.Log(
            "[ROOM LIST] room list request sent"
        );
    }

    public void OnClickUserRoomButton()
    {
        normalModeMenu?.Close();
        Debug.Log("[ROOM LIST] UserRoomButton Click");
        if (RequestPartyLeaveBeforeModeChange(GameMode.Custom)) return;

        if (RequestMatchmakingCancelBeforeModeChange(GameMode.Custom))
            return;

        if (NetworkManager.Instance == null)
        {
            Debug.LogError(
                "[ROOM LIST] NetworkManager.Instance is null"
            );

            return;
        }

        if (IsInCustomRoom())
        {
            ShowRoomMessage(
                "현재 방에 들어가 있습니다."
            );

            return;
        }

        // 이미 사설방 모드여도 종료하지 않고
        // 현재 방 목록을 다시 요청한다.
        if (currentGameMode == GameMode.Custom)
        {
            ShowRoomListPanel();
            NetworkManager.Instance.SendRoomList();

            Debug.Log(
                "[ROOM LIST] custom mode refresh request"
            );

            return;
        }

        previousModeBeforeCustom =
            currentGameMode;

        SelectGameMode(
            GameMode.Custom
        );

        ShowRoomListPanel();
        NetworkManager.Instance.SendRoomList();
    }
    public void OnClickTempGameStart()
    {
        if (NetworkManager.Instance == null)
            return;

        if (isMatchmakingQueued)
        {
            NetworkManager.Instance.SendMatchmakingCancel();
            return;
        }

        if (currentGameMode != GameMode.Normal && currentGameMode != GameMode.Rank && currentGameMode != GameMode.Deathmatch && currentGameMode != GameMode.Train)
        {
            ShowRoomMessage("일반 또는 랭크 모드에서 매칭할 수 있습니다.");
            return;
        }

        int mode = SelectedQueueId;
        if(mode==3 && NetworkManager.Instance.PartyPlayers.Count>1) {ShowRoomMessage("데스매치는 혼자 참가할 수 있습니다.");return;}
        if (!NetworkManager.Instance.IsPartyLeader)
        { LobbySocialController.Instance?.ReceiveResult(9); return; }
        if (!NetworkManager.Instance.PartyReadyToQueue)
        { LobbySocialController.Instance?.Toast("모든 파티원이 로비로 돌아와야 매칭을 시작할 수 있습니다."); return; }
        NetworkManager.Instance.SendTempGameStart(mode);
    }

    public void OnClickCloseTempGameRoom()
    {
        if (tempGameRoomPanel != null)
            tempGameRoomPanel.SetActive(false);

        HideAllTempGameSlots();

        currentGamePanelView = GamePanelView.None;
        SelectGameMode(GameMode.Normal);
    }

    public void OnRecvTempGameRoomEnter(int playerCount, List<TempGamePlayerData> players)
    {
        Debug.Log($"[TEMP GAME ROOM] enter success, playerCount={playerCount}");

        ShowTempGameRoomPanel();
        HideAllTempGameSlots();

        var occupiedSlots = new HashSet<int>();
        for (int i = 0; i < Mathf.Min(playerCount, players.Count); i++)
        {
            TempGamePlayerData p = players[i];

            if (tempGamePlayerSlots == null)
                break;

            if (p.slotIndex < 0 || p.slotIndex >= tempGamePlayerSlots.Length)
                continue;

            if (p.slotIndex >= playerCount)
                continue;
            if (!occupiedSlots.Add(p.slotIndex)) continue;

            Sprite icon = GetTempRoomCardSprite(p.playerIconId);
            Sprite border = GetSafeSprite(tempRoomBorderSprites, p.logoBorderId);
            Sprite rank = GetSafeSprite(tempRoomRankSprites, p.rankImageId);

            if (tempGamePlayerSlots[p.slotIndex] != null)
                tempGamePlayerSlots[p.slotIndex].SetData(icon, border, rank, p.nickname, p.preset);
        }
    }

    public void OnRecvTempGameStartResult(
        byte result,
        byte state,
        byte mode,
        ushort elapsedSeconds,
        byte tierRange,
        uint roomId)
    {
        Debug.Log(
            $"[MATCHMAKING] result={result}, state={state}, mode={mode}, " +
            $"elapsed={elapsedSeconds}, tierRange={tierRange}, roomId={roomId}");

        // state 0: queued, 1: found, 2: cancelled, 3: rejected
        if (result == 0 && state == 0)
        {
            NetworkManager.Instance.LastMatchmakingMode = mode;
            SelectGameMode(FromQueue(mode));
            isMatchmakingQueued = true;
            IsMatchmakingActive = true;
            matchmakingStartedRealtime = Time.realtimeSinceStartup - elapsedSeconds;
            UpdateMatchmakingButtonText(true);
            return;
        }

        if (result == 0 && state == 1)
        {
            CancelPendingPartyNavigation();
            ClearMatchmakingState();
            ClearPendingMatchmakingModeChange();
            var readyView = LobbySocialController.Instance?.readyPresentation;
            if (readyView == null || !readyView.EnterMatchScene())
                SceneNavigation.Load(ProjectVector.Core.ProjectScene.Match);
            return;
        }

        if (result == 0 && state == 2)
        {
            ClearMatchmakingState();
            if (waitingForPartyQueueCancel && pendingPartyModeAfterLeave != GameMode.None)
            {
                waitingForPartyQueueCancel = false;
                NetworkManager.Instance?.SendSocial(PacketType.PKT_CS_PARTY_LEAVE);
                return;
            }

            if (hasPendingModeAfterMatchmakingCancel)
            {
                GameMode nextMode = pendingModeAfterMatchmakingCancel;
                ClearPendingMatchmakingModeChange();
                EnterSelectedGameMode(nextMode);
            }

            return;
        }

        // result 2는 취소 요청이 이미 성립할 수 없는 상태다. 매칭 완료 응답을
        // 기다려야 할 수 있으므로 여기서 로컬 큐 상태를 임의로 해제하지 않는다.
        CancelPendingPartyNavigation();
        if (result != 2)
        {
            ClearMatchmakingState();
            ClearPendingMatchmakingModeChange();
        }

        ShowRoomMessage(
            result == 2
                ? "이미 매칭이 완료되었거나 취소할 매칭이 없습니다."
                : "매칭을 시작할 수 없습니다.");
    }

    private void UpdateMatchmakingButtonText(bool force = false)
    {
        if (matchmakingStartButtonText == null)
            return;

        if (!isMatchmakingQueued)
        {
            var net = NetworkManager.Instance;
            bool leader = net == null || net.IsPartyLeader;
            bool allReturned = net == null || net.PartyReadyToQueue;
            if (matchmakingStartButton != null) matchmakingStartButton.interactable = leader && allReturned;
            string idleText = !allReturned ? "파티원 복귀 대기" : !leader ? "리더 시작 대기" : "매칭 시작";
            if (force || matchmakingStartButtonText.text != idleText) matchmakingStartButtonText.text = idleText;

            return;
        }

        if (matchmakingStartButton != null) matchmakingStartButton.interactable = true;

        bool isPointerOverButton = false;
        if (matchmakingStartButton != null && matchmakingStartButton.gameObject.activeInHierarchy)
        {
            RectTransform buttonRect = matchmakingStartButton.transform as RectTransform;
            if (buttonRect != null)
                isPointerOverButton = RectTransformUtility.RectangleContainsScreenPoint(buttonRect, Input.mousePosition);
        }

        string nextText;
        if (isPointerOverButton)
        {
            nextText = "매치 취소";
        }
        else
        {
            int elapsedSeconds = Mathf.Max(
                0,
                Mathf.FloorToInt(Time.realtimeSinceStartup - matchmakingStartedRealtime));
            nextText = $"{elapsedSeconds / 60:00}:{elapsedSeconds % 60:00}";
        }

        if (force || matchmakingStartButtonText.text != nextText)
            matchmakingStartButtonText.text = nextText;
    }

    private void ClearMatchmakingState()
    {
        isMatchmakingQueued = false;
        IsMatchmakingActive = false;
        matchmakingStartedRealtime = 0f;
        UpdateMatchmakingButtonText(true);

        if (slotChangeConfirmPanel != null && isMatchmakingCancelConfirmation)
            slotChangeConfirmPanel.SetActive(false);

        isMatchmakingCancelConfirmation = false;
    }

    private bool RequestMatchmakingCancelBeforeModeChange(GameMode nextMode)
    {
        if (!isMatchmakingQueued || currentGameMode == nextMode)
            return false;

        pendingModeAfterMatchmakingCancel = nextMode;
        hasPendingModeAfterMatchmakingCancel = true;
        isMatchmakingCancelConfirmation = true;

        if (slotChangeConfirmText != null)
        {
            string modeName = nextMode == GameMode.Normal
                ? "일반"
                : nextMode == GameMode.Rank ? "랭크" : nextMode == GameMode.Deathmatch ? "데스매치" : nextMode == GameMode.Train ? "열차 호송" : "사용자 설정";
            slotChangeConfirmText.text = $"매칭을 취소하고 {modeName} 모드로 이동하시겠습니까?";
        }

        if (slotChangeConfirmPanel != null)
            slotChangeConfirmPanel.SetActive(true);

        return true;
    }

    private void EnterSelectedGameMode(GameMode mode)
    {
        if (mode == GameMode.Custom)
        {
            previousModeBeforeCustom = currentGameMode;
            SelectGameMode(GameMode.Custom);
            ShowRoomListPanel();
            NetworkManager.Instance.SendRoomList();
            return;
        }

        SelectGameMode(mode);
        NetworkManager.Instance?.SendPartyMode(mode == GameMode.Deathmatch ? (byte)0 : QueueId(mode));
        EnterTempGameRoom();
    }

    private bool RequestPartyLeaveBeforeModeChange(GameMode nextMode)
    {
        var net = NetworkManager.Instance;
        if (pendingPartyModeAfterLeave != GameMode.None) return true;
        if (net == null || net.PartyPlayers.Count < 2 || currentGameMode == nextMode) return false;
        // Only the leader can change the shared normal/ranked selection.
        // Custom rooms are not a party matchmaking mode, so anyone must leave first.
        if (net.IsPartyLeader && nextMode != GameMode.Custom && nextMode != GameMode.Deathmatch) return false;
        string modeName = nextMode == GameMode.Normal ? "일반" : nextMode == GameMode.Rank ? "랭크" : nextMode == GameMode.Deathmatch ? "데스매치" : nextMode == GameMode.Train ? "열차 호송" : "사용자 지정";
        LobbySocialController.Instance?.Confirm($"파티에서 나가고 {modeName} 모드로 이동하시겠습니까?", () =>
        {
            pendingPartyModeAfterLeave = nextMode;
            waitingForPartyQueueCancel = isMatchmakingQueued;
            if (waitingForPartyQueueCancel) net.SendMatchmakingCancel();
            else net.SendSocial(PacketType.PKT_CS_PARTY_LEAVE);
        });
        return true;
    }

    public void CancelPendingPartyNavigation()
    {
        pendingPartyModeAfterLeave = GameMode.None;
        waitingForPartyQueueCancel = false;
    }

    public void OnPartyModeReceived(byte mode)
    {
        var net = NetworkManager.Instance;
        if (net == null || IsInCustomRoom()) return;
        // This packet follows the membership and player-card snapshot. Wait for
        // that authoritative leave response before opening another mode's panel.
        if (net.PartyPlayers.Count == 1 && pendingPartyModeAfterLeave != GameMode.None)
        {
            var next = pendingPartyModeAfterLeave;
            CancelPendingPartyNavigation();
            EnterSelectedGameMode(next);
            return;
        }
        if (net.PartyPlayers.Count > 1)
        {
            SelectGameMode(FromQueue(mode));
            UpdateMatchmakingButtonText(true);
        }
    }

    private void ClearPendingMatchmakingModeChange()
    {
        hasPendingModeAfterMatchmakingCancel = false;
        pendingModeAfterMatchmakingCancel = GameMode.None;
        isMatchmakingCancelConfirmation = false;
    }

    private Sprite GetSafeSprite(Sprite[] sprites, int index)
    {
        if (sprites == null || sprites.Length == 0)
            return null;

        if (index < 0 || index >= sprites.Length)
            return sprites[0];

        return sprites[index];
    }

    private Sprite GetTempRoomCardSprite(int iconId)
    {
        int cardId = Mathf.Clamp(iconId, 0, 2);
        Sprite card = Resources.Load<Sprite>($"IconCard/icon{cardId}_card");
        return card != null ? card : GetSafeSprite(tempRoomIconSprites, cardId);
    }

    public void RefreshLocalChipCraft(ChipCraftPresetData preset)
    {
        if (preset == null) return;
        int iconId = preset.cardId;
        if (currentGamePanelView == GamePanelView.TempGameRoom && tempGamePlayerSlots != null)
        {
            // The local player's assigned slot can differ from slot zero.
            for (int i = 0; i < tempGamePlayerSlots.Length; i++)
            {
                TempGamePlayerSlotUI slot = tempGamePlayerSlots[i];
                if (slot != null && slot.gameObject.activeSelf &&
                    slot.Nickname == _profilePanelController.currentNickname)
                {
                    slot.SetCardSprite(GetTempRoomCardSprite(iconId));
                    slot.SetChipCraftPreset(preset);
                }
            }
        }

        if (currentRoomState == null || currentRoomState.members == null) return;
        uint localId = NetworkManager.Instance != null ? NetworkManager.Instance.MyPlayerId : 0;
        foreach (RoomMemberData member in currentRoomState.members)
        {
            if ((localId != 0 && member.playerId == localId) ||
                (localId == 0 && member.nickname == _profilePanelController.currentNickname))
                member.playerIconId = iconId;
        }
        if (currentGamePanelView == GamePanelView.RoomPanel && roomPanelUI != null)
            roomPanelUI.ApplyRoomState(currentRoomState);
    }

    public void OnRecvRoomList(List<RoomListData> rooms)
    {
        if(currentGameMode != GameMode.Custom || IsInCustomRoom()) return;
        Debug.Log($"[ROOM LIST UI] count={rooms.Count}");

        ShowRoomListPanel();

        var browser = roomListPanel.GetComponent<VectorRoomBrowser>();
        if (browser != null) { browser.Receive(rooms); return; }

        Debug.LogError("[ROOM LIST] Saved VectorRoomBrowser is not assigned in this scene.");
    }

    public void OnRecvRoomEnterResult(byte result, uint roomId)
    {
        Debug.Log($"[ROOM ENTER UI] result={result}, roomId={roomId}");

        if (result == (byte)RoomEnterResult.SUCCESS)
        {
            Debug.Log("[ROOM ENTER UI] success. wait for room state packet");
            return;
        }

        string msg = result switch
        {
            (byte)RoomEnterResult.ROOM_NOT_FOUND => "방을 찾을 수 없습니다.",
            (byte)RoomEnterResult.ROOM_FULL => "방이 가득 찼습니다.",
            (byte)RoomEnterResult.ALREADY_IN_ROOM => "이미 방에 들어가 있습니다.",
            (byte)RoomEnterResult.PLAYER_DATA_NOT_FOUND => "플레이어 정보를 찾을 수 없습니다.",
            (byte)RoomEnterResult.NOT_IN_LOBBY => "로비 상태가 아닙니다.",
            _ => "방 입장에 실패했습니다."
        };

        Debug.LogWarning($"[ROOM ENTER UI] fail: {msg}");

        ShowRoomListPanel();
        NetworkManager.Instance.SendRoomList();
    }

    public void OnRecvRoomState(RoomStateData roomState)
    {
        Debug.Log(
            $"[ROOM STATE UI] " +
            $"roomId={roomState.roomId}, " +
            $"roomName={roomState.roomName}, " +
            $"memberCount={roomState.members.Count}"
        );

        bool myLeader = false;

        for (int i = 0; i < roomState.members.Count; i++)
        {
            RoomMemberData member = roomState.members[i];

            if (member.nickname == _profilePanelController.currentNickname && member.isLeader)
            {
                myLeader = true;
                break;
            }
        }

        roomState.isLeader = myLeader;

        currentRoomState = roomState;
        currentGamePanelView = GamePanelView.RoomPanel;

        SelectGameMode(GameMode.Custom);

        ShowGamePanel();

        if (roomPanelUI != null)
        {
            roomPanelUI.OpenRoom(roomState);
        }
        else
        {
            Debug.LogWarning("[ROOM STATE UI] roomPanelUI is null");
        }
    }

    public void OnClickCloseRoomListPanel()
    {
        if (roomListPanel != null)
            roomListPanel.SetActive(false);

        if (currentGamePanelView == GamePanelView.RoomList)
            currentGamePanelView = GamePanelView.None;

        if (currentRoomState == null)
        {
            if (previousModeBeforeCustom == GameMode.None || previousModeBeforeCustom == GameMode.Custom)
                previousModeBeforeCustom = GameMode.Normal;

            SelectGameMode(previousModeBeforeCustom);
        }
    }

    public void HandleBack()
    {
        if (normalModeMenu && normalModeMenu.IsOpen) normalModeMenu.Close();
        else if (slotChangeConfirmPanel && slotChangeConfirmPanel.activeInHierarchy) OnClickCancelSlotChange();
        else if (slotSwapRequestPanel && slotSwapRequestPanel.activeInHierarchy) OnClickRejectSlotSwap();
        else if (slotAdminMenuPanel && slotAdminMenuPanel.activeInHierarchy) slotAdminMenuPanel.SetActive(false);
        else if (roomMessagePanel && roomMessagePanel.activeInHierarchy) roomMessagePanel.SetActive(false);
        else OnClickCloseGamePanel();
    }

    public void OnClickCloseGamePanel()
    {
        /*
         * 게임 내부 상태는 유지하고 메인 로비 화면으로만 돌아간다.
         * 이후 GameButton을 다시 누르면 currentGamePanelView 상태가 복원된다.
         */
        GetComponent<NavigationPanelController>().SelectLobbyMainMenu(LobbyMainMenu.Lobby);
    }

    public void OnRecvRoomCreateResult(RoomStateData roomState)
    {
        Debug.Log(
            $"[ROOM CREATE UI] " +
            $"roomId={roomState.roomId} " +
            $"roomName={roomState.roomName} " +
            $"mapName={roomState.mapName} " +
            $"isLeader={roomState.isLeader} " +
            $"canStart={roomState.canStart} " +
            $"memberCount={roomState.members.Count}"
        );

        currentRoomState = roomState;
        currentGamePanelView = GamePanelView.RoomPanel;

        SelectGameMode(GameMode.Custom);

        ShowGamePanel();

        if (roomPanelUI != null)
            roomPanelUI.OpenRoom(roomState);
        else
            Debug.LogWarning("[ROOM CREATE UI] roomPanelUI is null");
    }

    private void OnConfirmRoomLeave()
    {
        Debug.Log($"[ROOM LEAVE] confirm afterAction={afterRoomLeaveAction}");
        NetworkManager.Instance.SendRoomLeave();
    }

    public void OnRecvRoomLeaveResult(byte result, uint roomId, bool roomDeleted)
    {
        Debug.Log($"[ROOM LEAVE UI] result={result}, roomId={roomId}, roomDeleted={roomDeleted}, afterAction={afterRoomLeaveAction}");

        if (result != 0)
        {
            Debug.LogWarning($"[ROOM LEAVE UI] fail result={result}");
            return;
        }

        currentRoomState = null;

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();

        AfterRoomLeaveAction action = afterRoomLeaveAction;
        afterRoomLeaveAction = AfterRoomLeaveAction.OpenRoomList;

        if(action == AfterRoomLeaveAction.EnterTrain) {EnterSelectedGameMode(GameMode.Train);return;}
        if(action == AfterRoomLeaveAction.EnterDeathmatch) {EnterSelectedGameMode(GameMode.Deathmatch);return;}
        if (action == AfterRoomLeaveAction.EnterNormal)
        {
            SelectGameMode(GameMode.Normal);
            EnterTempGameRoom();
            return;
        }

        if (action == AfterRoomLeaveAction.EnterRank)
        {
            SelectGameMode(GameMode.Rank);
            EnterTempGameRoom();
            return;
        }

        currentGamePanelView = GamePanelView.RoomList;
        SelectGameMode(GameMode.Custom);

        ShowRoomListPanel();
        NetworkManager.Instance.SendRoomList();
    }

    private bool IsInCustomRoom()
    {
        return currentGamePanelView == GamePanelView.RoomPanel && currentRoomState != null;
    }

    private void RequestRoomLeave(AfterRoomLeaveAction action)
    {
        afterRoomLeaveAction = action;

        Debug.Log($"[ROOM LEAVE REQUEST UI] afterAction={afterRoomLeaveAction}");

        if (roomPanelUI == null || currentRoomState == null)
        {
            Debug.LogWarning("[ROOM LEAVE REQUEST UI] roomPanelUI or currentRoomState is null");
            return;
        }

        ShowGamePanel();
        roomPanelUI.OpenRoom(currentRoomState);
        roomPanelUI.ShowLeaveConfirmPanel();
    }

    private void SelectGameMode(GameMode mode)
    {
        normalModeMenu?.Close();
        currentGameMode = mode;
        if(normalModeMenu!=null) {normalModeMenu.Select(mode==GameMode.Deathmatch,mode==GameMode.Train);if(normalModeMenu.selectionText)normalModeMenu.selectionText.gameObject.SetActive(mode==GameMode.Normal || mode==GameMode.Deathmatch || mode==GameMode.Train); }
        ApplyGameModeButtonState();

        Debug.Log($"[GAME MODE SELECT] mode={currentGameMode}");
    }

    private void ApplyGameModeButtonState()
    {
        SetModeButtonState(normalGameButton, currentGameMode == GameMode.Normal || currentGameMode == GameMode.Deathmatch || currentGameMode == GameMode.Train);
        if(normalGameButton) normalGameButton.interactable=true;
        SetModeButtonState(rankGameButton, currentGameMode == GameMode.Rank);
        SetModeButtonState(customRoomButton, currentGameMode == GameMode.Custom);
    }

    private void SetModeButtonState(Button button, bool selected)
    {
        if (button == null)
            return;

        Color targetColor = selected ? selectedModeButtonColor : unselectedModeButtonColor;

        Image image = button.GetComponent<Image>();
        if (image != null)
            image.color = targetColor;

        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(.85f,.85f,.85f,1);
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white;
        button.colors = colors;

        button.interactable = !selected;
    }

    private void OnClickRoomSlot(RoomSlotTeam team, byte slotIndex)
    {
        Debug.Log($"[ROOM SLOT CLICK] team={team}, slot={slotIndex}");

        if (currentGamePanelView != GamePanelView.RoomPanel || currentRoomState == null)
        {
            Debug.LogWarning("[ROOM SLOT CLICK] not in room panel");
            return;
        }

        RoomMemberData targetMember = FindRoomMemberBySlot(team, slotIndex);

        pendingSlotChangeTeam = team;
        pendingSlotChangeIndex = slotIndex;

        if (slotChangeConfirmText != null)
        {
            if (targetMember == null)
            {
                slotChangeConfirmText.text = "이 자리로 이동하시겠습니까?";
            }
            else
            {
                slotChangeConfirmText.text =
                    targetMember.nickname + "님과 자리 변경을 요청하시겠습니까?";
            }
        }

        if (slotChangeConfirmPanel != null)
            slotChangeConfirmPanel.SetActive(true);
    }

    public void OnRecvRoomSlotChangeResult(
        byte result,
        RoomSlotTeam targetTeam,
        byte targetSlotIndex,
        string targetNickname)
    {
        Debug.Log(
            $"[ROOM SLOT CHANGE UI] " +
            $"result={result}, targetTeam={targetTeam}, slot={targetSlotIndex}, targetNickname={targetNickname}"
        );

        if (result == (byte)RoomSlotChangeResult.SUCCESS)
        {
            ShowRoomMessage("자리를 변경했습니다.");
            return;
        }

        if (result == (byte)RoomSlotChangeResult.REQUEST_SENT)
        {
            ShowRoomMessage(targetNickname + "님에게 자리 변경 요청을 보냈습니다.");
            return;
        }

        if (result == (byte)RoomSlotChangeResult.REJECTED)
        {
            ShowRoomMessage(targetNickname + "님이 자리 변경 요청을 거절했습니다.");
            return;
        }

        if (result == (byte)RoomSlotChangeResult.SAME_SLOT)
        {
            ShowRoomMessage("이미 해당 자리에 있습니다.");
            return;
        }

        if (result == (byte)RoomSlotChangeResult.REQUEST_ALREADY_EXISTS)
        {
            ShowRoomMessage("상대방에게 이미 처리 중인 요청이 있습니다.");
            return;
        }

        ShowRoomMessage("자리 변경에 실패했습니다.");
    }

    public void OnRecvRoomSlotSwapRequest(RoomSlotSwapRequestData data)
    {
        Debug.Log(
            $"[ROOM SLOT SWAP POPUP] requester={data.requesterNickname}, requesterId={data.requesterPlayerId}"
        );

        pendingSwapRequesterPlayerId = data.requesterPlayerId;

        if (slotSwapRequestText != null)
        {
            slotSwapRequestText.text =
                data.requesterNickname + "님과 자리를 변경하시겠습니까?";
        }

        if (slotSwapRequestPanel != null)
            slotSwapRequestPanel.SetActive(true);
    }

    private void OnClickAcceptSlotSwap()
    {
        Debug.Log($"[ROOM SLOT SWAP ACCEPT] requester={pendingSwapRequesterPlayerId}");

        if (pendingSwapRequesterPlayerId == 0)
            return;

        NetworkManager.Instance.SendRoomSlotSwapResponse(
            pendingSwapRequesterPlayerId,
            true
        );

        pendingSwapRequesterPlayerId = 0;

        if (slotSwapRequestPanel != null)
            slotSwapRequestPanel.SetActive(false);
    }

    private void OnClickRejectSlotSwap()
    {
        Debug.Log($"[ROOM SLOT SWAP REJECT] requester={pendingSwapRequesterPlayerId}");

        if (pendingSwapRequesterPlayerId == 0)
            return;

        NetworkManager.Instance.SendRoomSlotSwapResponse(
            pendingSwapRequesterPlayerId,
            false
        );

        pendingSwapRequesterPlayerId = 0;

        if (slotSwapRequestPanel != null)
            slotSwapRequestPanel.SetActive(false);
    }

    private void ShowRoomMessage(string message)
    {
        Debug.Log("[ROOM MESSAGE] " + message);

        if (roomMessageText != null)
            roomMessageText.text = message;

        if (roomMessagePanel != null)
            roomMessagePanel.SetActive(true);

        if (roomMessageCoroutine != null)
            StopCoroutine(roomMessageCoroutine);

        roomMessageCoroutine = StartCoroutine(HideRoomMessageAfterSeconds());
    }

    private IEnumerator HideRoomMessageAfterSeconds()
    {
        yield return new WaitForSeconds(roomMessageDuration);

        if (roomMessagePanel != null)
            roomMessagePanel.SetActive(false);

        roomMessageCoroutine = null;
    }

    private RoomMemberData FindRoomMemberBySlot(RoomSlotTeam team, byte slotIndex)
    {
        if (currentRoomState == null || currentRoomState.members == null)
            return null;

        for (int i = 0; i < currentRoomState.members.Count; i++)
        {
            RoomMemberData member = currentRoomState.members[i];

            if (member.team == team && member.slotIndex == slotIndex)
                return member;
        }

        return null;
    }

    private void OnClickConfirmSlotChange()
    {
        if (isMatchmakingCancelConfirmation)
        {
            if (slotChangeConfirmPanel != null)
                slotChangeConfirmPanel.SetActive(false);

            isMatchmakingCancelConfirmation = false;
            NetworkManager.Instance.SendMatchmakingCancel();
            return;
        }

        Debug.Log(
            $"[ROOM SLOT CHANGE CONFIRM] " +
            $"team={pendingSlotChangeTeam}, slot={pendingSlotChangeIndex}"
        );

        if (slotChangeConfirmPanel != null)
            slotChangeConfirmPanel.SetActive(false);

        NetworkManager.Instance.SendRoomSlotChange(
            pendingSlotChangeTeam,
            pendingSlotChangeIndex
        );
    }

    private void OnClickCancelSlotChange()
    {
        if (isMatchmakingCancelConfirmation)
        {
            ClearPendingMatchmakingModeChange();

            if (slotChangeConfirmPanel != null)
                slotChangeConfirmPanel.SetActive(false);

            return;
        }

        Debug.Log("[ROOM SLOT CHANGE CANCEL]");

        if (slotChangeConfirmPanel != null)
            slotChangeConfirmPanel.SetActive(false);
    }

    private void OnRightClickRoomSlot(RoomSlotTeam team, byte slotIndex)
    {
        Debug.Log($"[ROOM ADMIN RIGHT CLICK] team={team}, slot={slotIndex}");

        if (currentGamePanelView != GamePanelView.RoomPanel || currentRoomState == null)
            return;

        if (!currentRoomState.isLeader)
        {
            ShowRoomMessage("방장만 사용할 수 있습니다.");
            return;
        }

        RoomMemberData targetMember = FindRoomMemberBySlot(team, slotIndex);
        if (targetMember == null)
        {
            HideSlotAdminMenu();
            return;
        }

        if (targetMember.nickname == _profilePanelController.currentNickname)
        {
            ShowRoomMessage("자기 자신에게는 사용할 수 없습니다.");
            HideSlotAdminMenu();
            return;
        }

        selectedAdminTargetPlayerId = targetMember.playerId;
        selectedAdminTargetNickname = targetMember.nickname;

        if (slotAdminTargetText != null)
            slotAdminTargetText.text = targetMember.nickname;

        if (slotAdminMenuPanel != null)
        {
            slotAdminMenuPanel.SetActive(true);
            slotAdminMenuPanel.transform.position = Input.mousePosition;
        }
    }

    private void HideSlotAdminMenu()
    {
        selectedAdminTargetPlayerId = 0;
        selectedAdminTargetNickname = "";

        if (slotAdminMenuPanel != null)
            slotAdminMenuPanel.SetActive(false);
    }

    private void OnClickTransferLeader()
    {
        if (selectedAdminTargetPlayerId == 0)
            return;

        Debug.Log($"[ROOM ADMIN] transfer leader target={selectedAdminTargetPlayerId}");

        NetworkManager.Instance.SendRoomTransferLeader(selectedAdminTargetPlayerId);

        HideSlotAdminMenu();
    }

    private void OnClickKickMember()
    {
        if (selectedAdminTargetPlayerId == 0)
            return;

        Debug.Log($"[ROOM ADMIN] kick target={selectedAdminTargetPlayerId}");

        NetworkManager.Instance.SendRoomKick(selectedAdminTargetPlayerId);

        HideSlotAdminMenu();
    }

    public void OnRecvRoomTransferLeaderResult(
    byte result,
    uint targetPlayerId,
    string targetNickname)
    {
        Debug.Log(
            $"[ROOM TRANSFER LEADER UI] result={result}, target={targetPlayerId}, nickname={targetNickname}"
        );

        if (result == (byte)RoomAdminResult.SUCCESS)
        {
            ShowRoomMessage(targetNickname + "님에게 방장을 넘겼습니다.");
            return;
        }

        if (result == (byte)RoomAdminResult.NOT_LEADER)
        {
            ShowRoomMessage("방장만 사용할 수 있습니다.");
            return;
        }

        if (result == (byte)RoomAdminResult.CANNOT_TARGET_SELF)
        {
            ShowRoomMessage("자기 자신에게는 사용할 수 없습니다.");
            return;
        }

        ShowRoomMessage("방장 넘기기에 실패했습니다.");
    }

    public void OnRecvRoomKickResult(
        byte result,
        uint targetPlayerId,
        string targetNickname)
    {
        Debug.Log(
            $"[ROOM KICK UI] result={result}, target={targetPlayerId}, nickname={targetNickname}"
        );

        if (result == (byte)RoomAdminResult.SUCCESS)
        {
            ShowRoomMessage(targetNickname + "님을 강퇴했습니다.");
            return;
        }

        if (result == (byte)RoomAdminResult.NOT_LEADER)
        {
            ShowRoomMessage("방장만 사용할 수 있습니다.");
            return;
        }

        if (result == (byte)RoomAdminResult.CANNOT_TARGET_SELF)
        {
            ShowRoomMessage("자기 자신은 강퇴할 수 없습니다.");
            return;
        }

        ShowRoomMessage("강퇴에 실패했습니다.");
    }

    public void OnRecvRoomKicked(uint roomId, string kickerNickname)
    {
        Debug.Log($"[ROOM KICKED UI] roomId={roomId}, kicker={kickerNickname}");

        currentRoomState = null;
        currentGamePanelView = GamePanelView.RoomList;

        if (roomPanelUI != null)
            roomPanelUI.HideRoom();

        SelectGameMode(GameMode.Custom);

        ShowRoomListPanel();
        NetworkManager.Instance.SendRoomList();

        ShowRoomMessage(kickerNickname + "님에 의해 방에서 강퇴되었습니다.");
    }

    private void OnSelectRoomMap(GameMapId mapId)
    {
        if (currentRoomState == null || !currentRoomState.isLeader)
        {
            ShowRoomMessage("방장만 맵을 변경할 수 있습니다.");
            return;
        }

        NetworkManager.Instance?.SendRoomMapSet(mapId);
    }

    public void OnRecvRoomMapSetResult(byte result, GameMapId mapId)
    {
        if (result == 0)
        {
            Debug.Log($"[ROOM MAP SET UI] success map={mapId}");
            return;
        }

        string message = result switch
        {
            1 => "현재 사설방에 들어가 있지 않습니다.",
            2 => "방을 찾을 수 없습니다.",
            3 => "방장만 맵을 변경할 수 있습니다.",
            4 => "선택할 수 없는 맵입니다.",
            5 => "게임이 시작된 뒤에는 맵을 변경할 수 없습니다.",
            6 => "사설방에서만 맵을 직접 설정할 수 있습니다.",
            _ => "맵 변경에 실패했습니다."
        };

        roomPanelUI?.ShowMapSetError(message);
        ShowRoomMessage(message);
    }
    private void OnClickRoomGameStart()
    {
        Debug.Log("[ROOM GAME START] button click");

        if (currentRoomState == null)
        {
            ShowRoomMessage("방 정보가 없습니다.");
            return;
        }

        if (!currentRoomState.isLeader)
        {
            ShowRoomMessage("방장만 게임을 시작할 수 있습니다.");
            return;
        }

        if (!currentRoomState.canStart)
        {
            ShowRoomMessage("A팀 3명, B팀 3명이 있어야 시작할 수 있습니다.");
            return;
        }

        NetworkManager.Instance.SendRoomGameStart();
    }

    public void OnRecvRoomGameStartResult(byte result)
    {
        Debug.Log($"[ROOM GAME START UI] result={result}");

        if (result == (byte)RoomGameStartResult.SUCCESS)
        {
            SceneNavigation.Load(ProjectVector.Core.ProjectScene.Match);
            return;
        }

        if (result == (byte)RoomGameStartResult.NOT_LEADER)
        {
            ShowRoomMessage("방장만 게임을 시작할 수 있습니다.");
            return;
        }

        if (result == (byte)RoomGameStartResult.NOT_ALL_RETURNED_FROM_RESULT)
        {
            ShowRoomMessage("룸으로 돌아오지 못한 플레이어가 있습니다.");
            return;
        }

        if (result == (byte)RoomGameStartResult.NOT_ENOUGH_PLAYERS)
        {
            ShowRoomMessage("A팀 3명, B팀 3명이 있어야 시작할 수 있습니다.");
            return;
        }

        if (result == (byte)RoomGameStartResult.ALREADY_PLAYING)
        {
            ShowRoomMessage("이미 게임이 시작되었습니다.");
            return;
        }

        ShowRoomMessage("게임 시작에 실패했습니다.");
    }
    private void OnDestroy()
    {
        if (NetworkManager.Instance != null) NetworkManager.Instance.ClearGamePanelController(this);
    }
}
