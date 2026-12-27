using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;

public enum PreviewObjectType
{
    Character,
    PrimaryWeapon,
    SecondaryWeapon,
    MeleeWeapon,
}

[System.Serializable]
public class CharacterData
{
    public int characterId;
    public string characterName;
    public string roleName;
    public Sprite roleLogo;
    public Sprite[] skillIcons;
    public GameObject characterPrefab;
    public Sprite characterSprite;
    public bool isOwned;
    public GameObject lockImage;

    public UnityEngine.UI.Button selectButton;
    public UnityEngine.UI.Outline outline;

    [TextArea] public string qSkillName;
    [TextArea] public string qSkillDesc;

    [TextArea] public string wSkillName;
    [TextArea] public string wSkillDesc;

    [TextArea] public string eSkillName;
    [TextArea] public string eSkillDesc;

    [TextArea] public string rSkillName;
    [TextArea] public string rSkillDesc;
}

public class CharacterPanelController : MonoBehaviour
{
    [Header("Data Settings - Characters")]
    [SerializeField] private CharacterData[] characters;

    [Header("Data Settings - Equipments")]
    [SerializeField] private PreviewObjectData[] primaryWeapons;
    [SerializeField] private PreviewObjectData[] secondaryWeapons;
    [SerializeField] private PreviewObjectData[] meleeWeapons;
    [SerializeField] private WeaponPreviewCatalog weaponPreviewCatalog;

    [Header("Currently Selected Equipment Indexes")]
    [SerializeField] private int selectedPrimaryIndex = 0;
    [SerializeField] private int selectedSecondaryIndex = 0;
    [SerializeField] private int selectedMeleeIndex = 0;
    [SerializeField] private int selectedPrimarySkinIndex = 0;
    [SerializeField] private int selectedSecondarySkinIndex = 0;
    [SerializeField] private int selectedMeleeSkinIndex = 0;

    [Header("UI References")]
    [SerializeField] private GameObject characterPanel;
    [SerializeField] private TMP_Text roleLabel;
    [SerializeField] private Image[] skillImages = System.Array.Empty<Image>();
    public const string SkillKeys = "QCEX";
    [SerializeField] private GameObject detail;
    [SerializeField] private RawImage previewRawImage;
    [SerializeField] private Image preview2DImage;
    [SerializeField] private Image jobPortrait;
    [SerializeField] private TMP_Text dimensionCaption;
    [SerializeField] private TextMeshProUGUI characterNameText;
    [SerializeField] private TextMeshProUGUI skillNameText;
    [SerializeField] private TextMeshProUGUI skillDescText;
    [SerializeField] private ScrollRect descriptionScrollRect;
    [SerializeField] private Button equipButton;

    [SerializeField] private GameObject _profilePanel;
    [SerializeField] private GameObject _navigationPanel;

    [Header("Preset Root")]
    [SerializeField] private GameObject _presetPanel;

    [Header("Preset Parent Panel")]
    [SerializeField] private GameObject _skinPanel;
    [SerializeField] private GameObject _customizePanel;
    [SerializeField] private GameObject _backgroundStoryPanel;

    [Header("Preset Child Panel")]
    [SerializeField] private GameObject c_skinPanel;
    [SerializeField] private GameObject c_primaryWeaponPanel;
    [SerializeField] private GameObject c_secondaryWeaponPanel;
    [SerializeField] private GameObject c_meleeWeaponPanel;

    [Header("Preset Navigation Button")]
    [SerializeField] private Button n_SkinButton;
    [SerializeField] private Button n_CustomizationButton;
    [SerializeField] private Button n_BackgroundStoryButton;

    [Header("Preset Button")]
    [SerializeField] private Button _skinButton;
    [SerializeField] private Button _primaryWeponButton;
    [SerializeField] private Button _secondaryWeponButton;
    [SerializeField] private Button _meleeWeponButton;

    [Header("Spawn Settings")]
    [SerializeField] private Transform _objectSpawnPoint;

    [Header("Weapon Mount & Animation Settings")]
    [Tooltip("캐릭터 뼈대 하위에 만든 무기 장착용 소켓 오브젝트 이름")]
    [SerializeField] private string weaponSocketName = "RightHandSocket";

    [Header("Rotation Settings")]
    [SerializeField] private float rotationSpeed = 2f;
    private float lastMouseX;

    private float resetRotationSpeed = 720f; // 정면 복귀 속도
    private bool isResettingRotation = false;

    private int currentEquippedCharacterId = -1;
    private int currentPreviewCharacterId = -1;

    private GameObject currentSpawnedModel;  // 스폰된 캐릭터 3D 모델
    private GameObject currentSpawnedWeapon; // 손에 장착된 무기 3D 모델
    public CharacterWardrobe wardrobe;
    private bool isView3D = true;

