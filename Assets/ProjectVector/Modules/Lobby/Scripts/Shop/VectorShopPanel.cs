using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public sealed class VectorShopSlot
{
    public int itemId;
    public GameObject root;
    public Image icon, rarity;
    public TMP_Text label, gradeLabel, acquisition;
}

// Scene-authored UI only. No UI creation, destruction or layout in play mode.
public sealed class VectorShopPanel : MonoBehaviour
{
    [Header("Saved Lobby hierarchy")]
    public GameObject rewardDetails, historyPanel, probabilityPanel, resultPanel, purchasePanel;
    public GameObject[] rarityGroups;
    public StorePanelController storeController;
    public TMP_Text balance, status, description, historyText, historyPage, probabilityText, purchaseText;
    public VectorShopPreview preview;
    [Header("Single weapon reward")]
    public GameObject resultGrid;
    public VectorShopPreview weaponReceipt;
    public TMP_Text receiptGrade, receiptName, receiptStatus;
    public Button receiptConfirm;
    public Image receiptFallback;
    public Material weaponIconMaterial;
    public TMP_Text receiptHint, receiptAction;
    private IReadOnlyList<VectorShopReward> displayedRewards;
    private IReadOnlyList<VectorShopItem> displayedCatalog;
    public GachaManager sequence;
    public WeaponSkinDatabase skins;
    public VectorShopSlot[] rewardSlots, resultSlots;
    public Button[] transactionButtons;
    public TMP_Text drawCost, currencyButtonLabel;
    public Button retryButton;
    private static VectorShopPanel instance;
    private VectorShopState state;
    private VectorShopItem selected;
    private int currency, pendingCurrency, pendingCount, pendingItem, purchaseItem;
    private byte pendingOperation;
    private ulong pending;
    private float pendingSince;
    private readonly Dictionary<string, Sprite> icons = new();
    public static readonly Color[] GradeColors = { new Color32(255,203,78,255), new Color32(204,133,255,255), new Color32(104,205,244,255) };

    private void Awake()
    {
        instance = this;
        foreach (var icon in Resources.LoadAll<Sprite>("Shop/ShopRewardAtlas")) icons[icon.name] = icon;
    }
    private void OnEnable() { RequestState(); if (state != null) Refresh(); }
    private void OnDisable() { if (sequence != null) sequence.Dismiss(); CloseDialogs(); }
    private void OnDestroy() { if (instance == this) instance = null; }
    public bool HandleBack()
    {
        if (sequence && sequence.IsPlaying && sequence.CurrentPhase != GachaManager.Phase.Summary)
        {
            if (sequence.Multiple) sequence.ShowAll();
            else sequence.Skip();
        }
        else if (resultPanel && resultPanel.activeSelf) ConfirmResult();
        else if (storeController && storeController.CloseProfilePreview()) return true;
        else if (purchasePanel && purchasePanel.activeSelf) purchasePanel.SetActive(false);
        else if (rewardDetails.activeSelf || historyPanel.activeSelf || probabilityPanel.activeSelf) CloseDialogs();
        else
        {
            var navigation = GetComponent<VectorShopNavigation>();
            if (!navigation || navigation.CurrentPage == 0) return false;
            navigation.SelectPage(0);
        }
        return true;
    }

