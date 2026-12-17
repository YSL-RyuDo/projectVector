using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Both the character detail view and the existing preset picker use one preview.
// Only a successful server reply can change the equipped color.
public sealed class CharacterWardrobe : MonoBehaviour
{
    public GameObject choices;
    public HeroMastery mastery;
    public Button basic, apply, presetApply;
    public Button[] colors;
    public Image[] swatches, presetSwatches;
    public TMP_Text[] colorNames, presetColors;
    public TMP_Text applyText, presetTitle, presetInfo, presetApplyText;
    public SkinSelectionPanelUI selection;
    GameObject model;
    NetworkManager network;
    int hero = -1;
    int preview;
    bool manual, pending, failed;
    float deadline;
    public int ChangedSlots { get; private set; }

    void Awake()
    {
        basic.onClick.AddListener(() => Select(0));
        for (int i=0; i<colors.Length; i++)
        {
            int style = i+1;
            colors[i].onClick.AddListener(() => Select(style));
        }
        apply.onClick.AddListener(Equip);
        presetApply.onClick.AddListener(Equip);
        selection.SelectionChanged += Select;
    }

    void OnDestroy()
    {
        if (selection) selection.SelectionChanged -= Select;
        if (network) network.WardrobeChanged -= Receive;
    }

    public void Show(GameObject instance,int id)
    {
        if (network) network.WardrobeChanged -= Receive;
        network = NetworkManager.Instance;
        if (network) network.WardrobeChanged += Receive;
        hero = id;
        if(mastery) mastery.Bind(id);
        model = instance;
        manual = failed = pending = false;
        preview = network ? network.WearingOutfit(hero) : 0;
        if (network && !network.WardrobeReady) network.SendWardrobe(0,0);
        Refresh();
    }

    void Select(int index)
    {
        if (pending || (uint)index > 4) { SyncPreset(); return; }
        manual = true;
        failed = false;
        preview = index;
        Refresh();
    }

    void Equip()
    {
        if (!network || pending || !network.WardrobeReady ||
            (preview != 0 && !network.OwnsOutfit(hero,preview)) || preview == network.WearingOutfit(hero)) return;
        pending = true;
        deadline = Time.unscaledTime + 6;
        Refresh();
        network.SendWardrobe((byte)(preview+1),hero);
    }

    void Update()
    {
        if (!pending || Time.unscaledTime < deadline) return;
        pending = false;
        failed = true;
        Refresh();
        if (network) network.SendWardrobe(0,0);
    }

    void Receive(int status,int action,int id)
    {
        if (action != 0 && id == hero)
        {
            failed = status != 0;
            pending = false;
            if (!failed) manual = false;
        }
        if (!manual) preview = network.WearingOutfit(hero);
        Refresh();
    }

    public void SyncPreset()
    {
        if (selection.isActiveAndEnabled && selection.SelectedIndex != preview)
            selection.SyncSelection(preview);
    }

    void Refresh()
    {
        if (!model || (uint)hero >= 4) return;
        ChangedSlots = OutfitPalette.Apply(model,hero,preview);
        GetComponent<CharacterPanelController>().RenderCharacterPreview();
        SyncPreset();
        bool ready = network && network.WardrobeReady;
        bool locked = preview != 0 && (!network || !network.OwnsOutfit(hero,preview));
        bool equipped = ready && preview == network.WearingOutfit(hero);
        var active = new Color32(35,113,146,255);
        var idle = new Color32(37,54,73,255);
        basic.image.color = preview == 0 ? active : idle;
        for (int i=0;i<colors.Length;i++)
        {
            int index = OutfitPalette.Index(hero,i+1);
            presetSwatches[i].color = swatches[i].color = OutfitPalette.Swatches[index];
            colorNames[i].text = presetColors[i].text = OutfitPalette.Names[index];
            colors[i].image.color = preview == i+1 ? active : idle;
        }
        presetTitle.text = preview != 0 ? OutfitPalette.Names[OutfitPalette.Index(hero,preview)] : "기본 색상";
        presetInfo.text = preview == 0 ? "기본 제공" : locked ? "상점 구매 또는 보급 뽑기로 획득" : "보유 중";
        apply.interactable = presetApply.interactable = ready && !locked && !equipped && !pending;
        applyText.text = presetApplyText.text = pending ? "저장 중" : !ready ? "보유 정보 확인 중" :
            locked ? "미보유 · 상점에서 획득" : equipped ? "장착 중" : failed ? "다시 시도" : "장착";
    }
}
