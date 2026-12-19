using TMPro;
using UnityEngine;
using UnityEngine.UI;

// All rows and indicators are saved in Lobby.unity. Runtime changes only state.
public sealed class NormalModeMenu : MonoBehaviour
{
    public GameObject panel;
    public Button demolitionButton, deathmatchButton, trainButton;
    public GameObject demolitionCheck, deathmatchCheck, trainCheck;
    public Image demolitionBackground, deathmatchBackground, trainBackground;
    public TMP_Text selectionText, modeDescription;
    [SerializeField] private GameObject[] soloRules;
    [SerializeField] private RawImage operationBackdrop;
    [SerializeField] private Texture cityBackdrop, trainBackdrop;
    public GamePanelController controller;
    public bool IsOpen => panel && panel.activeSelf;
    static readonly Color Normal = new(.10f,.105f,.12f,1);
    static readonly Color Selected = new(.25f,.235f,.18f,1);
    void Awake()
    {
        demolitionButton.onClick.AddListener(() => controller.SelectNormalVariant(false));
        deathmatchButton.onClick.AddListener(() => controller.SelectNormalVariant(true));
        trainButton.onClick.AddListener(() => controller.SelectNormalVariant(false,true));
        Close();
    }
    public void Toggle() { if(panel) panel.SetActive(!panel.activeSelf); }
    public void Close() { if(panel) panel.SetActive(false); }
    public void Select(bool deathmatch, bool train=false, bool ranked=false)
    {
        foreach (var rule in soloRules) rule.SetActive(deathmatch);
        operationBackdrop.texture = train ? trainBackdrop : cityBackdrop;
        trainCheck.SetActive(train);
        trainBackground.color=train?Selected:Normal;
        demolitionCheck.SetActive(!deathmatch && !train); deathmatchCheck.SetActive(deathmatch);
        demolitionBackground.color=deathmatch||train?Normal:Selected;
        deathmatchBackground.color=deathmatch?Selected:Normal;
        modeDescription.text = ranked ? "랭크전" : train ? "열차 호송" : deathmatch ? "데스매치" : "일반 폭파";
        selectionText.text = train ? "3 대 3   /   호송   /   15분" : deathmatch ? "6인 개인전" : "3 대 3   /   폭파";
    }
    void Update()
    {
        if(!IsOpen) return;
        if(Input.GetMouseButtonDown(0) &&
            !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform,Input.mousePosition,GetComponentInParent<Canvas>().worldCamera) &&
            !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)panel.transform,Input.mousePosition,GetComponentInParent<Canvas>().worldCamera)) Close();
    }
}
