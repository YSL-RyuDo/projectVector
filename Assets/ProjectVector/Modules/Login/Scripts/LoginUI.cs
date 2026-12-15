using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

public enum LoginMode
{
    Login,
    Register
}

public class LoginUI : MonoBehaviour
{
    // =========================
    // 1. 변수
    // =========================

    public LoginMode mode = LoginMode.Login;

    public GameObject loginImagePanel;

    [System.Serializable]
    public struct LoginArtwork
    {
        public Sprite map;
        public Image character;
    }

    [Header("Login artwork")]
    public Image backdrop;
    public LoginArtwork[] artwork;

    // Retain the pair on logout and scene reload. Do not consume gameplay RNG.
    private static int sessionArtwork;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetArtwork() => sessionArtwork = -1;

    private void Awake()
    {
        if (!backdrop || artwork == null || artwork.Length == 0) return;
        if (sessionArtwork < 0 || sessionArtwork >= artwork.Length)
            sessionArtwork = new System.Random().Next(artwork.Length);
        ShowArtwork(sessionArtwork);
    }

    private void ShowArtwork(int index)
    {
        var selected = artwork[index];
        if (!selected.map || !selected.character) return;
        backdrop.sprite = selected.map;
        for (int i = 0; i < artwork.Length; ++i)
            if (artwork[i].character)
                artwork[i].character.gameObject.SetActive(i == index);
    }

    [Header("Inputs")]
    public TMP_InputField idInput;
    public TMP_InputField nicknameInput;
    public TMP_InputField passwordInput;
    public TMP_InputField confirmPasswordInput;

    [Header("Buttons")]
    public Button sendButton;
    public Button switchButton;
    public Button enterButton;

    [Header("Images")]
    public Image sendImage;
    public Sprite loginSendSprite;
    public Sprite registerSendSprite;

    public Image switchImage;
    public Sprite toRegisterSprite;
    public Sprite toLoginSprite;

    [Header("Popup")]
    public GameObject popupImage;
    public TMP_Text errorText;

    private bool isLoginSuccess = false;

    // =========================
    // 2. 초기화
    // =========================

    void Start()
    {
        NetworkManager.Instance.SetLoginUI(this);

        SetMode(LoginMode.Login);

        enterButton.gameObject.SetActive(false);
        errorText.gameObject.SetActive(false);

        if (popupImage != null)
            popupImage.SetActive(false);
    }

    // =========================
    // 3. 입력 처리
    // =========================

    void Update()
    {
        // TAB 이동
        if (Input.GetKeyDown(KeyCode.Tab))
            HandleTab();

        // ENTER 실행
        if (Input.GetKeyDown(KeyCode.Return))
        {
            if (!isLoginSuccess)
                OnClickSend();
            else
                OnClickEnter();
        }

        // ESC 팝업 닫기
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (popupImage.activeSelf)
                OnClickClosePopup();
        }
    }

    // =========================
    // 4. 모드 제어
    // =========================

    public void SetMode(LoginMode newMode)
    {
        mode = newMode;

        bool isRegister = (mode == LoginMode.Register);

        nicknameInput.gameObject.SetActive(isRegister);
        confirmPasswordInput.gameObject.SetActive(isRegister);

        sendImage.sprite = isRegister ? registerSendSprite : loginSendSprite;
        switchImage.sprite = isRegister ? toLoginSprite : toRegisterSprite;

        errorText.gameObject.SetActive(false);

        FocusFirstInput();
    }

    public void OnClickSwitch()
    {
        LoginMode nextMode = mode == LoginMode.Login
            ? LoginMode.Register
            : LoginMode.Login;

        SetMode(nextMode);

        if (nextMode == LoginMode.Register)
        {
            if (popupImage != null)
                popupImage.SetActive(true);

            if (errorText != null)
                errorText.gameObject.SetActive(false);
        }
    }

    // =========================
    // 5. 버튼 동작
    // =========================

    public void OnClickSend()
    {
        var network = NetworkManager.Instance;
        if (network == null || !network.IsConnected)
        {
            ShowError(network != null && network.IsConnecting ? "서버에 연결하고 있습니다. 잠시 기다려 주세요." : "서버에 연결하지 못했습니다. 다시 시도해 주세요.");
            network?.RetryInitialConnection();
            return;
        }
        if (mode == LoginMode.Login)
            TryLogin();
        else
            TryRegister();
    }

    public void OnClickEnter()
    {
        if (!isLoginSuccess)
            return;

        SceneNavigation.Load(ProjectVector.Core.ProjectScene.Lobby);
    }

    public void OnClickClosePopup()
    {
        popupImage.SetActive(false);
    }

    // =========================
    // 6. 서버 요청
    // =========================

    void TryLogin()
    {
        string id = idInput.text.Trim();
        string pw = passwordInput.text;

        if (id == "" || pw == "")
        {
            ShowError("아이디 / 비밀번호 입력");
            return;
        }

        NetworkManager.Instance.SendLogin(id, pw);
    }

    void TryRegister()
    {
        string id = idInput.text.Trim();
        string nick = nicknameInput.text.Trim();
        string pw = passwordInput.text;
        string confirm = confirmPasswordInput.text;

        if (pw != confirm)
        {
            ShowError("비밀번호 불일치");
            return;
        }

        NetworkManager.Instance.SendRegister(id, nick, pw, confirm);
    }

    // =========================
    // 7. 서버 응답
    // =========================

    public void OnLoginResult(bool success)
    {
        if (!success)
        {
            ShowError("로그인 실패");
            return;
        }

        if (popupImage != null)
            popupImage.SetActive(false);

        isLoginSuccess = true;
        enterButton.gameObject.SetActive(true);

        if (loginImagePanel != null)
            loginImagePanel.SetActive(false);
    }

    public void OnRegisterResult(bool success)
    {
        if (!success)
        {
            ShowError("회원가입 실패");
            return;
        }

        ClearInputs();
        SetMode(LoginMode.Login);
    }

    // =========================
    // 8. UI 처리
    // =========================

    public void ShowError(string msg)
    {
        popupImage.SetActive(true);
        errorText.text = msg;
        errorText.gameObject.SetActive(true);
    }

    void ClearInputs()
    {
        idInput.text = "";
        nicknameInput.text = "";
        passwordInput.text = "";
        confirmPasswordInput.text = "";
    }

    void FocusFirstInput()
    {
        idInput.Select();
        idInput.ActivateInputField();
    }

    // =========================
    // 9. TAB 이동
    // =========================

    void HandleTab()
    {
        if (mode == LoginMode.Login)
        {
            if (idInput.isFocused)
            {
                passwordInput.Select();
                passwordInput.ActivateInputField();
            }
            else
            {
                idInput.Select();
                idInput.ActivateInputField();
            }
        }
        else
        {
            if (idInput.isFocused)
            {
                nicknameInput.Select();
                nicknameInput.ActivateInputField();
            }
            else if (nicknameInput.isFocused)
            {
                passwordInput.Select();
                passwordInput.ActivateInputField();
            }
            else if (passwordInput.isFocused)
            {
                confirmPasswordInput.Select();
                confirmPasswordInput.ActivateInputField();
            }
            else
            {
                idInput.Select();
                idInput.ActivateInputField();
            }
        }
    }
    private void OnDestroy()
    {
        if (NetworkManager.Instance != null) NetworkManager.Instance.ClearLoginUI(this);
    }
}