using TMPro;
using UnityEngine;
using UnityEngine.UI;

// All rows and indicators are saved in Lobby.unity. Runtime changes only state.
public sealed class NormalModeMenu : MonoBehaviour
{
    public GameObject panel;
    public Button demolitionButton, deathmatchButton;
    public GameObject demolitionCheck, deathmatchCheck;
    public Image demolitionBackground, deathmatchBackground;
    public TMP_Text selectionText, modeDescription;
    public GamePanelController controller;
    public bool IsOpen => panel && panel.activeSelf;
    static readonly Color Normal = new(.10f,.105f,.12f,1);
    static readonly Color Selected = new(.25f,.235f,.18f,1);
    void Awake()
    {
        demolitionButton.onClick.AddListener(() => controller.SelectNormalVariant(false));
        deathmatchButton.onClick.AddListener(() => controller.SelectNormalVariant(true));
        Close();
    }
    public void Toggle() { if(panel) panel.SetActive(!panel.activeSelf); }
    public void Close() { if(panel) panel.SetActive(false); }
    public void Select(bool deathmatch)
    {
        demolitionCheck.SetActive(!deathmatch); deathmatchCheck.SetActive(deathmatch);
        demolitionBackground.color=deathmatch?Normal:Selected;
        deathmatchBackground.color=deathmatch?Selected:Normal;
        if(modeDescription)modeDescription.text=deathmatch?"6인 개인전 · 30킬 또는 5분":"3대3 팀 전투";
        if(selectionText) selectionText.text=deathmatch?"데스매치 · 6인 개인전":"일반 폭파 · 3대3";
    }
    void Update()
    {
        if(!IsOpen) return;
        if(Input.GetKeyDown(KeyCode.Escape)) {Close();return;}
        if(Input.GetMouseButtonDown(0) &&
            !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform,Input.mousePosition,GetComponentInParent<Canvas>().worldCamera) &&
            !RectTransformUtility.RectangleContainsScreenPoint((RectTransform)panel.transform,Input.mousePosition,GetComponentInParent<Canvas>().worldCamera)) Close();
    }
}
