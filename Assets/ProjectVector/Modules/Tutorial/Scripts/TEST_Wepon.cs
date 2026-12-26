using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

public class TESTWepon : MonoBehaviour
{
    [SerializeField] private WeaponData weaponData;
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private Camera cam;
    [SerializeField] private TMP_Text ammoText;

    private int currentAmmo;
    private float nextFireTime;

    private void Start()
    {
        if (cam == null)
            cam = Camera.main;

        if (ammoText == null)
        {
            GameObject ammoObj = GameObject.Find("AmmoText");

            if (ammoObj != null)
                ammoText = ammoObj.GetComponent<TMP_Text>();
        }

        if (weaponData != null)
            currentAmmo = weaponData.magSize;

        UpdateAmmoUI();
    }

    private void Update()
    {
        if (weaponData == null)
            return;

        if (Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame)
        {
            Fire();
        }

        if (Keyboard.current != null &&
            Keyboard.current.rKey.wasPressedThisFrame)
        {
            Reload();
        }
    }

    private void Fire()
    {
        if (Time.time < nextFireTime)
            return;

        if (currentAmmo <= 0)
            return;

        if (bulletPrefab == null ||
            firePoint == null ||
            cam == null)
            return;

        nextFireTime = Time.time + weaponData.fireRate;

        currentAmmo--;
        UpdateAmmoUI();

        Vector3 direction = cam.transform.forward;

        GameObject bullet = Instantiate(
            bulletPrefab,
            firePoint.position,
            Quaternion.LookRotation(direction)
        );

        Bullet bulletScript = bullet.GetComponent<Bullet>();

        if (bulletScript != null)
        {
            bulletScript.Init(
                null,
                weaponData.range,
                weaponData.muzzleVelocity,
                direction,
                false
            );
        }

        // 튜토리얼 적 데미지 판정 (본게임 Bullet은 튜토리얼 적에게 데미지를 주지 않음)
        if (Physics.Raycast(
                cam.transform.position,
                direction,
                out RaycastHit hit,
                weaponData.range,
                ~0,
                QueryTriggerInteraction.Ignore))
        {
            TutoEnemyMove enemy = hit.collider.GetComponentInParent<TutoEnemyMove>();

            if (enemy != null)
                enemy.Damage(weaponData.damage);
        }
    }

    private void Reload()
    {
        if (weaponData == null)
            return;

        currentAmmo = weaponData.magSize;

        UpdateAmmoUI();
    }

    public void Initialize(
        WeaponData data,
        int magAmmo,
        int reserve)
    {
        weaponData = data;

        currentAmmo = magAmmo;

        if (currentAmmo < 0)
            currentAmmo = 0;

        if (currentAmmo > weaponData.magSize)
            currentAmmo = weaponData.magSize;

        UpdateAmmoUI();
    }

    private void UpdateAmmoUI()
    {
        if (ammoText != null && weaponData != null)
        {
            ammoText.text =
                $"{currentAmmo} / {weaponData.magSize}";
        }
    }
}