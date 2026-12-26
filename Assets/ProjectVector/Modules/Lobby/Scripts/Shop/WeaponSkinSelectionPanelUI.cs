using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public sealed class WeaponSkinSelectionPanelUI : MonoBehaviour
{
    [Header("Preview")]
    [SerializeField] private CharacterPanelController characterPanelController;
    [SerializeField] private WeaponPreviewCategory weaponCategory;

    [Header("Weapon And Skin Button Templates")]
    [SerializeField] private Button[] weaponButtons;
    [SerializeField] private Button[] skinButtons;
    [SerializeField] private RectTransform skinSelectionCheckMark;

    [SerializeField] private TMP_Text listHeading, detailHeading, selectedSkinName;

    [Header("Skin Selection Colors")]
    [SerializeField] private Color normalSkinColor = new Color(1f, 1f, 1f, 0f);
    [SerializeField] private Color selectedSkinColor = new Color(1f, 1f, 1f, 0.4f);
    [SerializeField] private string skinIndicatorObjectName = "Image (1)";
    [SerializeField] private string skinNameObjectName = "Text (TMP) (1)";

    [Header("Local Selection State")]
    [SerializeField] private int selectedWeaponIndex;
    [SerializeField] private int[] selectedSkinByWeapon;

    private UnityAction[] weaponButtonActions;
    private UnityAction[] skinButtonActions;
    private Image[] skinSelectionIndicators;

    private struct SkinIndicatorStyle
    {
        public Vector2 AnchorMin;
        public Vector2 AnchorMax;
        public Vector2 Pivot;
        public Vector2 AnchoredPosition;
        public Vector2 SizeDelta;
        public Color Color;
    }

    private SkinIndicatorStyle selectedIndicatorStyle;
    private SkinIndicatorStyle normalIndicatorStyle;
    private bool hasSkinIndicatorStyles;

    private Vector2 checkAnchorMin;
    private Vector2 checkAnchorMax;
    private Vector2 checkPivot;
    private Vector2 checkAnchoredPosition;
    private Vector2 checkSizeDelta;

    public int SelectedWeaponIndex => selectedWeaponIndex;
    public int SelectedServerWeaponId => GetWeaponEntry(selectedWeaponIndex)?.WeaponId ?? -1;
    public event Action<int> WeaponSelectionChanged;
    public event Action<int, int> SkinSelectionChanged;

    private void Awake()
    {
        EnsureLocalSelectionState();
        CacheCheckMarkLayout();
        CacheSkinIndicatorStyles();
        BindButtons();
        SubscribeToServerLoadout();
        ApplyWeaponSelection(selectedWeaponIndex, false);
        ApplyServerLoadout();
    }

    private void OnDestroy()
    {
        UnbindButtons();
        UnsubscribeFromServerLoadout();
    }

    public void SelectWeapon(int weaponIndex)
    {
        ApplyWeaponSelection(weaponIndex, true);
    }

    public void SelectSkin(int skinIndex)
    {
        if (!IsValidWeaponIndex(selectedWeaponIndex) || !IsValidSkinIndex(skinIndex))
            return;

        bool selectionChanged = selectedSkinByWeapon[selectedWeaponIndex] != skinIndex;
        selectedSkinByWeapon[selectedWeaponIndex] = skinIndex;
        RefreshSkinSelection();
        UpdateWeaponPreview();

        if (selectionChanged)
        {
            SkinSelectionChanged?.Invoke(SelectedServerWeaponId, skinIndex);

            if (NetworkManager.Instance != null)
            {
                int skinId = characterPanelController != null
                    ? characterPanelController.GetWeaponSkinId(
                        weaponCategory,
                        selectedWeaponIndex,
                        skinIndex)
                    : skinIndex;
                int characterId = characterPanelController != null
                    ? characterPanelController.CurrentPreviewCharacterId
                    : -1;

                if (characterId >= 0)
                {
                    NetworkManager.Instance.SendWeaponSkinSelect(
                        characterId,
                        SelectedServerWeaponId,
                        skinId
                    );
                }
            }
        }
    }

    public int GetSelectedSkinIndex(int weaponIndex)
    {
        if (!IsValidWeaponIndex(weaponIndex))
            return 0;

        return selectedSkinByWeapon[weaponIndex];
    }

    public int GetSelectedSkinIndexByServerWeaponId(int weaponId)
    {
        for (int i = 0; i < weaponButtons.Length; i++)
        {
            if (GetWeaponEntry(i)?.WeaponId == weaponId)
                return GetSelectedSkinIndex(i);
        }

        return 0;
    }

    private void ApplyWeaponSelection(int weaponIndex, bool notify)
    {
        if (!IsValidWeaponIndex(weaponIndex))
            return;

        bool selectionChanged = selectedWeaponIndex != weaponIndex;
        selectedWeaponIndex = weaponIndex;

        RefreshWeaponSelection();
        RefreshAvailableSkins();
        RefreshSkinSelection();
        UpdateWeaponPreview();

        if (notify && selectionChanged)
            WeaponSelectionChanged?.Invoke(SelectedServerWeaponId);
    }


    private WeaponPreviewEntry GetWeaponEntry(int categoryIndex)
    {
        return characterPanelController != null
            ? characterPanelController.GetWeaponPreviewEntry(weaponCategory, categoryIndex)
            : null;
    }

    private void EnsureLocalSelectionState()
    {
        int weaponCount = weaponButtons?.Length ?? 0;
        if (weaponCount == 0)
            return;

        if (selectedSkinByWeapon == null || selectedSkinByWeapon.Length != weaponCount)
        {
            int[] previousState = selectedSkinByWeapon;
            selectedSkinByWeapon = new int[weaponCount];

            if (previousState != null)
            {
                int copyCount = Mathf.Min(previousState.Length, selectedSkinByWeapon.Length);
                Array.Copy(previousState, selectedSkinByWeapon, copyCount);
            }
        }

        selectedWeaponIndex = Mathf.Clamp(selectedWeaponIndex, 0, weaponCount - 1);

        for (int i = 0; i < selectedSkinByWeapon.Length; i++)
        {
            int maxSkinIndex = Mathf.Max(0, GetSkinCount(i) - 1);
            selectedSkinByWeapon[i] = Mathf.Clamp(selectedSkinByWeapon[i], 0, maxSkinIndex);
        }
    }

    private void BindButtons()
    {
        weaponButtonActions = new UnityAction[weaponButtons?.Length ?? 0];
        for (int i = 0; i < weaponButtonActions.Length; i++)
        {
            int capturedIndex = i;
            weaponButtonActions[i] = () => SelectWeapon(capturedIndex);

            if (weaponButtons[i] != null)
                weaponButtons[i].onClick.AddListener(weaponButtonActions[i]);
        }

        skinButtonActions = new UnityAction[skinButtons?.Length ?? 0];
        for (int i = 0; i < skinButtonActions.Length; i++)
        {
            int capturedIndex = i;
            skinButtonActions[i] = () => SelectSkin(capturedIndex);

            if (skinButtons[i] != null)
                skinButtons[i].onClick.AddListener(skinButtonActions[i]);
        }
    }

    private void UnbindButtons()
    {
        for (int i = 0; i < (weaponButtonActions?.Length ?? 0); i++)
        {
            if (weaponButtons != null && i < weaponButtons.Length && weaponButtons[i] != null)
                weaponButtons[i].onClick.RemoveListener(weaponButtonActions[i]);
        }

        for (int i = 0; i < (skinButtonActions?.Length ?? 0); i++)
        {
            if (skinButtons != null && i < skinButtons.Length && skinButtons[i] != null)
                skinButtons[i].onClick.RemoveListener(skinButtonActions[i]);
        }
    }

    private void RefreshWeaponSelection()
    {
        for (int i = 0; i < weaponButtons.Length; i++)
        {
            Button button = weaponButtons[i];
            if (button == null)
                continue;

            Outline outline = button.GetComponent<Outline>();
            if (outline != null)
                outline.enabled = i == selectedWeaponIndex;
        }
    }

    private void RefreshSkinSelection()
    {
        if (!IsValidWeaponIndex(selectedWeaponIndex) || skinButtons == null || skinButtons.Length == 0)
        {
            if (skinSelectionCheckMark != null)
                skinSelectionCheckMark.gameObject.SetActive(false);

            return;
        }

        int selectedSkinIndex = selectedSkinByWeapon[selectedWeaponIndex];
        var entry = GetWeaponEntry(selectedWeaponIndex);
        if (entry != null)
        {
            string title = entry.DisplayName + " \uC2A4\uD0A8 \uBAA9\uB85D";
            listHeading.text = detailHeading.text = title;
            selectedSkinName.text = characterPanelController.GetWeaponSkinDisplayName(
                weaponCategory, selectedWeaponIndex, selectedSkinIndex);
        }

        for (int i = 0; i < skinButtons.Length; i++)
        {
            Button button = skinButtons[i];
            bool isSelected = i == selectedSkinIndex;

            if (button != null && button.gameObject.activeSelf && button.targetGraphic != null)
                button.targetGraphic.color = isSelected ? selectedSkinColor : normalSkinColor;

            if (skinSelectionIndicators != null && i < skinSelectionIndicators.Length &&
                skinSelectionIndicators[i] != null)
            {
                ApplyIndicatorStyle(
                    skinSelectionIndicators[i],
                    isSelected ? selectedIndicatorStyle : normalIndicatorStyle);
            }
        }

        MoveCheckMark(selectedSkinIndex);
    }

    private void UpdateWeaponPreview()
    {
        if (characterPanelController != null)
        {
            int skinIndex = IsValidWeaponIndex(selectedWeaponIndex)
                ? selectedSkinByWeapon[selectedWeaponIndex]
                : 0;
            characterPanelController.SelectWeaponSkin(weaponCategory, selectedWeaponIndex, skinIndex);
        }
    }

    private void SubscribeToServerLoadout()
    {
        if (NetworkManager.Instance != null)
            NetworkManager.Instance.WeaponSkinLoadoutChanged += OnServerLoadoutChanged;

        if (characterPanelController != null)
            characterPanelController.PreviewCharacterChanged += OnPreviewCharacterChanged;
    }

    private void UnsubscribeFromServerLoadout()
    {
        if (NetworkManager.Instance != null)
            NetworkManager.Instance.WeaponSkinLoadoutChanged -= OnServerLoadoutChanged;

        if (characterPanelController != null)
            characterPanelController.PreviewCharacterChanged -= OnPreviewCharacterChanged;
    }

    private void OnServerLoadoutChanged(int characterId)
    {
        if (characterPanelController == null ||
            characterPanelController.CurrentPreviewCharacterId != characterId)
        {
            return;
        }

        ApplyServerLoadout();
    }

    private void OnPreviewCharacterChanged(int characterId)
    {
        if (NetworkManager.Instance != null &&
            NetworkManager.Instance.HasWeaponSkinLoadout(characterId))
        {
            ApplyServerLoadout();
            return;
        }

        for (int i = 0; i < (selectedSkinByWeapon?.Length ?? 0); i++)
            selectedSkinByWeapon[i] = 0;

        RefreshAvailableSkins();
        RefreshSkinSelection();
        UpdateWeaponPreview();
    }

    private void ApplyServerLoadout()
    {
        int characterId = characterPanelController != null
            ? characterPanelController.CurrentPreviewCharacterId
            : -1;

        if (NetworkManager.Instance == null ||
            characterId < 0 ||
            !NetworkManager.Instance.HasWeaponSkinLoadout(characterId) ||
            characterPanelController == null ||
            selectedSkinByWeapon == null)
        {
            return;
        }

        for (int weaponIndex = 0; weaponIndex < selectedSkinByWeapon.Length; weaponIndex++)
        {
            WeaponPreviewEntry entry = GetWeaponEntry(weaponIndex);
            if (entry == null)
                continue;

            int skinId = NetworkManager.Instance.GetEquippedWeaponSkinId(characterId, entry.WeaponId);
            selectedSkinByWeapon[weaponIndex] = characterPanelController.FindWeaponSkinIndex(
                weaponCategory,
                weaponIndex,
                skinId);
        }

        RefreshAvailableSkins();
        RefreshSkinSelection();
        UpdateWeaponPreview();
    }

    private void RefreshAvailableSkins()
    {
        int skinCount = GetSkinCount(selectedWeaponIndex);

        for (int i = 0; i < (skinButtons?.Length ?? 0); i++)
        {
            Button button = skinButtons[i];
            if (button == null)
                continue;

            bool isAvailable = i < skinCount;
            button.gameObject.SetActive(isAvailable);
            if (isAvailable)
                SetSkinButtonLabel(button, i);
        }

        if (IsValidWeaponIndex(selectedWeaponIndex))
        {
            selectedSkinByWeapon[selectedWeaponIndex] = Mathf.Clamp(
                selectedSkinByWeapon[selectedWeaponIndex],
                0,
                Mathf.Max(0, skinCount - 1));
        }
    }

    private void SetSkinButtonLabel(Button button, int skinIndex)
    {
        TextMeshProUGUI[] labels = button.GetComponentsInChildren<TextMeshProUGUI>(true);
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i].name != skinNameObjectName)
                continue;

            labels[i].text = characterPanelController != null
                ? characterPanelController.GetWeaponSkinDisplayName(weaponCategory, selectedWeaponIndex, skinIndex)
                : skinIndex == 0 ? "기본" : $"?�킨 {skinIndex}";
            break;
        }
    }

    private int GetSkinCount(int weaponIndex)
    {
        if (characterPanelController == null)
            return skinButtons?.Length ?? 0;

        return characterPanelController.GetWeaponSkinCount(weaponCategory, weaponIndex);
    }

    private void CacheSkinIndicatorStyles()
    {
        skinSelectionIndicators = new Image[skinButtons?.Length ?? 0];

        for (int i = 0; i < skinSelectionIndicators.Length; i++)
        {
            Transform indicatorTransform = skinButtons[i] != null
                ? skinButtons[i].transform.Find(skinIndicatorObjectName)
                : null;
            skinSelectionIndicators[i] = indicatorTransform != null
                ? indicatorTransform.GetComponent<Image>()
                : null;
        }

        Image selectedTemplate = skinSelectionIndicators.Length > 0 ? skinSelectionIndicators[0] : null;
        Image normalTemplate = skinSelectionIndicators.Length > 1 ? skinSelectionIndicators[1] : selectedTemplate;
        if (selectedTemplate == null || normalTemplate == null)
            return;

        selectedIndicatorStyle = CaptureIndicatorStyle(selectedTemplate);
        normalIndicatorStyle = CaptureIndicatorStyle(normalTemplate);
        hasSkinIndicatorStyles = true;
    }

    private static SkinIndicatorStyle CaptureIndicatorStyle(Image indicator)
    {
        RectTransform rect = indicator.rectTransform;
        return new SkinIndicatorStyle
        {
            AnchorMin = rect.anchorMin,
            AnchorMax = rect.anchorMax,
            Pivot = rect.pivot,
            AnchoredPosition = rect.anchoredPosition,
            SizeDelta = rect.sizeDelta,
            Color = indicator.color
        };
    }

    private void ApplyIndicatorStyle(Image indicator, SkinIndicatorStyle style)
    {
        if (!hasSkinIndicatorStyles || indicator == null)
            return;

        RectTransform rect = indicator.rectTransform;
        rect.anchorMin = style.AnchorMin;
        rect.anchorMax = style.AnchorMax;
        rect.pivot = style.Pivot;
        rect.anchoredPosition = style.AnchoredPosition;
        rect.sizeDelta = style.SizeDelta;
        indicator.color = style.Color;
    }

    private void CacheCheckMarkLayout()
    {
        if (skinSelectionCheckMark == null)
            return;

        checkAnchorMin = skinSelectionCheckMark.anchorMin;
        checkAnchorMax = skinSelectionCheckMark.anchorMax;
        checkPivot = skinSelectionCheckMark.pivot;
        checkAnchoredPosition = skinSelectionCheckMark.anchoredPosition;
        checkSizeDelta = skinSelectionCheckMark.sizeDelta;
    }

    private void MoveCheckMark(int skinIndex)
    {
        if (skinSelectionCheckMark == null || !IsValidSkinIndex(skinIndex))
            return;

        Button selectedButton = skinButtons[skinIndex];
        if (selectedButton == null)
        {
            skinSelectionCheckMark.gameObject.SetActive(false);
            return;
        }

        skinSelectionCheckMark.SetParent(selectedButton.transform, false);
        skinSelectionCheckMark.anchorMin = checkAnchorMin;
        skinSelectionCheckMark.anchorMax = checkAnchorMax;
        skinSelectionCheckMark.pivot = checkPivot;
        skinSelectionCheckMark.anchoredPosition = checkAnchoredPosition;
        skinSelectionCheckMark.sizeDelta = checkSizeDelta;
        skinSelectionCheckMark.SetAsLastSibling();
        skinSelectionCheckMark.gameObject.SetActive(true);
    }

    private bool IsValidWeaponIndex(int index)
    {
        return weaponButtons != null && index >= 0 && index < weaponButtons.Length;
    }

    private bool IsValidSkinIndex(int index)
    {
        return skinButtons != null && index >= 0 && index < skinButtons.Length &&
               index < GetSkinCount(selectedWeaponIndex) && skinButtons[index] != null &&
               skinButtons[index].gameObject.activeSelf;
    }
}
