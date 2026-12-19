using UnityEngine;

public class LobbyManager : MonoBehaviour
{
    public static LobbyManager Instance { get; private set; }
    public NavigationPanelController Navigation { get; private set; }
    public LobbyPanelController Lobby { get; private set; }
    public CharacterPanelController Character { get; private set; }
    public GamePanelController Game { get; private set; }
    public ProfilePanelController Profile { get; private set; }
    public ChatPanelController Chat { get; private set; }

    void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        Navigation = GetComponent<NavigationPanelController>();
        Lobby = GetComponent<LobbyPanelController>();
        Character = GetComponent<CharacterPanelController>();
        Game = GetComponent<GamePanelController>();
        Profile = GetComponent<ProfilePanelController>();
        Chat = GetComponent<ChatPanelController>();
    }

    void Start()
    {
        if (NetworkManager.Instance == null)
        {
            Debug.LogError("[LOBBY] NetworkManager.Instance is null");
            return;
        }
        NetworkManager.Instance.SetLobbyManager(this);
        NetworkManager.Instance.SendLobbyEnter();
    }

    void Update()
    {
        if (!VectorSettingsPanel.Instance && Input.GetKeyDown(KeyCode.Escape)) HandleBack();
    }

    // Dispatch once, before the shared settings shortcut can open a second layer.
    public bool HandleBack()
    {
        if (NicknameController.Instance && NicknameController.Instance.HandleBack()) return true;
        var social = LobbySocialController.Instance;
        if (social && social.HandleBack()) return true;
        var profile = MyPagePanelController.Instance;
        if (profile && profile.HandleBack()) return true;
        if (Chat && Chat.CloseIfOpen()) return true;
        var pass = GetComponentInChildren<VectorEventPass>();
        if (pass) { pass.Close(); return true; }
        if (Lobby && Lobby.CloseSelection()) return true;
        if (!Navigation) return false;
        switch (Navigation.currentLobbyMainMenu)
        {
            case LobbyMainMenu.Character:
                if (Character && Character.HandleBack()) return true;
                break;
            case LobbyMainMenu.Game:
                Game.HandleBack();
                return true;
            case LobbyMainMenu.Store:
                var shop = Navigation.StoreRoot.GetComponentInChildren<VectorShopPanel>();
                if (shop && shop.HandleBack()) return true;
                break;
            case LobbyMainMenu.Career:
                var rank = GetComponentInChildren<CareerRankPresentation>();
                if (rank && rank.HandleBack()) return true;
                break;
            default: return false;
        }
        Navigation.OnClickLobbyMainButton();
        return true;
    }

    private void OnDestroy()
    {
        if (NetworkManager.Instance != null) NetworkManager.Instance.ClearLobbyManager(this);
        if (Instance == this) Instance = null;
    }
}