using UnityEngine;
using UnityEngine.InputSystem;

public class ArmADS : MonoBehaviour
{
    [System.Serializable]
    public struct WeaponArmTransform
    {
        [Header("��(Arm) �⺻ ��ġ & ȸ��")]
        public Vector3 defaultPosition;
        public Vector3 defaultRotation;

        [Header("��(Arm) ����(ADS) ��ġ & ȸ��")]
        public Vector3 adsPosition;
        public Vector3 adsRotation;

        [Header("���� ����(Weapon) ��ġ & ȸ�� ������")]
        public Vector3 weaponPositionOffset;
        public Vector3 weaponRotationOffset;
    }

    [Header("���� Ÿ�Ժ� ��ġ �� ������ ����")]
    [SerializeField]
    private WeaponArmTransform arTransform = new WeaponArmTransform
    {
        defaultPosition = Vector3.zero,
        defaultRotation = Vector3.zero,
        adsPosition = new Vector3(0f, -0.1f, 0.2f),
        adsRotation = Vector3.zero,
        weaponPositionOffset = Vector3.zero,
        weaponRotationOffset = Vector3.zero
    };

    [SerializeField]
    private WeaponArmTransform pistolTransform = new WeaponArmTransform
    {
        defaultPosition = Vector3.zero,
        defaultRotation = Vector3.zero,
        adsPosition = new Vector3(0f, -0.05f, 0.15f),
        adsRotation = Vector3.zero,
        weaponPositionOffset = Vector3.zero,
        weaponRotationOffset = Vector3.zero
    };

    [SerializeField]
    private WeaponArmTransform knifeTransform = new WeaponArmTransform
    {
        defaultPosition = Vector3.zero,
        defaultRotation = Vector3.zero,
        adsPosition = Vector3.zero,
        adsRotation = Vector3.zero,
        weaponPositionOffset = Vector3.zero,
        weaponRotationOffset = Vector3.zero
    };

    [Header("���� �ӵ�")]
    [SerializeField] private float adsSpeed = 15f;
    // Move the entire animated rig together so both hands keep their authored grips.
    private static readonly Vector3 longReloadOffset = new Vector3(.048f, .012f, .15f);
    private static readonly Vector3 pistolReloadOffset = new Vector3(-.068f, .038f, .155f);

    [Header("������ �ִϸ��̼�")]
    [Tooltip("������ �ִϸ��̼��� ���� ����(��)")]
    [SerializeField] private float reloadAnimationLength = 1.5f;

    [Header("�ִϸ����� ���� �� �Ķ����")]
    [SerializeField] private Animator armAnimator;
    [SerializeField] private string weaponTypeParam = "WeaponType";
    [SerializeField] private string reloadBoolParam = "IsReloading";

    [Header("Į ����")]
    [SerializeField] private float knifeAttackCooldown = 0.7f;

    private Vector3 targetPos;
    private Quaternion targetRot;

    private bool isADS = false;

    private PlayerItem playerItem;
    private WeaponData.WeaponType currentWeaponType =
        WeaponData.WeaponType.AR;

    private Weapon lastWeapon = null;
    private int lastWeaponTypeValue = -1;

    private WeaponArmTransform currentSetting;

    private float knifeAttackTimer = 0f;
    private bool wasReloading;
    private WeaponPerformance weaponPerformance;
    private Transform leftShoulder, leftUpper, leftElbow;
    private Vector3 shoulderPosition, upperPosition;
    private Quaternion upperRotation, elbowRotation;
    private float reloadBlend;
    private bool sleeveAdjusted;

    private void RestoreSleeve()
    {
        if (!sleeveAdjusted) return;
        sleeveAdjusted = false;
        if (!leftShoulder || !leftUpper || !leftElbow) return;
        leftShoulder.localPosition = shoulderPosition;
        leftUpper.SetLocalPositionAndRotation(upperPosition, upperRotation);
        leftElbow.localRotation = elbowRotation;
    }

