using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class Weapon : Item
{
    [Header("References")]
    [SerializeField] private WeaponData weaponData;
    [SerializeField] private WeaponRecoil recoilSystem;
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private TMP_Text ammoText;

    [Header("Hit Scan")]
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Camera")]
    private Camera cam;
    private FPSCameraLook cameraLook;
    private PlayerCameraController cameraController;

    [Header("Drop")]
    [SerializeField] private Transform dropPoint;

    private AudioSource audioSource;

    [Header("3D Gun Audio")]
    [SerializeField, Range(0f, 1f)] private float gunVolume = 1f;
    [SerializeField, Min(0.01f)] private float gunMinDistance = 3f;
    [SerializeField, Min(0.01f)] private float gunMaxDistance = 80f;

    private PlayerHP ownerHP;
    private bool isPlayer;

    private int currentAmmo;
    private int reserveAmmo;
    private float nextFireTime;
    private bool isADS;
    private bool waitForAimRelease;

    [Header("Recoil Logic")]
    private int currentShotIndex = 0;
    private float lastAttackVisualTime = -999f;

    private IFireStrategy fireStrategy;

    private PlayerIdentity _playerIdentity;

    private PlayerMovement playerMovement;
    private ARMotion arMotion;

    private GameObject crosshair;
    private VectorCrosshairGraphic spreadIndicator;

    private PlayerItem playerItem;

    private WeaponSkinSlot skinSlot;

    public WeaponData Data => weaponData;
    public bool IsAiming => isADS;
    private uint activeShotId;
    private Vector3 activeDamageOrigin;
    private byte nextPelletIndex;
    public int CurrentAmmo => currentAmmo;
    public int ReserveAmmo => reserveAmmo;
    public int MagazineCapacity => GetMagazineCapacity();
    public WeaponSkinData AppliedSkin { get; private set; }

    [SerializeField] private float adsSmoothTime = 0.05f;
    private float fovVelocity;

    private bool isTestMode = false; // 테스트 모드

    void Awake()
    {
        audioSource = GetComponent<AudioSource>();

        if (audioSource == null)
            audioSource = GetComponentInChildren<AudioSource>(true);

        ConfigureWeaponAudioSource(audioSource);

        arMotion = GetComponent<ARMotion>();

        if (arMotion == null)
            arMotion = GetComponentInChildren<ARMotion>(true);

        ownerHP = GetComponentInParent<PlayerHP>();
        isPlayer = GetComponentInParent<PlayerMovement>() != null;
        playerMovement = GetComponentInParent<PlayerMovement>();

        if (!isPlayer)
        {
            enabled = false;
            return;
        }

        cameraController = GetComponentInParent<PlayerCameraController>();

        if (cameraController != null)
        {
            cam = cameraController.PlayerCamera;
            cameraLook = cameraController.CameraLook;
        }

        _playerIdentity = GetComponentInParent<PlayerIdentity>();

        if (recoilSystem == null)
            recoilSystem = GetComponentInParent<WeaponRecoil>();

        GameObject ammoObj = GameObject.Find("AmmoText");

        if (ammoObj != null)
            ammoText = ammoObj.GetComponent<TMP_Text>();

        GameObject crosshairObj = GameObject.Find("CrossHair");

        if (crosshairObj != null)
        {
            crosshair = crosshairObj;
            spreadIndicator = crosshair.GetComponentInChildren<VectorCrosshairGraphic>(true);
        }

        playerItem = GetComponentInParent<PlayerItem>();

        skinSlot = GetComponent<WeaponSkinSlot>();
        if (skinSlot == null)
            skinSlot = GetComponentInChildren<WeaponSkinSlot>(true);
    }

    public void Initialize(
        WeaponData data,
        Transform dp,
        int mag,
        int reserve)
    {
        if (data == null)
        {
            Debug.LogError(
                $"[WEAPON INIT FAIL] WeaponData is null. object={name}",
                this
            );

            enabled = false;
            return;
        }

        weaponData = data;
        dropPoint = dp;
        currentAmmo = mag;
        reserveAmmo = reserve;

        SetupStrategy();

        UpdateAmmoUI();

        if (cameraController != null)
        {
            cameraController.SetFOV(weaponData.normalFOV);
        }
    }

    void Update()
    {
        if (GameController.Instance != null &&
            GameController.Instance.IsPaused)
        {
            return;
        }

        if (Mouse.current == null)
            return;

        if (Keyboard.current == null)
            return;

        var practice = PracticePlayerContext.For(this);
        if (practice != null && practice.range.MenuOpen) return;
        if (!isTestMode)
        {
            if (_playerIdentity == null)
                return;

            if (practice == null && NetworkManager.Instance == null && !KswTestOfflinePlayer.IsActiveFor(this))
                return;

            if (practice == null && !KswTestOfflinePlayer.IsActiveFor(this) && _playerIdentity.PlayerId != NetworkManager.Instance.MyPlayerId)
                return;
        }

        if (ShouldBlockWeaponInput())
            return;

        if (SettingsMenu.Instance != null &&
            SettingsMenu.Instance.IsOpen)
        {
            return;
        }

        if (!isPlayer)
            return;

        if (ownerHP != null && ownerHP.IsDead)
            return;

        if (weaponData == null)
            return;

        HandleADS();

        if (!isADS && spreadIndicator && spreadIndicator.isActiveAndEnabled &&
            weaponData.weaponType != WeaponData.WeaponType.Knife &&
            (!SpectatorManager.Instance || !SpectatorManager.Instance.IsSpectating))
        {
            spreadIndicator.ShowSpread(CurrentSpread(), weaponData.hipFireSpread);
        }

        if (playerItem != null && playerItem.IsReloading)
            return;

        bool isFiringInput =
            IsAutomatic()
                ? VectorInput.Held("Fire")
                : VectorInput.Down("Fire");

        if (isFiringInput)
        {
            bool cannotAttack =
                RoundManager.Instance != null &&
                !RoundManager.Instance.CanAttack;

            if (cannotAttack)
                return;

            OnUse();
        }
        // A burst ends after recovery, not on the first frame without mouse input.
    }

    void OnEnable()
    {
        isADS = false;
        waitForAimRelease = false;
        SetCrosshairActive(true);
        UpdateAmmoUI();
    }

    void OnDisable()
    {
        currentShotIndex = 0;
        lastAttackVisualTime = -999f;
        // Cancel shared aim state before the next weapon becomes active.
        ForceCancelADS();

        SetCrosshairActive(true);

        StopAllCoroutines();
    }

    public void SetADSVisualFromServer(bool value)
    {
        if (playerMovement != null && playerMovement.IsMine) return;
        isADS = value && weaponData != null && weaponData.weaponType != WeaponData.WeaponType.Knife &&
            weaponData.weaponType != WeaponData.WeaponType.Pistol && weaponData.weaponType != WeaponData.WeaponType.Shotgun;
        playerMovement?.SetADS(isADS);
        cameraLook?.SetADSFromServer(isADS);
        SetCrosshairActive(!isADS);
    }

    public void ForceCancelADS()
    {
        if (!isADS)
            return;

        isADS = false;

        cameraLook?.SetADS(false);
        playerMovement?.SetADS(false);
        fovVelocity = 0f;

        SetCrosshairActive(true);

        if (weaponData != null && cameraController != null)
            cameraController.SetFOV(weaponData.normalFOV);
    }

    private bool ShouldBlockWeaponInput()
    {
        if (!GameplayActionPolicy.CanAct(this, GameplayAction.Fire))
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }
        var practice = PracticePlayerContext.For(this);
        if (practice != null && practice.range.MenuOpen) return true;
        if (StorePanelUI.IsBlockingGameplayInput)
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (ControllerSkill_E.IsSelectingSmoke || ControllerSkill_E.IsSmokeMapOpen || ControllerSkill_E.IsBlockingWeaponInput)
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (EntrySkill_X.IsLocalBladeMode)
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        EntryDashMotor dashMotor = GetComponentInParent<EntryDashMotor>();

        if (dashMotor != null && dashMotor.IsDashing)
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        ElectricShock myShock = GetComponentInParent<ElectricShock>();

        if (myShock != null && myShock.IsStunned)
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (InitiatorSkill_Q.IsLocalDroneMode || InitiatorSkill_C.ShouldBlockWeaponInput())
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (SentinelSkill_C.ShouldBlockWeaponInput())
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (SentinelSkill_E.ShouldBlockWeaponInput())
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        if (SentinelSkill_X.ShouldBlockWeaponInput())
        {
            ForceCancelADS();
            currentShotIndex = 0;
            return true;
        }

        return false;
    }

    private void HandleADS()
    {
        if (ShouldBlockWeaponInput())
            return;

        if (weaponData == null)
            return;

        if (cameraController == null)
            return;

        if (cameraController.PlayerCamera == null)
            return;

        bool cannotADS =
            weaponData.weaponType == WeaponData.WeaponType.Pistol ||
            weaponData.weaponType == WeaponData.WeaponType.Shotgun ||
            weaponData.weaponType == WeaponData.WeaponType.Knife;

        bool reloading =
            playerItem != null &&
            playerItem.IsReloading;

        if (cannotADS || reloading)
        {
            if (isADS)
            {
                isADS = false;

                cameraLook?.SetADS(false);
                playerMovement?.SetADS(false);
            }

            SetCrosshairActive(true);
            cameraController.SetFOV(weaponData.normalFOV);

            return;
        }

        if (Mouse.current == null)
            return;

        bool adsInput = VectorInput.Held("Aim");
        if (!adsInput) waitForAimRelease = false;
        if (waitForAimRelease) adsInput = false;

        if (adsInput != isADS)
        {
            isADS = adsInput;

            cameraLook?.SetADS(isADS);
            playerMovement?.SetADS(isADS);

            SetCrosshairActive(!isADS);
        }


        float targetFOV = isADS ? weaponData.adsFOV : weaponData.normalFOV;

        Camera playerCamera = cameraController.PlayerCamera;

        if (playerCamera == null)
            return;

        playerCamera.fieldOfView = Mathf.SmoothDamp(
            playerCamera.fieldOfView,
            targetFOV,
            ref fovVelocity,
            adsSmoothTime
        );
    }

    private void SetCrosshairActive(bool active)
    {

        if (crosshair != null && ShouldUpdateAmmoUI())
            crosshair.SetActive(active);
    }

    public override void OnUse()
    {
        base.OnUse();

        if (ShouldBlockWeaponInput())
            return;

        EntrySkill_E beastStealth =
            GetComponentInParent<EntrySkill_E>();

        if (beastStealth != null &&
            beastStealth.IsStealth)
        {
            NetworkManager.Instance?.SendBeastStealthCancel();
        }

        if (weaponData == null)
            return;

        if (playerItem != null && playerItem.IsReloading)
            return;

        if (Time.time < nextFireTime)
            return;

        var practice = PracticePlayerContext.For(this);
        if (UsesAmmo() && currentAmmo <= 0 && !(practice != null && practice.range.infiniteAmmo))
            return;

        if (ownerHP != null && ownerHP.IsDead)
            return;

        nextFireTime =
            Time.time + weaponData.fireRate;
        activeShotId = 0;
        activeDamageOrigin = firePoint != null ? firePoint.position : cam != null ? cam.transform.position : transform.position;
        nextPelletIndex = 0;

        if (UsesAmmo())
        {
            if (practice == null || !practice.range.infiniteAmmo) currentAmmo--;

            UpdateAmmoUI();

            if (practice == null && NetworkManager.Instance != null)
                activeShotId = NetworkManager.Instance.SendTrackedFire(GetWeaponId(), activeDamageOrigin);
        }

        if (practice != null) practice.GetComponent<PracticeWeaponInput>()?.RecordShot();

        GetComponentInParent<WeaponPerformance>()?.Fired(this);
        if (weaponData.weaponType == WeaponData.WeaponType.Knife) GetComponent<KnifeMotion>()?.PlayAttack();
        PlayAttackRecoilVisual();
        FireCurrentWeapon();
        PlayLocalGunSound();

        Debug.Log(
            $"[WEAPON USE] weapon={weaponData.name}, ammo={currentAmmo}/{reserveAmmo}"
        );
    }

    public void PlayFireVisualFromServer()
    {
        GetComponentInParent<WeaponPerformance>()?.Fired(this);
        PlayAttackRecoilVisual();
        PlayRemoteGunSound();

        Debug.Log(
            $"[REMOTE FIRE SOUND] playerId={_playerIdentity?.PlayerId}, weaponId={GetWeaponId()}"
        );
    }

    private void ConfigureWeaponAudioSource(AudioSource source)
    {
        if (source == null)
            return;

        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = Mathf.Max(0.01f, gunMinDistance);
        source.maxDistance = Mathf.Max(source.minDistance, gunMaxDistance);
        source.dopplerLevel = 0f;
        source.volume = gunVolume;
        VectorAudio.Route(source,"WeaponVolume");
    }

    private void PlayLocalGunSound()
    {
        if (weaponData == null ||
            weaponData.gunSound == null)
        {
            return;
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();

            if (audioSource == null)
                audioSource = GetComponentInChildren<AudioSource>(true);
        }

        if (audioSource != null &&
            audioSource.isActiveAndEnabled)
        {
            ConfigureWeaponAudioSource(audioSource);
            audioSource.PlayOneShot(weaponData.gunSound);
            return;
        }

        PlayTemporarySpatialSound(
            weaponData.gunSound,
            transform.position,
            $"LocalGunSound_{GetWeaponId()}"
        );
    }

    private void PlayRemoteGunSound()
    {
        if (weaponData == null ||
            weaponData.gunSound == null)
        {
            return;
        }

        Vector3 soundPosition =
            _playerIdentity != null
                ? _playerIdentity.transform.position
                : transform.position;

        PlayTemporarySpatialSound(
            weaponData.gunSound,
            soundPosition,
            $"RemoteGunSound_{GetWeaponId()}"
        );
    }

    private void PlayTemporarySpatialSound(
        AudioClip clip,
        Vector3 position,
        string objectName)
    {
        if (clip == null)
            return;

        VectorSpatialSound.Play(clip, position, gunVolume, "WeaponVolume", gunMinDistance, gunMaxDistance);
    }

    public void PlayKnifeAttackVisualFromServer()
    {
        PlayAttackRecoilVisual();
    }

    private void PlayAttackRecoilVisual()
    {
        if (weaponData == null)
            return;

        if (recoilSystem == null)
        {
            recoilSystem =
                GetComponentInParent<WeaponRecoil>();
        }

        if (recoilSystem == null)
        {
            Debug.LogWarning(
                $"[ATTACK VISUAL] WeaponRecoil not found. weapon={name}"
            );

            return;
        }

        if (weaponData.recoilPattern == null ||
            weaponData.recoilPattern.Length == 0)
        {
            Debug.LogWarning(
                $"[ATTACK VISUAL] recoilPattern is empty. weapon={weaponData.name}"
            );

            return;
        }

        float resetDelay = Mathf.Max(weaponData.fireRate * 1.85f, .19f);

        if (Time.time - lastAttackVisualTime > resetDelay)
        {
            currentShotIndex = 0;
        }

        int index =
            Mathf.Min(
                currentShotIndex,
                weaponData.recoilPattern.Length - 1
            );

        float recoilMultiplier =
            isADS
                ? weaponData.adsRecoilMultiplier
                : weaponData.recoilMultiplier;

        float recoveryDelay = Mathf.Clamp(weaponData.fireRate * 1.2f, .09f, .32f);

        recoilSystem.FireRecoil(
            weaponData.recoilPattern[index],
            recoilMultiplier,
            isADS,
            recoveryDelay
        );

        currentShotIndex++;
        lastAttackVisualTime = Time.time;
    }

    private void FireCurrentWeapon()
    {
        if (ShouldBlockWeaponInput())
            return;

        if (weaponData == null)
            return;

        switch (weaponData.weaponType)
        {
            case WeaponData.WeaponType.SR:
                FireHitscan();
                // Resolve the accepted shot with scoped spread before leaving ADS.
                if (isADS)
                {
                    waitForAimRelease = true;
                    ForceCancelADS();
                }
                break;

            case WeaponData.WeaponType.AR:
            case WeaponData.WeaponType.SMG:
            case WeaponData.WeaponType.LMG:
            case WeaponData.WeaponType.Pistol:
            case WeaponData.WeaponType.DMR:
                FireProjectile();
                break;

            case WeaponData.WeaponType.Shotgun:
                fireStrategy?.Fire();
                break;

            case WeaponData.WeaponType.Knife:
                fireStrategy?.Fire();
                break;
        }
    }

    public override void OnDrop()
    {
        DropWeapon();
    }

    private void FireHitscan()
    {
        if (ShouldBlockWeaponInput() || cam == null || weaponData == null) return;
        Vector3 direction = GetSpreadDirection(cam.transform.forward);
        Vector3 origin = cam.transform.position;
        var enclosing = WeaponShotTrace.EnclosingCollider(origin, hitMask, _playerIdentity, ShotOwnerRoot);
        if (enclosing != null)
        {
            TryHandlePlayerCollider(enclosing, activeShotId, 0, origin);
            SpawnBulletVisual(direction, origin, -direction, enclosing.GetComponentInParent<PlayerIdentity>() == null, enclosing);
            return;
        }
        bool hasHit = TryGetFirstValidHit(new Ray(origin, direction), weaponData.range, out var hit);
        Vector3 target = hasHit ? hit.point : origin + direction * weaponData.range;
        if (hasHit)
        {
            if (PracticePlayerContext.For(this) != null && hit.collider.TryGetComponent<PracticeTargetZone>(out var practiceTarget))
                practiceTarget.HitAt(activeDamageOrigin, hit.point);
            else if (!TryHandleDeviceHit(hit))
                TryHandlePlayerCollider(hit.collider, activeShotId, 0, hit.point);
        }
        SpawnBulletVisual(direction, target, hasHit ? hit.normal : Vector3.zero,
            hasHit && hit.collider.GetComponentInParent<PlayerIdentity>() == null && !hit.collider.TryGetComponent<PracticeTargetZone>(out _), hasHit ? hit.collider : null);
    }

    private Transform ShotOwnerRoot => _playerIdentity != null ? _playerIdentity.transform : transform.root;

    private bool TryGetFirstValidHit(Ray ray, float range, out RaycastHit result)
    {
        return WeaponShotTrace.FirstHit(ray, range, hitMask, _playerIdentity, ShotOwnerRoot, out result);
    }

    private bool TryHandleDeviceHit(RaycastHit hit)
    {
        return TryHandleScannerHit(hit) || TryHandleDroneHit(hit) || TryHandleSentinelTrapHit(hit) ||
            TryHandleSentinelQTrapHit(hit) || TryHandleSentinelETrapHit(hit);
    }

    private bool TryHandleDroneHit(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;

        DroneHitbox droneHitbox =
            hit.collider.GetComponent<DroneHitbox>();

        if (droneHitbox == null)
        {
            droneHitbox =
                hit.collider.GetComponentInParent<DroneHitbox>();
        }

        if (droneHitbox == null)
            return false;

        if (droneHitbox.DroneId == 0)
        {
            Debug.LogWarning("[DRONE HIT] DroneId is 0");
            return false;
        }

        if (NetworkManager.Instance == null)
            return true;

        Drone drone =
            droneHitbox.Drone;

        if (drone != null &&
            drone.OwnerPlayerId == NetworkManager.Instance.MyPlayerId)
        {
            Debug.Log(
                $"[DRONE HIT] ignored own drone. droneId={droneHitbox.DroneId}"
            );

            return true;
        }

        Debug.Log(
            $"[DRONE HIT SEND] droneId={droneHitbox.DroneId}, hitObject={hit.collider.name}"
        );

        HitManager.TriggerEnemyHit();

        NetworkManager.Instance.SendDroneHit(
            droneHitbox.DroneId
        );

        return true;
    }

    private bool TryHandlePlayerCollider(Collider collider, uint shotId, byte pellet, Vector3 point)
    {
        var target = collider != null ? collider.GetComponentInParent<PlayerIdentity>() : null;
        if (target == null) return false;
        if (_playerIdentity == null || target.PlayerId == _playerIdentity.PlayerId ||
            ClientMatchContext.AreTeammates(target,_playerIdentity)) return true;
        var hp = target.GetComponentInChildren<PlayerHP>(true);
        if (hp != null && hp.IsDead) return true;
        if (NetworkManager.Instance != null && _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId)
        {
            NetworkManager.Instance.SendTrackedHit(target.PlayerId, WeaponShotTrace.GetHitZone(collider), shotId, pellet, point, target.GetComponent<PlayerMovement>()?.RenderedSampleTime ?? 0, collider.transform);
        }
        return true;
    }

    private void SpawnBulletVisual(Vector3 shootDir, Vector3 targetPoint, Vector3 normal, bool surfaceImpact, Collider surface)
    {
        if (bulletPrefab == null || firePoint == null) return;
        var bullet = CombatEffectPool.Rent(bulletPrefab, firePoint.position, Quaternion.LookRotation(shootDir));
        var visual = bullet.GetComponent<Bullet>();
        if (visual != null) visual.InitVisual(targetPoint, normal, surfaceImpact, 1000f, surface);
        else Destroy(bullet);
    }

    public void FireProjectile()
    {
        if (ShouldBlockWeaponInput() || cam == null || weaponData == null || bulletPrefab == null) return;
        Vector3 direction = GetSpreadDirection(cam.transform.forward);
        var bullet = CombatEffectPool.Rent(bulletPrefab, cam.transform.position, Quaternion.LookRotation(direction));
        var projectile = bullet.GetComponent<Bullet>();
        if (projectile == null) { Destroy(bullet); return; }
        bool owned = PracticePlayerContext.For(this) != null || (NetworkManager.Instance != null &&
            _playerIdentity != null && _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId);
        projectile.Init(_playerIdentity, weaponData.range, weaponData.muzzleVelocity, direction, owned,
            hitMask, activeShotId, nextPelletIndex++, TryHandleDeviceHit, activeDamageOrigin);
    }

    void SetupStrategy()
    {
        switch (weaponData.weaponType)
        {
            case WeaponData.WeaponType.Pistol:
            case WeaponData.WeaponType.AR:
            case WeaponData.WeaponType.SMG:
            case WeaponData.WeaponType.LMG:
            case WeaponData.WeaponType.SR:
                fireStrategy = null;
                break;

            case WeaponData.WeaponType.Shotgun:
                fireStrategy =
                    new ShotGunFire(this, 12);
                break;

            case WeaponData.WeaponType.Knife:
                fireStrategy =
                    new MeleeFire(
                        this.transform,
                        this.weaponData.range,
                        this.weaponData.damage
                    );
                break;
        }
    }

    private int GetMagazineCapacity()
    {
        if (weaponData == null)
            return 0;

        switch (weaponData.weaponId)
        {
            case 0: return 12;
            case 1: return 7;
            case 2: return 6;
            case 3: return 20;
            case 4: return 30;
            case 5: return 5;
            case 6: return 5;
            case 7: return 12;
            case 8: return 30;
            case 9: return 25;
            case 10: return 100;
            case 11: return 5;
            case 12: return 5;
            case 13: return 0;

            default:
                return Mathf.Max(
                    0,
                    weaponData.magSize
                );
        }
    }

    public bool CanReloadNow()
    {
        if (weaponData == null)
            return false;

        if (weaponData.weaponType ==
            WeaponData.WeaponType.Knife)
        {
            return false;
        }

        int maxAmmo =
            GetMagazineCapacity();

        if (maxAmmo <= 0)
            return false;

        bool isBuyPhase =
            RoundManager.Instance != null &&
            RoundManager.Instance.currentState ==
            RoundManager.RoundState.Preparation;

        if (isBuyPhase)
        {
            return currentAmmo < maxAmmo ||
                   reserveAmmo < weaponData.maxReserveAmmo;
        }

        if (currentAmmo >= maxAmmo)
            return false;

        if (reserveAmmo <= 0)
            return false;

        return true;
    }

    private void UpdateAmmoUI()
    {
        if (!ShouldUpdateAmmoUI())
            return;

        if (ammoText != null)
            ammoText.text = $"{currentAmmo} / {reserveAmmo}";

        if (InGameUIManager.Instance != null)
            InGameUIManager.Instance.SetBulletText(
                currentAmmo,
                reserveAmmo
            );
    }

    private bool ShouldUpdateAmmoUI()
    {
        if (_playerIdentity == null)
            _playerIdentity = GetComponentInParent<PlayerIdentity>();

        if (_playerIdentity == null ||
            NetworkManager.Instance == null)
        {
            return false;
        }

        if (SpectatorManager.Instance != null &&
            SpectatorManager.Instance.IsSpectating)
        {
            return SpectatorManager.Instance.CurrentTargetPlayerId ==
                   _playerIdentity.PlayerId;
        }

        return _playerIdentity.PlayerId ==
               NetworkManager.Instance.MyPlayerId;
    }

    public void ReloadFull()
    {
        currentAmmo =
            GetMagazineCapacity();

        reserveAmmo =
            weaponData.maxReserveAmmo;

        UpdateAmmoUI();
    }

    public void SetAmmo(
        int mag,
        int reserve)
    {
        currentAmmo = mag;
        reserveAmmo = reserve;

        UpdateAmmoUI();
    }

    public void SetDropPoint(Transform point)
    {
        dropPoint = point;
    }

    public void DropWeapon()
    {
        Debug.LogWarning(
            "[WEAPON] DropWeapon local drop disabled. Use PlayerItem server drop flow."
        );
    }

    bool IsAutomatic()
    {
        return weaponData.weaponType == WeaponData.WeaponType.AR ||
               weaponData.weaponType == WeaponData.WeaponType.SMG ||
               weaponData.weaponType == WeaponData.WeaponType.LMG;
    }

    // Use the actual displacement after collisions. Opposite keys and running
    // into a wall restore accuracy, while walking and slow effects scale it.
    internal static float MovementSpread(WeaponData data, bool ads, float speed, float runSpeed, bool grounded)
    {
        float rest = ads ? data.adsSpread : data.hipFireSpread;
        float moving = Mathf.Max(rest, .002f) * Mathf.Max(1f, data.moveSpreadMultiplier);
        if (!grounded) return Mathf.Max(moving, data.hipFireSpread * 2f);
        float fraction = Mathf.InverseLerp(.1f, Mathf.Max(.5f, runSpeed), speed);
        return Mathf.Lerp(rest, moving, fraction * fraction);
    }

    private float CurrentSpread()
    {
        float spread = playerMovement
            ? MovementSpread(weaponData, isADS, playerMovement.PlanarSpeed, playerMovement.Speed, playerMovement.GetIsGrounded())
            : (isADS ? weaponData.adsSpread : weaponData.hipFireSpread);

        // Concussion affects local aiming stability, never action eligibility or camera rotation.
        if (SentinelFeedbackUI.LocalConcussed && _playerIdentity != null && NetworkManager.Instance != null &&
            _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId)
            spread = Mathf.Max(spread * 1.65f, 0.006f);

        return spread;
    }

    Vector3 GetSpreadDirection(Vector3 baseDirection)
    {
        if (cam == null)
            return baseDirection.normalized;

        Vector2 randomCircle =
            UnityEngine.Random.insideUnitCircle * CurrentSpread();

        Vector3 spreadDir =
            baseDirection +
            cam.transform.right * randomCircle.x +
            cam.transform.up * randomCircle.y;

        return spreadDir.normalized;
    }

    public WeaponData.WeaponType GetWeaponType()
    {
        return weaponData.weaponType;
    }

    public void ThrowGrenade()
    {
        if (ShouldBlockWeaponInput())
            return;

        if (bulletPrefab == null ||
            firePoint == null)
        {
            return;
        }

        GameObject grenade =
            Instantiate(
                bulletPrefab,
                firePoint.position,
                firePoint.rotation
            );

        Rigidbody rb =
            grenade.GetComponent<Rigidbody>();

        if (rb != null)
        {
            rb.AddForce(
                firePoint.forward * weaponData.muzzleVelocity,
                ForceMode.Impulse
            );
        }
    }

    public void FireRaycast()
    {
        if (ShouldBlockWeaponInput())
            return;

        FireHitscan();
    }

    private bool UsesAmmo()
    {
        if (weaponData == null)
            return false;

        return weaponData.weaponType !=
               WeaponData.WeaponType.Knife;
    }

    public int GetWeaponId()
    {
        if (weaponData == null)
            return 0;

        return weaponData.weaponId;
    }

    public float GetWeight()
    {
        if (weaponData == null)
            return 1f;

        return weaponData.weight;
    }

    public float GetWeaponReLoadTime()
    {
        if (weaponData == null)
            return 0;

        return weaponData.reloadTime;
    }

    private bool TryHandleScannerHit(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;

        ScannerHitbox scannerHitbox =
            hit.collider.GetComponent<ScannerHitbox>();

        if (scannerHitbox == null)
        {
            scannerHitbox =
                hit.collider.GetComponentInParent<ScannerHitbox>();
        }

        if (scannerHitbox == null)
            return false;

        if (scannerHitbox.ScannerId == 0)
        {
            Debug.LogWarning("[SCANNER HIT] ScannerId is 0");
            return true;
        }

        if (NetworkManager.Instance == null)
            return true;

        ScannerProjectile scanner =
            scannerHitbox.Scanner;

        if (scanner != null &&
            scanner.OwnerPlayerId == NetworkManager.Instance.MyPlayerId)
        {
            Debug.Log(
                $"[SCANNER HIT] ignored own scanner. scannerId={scannerHitbox.ScannerId}"
            );

            return true;
        }

        NetworkManager.Instance.SendScannerHit(
            scannerHitbox.ScannerId
        );

        Debug.Log(
            $"[SCANNER HIT SEND] scannerId={scannerHitbox.ScannerId}"
        );

        return true;
    }

    private bool TryHandleSentinelTrapHit(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;

        Sentinel_Trap trap =
            hit.collider.GetComponent<Sentinel_Trap>();

        if (trap == null)
        {
            trap =
                hit.collider.GetComponentInParent<Sentinel_Trap>();
        }

        if (trap == null)
            return false;

        if (trap.TrapId == 0)
        {
            Debug.LogWarning("[SENTINEL C HIT] TrapId is 0");
            return true;
        }

        if (NetworkManager.Instance == null)
            return true;

        if (trap.OwnerPlayerId == NetworkManager.Instance.MyPlayerId)
        {
            Debug.Log(
                $"[SENTINEL C HIT] ignored own trap. trapId={trap.TrapId}"
            );

            return true;
        }

        if (_playerIdentity != null &&
            _playerIdentity.Team == trap.OwnerTeam)
        {
            Debug.Log(
                $"[SENTINEL C HIT] ignored friendly trap. trapId={trap.TrapId}"
            );

            return true;
        }

        if (SentinelCNetworkManager.Instance != null &&
            SentinelCNetworkManager.Instance.IsSkillProtected(
                trap.OwnerPlayerId
            ))
        {
            Debug.Log(
                $"[SENTINEL C HIT] protected by X. trapId={trap.TrapId}"
            );

            return true;
        }

        if (weaponData == null)
            return true;

        HitManager.TriggerEnemyHit();

        NetworkManager.Instance.SendSentinelCHit(
            trap.TrapId,
            weaponData.damage
        );

        Debug.Log(
            $"[SENTINEL C HIT SEND] trapId={trap.TrapId}, damage={weaponData.damage}"
        );

        return true;
    }

    private bool TryHandleSentinelQTrapHit(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;

        Sentinel_SlowTrap trap =
            hit.collider.GetComponent<Sentinel_SlowTrap>();

        if (trap == null)
        {
            trap =
                hit.collider.GetComponentInParent<Sentinel_SlowTrap>();
        }

        if (trap == null)
            return false;

        if (trap.TrapId == 0)
        {
            Debug.LogWarning("[SENTINEL Q HIT] TrapId is 0");
            return true;
        }

        if (NetworkManager.Instance == null)
            return true;

        if (trap.OwnerPlayerId == NetworkManager.Instance.MyPlayerId)
        {
            Debug.Log(
                $"[SENTINEL Q HIT] ignored own trap. trapId={trap.TrapId}"
            );

            return true;
        }

        if (_playerIdentity != null &&
            _playerIdentity.Team == trap.OwnerTeam)
        {
            Debug.Log(
                $"[SENTINEL Q HIT] ignored friendly trap. trapId={trap.TrapId}"
            );

            return true;
        }

        if (SentinelCNetworkManager.Instance != null &&
            SentinelCNetworkManager.Instance.IsSkillProtected(
                trap.OwnerPlayerId
            ))
        {
            Debug.Log(
                $"[SENTINEL Q HIT] protected by X. trapId={trap.TrapId}"
            );

            return true;
        }

        HitManager.TriggerEnemyHit();
        NetworkManager.Instance.SendSentinelQHit(trap.TrapId);

        Debug.Log(
            $"[SENTINEL Q HIT SEND] trapId={trap.TrapId}"
        );

        return true;
    }

    private bool TryHandleSentinelETrapHit(RaycastHit hit)
    {
        if (hit.collider == null)
            return false;

        TrapDevice trap =
            hit.collider.GetComponent<TrapDevice>();

        if (trap == null)
        {
            trap =
                hit.collider.GetComponentInParent<TrapDevice>();
        }

        if (trap == null)
            return false;

        if (trap.TrapId == 0)
        {
            Debug.LogWarning("[SENTINEL E HIT] TrapId is 0");
            return true;
        }

        if (NetworkManager.Instance == null)
            return true;

        if (trap.OwnerPlayerId ==
            NetworkManager.Instance.MyPlayerId)
        {
            Debug.Log(
                $"[SENTINEL E HIT] ignored own trap. " +
                $"trapId={trap.TrapId}"
            );

            return true;
        }

        if (_playerIdentity != null &&
            _playerIdentity.Team == trap.OwnerTeam)
        {
            Debug.Log(
                $"[SENTINEL E HIT] ignored friendly trap. " +
                $"trapId={trap.TrapId}"
            );

            return true;
        }

        if (SentinelCNetworkManager.Instance != null &&
            SentinelCNetworkManager.Instance.IsSkillProtected(
                trap.OwnerPlayerId
            ))
        {
            Debug.Log(
                $"[SENTINEL E HIT] protected by X. " +
                $"trapId={trap.TrapId}"
            );

            return true;
        }

        HitManager.TriggerEnemyHit();
        NetworkManager.Instance.SendSentinelEHit(trap.TrapId);

        Debug.Log(
            $"[SENTINEL E HIT SEND] trapId={trap.TrapId}"
        );

        return true;
    }

    public void ApplySkin(WeaponSkinData skin, WeaponData expectedWeapon)
    {
        if (skin != null && skin.baseWeapon != null && skin.baseWeapon != expectedWeapon)
        {
            Debug.LogWarning(
                $"[WEAPON SKIN] mismatch. skin={skin.name} expects {skin.baseWeapon.name}, " +
                $"but current weapon is {expectedWeapon.name}. Skin not applied."
            );
            return;
        }

        AppliedSkin = skin;

        if (skinSlot == null)
            skinSlot = GetComponent<WeaponSkinSlot>();

        if (skinSlot == null)
            skinSlot = GetComponentInChildren<WeaponSkinSlot>(true);

        if (skinSlot == null)
        {
            Debug.LogWarning($"[WEAPON SKIN] WeaponSkinSlot missing on {name}. Skin cannot be applied.");
            return;
        }

        skinSlot.ApplySkin(skin);
    }
}
