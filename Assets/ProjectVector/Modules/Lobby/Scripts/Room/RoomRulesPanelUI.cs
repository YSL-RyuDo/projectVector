using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum GameMapId : byte
{
    TestMap = 0,
    Desert = 1,
    Construction = 2,
    City = 3,
    Train = 4
}

public class RoomRulesPanelUI : MonoBehaviour
{
    [Header("Controls")]
    [SerializeField] private Button closeButton;
    [SerializeField] private Button testMapButton;
    [SerializeField] private Button desertButton;
    [SerializeField] private Button constructionButton;
    [SerializeField] private Button cityButton, trainButton;
    [SerializeField] private TMP_Text selectedMapText;

    [Header("Selection Colors")]
    [SerializeField] private Color normalColor = new Color32(58, 66, 78, 255);
    [SerializeField] private Color selectedColor = new Color32(201, 42, 58, 255);

    public Action<GameMapId> OnMapSelected;

    private void Awake()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(Hide);
        }

        if (testMapButton != null)
        {
            testMapButton.onClick.RemoveAllListeners();
            testMapButton.onClick.AddListener(() => OnMapSelected?.Invoke(GameMapId.TestMap));
        }

        if (desertButton != null)
        {
            desertButton.onClick.RemoveAllListeners();
            desertButton.onClick.AddListener(() => OnMapSelected?.Invoke(GameMapId.Desert));
        }
        if (constructionButton != null)
        {
            constructionButton.onClick.RemoveAllListeners();
            constructionButton.onClick.AddListener(() => OnMapSelected?.Invoke(GameMapId.Construction));
        }
        if (trainButton) trainButton.onClick.AddListener(() => OnMapSelected?.Invoke(GameMapId.Train));
        if (cityButton != null)
        {
            cityButton.onClick.RemoveAllListeners();
            cityButton.onClick.AddListener(() => OnMapSelected?.Invoke(GameMapId.City));
        }
    }

    public void Show(string currentMapName)
    {
        gameObject.SetActive(true);
        ApplySelectedMap(currentMapName);
        transform.SetAsLastSibling();
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void ApplySelectedMap(string mapName)
    {
        bool isDesert = string.Equals(mapName, "Desert", StringComparison.OrdinalIgnoreCase);
        bool isConstruction = string.Equals(mapName, "Construction", StringComparison.OrdinalIgnoreCase);
        bool isCity = string.Equals(mapName, "City", StringComparison.OrdinalIgnoreCase);
        bool train = string.Equals(mapName, "Train", StringComparison.OrdinalIgnoreCase);
        if(trainButton) SetButtonSelected(trainButton,train);
        SetButtonSelected(testMapButton, !train && !isDesert && !isConstruction && !isCity);
        SetButtonSelected(desertButton, isDesert);
        SetButtonSelected(constructionButton, isConstruction);
        SetButtonSelected(cityButton, isCity);

        if (selectedMapText != null)
            selectedMapText.text = train ? "현재 선택: 열차 호송" : isCity ? "현재 선택: 도시" : isConstruction ? "현재 선택: 공사장" : isDesert ? "현재 선택: Desert" : "현재 선택: TestMap";
    }

    private void SetButtonSelected(Button button, bool selected)
    {
        if (button != null && button.targetGraphic != null)
            button.targetGraphic.color = selected ? selectedColor : normalColor;
    }
}