    private void OnDisable()
    {
        RestoreSleeve();
        reloadBlend = 0f;
    }

    // The FP mesh ends at the shoulder. Swing that end below the camera around
    // the elbow, keeping the animated forearm, wrist and grip in world space.
    private void PoseReloadSleeve(bool reloading)
    {
        if (!leftShoulder || !leftElbow || !leftUpper) return;
        reloadBlend = Mathf.Lerp(reloadBlend, reloading ? 1f : 0f, adsSpeed * Time.deltaTime);
        if (reloadBlend < .001f || currentWeaponType == WeaponData.WeaponType.Knife) return;
        shoulderPosition = leftShoulder.localPosition;
        upperPosition = leftUpper.localPosition;
        upperRotation = leftUpper.localRotation;
        elbowRotation = leftElbow.localRotation;
        var pivot = leftElbow.position;
        var forearmRotation = leftElbow.rotation;
        var axis = leftUpper.position - pivot;
        var downBack = transform.parent.TransformDirection(new Vector3(-.18f, -.82f, -.60f));
        var turn = Quaternion.Slerp(Quaternion.identity,
            Quaternion.FromToRotation(axis, downBack), reloadBlend);
        // The open rim is also weighted to the clavicle. Recess it before
        // restoring the elbow pivot, so its inner faces cannot enter the shot.
        leftShoulder.position += transform.parent.TransformDirection(new Vector3(0f, -.19f, -.12f)) * reloadBlend;
        leftUpper.SetPositionAndRotation(pivot + turn * axis, turn * leftUpper.rotation);
        leftElbow.rotation = forearmRotation;
        sleeveAdjusted = true;
    }

    private void OnEnable()
    {
        // Animator resets its parameters when the rig is re-enabled (character/round switches).
        // Do not retain a cached AR value while the actual rig has returned to its pistol default.
        lastWeaponTypeValue = -1;
        lastWeapon = null;
        wasReloading = false;
        isADS = false;
    }

    private void Awake()
    {
        if (armAnimator == null)
        {
            armAnimator = GetComponent<Animator>();

            if (armAnimator == null)
            {
                armAnimator = GetComponentInChildren<Animator>(true);
            }
        }

        foreach (var bone in GetComponentsInChildren<Transform>(true))
        {
            if (bone.name != "mixamorig:LeftForeArm" || bone.parent.name != "mixamorig:LeftArm") continue;
            leftElbow = bone;
            leftUpper = bone.parent;
            if (leftUpper.parent && leftUpper.parent.name == "mixamorig:LeftShoulder")
                leftShoulder = leftUpper.parent;
            break;
        }
        playerItem = GetComponentInParent<PlayerItem>(true);
        weaponPerformance = GetComponentInParent<WeaponPerformance>(true);

        if (playerItem == null)
        {
            Debug.LogError("[ArmADS] PlayerItem�� ã�� �� �����ϴ�.");
        }

        if (armAnimator != null)
        {
            armAnimator.speed = 1f;
        }
    }

    private void Update()
    {
        RestoreSleeve();
        // Observer input must never animate the spectated player.
        if (playerItem != null && playerItem.GetComponent<PlayerMovement>()?.IsMine != true) return;
        if (InGameChatUI.IsChatOpen)
        {
            isADS = false;
            return;
        }

        // ������


        // ADS

        // Aim pose is resolved in LateUpdate from the weapon's accepted state.

        // Į ����

        if (Mouse.current != null &&
            VectorInput.Down("Fire"))
        {
            // FirstPersonKnifeGrip is triggered only by Weapon.OnUse after gameplay locks.
            // Do not layer the legacy raw-input arm clip over that accepted swing.
            bool authoredKnifeGrip = playerItem?.GetCurrentWeapon()?.GetComponent<FirstPersonKnifeGrip>()?.Ready == true;
            if (!authoredKnifeGrip && !GetComponentInParent<WeaponPerformance>() && currentWeaponType == WeaponData.WeaponType.Knife &&
                knifeAttackTimer <= 0f)
            {
                if (armAnimator != null)
                {
                    armAnimator.SetTrigger("Knife_Attack");

                    knifeAttackTimer = knifeAttackCooldown;
                }
            }
        }

        // Į ���� ��Ÿ��
        if (knifeAttackTimer > 0f)
        {
            knifeAttackTimer -= Time.deltaTime;
        }
    }

