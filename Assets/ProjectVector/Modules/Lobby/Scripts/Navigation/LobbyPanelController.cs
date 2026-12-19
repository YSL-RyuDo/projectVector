using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public struct LobbyBackgroundPreset
{
    public Vector3 characterPosition;
    public Vector3 characterRotation;
    public Vector3 cameraPosition;
    public Vector3 cameraRotation;
}

public class LobbyPanelController : MonoBehaviour
{
    [Header("Character Popup")]
    [SerializeField] private GameObject characterSelectPopup;
    [SerializeField] private Transform characterSlotContent;
    [SerializeField] private GameObject characterSlotPrefab;
    [SerializeField] private Sprite[] characterSprites;

    [Header("Character")]
    [SerializeField] private GameObject[] CharacterPrefebs;
    [SerializeField] private Camera lobbyCamera;
    private GameObject currentCharacter;
    int displayedCharacter;
    Vector3 home;
    Quaternion homeRotation;
    Vector2 sway;
    bool framed;
    float arrival;
    Vector3 anchor;
    void LateUpdate()
    {
        if(!framed || !currentCharacter || !lobbyCamera || !lobbyCamera.isActiveAndEnabled) return;
        float dt=Mathf.Min(Time.unscaledDeltaTime,.1f);
        Vector2 pointer=Vector2.zero;
        var mouse=UnityEngine.InputSystem.Mouse.current;
        if(mouse!=null && Application.isFocused && Cursor.lockState!=CursorLockMode.Locked)
        {
            var xy=mouse.position.ReadValue();
            if(xy.x>0 && xy.y>0 && xy.x<Screen.width && xy.y<Screen.height)
                pointer=new Vector2(xy.x/Screen.width-.5f,xy.y/Screen.height-.5f);
        }
        sway=Vector2.Lerp(sway,pointer,1-Mathf.Exp(-5f*dt));
        arrival=Mathf.Max(0,arrival-dt/.82f);
        float ease=arrival*arrival*arrival;
        // Each background preset is a separate room. Ease inside its frame, never fly between rooms.
        Vector3 center=anchor;
        float distance=Mathf.Max(.1f,Vector3.Distance(home,center));
        var offset=homeRotation*new Vector3(.058f*sway.x+.034f*ease,.03f*sway.y,-.085f*ease)*distance;
        var look=Quaternion.FromToRotation(center-home,center-home-offset);
        lobbyCamera.transform.SetPositionAndRotation(home+offset,look*homeRotation);
    }
    void OnDisable()
    {
        if(framed && lobbyCamera)lobbyCamera.transform.SetPositionAndRotation(home,homeRotation);
    }
    public void RefreshOutfit()
    {
        if (currentCharacter && NetworkManager.Instance)
            OutfitPalette.Apply(currentCharacter,displayedCharacter,NetworkManager.Instance.WearingOutfit(displayedCharacter));
    }

    [Header("Background")]
    [SerializeField] private LobbyBackgroundPreset[] backgroundPresets;

    [Header("Background Popup")]
    [SerializeField] private GameObject backgroundSelectPopup;

    private readonly List<GameObject> characterSlots = new();

    private ProfilePanelController _profilePanelController;

    void Start()
    {
        NetworkManager.Instance?.SetLobbyPanelController(this);
        _profilePanelController = GetComponent<ProfilePanelController>();

        if (characterSelectPopup != null)
            characterSelectPopup.SetActive(false);

        if (backgroundSelectPopup != null)
            backgroundSelectPopup.SetActive(false);
    }

