using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class StorePanelUI : MonoBehaviour
{
    public static StorePanelUI Instance;
    public static int EscapeFrame {get; private set;} = -1;

    private static int blockGameplayInputThroughFrame = -1;

    public static bool IsBlockingGameplayInput =>
        (NetworkManager.Instance != null && NetworkManager.Instance.ReconnectBusy) ||
        VectorVoicePanel.BlocksGameplayInput ||
        (Instance != null && Instance.IsOpen()) ||
        Time.frameCount <= blockGameplayInputThroughFrame;

    [Header("Root")]
    [SerializeField] private GameObject storePanelRoot;

    [Header("Close")]
    [SerializeField] private Button closeButton;

    [Header("Player Info")]
    [SerializeField] private Image playerCharacterImage;
    [SerializeField] private TMP_Text playerNicknameText;
    [SerializeField] private TMP_Text playerCreditText;

    [Header("Character Sprites")]
    [SerializeField] private Sprite[] characterSprites;

    [Header("Store Items")]
    [SerializeField] private StoreItemButton[] itemButtons;
    [SerializeField] private StoreSkillButton[] skillButtons;

    [SerializeField] private LoadoutSummaryUI loadoutSummary;
    private int currentCredits = 0;
    private TeamPurchaseState purchaseState;

    // Only hide first-person meshes. Keep animations, equipment selection, and
    // third-person visuals running, including when an item changes in the shop.
    private Transform shopViewRoot;
    private readonly List<Renderer> viewMeshes = new();
    private readonly List<Renderer> hiddenByShop = new();

    private void HideFirstPersonView()
    {
        if (!shopViewRoot)
        {
            var player = NetworkManager.Instance ? NetworkManager.Instance.MyPlayer : null;
            if (!player) return;
            shopViewRoot = player.transform.Find("CameraRoot");
            if (!shopViewRoot) return;
        }

        shopViewRoot.GetComponentsInChildren(true, viewMeshes);
        foreach (var mesh in viewMeshes)
        {
            if (!(mesh is MeshRenderer || mesh is SkinnedMeshRenderer) || mesh.forceRenderingOff) continue;
            mesh.forceRenderingOff = true;
            if (!hiddenByShop.Contains(mesh)) hiddenByShop.Add(mesh);
        }
        // An item can leave the camera hierarchy before the shop closes.
        for (int i = hiddenByShop.Count - 1; i >= 0; --i)
        {
            var mesh = hiddenByShop[i];
            if (mesh && mesh.transform.IsChildOf(shopViewRoot)) continue;
            if (mesh) mesh.forceRenderingOff = false;
            hiddenByShop.RemoveAt(i);
        }
    }

    private void RestoreFirstPersonView()
    {
        foreach (var mesh in hiddenByShop)
            if (mesh) mesh.forceRenderingOff = false;
        hiddenByShop.Clear();
        viewMeshes.Clear();
        shopViewRoot = null;
    }

    private void LateUpdate()
    {
        if (IsOpen()) HideFirstPersonView();
        else if (hiddenByShop.Count > 0) RestoreFirstPersonView();
    }

    private void OnDisable() => RestoreFirstPersonView();

    private void OnEnable()
    {
        var next = NetworkManager.Instance != null ? NetworkManager.Instance.Purchases : null;
        if (ReferenceEquals(purchaseState, next)) return;
        UnbindPurchases();
        purchaseState = next;
        if (purchaseState != null) purchaseState.CreditsReceived += SetCreditDirect;
    }

    private void UnbindPurchases()
    {
        if (purchaseState != null) purchaseState.CreditsReceived -= SetCreditDirect;
        purchaseState = null;
    }

    private void Awake()
    {
        Instance = this;
        ClientMatchContext.State.Changed += OnMatchPolicyChanged;
        blockGameplayInputThroughFrame = -1;

        if (storePanelRoot != null)
            storePanelRoot.SetActive(false);

        if (closeButton != null)
            closeButton.onClick.AddListener(Close);

        ResolveSkillButtons();
        ResetOwnedItemsForNewRound();
    }

    private void OnDestroy()
    {
        // Hidden shops still receive purchase results; scene destruction detaches them.
        ClientMatchContext.State.Changed -= OnMatchPolicyChanged;
        UnbindPurchases();
        if (Instance == this)
            Instance = null;

        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
    }

    private void Update()
    {
        // 키보드 장치가 없어도 상태가 바뀌어 이용할 수 없게 되면 상점을 닫는다.
        if (IsOpen() && !CanOpenStore()) Close();

        if (Keyboard.current == null)
            return;

        if (InGameChatUI.IsChatOpen || VectorSettingsPanel.BlocksInput) return;
        if (Keyboard.current.bKey.wasPressedThisFrame)
        {
            if (IsOpen())
                Close();
            else
                TryOpen();
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame && IsOpen())
        {
            EscapeFrame=Time.frameCount;
            Close();
        }

        if (IsOpen() && !CanOpenStore())
        {
            Close();
        }
    }

    public bool IsOpen()
    {
        return storePanelRoot != null && storePanelRoot.activeSelf;
    }

    private bool CanOpenStore()
    {
        if (VectorSettingsPanel.BlocksInput || (SettingsMenu.Instance != null && SettingsMenu.Instance.IsOpen))
            return false;

        return ClientMatchContext.CanOpenStore(
            RoundManager.Instance != null && RoundManager.Instance.IsBuyPhase);
    }

    public void TryOpen()
    {
        if (!CanOpenStore())
        {
            Debug.Log("[STORE] 구매 페이즈가 아니라 열 수 없습니다.");
            return;
        }

        if (GameController.Instance != null) GameController.Instance.isLoading = true;

        Open();
    }

    public void Open()
    {
        if (!CanOpenStore()) return;

        if (storePanelRoot == null)
            return;

        blockGameplayInputThroughFrame =
            Mathf.Max(blockGameplayInputThroughFrame, Time.frameCount);

        InGameScoreboardUI.Instance?.Close();
        RefreshPlayerInfo();
        RefreshItemButtons();

        if (ClientMatchContext.State.AllowsTeamPurchases)
            NetworkManager.Instance?.SendTeamPurchase(3);
        storePanelRoot.SetActive(true);
        HideFirstPersonView();
        MiniMapManager.Instance?.SetStoreSuppressed(true);
        storePanelRoot.transform.SetAsLastSibling();

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public void Close()
    {
        RestoreFirstPersonView();
        if (storePanelRoot == null)
            return;

        // UI click/release input must not leak into weapon input after closing.
        blockGameplayInputThroughFrame =
            Mathf.Max(blockGameplayInputThroughFrame, Time.frameCount + 1);

        if (GameController.Instance != null) GameController.Instance.isLoading = false;

        storePanelRoot.SetActive(false);
        MiniMapManager.Instance?.SetStoreSuppressed(false);

        if (!SettingsMenu.PreserveOpenMenuCursor())
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }

        Debug.Log("[STORE] close");
    }

    public void RefreshPlayerInfo()
    {
        if (NetworkManager.Instance == null)
            return;

        if (!NetworkManager.Instance.TryGetMyScoreboardMember(out ScoreboardMemberData myData))
            return;

        if (playerNicknameText != null)
            playerNicknameText.text = myData.nickname;

        currentCredits = myData.credits;
        if(loadoutSummary)loadoutSummary.SetData(myData);

        RefreshItemButtons();

        if (playerCharacterImage != null)
        {
            Sprite sprite = GetCharacterSprite(myData.characterId);

            playerCharacterImage.sprite = sprite;
            playerCharacterImage.enabled = sprite != null;
        }
    }

    public void SetCreditDirect(int credits)
    {
        currentCredits = credits;

        RefreshItemButtons();
    }

    public static string FormatBalance(int credits) => $"보유  {credits:N0}";

    private void OnMatchPolicyChanged()
    {
        if (IsOpen() && !CanOpenStore()) Close();
        RefreshPlayerInfo();
        RefreshItemButtons();
    }

    private void RefreshItemButtons()
    {
        // 다음 부활용 선택 초안을 표시하며 서버가 확정한 인벤토리를 변경하지 않는다.
        var state = ClientMatchContext.State;
        if (playerCreditText) playerCreditText.text = state.IsDeathmatch ? "무료" : FormatBalance(currentCredits);
        if (state.IsDeathmatch)
        {
            if (loadoutSummary) loadoutSummary.SetDeathmatchSelection(state);
        }
        bool buyPhase = CanOpenStore();

        if (itemButtons != null)
        {
            foreach (StoreItemButton itemButton in itemButtons)
            {
                if (itemButton != null)
                    itemButton.Refresh(currentCredits, buyPhase);
            }
        }

        if (skillButtons != null)
        {
            foreach (StoreSkillButton skillButton in skillButtons)
            {
                if (skillButton != null)
                    skillButton.Refresh(currentCredits, buyPhase);
            }
        }
    }

    public void ResetOwnedItemsForNewRound()
    {
        if (itemButtons == null)
            return;

        foreach (StoreItemButton itemButton in itemButtons)
        {
            if (itemButton == null)
                continue;

            itemButton.SetOwned(false);
        }

        // 기본 권총 P92는 라운드 시작 시 기본 보유
        SetOwnedWeaponFromServer(0);

        RefreshItemButtons();
    }

    public void SetOwnedWeaponFromServer(int weaponId)
    {
        if (itemButtons == null)
            return;

        foreach (StoreItemButton itemButton in itemButtons)
        {
            if (itemButton == null)
                continue;

            if (!itemButton.IsWeaponButton())
                continue;

            // 같은 슬롯 무기는 전부 보유 해제
            // 예: AK 보유 중 AWM 구매하면 AK는 보유 해제, AWM은 보유
            if (itemButton.IsSameSlotWeapon(weaponId))
                itemButton.SetOwned(false);
        }

        foreach (StoreItemButton itemButton in itemButtons)
        {
            if (itemButton == null)
                continue;

            if (!itemButton.IsWeaponButton())
                continue;

            if (itemButton.ItemId == weaponId)
            {
                itemButton.SetOwned(true);
                break;
            }
        }

        RefreshItemButtons();
    }

    public void RemoveOwnedWeaponFromServer(int weaponId)
    {
        if (itemButtons == null)
            return;

        foreach (StoreItemButton itemButton in itemButtons)
        {
            if (itemButton == null)
                continue;

            if (!itemButton.IsWeaponButton())
                continue;

            if (itemButton.ItemId == weaponId)
            {
                itemButton.SetOwned(false);
                break;
            }
        }

        RefreshItemButtons();
    }

    public void SetOwnedArmorFromServer(int maxBarrier)
    {
        if (itemButtons == null)
            return;

        foreach (StoreItemButton itemButton in itemButtons)
        {
            if (itemButton == null)
                continue;

            if (!itemButton.IsArmorButton())
                continue;

            itemButton.SetOwned(false);
            itemButton.SetBlockedByBetterArmor(false);
        }

        // 방어구 없음
        if (maxBarrier <= 0)
        {
            RefreshItemButtons();
            return;
        }

        // 경량 베리어 보유
        if (maxBarrier == 50)
        {
            foreach (StoreItemButton itemButton in itemButtons)
            {
                if (itemButton == null)
                    continue;

                if (!itemButton.IsArmorButton())
                    continue;

                if (itemButton.ItemId == 0)
                {
                    itemButton.SetOwned(true);
                }

                // 중량은 구매 가능해야 하므로 막지 않는다.
                if (itemButton.ItemId == 1)
                {
                    itemButton.SetOwned(false);
                    itemButton.SetBlockedByBetterArmor(false);
                }
            }

            RefreshItemButtons();
            return;
        }

        // 중량 베리어 보유
        if (maxBarrier >= 100)
        {
            foreach (StoreItemButton itemButton in itemButtons)
            {
                if (itemButton == null)
                    continue;

                if (!itemButton.IsArmorButton())
                    continue;

                if (itemButton.ItemId == 0)
                {
                    // 경량은 보유 표시는 하지 않는다.
                    // 가격은 그대로 보이되 클릭만 막는다.
                    itemButton.SetOwned(false);
                    itemButton.SetBlockedByBetterArmor(true);
                }

                if (itemButton.ItemId == 1)
                {
                    itemButton.SetOwned(true);
                    itemButton.SetBlockedByBetterArmor(false);
                }
            }

            RefreshItemButtons();
            return;
        }

        RefreshItemButtons();
    }

    private Sprite GetCharacterSprite(int characterId)
    {
        if (characterSprites == null)
            return null;

        if (characterId < 0 || characterId >= characterSprites.Length)
            return null;

        return characterSprites[characterId];
    }

    private void ResolveSkillButtons()
    {
        if(skillButtons==null || skillButtons.Length!=4 || System.Array.Exists(skillButtons,b=>b==null))
            Debug.LogError("Store skill buttons must be authored and saved in the scene.");
    }
}