    public static Vector3 RifleFraming(bool sentinel) => sentinel ? new Vector3(-.036f, -.04f, .145f) : new Vector3(-.05f, -.039f, .058f);

    private void LateUpdate()
    {
        Weapon weapon = playerItem != null ? playerItem.GetCurrentWeapon() : null;
        isADS = weapon != null && weapon.IsAiming && !playerItem.IsReloading && !playerItem.IsRemoteReloading;
        bool equipped = weapon && weapon != lastWeapon;
        UpdateWeaponTypeAndTransform();
        bool reloading = weapon != null && (playerItem.IsReloading || playerItem.IsRemoteReloading);
        // The weapon rig solves both arms from the base stance. Keep the legacy
        // sleeve displacement and generic reload clip out of that solve.
        bool rifle = weaponPerformance && weaponPerformance.UsesRifleHands(weapon);
        if (rifle)
        {
            reloading = false;
            reloadBlend = 0;
            if (!isADS) targetPos += RifleFraming(weaponPerformance.SentinelRig);
            if (equipped && playerItem.IsHeldWeaponVisible)
            {
                // FirstPersonEquipmentTransition moves the complete rig into view.
                // Resolve the AR socket now so it never sweeps in from the old pistol or knife.
                string stance = currentWeaponType == WeaponData.WeaponType.Pistol ? "Base Layer.Pistol" : "Base Layer.AR";
                if (armAnimator && armAnimator.isActiveAndEnabled &&
                    armAnimator.HasState(0, Animator.StringToHash(stance)))
                {
                    armAnimator.Play(stance, 0, 0);
                    armAnimator.Update(0);
                }
                transform.SetLocalPositionAndRotation(targetPos, targetRot);
                weapon.GetComponent<WeaponADS>()?.SnapToHip();
            }
        }
        // Drive the animation from accepted reload state, including cancellations.
        if (reloading != wasReloading)
        {
            if (reloading) Reload();
            else EndReload();
            wasReloading = reloading;
        }
        Vector3 reloadOffset = currentWeaponType == WeaponData.WeaponType.Pistol
            ? pistolReloadOffset : longReloadOffset;
        transform.localPosition = Vector3.Lerp(
            transform.localPosition,
            reloading ? targetPos + reloadOffset : targetPos,
            adsSpeed * Time.deltaTime
        );

        transform.localRotation = Quaternion.Slerp(
            transform.localRotation,
            targetRot,
            adsSpeed * Time.deltaTime
        );
        PoseReloadSleeve(reloading);
    }

    // RELOAD

    public void Reload()
    {
        // Į�� ������ �Ұ���
        if (currentWeaponType == WeaponData.WeaponType.Knife)
            return;

        if (playerItem == null)
            return;

        Weapon currentWeapon = playerItem.GetCurrentWeapon();

        if (currentWeapon == null)
            return;

        // ���� ������ ���� ���� Ȯ��
        if (!currentWeapon.CanReloadNow())
            return;

        // Weapon.cs�� �̹� �����ϴ� �Լ� ���
        float reloadTime = currentWeapon.GetWeaponReLoadTime();

        // reloadTime�� ���� Animator �ӵ� ����
        SetReloadAnimationSpeed(reloadTime);

        if (armAnimator != null)
        {
            armAnimator.SetBool(reloadBoolParam, true);
        }

        // ������ �� ADS ����
        isADS = false;
    }

    public void EndReload()
    {
        if (armAnimator != null)
        {
            armAnimator.SetBool(reloadBoolParam, false);

            // Animator �ӵ� ���󺹱�
            armAnimator.speed = 1f;
        }

        isADS = false;
    }