    public void ApplyCharacter(int characterId)
    {
        if (currentCharacter != null)
            Destroy(currentCharacter);

        if (CharacterPrefebs == null || CharacterPrefebs.Length == 0)
            return;

        if (characterId < 0 || characterId >= CharacterPrefebs.Length)
            characterId = 0;

        currentCharacter = Instantiate(CharacterPrefebs[characterId]);
        displayedCharacter = characterId;
        RefreshOutfit();

        // A newly selected model has no visibility history until the camera renders.
        // Evaluate its first pose before showing it, even during a background switch.
        var animator = currentCharacter.GetComponentInChildren<Animator>();
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0f);
        }
    }

    public void ApplyBackgroundPreset(int backgroundId)
    {
        if (backgroundPresets == null || backgroundPresets.Length == 0)
            return;

        if (backgroundId < 0 || backgroundId >= backgroundPresets.Length)
            backgroundId = 0;

        LobbyBackgroundPreset preset = backgroundPresets[backgroundId];

        if (currentCharacter != null)
        {
            currentCharacter.transform.position = preset.characterPosition;
            currentCharacter.transform.rotation = Quaternion.Euler(preset.characterRotation);
        }

        if (lobbyCamera != null)
        {
            home=preset.cameraPosition;
            anchor=preset.characterPosition+Vector3.up*(Vector3.Distance(home,preset.characterPosition)*.25f);
            homeRotation=Quaternion.Euler(preset.cameraRotation);
            sway=Vector2.zero;
            framed=true;
            arrival=1;
            lobbyCamera.transform.SetPositionAndRotation(home,homeRotation);
        }
    }

    public void OnRecvLobbyCharacterSelectResult(byte result, int modelId)
    {
        if (result != 1)
            return;

        _profilePanelController.currentlobbyCharacterId = modelId;

        ApplyCharacter(_profilePanelController.currentlobbyCharacterId);
        ApplyBackgroundPreset(_profilePanelController.currentlobbyBackgroundId);

        if (characterSelectPopup != null)
            characterSelectPopup.SetActive(false);
    }

    public void OnRecvLobbyBackgroundSelectResult(byte result, int backgroundId)
    {
        if (result != 1)
            return;

        _profilePanelController.currentlobbyBackgroundId = backgroundId;
        ApplyBackgroundPreset(_profilePanelController.currentlobbyBackgroundId);

        if (backgroundSelectPopup != null)
            backgroundSelectPopup.SetActive(false);
    }

    public void OnRecvLobbyCharacterList(
    List<LobbyCharacterData> list,
    int currentCharacterModelId)
    {
        _profilePanelController.currentlobbyCharacterId = currentCharacterModelId;

        // 기존에 생성된 캐릭터 버튼 제거
        for (int i = 0; i < characterSlots.Count; i++)
        {
            if (characterSlots[i] != null)
                Destroy(characterSlots[i]);
        }

        characterSlots.Clear();

        if (list == null)
        {
            Debug.LogError("[CHARACTER LIST] 캐릭터 목록이 null입니다.");
            return;
        }

        if (characterSlotPrefab == null)
        {
            Debug.LogError("[CHARACTER LIST] characterSlotPrefab이 연결되지 않았습니다.");
            return;
        }

        if (characterSlotContent == null)
        {
            Debug.LogError("[CHARACTER LIST] characterSlotContent가 연결되지 않았습니다.");
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            LobbyCharacterData characterData = list[i];

            // 보유하지 않은 캐릭터는 버튼 생성하지 않음
            if (!characterData.owned)
                continue;

            int characterId = characterData.characterId;

            // 캐릭터 버튼 생성
            GameObject slot = Instantiate(
                characterSlotPrefab,
                characterSlotContent
            );

            characterSlots.Add(slot);

            // 생성된 프리팹에서 Button 찾기
            Button button = slot.GetComponent<Button>();

            if (button == null)
                button = slot.GetComponentInChildren<Button>(true);

            if (button == null)
            {
                Debug.LogError(
                    $"[CHARACTER SLOT] Button 컴포넌트를 찾지 못했습니다. " +
                    $"characterId={characterId}"
                );

                continue;
            }

            // 캐릭터 번호에 맞는 버튼 이미지 적용
            if (characterSprites == null ||
                characterSprites.Length == 0)
            {
                Debug.LogError(
                    "[CHARACTER SLOT] characterSprites 배열이 비어 있습니다."
                );
            }
            else if (characterId < 0 ||
                     characterId >= characterSprites.Length)
            {
                Debug.LogError(
                    $"[CHARACTER SLOT] 캐릭터 번호가 스프라이트 배열 범위를 벗어났습니다. " +
                    $"characterId={characterId}, " +
                    $"spriteCount={characterSprites.Length}"
                );
            }
            else if (characterSprites[characterId] == null)
            {
                Debug.LogError(
                    $"[CHARACTER SLOT] characterSprites[{characterId}]에 " +
                    "스프라이트가 등록되지 않았습니다."
                );
            }
            else
            {
                Image buttonImage = button.image;

                // Button의 Target Graphic이 연결되지 않은 경우
                if (buttonImage == null)
                    buttonImage = button.GetComponent<Image>();

                if (buttonImage != null)
                {
                    buttonImage.sprite = characterSprites[characterId];
                    buttonImage.enabled = true;
                    buttonImage.preserveAspect = true;
                    buttonImage.color = Color.white;

                    Debug.Log(
                        $"[CHARACTER SLOT] 버튼 이미지 적용 완료. " +
                        $"characterId={characterId}, " +
                        $"sprite={characterSprites[characterId].name}"
                    );
                }
                else
                {
                    Debug.LogError(
                        $"[CHARACTER SLOT] 버튼에 Image 컴포넌트가 없습니다. " +
                        $"characterId={characterId}"
                    );
                }
            }

            // 슬롯 내부 텍스트 설정
            TMP_Text[] texts =
                slot.GetComponentsInChildren<TMP_Text>(true);

            if (texts.Length > 0)
            {
                texts[0].text = "";
            }

            if (texts.Length > 1)
            {
                texts[1].text =
                    characterId == _profilePanelController.currentlobbyCharacterId
                        ? "선택중"
                        : "";
            }

            // 버튼 클릭 이벤트 연결
            button.onClick.RemoveAllListeners();

            button.onClick.AddListener(() =>
            {
                OnClickCharacterSelect(characterId);
            });
        }

        if (characterSelectPopup == null)
        {
            Debug.LogError(
                "[CHARACTER LIST] characterSelectPopup이 연결되지 않았습니다."
            );
        }
    }

    public void OnClickCharacterSelect(int characterId)
    {
        NetworkManager.Instance.SendLobbyCharacterSelect(characterId);
    }

    public bool CloseSelection()
    {
        if (characterSelectPopup && characterSelectPopup.activeInHierarchy) characterSelectPopup.SetActive(false);
        else if (backgroundSelectPopup && backgroundSelectPopup.activeInHierarchy) backgroundSelectPopup.SetActive(false);
        else return false;
        return true;
    }

    public void OnClickOpenCharacterSelect()
    {
        if (characterSelectPopup == null)
            return;

        bool shouldOpen = !characterSelectPopup.activeSelf;
        if (shouldOpen && backgroundSelectPopup != null)
            backgroundSelectPopup.SetActive(false);
        characterSelectPopup.SetActive(shouldOpen);

        if (shouldOpen)
            NetworkManager.Instance?.SendLobbyCharacterList();
    }

    public void OnClickOpenBackgroundSelect()
    {
        if (backgroundSelectPopup == null)
            return;

        bool shouldOpen = !backgroundSelectPopup.activeSelf;
        if (shouldOpen && characterSelectPopup != null)
            characterSelectPopup.SetActive(false);
        backgroundSelectPopup.SetActive(shouldOpen);
    }

    public void OnClickBackgroundSelect(int backgroundId)
    {
        NetworkManager.Instance.SendLobbyBackgroundSelect(backgroundId);
    }

    private void OnDestroy()
    {
        NetworkManager.Instance?.ClearLobbyPanelController(this);
    }
}