    private void Update()
    {
        if (sequence && sequence.AwaitingAdvance && Input.GetKeyDown(KeyCode.Space)) sequence.Skip();
        if (pending != 0 && Time.unscaledTime - pendingSince > 10)
        { status.text = "연결이 지연되고 있습니다. 다시 확인해 주세요."; if(retryButton != null) retryButton.gameObject.SetActive(true); }
    }
    private void RequestState(int page = 0) => NetworkManager.Instance?.SendShopRequest(0, 0, 1, 0, 0,
        Mathf.Clamp(page, 0, VectorShopState.HistoryPageLimit - 1));
    public static void Receive(byte[] bytes)
    {
        if (instance == null) return;
        try { instance.Apply(VectorShopState.Parse(bytes)); }
        catch (Exception e) { Debug.LogError("[SHOP] " + e.Message); instance.status.text = "상점 정보를 불러오지 못했습니다."; }
    }
    private void Apply(VectorShopState value)
    {
        state = value;
        if(value.status==0) NetworkManager.Instance?.UpdateOutfitOwnership(value);
        if(value.status!=1) MoneyManager.Instance?.SetServerBalances(value.coin0, value.coin1);
        bool transaction = pending != 0 && pending == value.request;
        if (transaction) pending = 0;
        Refresh();
        if (value.status != 0)
        {
            status.text = new[] { "", "상점 데이터 오류", "잘못된 요청", "재화가 부족합니다", "이미 상점에서 보유한 스킨입니다", "저장 실패. 재화는 차감되지 않았습니다" }[Mathf.Clamp(value.status,0,5)];
            return;
        }
        status.text = "";
        if(retryButton != null) retryButton.gameObject.SetActive(false);
        if (transaction && value.rewards.Count > 0)
        {
            CloseDialogs();
            if (isActiveAndEnabled && sequence != null)
                sequence.Play(value.rewards, value.items, ResolveModel, () =>
                {
                    if (value.rewards.Count > 1 || sequence.RevealedMythCount == 0)
                        PresentResults(value.rewards,value.items);
                });
            else ShowResults(value.rewards);
        }
        if (historyPanel.activeSelf) FillHistory();
    }
    private void Refresh()
    {
        if (state == null) return;
        balance.text = ""; // Existing MoneyManager/header is the only balance display.
        RefreshCost();
        var navigation = GetComponent<VectorShopNavigation>();
        if (navigation != null) navigation.Refresh(state, Icon);
        foreach (var button in transactionButtons) if (button != null) button.interactable = pending == 0 && state.status != 1 && state.items.Count > 0;
        foreach (var slot in rewardSlots)
        {
            var item = state.items.FirstOrDefault(i => i.id == slot.itemId);
            slot.root.SetActive(item != null);
            if (item == null) continue;
            slot.icon.sprite = Icon(item);
            slot.label.text = $"{item.DisplayName}\n{state.Chance(item):0.###}% · {(state.owned.Contains(item.id) ? "보유" : "미보유")}";
        }
        if (selected != null) UpdateDescription();
    }
    public void DrawOne() => Transact(1,1,0);
    public void DrawTen() => Transact(1,10,0);
    public void ChangeCurrency()
    {
        currency = 1 - currency;
        RefreshCost();
        UpdateDescription();
    }
    private void RefreshCost()
    {
        if(drawCost!=null) drawCost.text=$"1회  { (currency==0?300:1):N0}    ·    10회  {(currency==0?3000:10):N0}";
        if(currencyButtonLabel!=null) currencyButtonLabel.text=(currency == 0 ? "코인" : "티켓") + " · 변경";
    }
    private void Transact(byte operation, int count, int item)
    {
        if (pending != 0 || state == null || state.status == 1 || state.items.Count == 0 || sequence.IsPlaying) return;
        pending = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0); if (pending == 0) pending = 1;
        pendingOperation = operation; pendingCount = count; pendingItem = item; pendingCurrency = operation == 2 ? 0 : currency;
        SendPending();
    }
    private void SendPending()
    {
        pendingSince = Time.unscaledTime;
        foreach (var button in transactionButtons) if (button != null) button.interactable = false;
        status.text = "처리 중…";
        NetworkManager.Instance?.SendShopRequest(pendingOperation,pendingCurrency,pendingCount,pendingItem,pending,0);
    }
    public void Retry() { if (pending != 0) SendPending(); else RequestState(); }
    public void CloseDialogs()
    {
        if (sequence != null && sequence.CurrentPhase == GachaManager.Phase.Summary) sequence.Dismiss();
        displayedRewards = null;
        displayedCatalog = null;
        foreach (var panel in new[] { rewardDetails, historyPanel, probabilityPanel, resultPanel, purchasePanel }) if (panel != null) panel.SetActive(false);
    }
    public void ShowDetails() => ShowGrade(-1);
    public void ShowGrade(int grade) => ShowSelection(grade, -1);
    public void ShowSelection(int grade, int initialId)
    {
        CloseDialogs(); rewardDetails.SetActive(true);
        for (int i=0;i<rarityGroups.Length;++i) rarityGroups[i].SetActive(grade < 0 || i == grade);
        if (state == null) { status.text = "상점 데이터를 기다리는 중입니다"; RequestState(); return; }
        var item = state.items.FirstOrDefault(i => (grade < 0 || i.grade == grade) && (initialId < 0 || initialId == i.id));
        if (item != null) SelectReward(item.id);
    }
    public void SelectReward(int id)
    {
        selected = state?.items.FirstOrDefault(i => i.id == id);
        if (selected == null) return;
        foreach (var slot in rewardSlots)
        {
            var outline = slot.root.GetComponent<UnityEngine.UI.Outline>();
            if (outline != null) outline.enabled = slot.itemId == id;
        }
        if (sequence) sequence.PreviewSound();
        preview.Present(ResolveModel(selected), GradeColors[selected.grade], selected.kind == 0, selected.OutfitId, selected.skin);
        UpdateDescription();
    }
    private void UpdateDescription()
    {
        if (selected == null || state == null) return;
        description.text = $"<size=32>{selected.DisplayName}</size>\n\n{selected.GradeName} · {(selected.kind == 0 ? "의상 색상 스킨" : "무기 스킨")}\n\n개별 확률 {state.Chance(selected):0.###}%\n{(state.owned.Contains(selected.id) ? "보유 중" : "미보유")}\n\n코인 ×{selected.price:N0}";
    }
    public void ConfirmPurchase()
    {
        if (selected == null) return;
        purchaseItem = selected.id; purchaseText.text = $"{selected.DisplayName}\n코인 ×{selected.price:N0}\n구매하시겠습니까?";
        purchasePanel.SetActive(true);
    }
    public void Purchase() { purchasePanel.SetActive(false); Transact(2,1,purchaseItem); }
    public void ShowProbabilities()
    {
        CloseDialogs(); probabilityPanel.SetActive(true);
        if (state == null) return;
        probabilityText.text = "신화 5% · 희귀 24% · 고급 71%\n등급 내 무기 스킨과 캐릭터별 의상 묶음은 균등 확률입니다. 의상은 4색 중 1색을 균등 추첨합니다.\n매 회 독립 추첨 / 천장 없음\n1회: 코인 300 또는 티켓 1 / 10회: 코인 3,000 또는 티켓 10\n중복 환급(코인): 신화150 · 희귀75 · 고급30\n\n" + string.Join("\n", state.items.OrderBy(i => i.grade).Select(i => $"[{i.GradeName}] {i.DisplayName}   {state.Chance(i):0.######}%"));
    }
    public void ShowHistory() { CloseDialogs(); historyPanel.SetActive(true); FillHistory(); RequestState(); }
    public void PreviousHistory() { if (state != null && state.page > 0) RequestState(state.page - 1); }
    public void NextHistory() { if (state != null && state.page + 1 < Mathf.Min(state.pages, VectorShopState.HistoryPageLimit)) RequestState(state.page + 1); }
    private void FillHistory()
    {
        if (state == null) return;
        historyPage.text = $"{state.page+1} / {state.pages}";
        historyText.lineSpacing = 10f;
        historyText.text = state.history.Count == 0 ? "아직 획득 기록이 없습니다." : string.Join("\n", state.history.Select(r => $"{DateTimeOffset.FromUnixTimeSeconds(r.time).ToLocalTime():yyyy-MM-dd HH:mm:ss}   {state.items.FirstOrDefault(i=>i.id==r.item)?.DisplayName}   {(r.duplicate ? $"중복 · 코인 +{r.refund}" : "NEW ×1")}"));
    }
    private void ShowResults(IReadOnlyList<VectorShopReward> rewards) => PresentResults(rewards, state.items);

    private void PresentResults(IReadOnlyList<VectorShopReward> rewards, IReadOnlyList<VectorShopItem> catalog)
    {
        // Reopening a card is entirely local, even if the server refreshes the catalog meanwhile.
        displayedRewards = rewards;
        displayedCatalog = catalog;
        bool single = rewards.Count == 1;
        resultGrid.SetActive(!single);
        weaponReceipt.studio.gameObject.SetActive(false);
        resultPanel.transform.SetAsLastSibling();
        resultPanel.SetActive(true);
        if (single)
        {
            OpenResult(0);
            return;
        }

        for (int i=0;i<resultSlots.Length;++i)
        {
            var slot = resultSlots[i];
            slot.root.SetActive(i < rewards.Count);
            if (i >= rewards.Count) continue;
            var reward = rewards[i];
            var item = catalog.FirstOrDefault(x => x.id == reward.item);
            var accent = item == null ? Color.white : GradeColors[item.grade];
            slot.icon.sprite = item == null ? null : Icon(item);
            slot.icon.enabled = slot.icon.sprite;
            slot.icon.material = item != null && item.kind == 1 ? weaponIconMaterial : null;
            slot.root.GetComponent<Image>().color = Color.Lerp(new Color32(13,21,37,255),accent,.17f);
            slot.rarity.color = slot.gradeLabel.color = accent;
            slot.gradeLabel.text = item?.GradeName ?? "";
            slot.label.text = item?.DisplayName ?? $"보상 #{reward.item}";
            slot.acquisition.text = reward.duplicate ? $"코인 +{reward.refund}" : "NEW";
            slot.acquisition.color = reward.duplicate ? new Color32(255,212,132,255) : Color.white;
        }
    }

    public void OpenResult(int index)
    {
        if (displayedRewards == null || (uint)index >= displayedRewards.Count) return;
        var reward = displayedRewards[index];
        var item = displayedCatalog.FirstOrDefault(x => x.id == reward.item);
        var accent = item == null ? Color.white : GradeColors[item.grade];
        resultGrid.SetActive(false);
        var stage = weaponReceipt.studio;
        stage.gameObject.SetActive(true);
        weaponReceipt.gameObject.SetActive(true);
        var model = item == null ? null : ResolveModel(item);
        bool rendered = model && weaponReceipt.PresentReceipt(model, accent, item.grade == 0, item.OutfitId, item.skin);
        weaponReceipt.gameObject.SetActive(rendered);
        receiptHint.gameObject.SetActive(rendered);
        receiptFallback.sprite = !rendered && item != null ? Icon(item) : null;
        receiptFallback.material = item != null && item.kind == 1 ? weaponIconMaterial : null;
        receiptFallback.gameObject.SetActive(receiptFallback.sprite != null);
        if (!rendered)
        {
            stage.Prepare(-1,accent,false,true);
            stage.Focus(1);
        }
        receiptGrade.text = item == null ? "획득한 보상" : item.GradeName + (item.kind == 0 ? "    /    의상 스킨" : "    /    무기 스킨");
        receiptGrade.color = receiptConfirm.targetGraphic.color = accent;
        receiptName.text = item?.DisplayName ?? $"보상 #{reward.item}";
        receiptStatus.text = reward.duplicate ? $"중복 획득   ·   코인 +{reward.refund}" : "신규 획득";
        receiptStatus.color = reward.duplicate ? Color.white : accent;
        receiptAction.text = displayedRewards.Count > 1 ? "목록으로     ESC" : "확인     ESC";
    }

    public void ConfirmResult()
    {
        if (displayedRewards != null && displayedRewards.Count > 1 && !resultGrid.activeSelf)
        {
            weaponReceipt.studio.gameObject.SetActive(false);
            resultGrid.SetActive(true);
            return;
        }
        CloseDialogs();
    }
    // Catalog model order is Casual1, PicoChan, UnityChan and Controller.
    public Sprite[] characterCards;
    public Sprite Icon(VectorShopItem item)
    {
        if (item.kind == 0 && item.model >= 0 && characterCards != null && item.model < characterCards.Length && characterCards[item.model])
            return characterCards[item.model];
        icons.TryGetValue(item.kind == 0 ? "character_"+item.model : $"weapon_{item.model}_{item.skin}", out var icon); return icon;
    }
    private GameObject ResolveModel(VectorShopItem item) => item.kind == 0
        ? Resources.Load<GameObject>("LobbyCharacter/" + new[] { "Casual1","PicoChan","unitychan","Controller" }[Mathf.Clamp(item.model,0,3)])
        : skins?.GetById(item.model,item.skin)?.visualModelPrefab;
}