    private int currentWeaponAnimIndex = -1; // 현재 애니메이션 파라미터 상태 기록

    public Transform ObjectSpawnPoint => _objectSpawnPoint;
    public int CurrentPreviewCharacterId => currentPreviewCharacterId;
    public event System.Action<int> PreviewCharacterChanged;

    private enum PresetState
    {
        skin,
        customize,
        backgroundStory
    }

    private enum PreviewState
    {
        skin,
        primaryWepon,
        secondaryWepon,
        meleeWepon,
    }

    private PresetState _presetState = PresetState.skin;
    private PreviewState _previewState = PreviewState.skin;

    void Start()
    {
        _presetState = PresetState.skin;
        _previewState = PreviewState.skin;

        OnNSkinButton();

        DisableAllOutlines();
        SetSelectButtonsInteractable();
    }

    [SerializeField] private GameObject captureNotice;
    private float noticeUntil;
    [SerializeField] private TMP_Text[] spinLabels;
    private bool spinning, zoomed;

    private void SetSpinning(bool value)
    {
        if (spinning == value) return;
        spinning = value;
        foreach (var caption in spinLabels)
            if (caption) caption.text = value ? "\uD68C\uC804 \uC815\uC9C0" : "\uC790\uB3D9 \uD68C\uC804";
    }

    private void Update()
    {
        if (characterPanel && characterPanel.activeInHierarchy)
        {
            if (captureNotice && captureNotice.activeSelf && Time.unscaledTime >= noticeUntil)
                captureNotice.SetActive(false);
            if (spinning && currentSpawnedModel)
                currentSpawnedModel.transform.Rotate(Vector3.up, 32f * Time.unscaledDeltaTime, Space.World);
            var keys = UnityEngine.InputSystem.Keyboard.current;
            var focus = EventSystem.current?.currentSelectedGameObject;
            if (keys != null && !VectorSettingsPanel.BlocksInput &&
                (!focus || (!focus.GetComponentInParent<TMP_InputField>() && !focus.GetComponentInParent<InputField>())) &&
                (!_presetPanel.activeInHierarchy || _presetState == PresetState.skin))
            {
                if (keys.tKey.wasPressedThisFrame) OnPresetButton();
                if (keys.pKey.wasPressedThisFrame && _presetPanel.activeInHierarchy) OnScreenshotButton();
            }
        }
        // 정면 리셋 애니메이션 처리
        if (isResettingRotation && currentSpawnedModel != null)
        {
            Quaternion targetRotation = Quaternion.Euler(0f, 180f, 0f);

            // 목표 회전값으로 부드럽게 회전
            currentSpawnedModel.transform.rotation = Quaternion.RotateTowards(
    currentSpawnedModel.transform.rotation,
    targetRotation,
    resetRotationSpeed * Time.deltaTime
);

            // 거의 목표 각도에 도달했으면 리셋 종료 (오차 0.1도 이하)
            if (Quaternion.Angle(currentSpawnedModel.transform.rotation, targetRotation) < 0.1f)
            {
                currentSpawnedModel.transform.rotation = targetRotation;
                isResettingRotation = false;
            }
        }
    }

    /// <summary>
    /// 현재 스폰된 캐릭터 모델을 정면(-180도)으로 부드럽게 회전시킵니다.
    /// </summary>
    public void ResetCharacterRotationSmooth()
    {
        if (currentSpawnedModel == null) return;

        // 정면 리셋 플래그 활성화
        isResettingRotation = true;
    }

    public void OpenCharacterPanel()
    {
        if (!characterPanel) return;

        ResetViewControls();
        characterPanel.SetActive(true);
        if (detail) detail.SetActive(true);
        if (_presetPanel) _presetPanel.SetActive(false);
        if (_weaponPresetPanel) _weaponPresetPanel.SetActive(false);
        isView3D = true;
        _previewState = PreviewState.skin;

        var profile = LobbyManager.Instance ? LobbyManager.Instance.Profile : null;
        int equipped = profile ? profile.currentlobbyCharacterId : -1;
        int index = System.Array.FindIndex(characters, c => c != null && c.isOwned && c.characterId == equipped);
        if (index < 0) index = System.Array.FindIndex(characters, c => c != null && c.isOwned);
        SelectCharacter(index);
    }

    public void CloseCharacterPanel()
    {
        DestroyCurrentModel();

        if (characterPanel != null)
        {
            characterPanel.SetActive(false);
        }
    }

