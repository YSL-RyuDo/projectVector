using UnityEngine;

/// <summary>
/// Enables local offline player control, camera, and weapon testing strictly in the KSW_Test scene
/// when no NetworkManager is present.
/// </summary>
public sealed class KswTestOfflinePlayer : MonoBehaviour
{
    [SerializeField] private bool enableOfflineTest = true;
    [SerializeField] private bool keepThirdPersonModelVisible = true;

    public bool IsOfflineTestActive =>
        enableOfflineTest &&
        gameObject.scene.name == "KSW_Test" &&
        NetworkManager.Instance == null;

    public static bool IsActiveFor(Component component)
    {
        if (component == null) return false;
        var marker = component.GetComponentInParent<KswTestOfflinePlayer>();
        return marker != null && marker.IsOfflineTestActive;
    }

    private void Awake()
    {
        if (!IsOfflineTestActive) return;

        var identity = GetComponent<PlayerIdentity>();
        if (identity != null)
        {
            identity.PlayerId = uint.MaxValue;
            identity.Team = 255;
            identity.UserId = "ksw_test";
        }
        gameObject.tag = "Player";
    }

    private void Start()
    {
        if (!IsOfflineTestActive) return;

        // Disable standalone scene Main Camera so the player's first-person camera renders cleanly.
        var mainCam = Camera.main;
        if (mainCam != null && !mainCam.transform.IsChildOf(transform))
        {
            mainCam.gameObject.SetActive(false);
        }

        GetComponent<PlayerMovement>()?.SetLocalPlayer(true);
        GetComponent<PlayerCameraController>()?.SetLocalPlayer(true);
        if (keepThirdPersonModelVisible)
        {
            GetComponent<PlayerDeathController>()?.SetModelVisible(true);
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