    // RELOAD ANIMATION SPEED

    private void SetReloadAnimationSpeed(float reloadTime)
    {
        if (armAnimator == null)
            return;

        if (reloadTime <= 0f)
        {
            armAnimator.speed = 1f;
            return;
        }

        if (reloadAnimationLength <= 0f)
        {
            armAnimator.speed = 1f;
            return;
        }

        /*
         * ����
         *
         * Reload �ִϸ��̼� ���� ���� = 1.5��
         *
         * ���� A
         * reloadTime = 1.5
         * Animator.speed = 1.0
         *
         * ���� B
         * reloadTime = 2.0
         * Animator.speed = 0.75
         *
         * ���� C
         * reloadTime = 1.0
         * Animator.speed = 1.5
         */

        armAnimator.speed =
            reloadAnimationLength / reloadTime;
    }

    // WEAPON TYPE

    private void UpdateWeaponTypeAndTransform()
    {
        Weapon currentWeapon = null;

        if (playerItem != null)
        {
            currentWeapon = playerItem.GetCurrentWeapon();

            if (currentWeapon != null)
            {
                currentWeaponType =
                    currentWeapon.GetWeaponType();
            }
        }

        int animWeaponTypeValue;

        switch (currentWeaponType)
        {
            case WeaponData.WeaponType.Pistol:
                currentSetting = pistolTransform;
                animWeaponTypeValue = 0;
                break;

            case WeaponData.WeaponType.Knife:
                currentSetting = knifeTransform;
                animWeaponTypeValue = 2;
                break;

            case WeaponData.WeaponType.AR:
            default:
                currentSetting = arTransform;
                animWeaponTypeValue = 1;
                break;
        }

        // Animator WeaponType ����
        if (armAnimator != null &&
            (lastWeaponTypeValue != animWeaponTypeValue ||
             armAnimator.GetInteger(weaponTypeParam) != animWeaponTypeValue))
        {
            lastWeaponTypeValue = animWeaponTypeValue;

            armAnimator.SetInteger(
                weaponTypeParam,
                animWeaponTypeValue
            );
        }

        // ���Ⱑ ������� ��
        if (currentWeapon != null &&
            currentWeapon != lastWeapon)
        {
            lastWeapon = currentWeapon;

            Transform weaponTransform =
                currentWeapon.transform;

            weaponTransform.localPosition =
                currentSetting.weaponPositionOffset;

            weaponTransform.localRotation =
                Quaternion.Euler(
                    currentSetting.weaponRotationOffset
                );

            // ���� ���� �� Animator �ӵ� �ʱ�ȭ
            if (armAnimator != null)
            {
                armAnimator.speed = 1f;
            }
        }

        // ADS ��ġ / �⺻ ��ġ
        if (isADS)
        {
            targetPos =
                currentSetting.adsPosition;

            targetRot =
                Quaternion.Euler(
                    currentSetting.adsRotation
                );
        }
        else
        {
            targetPos =
                currentSetting.defaultPosition;

            targetRot =
                Quaternion.Euler(
                    currentSetting.defaultRotation
                );
        }
    }

    // CAN AIM

    public bool CanAim()
    {
        if (playerItem == null)
            return false;

        Weapon currentWeapon =
            playerItem.GetCurrentWeapon();

        if (currentWeapon == null)
            return false;

        WeaponData.WeaponType weaponType =
            currentWeapon.GetWeaponType();

        // Pistol / Knife / ShotGun�� ADS �Ұ���
        if (weaponType == WeaponData.WeaponType.Pistol ||
            weaponType == WeaponData.WeaponType.Knife ||
            weaponType == WeaponData.WeaponType.Shotgun)
        {
            return false;
        }

        return true;
    }

    // EXTERNAL ADS

    public void SetADS(bool ads)
    {
        if (ads && !CanAim())
        {
            isADS = false;
            return;
        }

        isADS = ads;
    }

    public bool IsADS => isADS;
}