    public void SelectCharacter(int index)
    {
        if (index < 0 || index >= characters.Length) return;

        CharacterData data = characters[index];
        UpdateOutline(index);
        if (jobPortrait) jobPortrait.sprite = data.roleLogo;
        if (roleLabel) roleLabel.text = data.roleName;
        for (int i = 0; i < skillImages.Length; i++)
        {
            var icon = skillImages[i];
            if (!icon) continue;
            icon.sprite = data.skillIcons != null && i < data.skillIcons.Length ? data.skillIcons[i] : null;
            icon.enabled = icon.sprite != null;
        }
        currentPreviewCharacterId = data.characterId;

        PreviewCharacterChanged?.Invoke(currentPreviewCharacterId);

        if (NetworkManager.Instance != null)
            NetworkManager.Instance.SendWeaponSkinLoadoutRequest(currentPreviewCharacterId);

        if (preview2DImage != null)
        {
            preview2DImage.sprite = data.characterSprite;
        }

        UpdateVisibilityByMode();

        if (characterNameText != null)
        {
            characterNameText.text = data.characterName;
        }

        SpawnCharacterModel(data.characterPrefab);
        SelectSkill("Q");
    }

    public void SelectPrimaryWeapon(int index)
    {
        if (index >= 0 && index < GetWeaponCount(WeaponPreviewCategory.Primary))
        {
            selectedPrimaryIndex = index;
            if (_previewState == PreviewState.primaryWepon) ChangePreviewState();
        }
    }

    public void SelectSecondaryWeapon(int index)
    {
        if (index >= 0 && index < GetWeaponCount(WeaponPreviewCategory.Secondary))
        {
            selectedSecondaryIndex = index;
            if (_previewState == PreviewState.secondaryWepon) ChangePreviewState();
        }
    }

    public void SelectMeleeWeapon(int index)
    {
        if (index >= 0 && index < GetWeaponCount(WeaponPreviewCategory.Melee))
        {
            selectedMeleeIndex = index;
            if (_previewState == PreviewState.meleeWepon) ChangePreviewState();
        }
    }

    public int GetWeaponCount(WeaponPreviewCategory category)
    {
        if (weaponPreviewCatalog != null)
            return weaponPreviewCatalog.GetCount(category);

        PreviewObjectData[] fallback = GetFallbackWeaponData(category);
        return fallback?.Length ?? 0;
    }

    public WeaponPreviewEntry GetWeaponPreviewEntry(WeaponPreviewCategory category, int index)
    {
        return weaponPreviewCatalog != null
            ? weaponPreviewCatalog.GetEntry(category, index)
            : null;
    }

    public int GetWeaponSkinCount(WeaponPreviewCategory category, int weaponIndex)
    {
        if (weaponPreviewCatalog != null)
            return weaponPreviewCatalog.GetSkinCount(category, weaponIndex);

        return weaponIndex >= 0 && weaponIndex < GetWeaponCount(category) ? 1 : 0;
    }

    public string GetWeaponSkinDisplayName(WeaponPreviewCategory category, int weaponIndex, int skinIndex)
    {
        if (skinIndex <= 0)
            return "기본";

        WeaponSkinData skinData = weaponPreviewCatalog != null
            ? weaponPreviewCatalog.GetSkinData(category, weaponIndex, skinIndex)
            : null;
        return skinData != null && !string.IsNullOrWhiteSpace(skinData.skinName)
            ? skinData.skinName
            : $"스킨 {skinIndex}";
    }

    public int GetWeaponSkinId(WeaponPreviewCategory category, int weaponIndex, int skinIndex)
    {
        return weaponPreviewCatalog != null
            ? weaponPreviewCatalog.GetSkinId(category, weaponIndex, skinIndex)
            : 0;
    }

    public int FindWeaponSkinIndex(WeaponPreviewCategory category, int weaponIndex, int skinId)
    {
        return weaponPreviewCatalog != null
            ? weaponPreviewCatalog.FindSkinIndex(category, weaponIndex, skinId)
            : 0;
    }
    public void SelectWeaponSkin(WeaponPreviewCategory category, int weaponIndex, int skinIndex)
    {
        int skinCount = GetWeaponSkinCount(category, weaponIndex);
        if (skinCount <= 0)
            return;

        int validatedSkinIndex = Mathf.Clamp(skinIndex, 0, skinCount - 1);
        switch (category)
        {
            case WeaponPreviewCategory.Primary:
                selectedPrimarySkinIndex = validatedSkinIndex;
                break;
            case WeaponPreviewCategory.Secondary:
                selectedSecondarySkinIndex = validatedSkinIndex;
                break;
            case WeaponPreviewCategory.Melee:
                selectedMeleeSkinIndex = validatedSkinIndex;
                break;
        }

        SelectWeapon(category, weaponIndex);
    }

    public void SelectWeapon(WeaponPreviewCategory category, int index)
    {
        switch (category)
        {
            case WeaponPreviewCategory.Primary:
                SelectPrimaryWeapon(index);
                break;
            case WeaponPreviewCategory.Secondary:
                SelectSecondaryWeapon(index);
                break;
            case WeaponPreviewCategory.Melee:
                SelectMeleeWeapon(index);
                break;
        }
    }


    public void ToggleDimensionView()
    {
        ResetViewControls();
        isView3D = !isView3D;
        UpdateVisibilityByMode();
    }

    private void UpdateVisibilityByMode()
    {
        if (previewRawImage != null) previewRawImage.gameObject.SetActive(isView3D);
        if (preview2DImage != null) preview2DImage.gameObject.SetActive(!isView3D);
        if (dimensionCaption) dimensionCaption.text = isView3D ? "2D \uC6D0\uD654 \uBCF4\uAE30" : "3D \uBAA8\uB378 \uBCF4\uAE30";
    }

    public void ClickPresetButton()
    {
        isView3D = true;
        UpdateVisibilityByMode();
        var selected=GetCharacterDataById(currentPreviewCharacterId);
        if(selected!=null && presetHeadings!=null)
            foreach(var heading in presetHeadings)if(heading)heading.text=selected.characterName;
        _presetPanel.SetActive(true);
        _profilePanel.SetActive(false);
        _navigationPanel.SetActive(false);
        OnSkinButton();
        _presetState = PresetState.skin;
        ChangePresetState();
    }

    public void SelectSkill(string skillType)
    {
        CharacterData data = GetCharacterDataById(currentPreviewCharacterId);
        if (data == null) return;

        var key = skillType.ToUpperInvariant();
        int active = SkillKeys.IndexOf(key, System.StringComparison.Ordinal);
        for (int i = 0; i < skillImages.Length; i++)
        {
            if (skillImages[i]) skillImages[i].color = i == active ? new Color(.38f,.9f,1f) : Color.white;
        }

        switch (key)
        {
            case "Q":
                skillNameText.text = data.qSkillName;
                skillDescText.text = data.qSkillDesc;
                break;
            case "C":
                skillNameText.text = data.wSkillName;
                skillDescText.text = data.wSkillDesc;
                break;
            case "E":
                skillNameText.text = data.eSkillName;
                skillDescText.text = data.eSkillDesc;
                break;
            case "X":
                skillNameText.text = data.rSkillName;
                skillDescText.text = data.rSkillDesc;
                break;
        }

        ResetScrollPosition();
    }

    private CharacterData GetCharacterDataById(int id)
    {
        foreach (var charData in characters)
        {
            if (charData.characterId == id) return charData;
        }
        return null;
    }

    private void ResetScrollPosition()
    {
        if (descriptionScrollRect != null)
        {
            descriptionScrollRect.verticalNormalizedPosition = 1f;
        }
    }

    private void SetLayerRecursively(GameObject obj, string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        if (layer == -1) return;

        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layerName);
        }
    }

    private void UpdateOutline(int selectedIndex)
    {
        for (int i = 0; i < characters.Length; i++)
        {
            if (characters[i].outline == null) continue;
            characters[i].outline.enabled = (i == selectedIndex);
        }
    }

    private void DisableAllOutlines()
    {
        foreach (CharacterData data in characters)
        {
            if (data.outline != null)
            {
                data.outline.enabled = false;
            }
        }
    }

    private void SetSelectButtonsInteractable()
    {
        foreach (var data in characters)
        {
            if (data.selectButton != null)
            {
                data.selectButton.interactable = data.isOwned;
            }

            if (data.lockImage != null)
            {
                data.lockImage.SetActive(!data.isOwned);
            }
        }
    }

    public void BeginDrag(PointerEventData eventData)
    {
        lastMouseX = eventData.position.x;
    }

    public void Drag(PointerEventData eventData)
    {
        if (currentSpawnedModel == null) return;

        SetSpinning(false);
        if (zoomed && previewRawImage && eventData.delta.y != 0f)
        {
            var rect = eventData.pointerDrag ? eventData.pointerDrag.GetComponent<RectTransform>() : null;
            if (!rect) rect = previewRawImage.rectTransform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out var now)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position - eventData.delta, eventData.pressEventCamera, out var before))
            {
                var crop = previewRawImage.uvRect;
                crop.y = Mathf.Clamp(crop.y - (now.y - before.y) * crop.height / Mathf.Max(1f, rect.rect.height), 0, 1f - crop.height);
                ApplyCrop(crop);
            }
        }
        float deltaX = eventData.position.x - lastMouseX;
        currentSpawnedModel.transform.Rotate(
            Vector3.up,
            -deltaX * rotationSpeed,
            Space.World);

        lastMouseX = eventData.position.x;
    }

    #region Character Panel Button
    public bool HandleBack()
    {
        if (_weaponSkinPreviewPanel && _weaponSkinPreviewPanel.activeInHierarchy) OnWeaponSkinPreviewButton();
        else if (_weaponPresetPanel && _weaponPresetPanel.activeInHierarchy) OnWeaponPresetButton();
        else if (_presetPanel && _presetPanel.activeInHierarchy) OnPresetBackButton();
        else return false;
        return true;
    }

    public void OnPresetBackButton()
    {
        ResetViewControls();
        _presetPanel.SetActive(false);
        _profilePanel.SetActive(true);
        _navigationPanel.SetActive(true);

        OnSkinButton();
    }

    public void OnPresetButton()
    {
        if (!isView3D) ToggleDimensionView();
        isResettingRotation = false;
        SetSpinning(!spinning);
    }

    public void OnRotateButton()
    {
        if (!isView3D) ToggleDimensionView();
        SetSpinning(false);
        isResettingRotation = false;
        if (currentSpawnedModel) currentSpawnedModel.transform.Rotate(Vector3.up, 45f, Space.World);
    }

    public void OnZoomButton()
    {
        if (!isView3D) ToggleDimensionView();
        zoomed = !zoomed;
        if (!previewRawImage) return;
        ApplyCrop(zoomed ? new Rect(.18f, _previewState == PreviewState.skin ? .36f : .18f, .64f, .64f) : new Rect(0, 0, 1, 1));
    }

    private void ApplyCrop(Rect crop)
    {
        foreach (var view in characterPanel.GetComponentsInChildren<RawImage>(true))
            if (view.texture == previewRawImage.texture) view.uvRect = crop;
    }

    private void ResetViewControls()
    {
        SetSpinning(false);
        if (zoomed) OnZoomButton();
    }

    public void OnScreenshotButton()
    {
        string folder = System.IO.Path.Combine(Application.persistentDataPath, "Screenshots");
        System.IO.Directory.CreateDirectory(folder);
        if (captureNotice) captureNotice.SetActive(false);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, $"Vector_{System.DateTime.Now:yyyyMMdd_HHmmss_fff}.png"));
        StartCoroutine(ShowCaptureNotice());
    }

    private System.Collections.IEnumerator ShowCaptureNotice()
    {
        yield return new WaitForEndOfFrame();
        noticeUntil = Time.unscaledTime + 1.5f;
        if (captureNotice) captureNotice.SetActive(true);
    }
    #endregion

    #region PresetPanelButton

    private void ChangePreviewState()
    {
        UpdatePreviewPanels();

        if (currentSpawnedModel == null) return;

        GameObject targetWeaponPrefab = null;
        int weaponAnimIndex = 0;

        switch (_previewState)
        {
            case PreviewState.skin:
                weaponAnimIndex = 0;
                break;

            case PreviewState.primaryWepon:
                targetWeaponPrefab = GetWeaponPreviewPrefab(WeaponPreviewCategory.Primary, selectedPrimaryIndex, selectedPrimarySkinIndex);
                weaponAnimIndex = 1;
                break;

            case PreviewState.secondaryWepon:
                targetWeaponPrefab = GetWeaponPreviewPrefab(WeaponPreviewCategory.Secondary, selectedSecondaryIndex, selectedSecondarySkinIndex);
                weaponAnimIndex = 2;
                break;

            case PreviewState.meleeWepon:
                targetWeaponPrefab = GetWeaponPreviewPrefab(WeaponPreviewCategory.Melee, selectedMeleeIndex, selectedMeleeSkinIndex);
                weaponAnimIndex = 3;
                break;
        }

        EquipWeaponToCharacter(targetWeaponPrefab);
        UpdateCharacterAnimation(weaponAnimIndex);
    }

    private GameObject GetWeaponPreviewPrefab(WeaponPreviewCategory category, int index, int skinIndex)
    {
        if (weaponPreviewCatalog != null)
        {
            GameObject catalogPrefab = weaponPreviewCatalog.GetPreviewPrefab(category, index, skinIndex);
            if (catalogPrefab != null)
                return catalogPrefab;
        }

        PreviewObjectData[] fallback = GetFallbackWeaponData(category);
        if (fallback == null || index < 0 || index >= fallback.Length || fallback[index] == null)
            return null;

        return fallback[index].objectPrefab;
    }

    private PreviewObjectData[] GetFallbackWeaponData(WeaponPreviewCategory category)
    {
        switch (category)
        {
            case WeaponPreviewCategory.Primary:
                return primaryWeapons;
            case WeaponPreviewCategory.Secondary:
                return secondaryWeapons;
            case WeaponPreviewCategory.Melee:
                return meleeWeapons;
            default:
                return null;
        }
    }

    private void UpdatePreviewPanels()
    {
        if (c_skinPanel != null)
            c_skinPanel.SetActive(_previewState == PreviewState.skin);

        if (c_primaryWeaponPanel != null)
            c_primaryWeaponPanel.SetActive(_previewState == PreviewState.primaryWepon);

        if (c_secondaryWeaponPanel != null)
            c_secondaryWeaponPanel.SetActive(_previewState == PreviewState.secondaryWepon);

        if (c_meleeWeaponPanel != null)
            c_meleeWeaponPanel.SetActive(_previewState == PreviewState.meleeWepon);

    }

    private void SpawnCharacterModel(GameObject charPrefab)
    {
        DestroyCurrentModel();

        if (charPrefab == null || _objectSpawnPoint == null) return;

        Quaternion absolute180Rotation = Quaternion.Euler(0f, 180f, 0f);
        currentSpawnedModel = Instantiate(charPrefab, _objectSpawnPoint.position, absolute180Rotation);
        currentSpawnedModel.transform.SetParent(_objectSpawnPoint);
        var previewAnimator = currentSpawnedModel.GetComponentInChildren<Animator>();
        if (previewAnimator && previewAnimator.runtimeAnimatorController)
        {
            previewAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            previewAnimator.Update(0f);
        }
        SetLayerRecursively(currentSpawnedModel, "SelectModel");
        if (wardrobe) wardrobe.Show(currentSpawnedModel,currentPreviewCharacterId);
        else RenderCharacterPreview();
        currentWeaponAnimIndex = -1;
        ChangePreviewState();
    }

    public void RenderCharacterPreview()
    {
        // Populate the shared preview texture immediately, even when the window
        // is in the background and Unity skips its normal camera pass.
        if (previewRawImage && previewRawImage.isActiveAndEnabled && _objectSpawnPoint.parent)
        {
            var camera = _objectSpawnPoint.parent.GetComponentInChildren<Camera>();
            if (camera && camera.targetTexture && camera.targetTexture == previewRawImage.texture)
                camera.Render();
        }

    }

    private void EquipWeaponToCharacter(GameObject weaponPrefab)
    {
        DestroyCurrentWeapon();

        if (weaponPrefab == null || currentSpawnedModel == null) return;

        string socketName = currentPreviewCharacterId == 2 && _previewState == PreviewState.primaryWepon
            ? "RightHandRifleSocket" : currentPreviewCharacterId == 2 && _previewState == PreviewState.meleeWepon
            ? "RightHandKnifeSocket" : weaponSocketName;
        Transform socket = FindChildRecursive(currentSpawnedModel.transform, socketName);

        if (socket == null)
        {
            socket = currentSpawnedModel.transform;
            Debug.LogWarning($"[{weaponSocketName}] 소켓을 찾지 못해 캐릭터 루트 위치에 무기를 생성합니다.");
        }

        currentSpawnedWeapon = Instantiate(weaponPrefab, socket.position, socket.rotation, socket);
        currentSpawnedWeapon.transform.localPosition = Vector3.zero;
        currentSpawnedWeapon.transform.localRotation = Quaternion.identity;

        SetLayerRecursively(currentSpawnedWeapon, "SelectModel");
        DisablePreviewWeaponComponents(currentSpawnedWeapon);
    }

    private void DisablePreviewWeaponComponents(GameObject previewWeapon)
    {
        if (previewWeapon == null)
            return;

        Behaviour[] behaviours = previewWeapon.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
            behaviours[i].enabled = false;

        Collider[] colliders = previewWeapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;

        Rigidbody[] rigidbodies = previewWeapon.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rigidbodies.Length; i++)
        {
            rigidbodies[i].isKinematic = true;
            rigidbodies[i].detectCollisions = false;
        }
    }

    private void UpdateCharacterAnimation(int weaponAnimIndex)
    {
        if (currentSpawnedModel == null) return;

        if (currentWeaponAnimIndex == weaponAnimIndex) return;
        currentWeaponAnimIndex = weaponAnimIndex;

        Animator animator = currentSpawnedModel.GetComponent<Animator>();
        if (animator == null)
        {
            animator = currentSpawnedModel.GetComponentInChildren<Animator>();
        }

        if (animator != null)
        {
            string prefix = "";
            switch (currentPreviewCharacterId)
            {
                case 0: prefix = "Initiator"; break;
                case 1: prefix = "Controller"; break;
                case 2: prefix = "Sentinel"; break;
                case 3: prefix = "Entry"; break;
                default: prefix = "Initiator"; break;
            }

            // 무기 종류에 따른 Suffix 접미사 결정
            string suffix = "";
            switch (weaponAnimIndex)
            {
                case 0: suffix = "Idle"; break;
                case 1: suffix = "Preset_AK47"; break;
                case 2: suffix = "Preset_Pistol"; break;
                case 3: suffix = "Preset_Melee"; break;
                case 4: suffix = "Preset_Item"; break;
            }

            // Prefix + "_" + Suffix 조합 (예: "Controller_Preset_AK47")
            string stateName = $"{prefix}_{suffix}";

            animator.CrossFadeInFixedTime(stateName, 0.15f);
        }
    }

    private Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform result = FindChildRecursive(child, name);
            if (result != null) return result;
        }
        return null;
    }

    private void DestroyCurrentModel()
    {
        DestroyCurrentWeapon();

        if (currentSpawnedModel != null)
        {
            currentSpawnedModel.SetActive(false);
            Destroy(currentSpawnedModel);
            currentSpawnedModel = null;
        }
    }

    private void DestroyCurrentWeapon()
    {
        if (currentSpawnedWeapon != null)
        {
            Destroy(currentSpawnedWeapon);
            currentSpawnedWeapon = null;
        }
    }

    [SerializeField] private TMP_Text[] presetHeadings;
    [SerializeField] private Button[] presetTabs;
    [SerializeField] private Sprite[] activeTabs;

    private void HighlightTab(Button selectedButton,int first,int end)
    {
        if (presetTabs == null || activeTabs == null || presetTabs.Length < end || activeTabs.Length < end) return;
        for(int i=first;i<end;i++)
        {
            var b=presetTabs[i];
            if (!b || !b.image) continue;
            b.image.overrideSprite = b == selectedButton ? activeTabs[i] : null;
        }
    }

    private void UpdatePresetButtonOutlines(Button selectedButton)
    {
        if (presetTabs?.Length == 7) { HighlightTab(selectedButton,3,7); return; }
        Button[] presetButtons = new Button[]
        {
            _skinButton,
            _primaryWeponButton,
            _secondaryWeponButton,
            _meleeWeponButton,
        };

        foreach (Button btn in presetButtons)
        {
            if (btn == null) continue;

            UnityEngine.UI.Outline outline = btn.GetComponent<UnityEngine.UI.Outline>();
            if (outline != null)
            {
                outline.enabled = (btn == selectedButton);
            }
        }
    }

    public void OnSkinButton()
    {
        _previewState = PreviewState.skin;
        UpdatePresetButtonOutlines(_skinButton);
        ChangePreviewState();
        if (wardrobe) wardrobe.SyncPreset();
    }

    public void OnPrimaryWeaponButton()
    {
        _previewState = PreviewState.primaryWepon;
        UpdatePresetButtonOutlines(_primaryWeponButton);
        ChangePreviewState();
    }

    public void OnSecondaryWeaponButton()
    {
        _previewState = PreviewState.secondaryWepon;
        UpdatePresetButtonOutlines(_secondaryWeponButton);
        ChangePreviewState();
    }

    public void OnMeleeWeaponButton()
    {
        _previewState = PreviewState.meleeWepon;
        UpdatePresetButtonOutlines(_meleeWeponButton);
        ChangePreviewState();
    }


    #endregion

    #region Preset Navigation Buttons
    private void ChangePresetState()
    {
        bool skins = _presetState == PresetState.skin;
        if (_skinButton) _skinButton.transform.parent.gameObject.SetActive(skins);
        if (_weaponPresetPanel) _weaponPresetPanel.SetActive(false);
        if (_weaponSkinPreviewPanel) _weaponSkinPreviewPanel.SetActive(false);
        if (!skins)
        {
            ResetViewControls();
            c_primaryWeaponPanel.SetActive(false);
            c_secondaryWeaponPanel.SetActive(false);
            c_meleeWeaponPanel.SetActive(false);
        }
        switch (_presetState)
        {
            case PresetState.skin:
                _skinPanel.SetActive(true);
                if (wardrobe) wardrobe.SyncPreset();
                _customizePanel.SetActive(false);
                _backgroundStoryPanel.SetActive(false);
                UpdateNavButtonOutlines(n_SkinButton);
                break;
            case PresetState.customize:
                _skinPanel.SetActive(false);
                _customizePanel.SetActive(true);
                _backgroundStoryPanel.SetActive(false);
                UpdateNavButtonOutlines(n_CustomizationButton);
                break;
            case PresetState.backgroundStory:
                _skinPanel.SetActive(false);
                _customizePanel.SetActive(false);
                _backgroundStoryPanel.SetActive(true);
                UpdateNavButtonOutlines(n_BackgroundStoryButton);
                PrintCharacterBackgroundStory(currentPreviewCharacterId);
                break;
        }
    }

    private void UpdateNavButtonOutlines(Button selectedButton)
    {
        if (presetTabs?.Length == 7) { HighlightTab(selectedButton,0,3); return; }
        Button[] navButtons = new Button[]
        {
            n_SkinButton,
            n_CustomizationButton,
            n_BackgroundStoryButton
        };

        foreach (Button btn in navButtons)
        {
            if (btn == null) continue;

            UnityEngine.UI.Outline outline = btn.GetComponent<UnityEngine.UI.Outline>();
            if (outline != null)
            {
                outline.enabled = (btn == selectedButton);
            }
        }
    }

    public void OnNSkinButton()
    {
        _presetState = PresetState.skin;
        OnSkinButton();
        ChangePresetState();
    }

    public void OnNCustomizationButton()
    {
        _presetState = PresetState.customize;
        UpdateNavButtonOutlines(n_CustomizationButton);
        ChangePresetState();
    }

    public void OnNBackgroundStoryButton()
    {
        _presetState = PresetState.backgroundStory;
        UpdateNavButtonOutlines(n_BackgroundStoryButton);
        ChangePresetState();
    }
    #endregion

    #region Character Background Story UI
    [Header("Character Sprite")]
    [SerializeField] private Image _characterStoryImage;

    [Header("Character Background Story UI")]
    [SerializeField] private TextMeshProUGUI _characterNameText;
    [SerializeField] private TextMeshProUGUI _characterGenderText;
    [SerializeField] private TextMeshProUGUI _characterBirhdayText;
    [SerializeField] private TextMeshProUGUI _characterStatureText;
    [SerializeField] private TextMeshProUGUI _characterCampText;
    [SerializeField] private TextMeshProUGUI _characterHobbyText;
    [SerializeField] private TextMeshProUGUI _characterEatingHabitsText;
    [SerializeField] private TextMeshProUGUI _characterIndividualityText;
    [SerializeField] private TextMeshProUGUI _characterIntroText;
    [SerializeField] private TextMeshProUGUI _characterObservationNotesText;

    [Header("Character Background Story Data")]
    [SerializeField] private BackgroundStoryData[] _characterData;

    public void PrintCharacterBackgroundStory(int previewCharacterId)
    {
        CharacterData charData = GetCharacterDataById(previewCharacterId);
        if (charData == null) return;

        if (_characterNameText != null)
            _characterNameText.text = charData.characterName;

        BackgroundStoryData storyData = GetBackgroundStoryDataById(previewCharacterId);
        if (storyData == null) return;

        if (_characterGenderText != null) _characterGenderText.text = storyData.gender;
        if (_characterBirhdayText != null) _characterBirhdayText.text = storyData.birthday;
        if (_characterStatureText != null) _characterStatureText.text = storyData.stature;
        if (_characterCampText != null) _characterCampText.text = storyData.camp;
        if (_characterHobbyText != null) _characterHobbyText.text = storyData.hobby;
        if (_characterEatingHabitsText != null) _characterEatingHabitsText.text = storyData.eatingHabits;
        if (_characterIndividualityText != null) _characterIndividualityText.text = storyData.individuality;
        if (_characterIntroText != null) _characterIntroText.text = storyData.intro;
        if (_characterObservationNotesText != null) _characterObservationNotesText.text = storyData.observationNotes;

        if (_characterStoryImage != null)
        {
            _characterStoryImage.sprite = charData.characterSprite ? charData.characterSprite : storyData.characterSprite;
            _characterStoryImage.preserveAspect = true;
            _characterStoryImage.gameObject.SetActive(true);
        }
    }

    private BackgroundStoryData GetBackgroundStoryDataById(int id)
    {
        if (_characterData == null) return null;

        foreach (var data in _characterData)
        {
            if (data != null && data.characterId == id)
                return data;
        }
        return null;
    }
    #endregion

    public bool IsCharacterFacingFront
    {
        get
        {
            if (currentSpawnedModel == null)
                return true;

            return Quaternion.Angle(
                currentSpawnedModel.transform.rotation,
                Quaternion.Euler(0f, 180f, 0f)
            ) < 0.1f;
        }
    }

    [SerializeField] private GameObject _weaponPresetPanel;
    [SerializeField] private GameObject _weaponSkinPreviewPanel;

    public void OnWeaponPresetButton()
    {
        if (_weaponSkinPreviewPanel) _weaponSkinPreviewPanel.SetActive(false);
        _weaponPresetPanel.SetActive(!_weaponPresetPanel.activeSelf);
    }

    public void OnWeaponSkinPreviewButton()
    {
        _weaponSkinPreviewPanel.SetActive(!_weaponSkinPreviewPanel.activeSelf);
    }
}