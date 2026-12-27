using System.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerItem : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WeaponData primary;
    [SerializeField] private WeaponData secondary;
    [SerializeField] private WeaponData melee;
    [SerializeField] private WeaponData thrown;
    [SerializeField] private GameObject spike;

    [Header("others")]
    [SerializeField] private Transform itemHolder;   // 1인칭 무기 홀더 (카메라 자식)
    [SerializeField] private Transform tpItemHolder; // 3인칭 무기 홀더 (3인칭 캐릭터 손 Bone)
    [SerializeField] private Transform dropPoint;
    [SerializeField] private float pickupRange = 2.5f;
    [SerializeField] private LayerMask itemLayer;

    [Header("Skin")]
    [SerializeField] private WeaponSkinDatabase skinDatabase;
    private PlayerSkinLoadout skinLoadout;

    private Item[] items = new Item[5]; // 0~4 (5번 = Spike) - 1인칭
    private GameObject[] tpWeaponObjects = new GameObject[5]; // 3인칭 무기 오브젝트 저장 배열
    private PlayerSpike playerSpike;
    [SerializeField] private int currentIndex = -1;

    private PlayerIdentity _playerIdentity;
    private bool defaultItemsInitialized;
    private readonly ProjectVector.Core.EquipmentVisibilityState visibility = new();
    public bool IsHeldWeaponVisible => visibility.IsVisible && GetComponent<PlayerHP>()?.IsDead != true && GetComponent<PlayerDeathController>()?.IsDead != true;

    private bool isReloading;
    private Coroutine reloadCoroutine;
    private GameObject reloadingWeaponObject;

    public bool IsReloading => isReloading;
    private float reloadEndsAt;
    public float ReloadRemaining => isReloading ? Mathf.Max(0f, reloadEndsAt - Time.time) : 0f;
    public bool IsRemoteReloading => remoteIsReloading;
    public bool RemoteReloadFor(int id) => remoteIsReloading && remoteReloadWeaponId == id;

    public Item[] Items => items;
    public int CurrentIndex => currentIndex;

    private int reloadingWeaponId = -1;

    private bool remoteIsReloading;
    private int remoteReloadWeaponId = -1;

    void Awake()
    {
        if (skinDatabase != null)
            skinDatabase.Register();

        skinLoadout = GetComponent<PlayerSkinLoadout>();

        if (skinLoadout == null)
            Debug.LogWarning("[PLAYER ITEM] PlayerSkinLoadout not found. skins will not apply.");
    }

    private void Start()
    {
        InitializeForMatch();
    }

    public void InitializeForMatch()
    {
        if (playerSpike == null)
            playerSpike = GetComponent<PlayerSpike>();

        if (_playerIdentity == null)
            _playerIdentity = GetComponent<PlayerIdentity>();

        if (defaultItemsInitialized)
            return;

        defaultItemsInitialized = true;
        InitializeDefaultItems();

        currentIndex = -1;

        if (items[1] != null)
            Switch(1);
        else if (items[2] != null)
            Switch(2);
    }

    private bool WeaponActionBlocked()
    {
        // Menus stop new input, not a reload that the server already accepted.
        return !GameplayActionPolicy.CanAct(this, GameplayAction.WeaponChange, false);
    }

    public bool TrySelectWeapon(int slot)
    {
        if (!GameplayActionPolicy.CanAct(this, GameplayAction.WeaponChange)) return false;
        if (slot < 0 || slot > 2 || items[slot] == null) return false;
        if (_playerIdentity == null || (!KswTestOfflinePlayer.IsActiveFor(this) && (NetworkManager.Instance == null ||
            _playerIdentity.PlayerId != NetworkManager.Instance.MyPlayerId))) return false;
        RequestWeaponSwitch(slot);
        return true;
    }

    private void LateUpdate()
    {
        // Inventory/view acknowledgements may refresh a held model during a skill.
        // Preserve those data updates, but never render a gun over the drone rig.
        var drone = GetComponent<InitiatorSkill_Q>();
        if (drone != null) SetWeaponVisibility(!drone.BlocksWeaponPresentation || drone.ShowTransitionWeapon, drone);
    }

    // Internal completion of an already queued request, not a new input action.
    // Fire/reload remain locked until the draw animation has finished.
    public void RestoreQueuedDroneWeapon(int slot)
    {
        var drone=GetComponent<InitiatorSkill_Q>();
        if (drone == null || !drone.CanRestoreQueuedWeapon || _playerIdentity == null ||
            NetworkManager.Instance == null || _playerIdentity.PlayerId != NetworkManager.Instance.MyPlayerId) return;
        if (slot < 0 || slot > 2 || items[slot] == null || currentIndex == slot) return;
        Switch(slot);
    }

    private void OnDisable()
    {
        // Disabling a component does not stop its coroutines in Unity.
        if (isReloading || reloadCoroutine != null) CancelReload(false);
    }

    void Update()
    {
        if (WeaponActionBlocked())
        {
            if (isReloading) CancelReload(false);
            return;
        }
        var practice = PracticePlayerContext.For(this);
        if (practice != null && practice.range.MenuOpen) return;
        if (!GameplayActionPolicy.CanAct(this, GameplayAction.WeaponChange))
            return;

        if (!gameObject.CompareTag("Player"))
            return;

        if (GameController.Instance != null && GameController.Instance.IsPaused)
            return;

        bool offlineTest = KswTestOfflinePlayer.IsActiveFor(this);
        if (_playerIdentity == null || (practice == null && !offlineTest && NetworkManager.Instance == null))
            return;

        if (practice == null && !offlineTest && _playerIdentity.PlayerId != NetworkManager.Instance.MyPlayerId)
            return;

        if (Keyboard.current == null)
            return;

        if (VectorInput.Down("Primary"))
        {
            RequestWeaponSwitch(0);
            return;
        }

        if (VectorInput.Down("Secondary"))
        {
            RequestWeaponSwitch(1);
            return;
        }

        if (VectorInput.Down("Melee"))
        {
            RequestWeaponSwitch(2);
            return;
        }

        if (VectorInput.Down("Spike"))
        {
            RequestWeaponSwitch(4);
            return;
        }

        if (VectorInput.Down("Reload"))
        {
            TryStartReload();
            return;
        }

        if (practice != null) return; // Practice weapon changes use the authored armory, not server drop requests.
        if (VectorInput.Down("Interact") && !StorePanelUI.IsBlockingGameplayInput &&
            GameplayActionPolicy.CanAct(this, GameplayAction.Interact))
        {
            // One owner for the shared key: pickup/objective first, drop only in empty space.
            if (TryPickupLookedItem()) return;
            if (playerSpike != null && playerSpike.TryBeginContextInteraction()) return;
            if (!isReloading) DropCurrentItem();
        }
    }

    private void InitializeDefaultItems()
    {
        // 중복 생성을 방지하기 위해 기존 tpItemHolder의 자식들을 한번 비워줍니다.
        ClearAllTpWeaponObjects();

        items[0] = null;

        if (secondary != null)
            CreateStartingItem(secondary, 1);
        else
            items[1] = null;

        if (melee != null)
            CreateStartingItem(melee, 2);
        else
            items[2] = null;

        items[3] = null;

        if (spike != null)
        {
            GameObject obj = Instantiate(spike, itemHolder);
            obj.transform.localPosition = new Vector3(0.75f, -0.2f, 1f);
            obj.transform.localRotation = Quaternion.identity;

            Item item = obj.GetComponent<Item>();
            items[4] = item;
            obj.SetActive(false);

            if (tpItemHolder != null)
            {
                GameObject tpObj = Instantiate(spike, tpItemHolder);
                tpObj.transform.localPosition = Vector3.zero;
                tpObj.transform.localRotation = Quaternion.identity;
                DisableHeldWeaponPhysics(tpObj);
                tpWeaponObjects[4] = tpObj;
                tpObj.SetActive(false);
            }
        }
        else
        {
            items[4] = null;
        }
    }

    private void ClearAllTpWeaponObjects()
    {
        for (int i = 0; i < tpWeaponObjects.Length; i++)
        {
            if (tpWeaponObjects[i] != null)
            {
                if (Application.isPlaying)
                    Destroy(tpWeaponObjects[i]);
                else
                    DestroyImmediate(tpWeaponObjects[i]);

                tpWeaponObjects[i] = null;
            }
        }
    }

    private void CreateStartingItem(WeaponData data, int slot)
    {
        GameObject obj = SpawnWeaponObject(data, data.magSize, data.maxReserveAmmo, null, slot);

        Item item = obj.GetComponent<Item>();
        items[slot] = item;

        obj.SetActive(false);
    }

    void TryPickup()
    {
        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            pickupRange,
            itemLayer
        );

        DroppedItem nearest = null;
        float minDist = float.MaxValue;

        foreach (var hit in hits)
        {
            DroppedItem di = hit.GetComponent<DroppedItem>();

            if (di == null)
                di = hit.GetComponentInParent<DroppedItem>();

            if (di == null)
                continue;

            float dist = Vector3.Distance(transform.position, di.transform.position);

            if (dist < minDist)
            {
                minDist = dist;
                nearest = di;
            }
        }

        if (nearest != null)
        {
            nearest.Pickup(this);
        }
    }

    public void PickupItem(DroppedItem dropped)
    {
        if (dropped == null)
            return;

        dropped.Pickup(this);
    }

    public void EquipItem(int slot, DroppedItem dropped)
    {
        Debug.LogWarning("[PLAYER ITEM] EquipItem is disabled. Use server pickup flow.");
    }

    private void DropCurrentItem()
    {
        if (currentIndex < 0 || currentIndex >= items.Length)
            return;

        if (items[currentIndex] == null)
            return;

        if (currentIndex == 4)
        {
            if (playerSpike == null)
                playerSpike = GetComponent<PlayerSpike>();

            if (playerSpike == null)
                return;

            if (!playerSpike.hasSpike)
                return;

            playerSpike.RequestDrop();
            return;
        }

        Weapon weapon = items[currentIndex].GetComponent<Weapon>();

        if (weapon == null)
            return;

        if (NetworkManager.Instance == null)
            return;

        // Animated hand sockets can point inside the body/wall. Drop in front of the actor.
        Vector3 dropDirection = transform.forward;
        Vector3 dropOrigin = transform.position + Vector3.up * .6f;
        float forwardDistance = .7f;
        int worldMask = ~LayerMask.GetMask("Player", "LocalPlayer", "Enemy", "PlayerBody", "HitBox", "FirstPersonArms", "Item");
        if (Physics.SphereCast(dropOrigin, .15f, dropDirection, out var wall, forwardDistance, worldMask, QueryTriggerInteraction.Ignore))
            forwardDistance = Mathf.Max(0, wall.distance - .05f);
        Vector3 dropPosition = dropOrigin + dropDirection * forwardDistance;

        NetworkManager.Instance.SendWeaponDropRequest(
            weapon.GetWeaponId(),
            dropPosition,
            dropDirection
        );
    }

    private void RequestWeaponSwitch(int index)
    {
        if(index<0 || index>=items.Length || !items[index] || currentIndex==index)return;
        if(index==4 && (playerSpike==null || !playerSpike.hasSpike))return;
        if(isReloading)CancelReload(false);
        var transition=GetComponent<FirstPersonEquipmentTransition>();
        if(transition)transition.Request(index,()=>Switch(index));
        else Switch(index);
    }

    void Switch(int index)
    {
        if (index < 0 || index >= items.Length)
            return;

        if (items[index] == null)
        {
            Debug.Log($"[PLAYER ITEM] slot empty. index={index}");
            return;
        }

        if (currentIndex == index)
        {
            items[index].OnEquip();
            ApplySelectedWeaponVisibility();
            RefreshLocalInventoryHUD();
            return;
        }

        if (index == 4 && playerSpike != null && !playerSpike.hasSpike)
        {
            Debug.Log("스파이크가 없어서 4번 슬롯으로 전환할 수 없습니다.");
            return;
        }

        if (isReloading)
        {
            int canceledWeaponId = reloadingWeaponId;
            CancelReload(false);
        }

        if (currentIndex >= 0 && currentIndex < items.Length)
        {
            items[currentIndex]?.OnUnequip();
        }

        currentIndex = index;

        // 1인칭 및 3인칭 무기들의 활성화 상태를 한 번에 동기화
        SwitchWeaponVisualOnlyBySlot(currentIndex);

        items[currentIndex]?.OnEquip();
        ApplySelectedWeaponVisibility();

        Weapon weapon = items[currentIndex].GetComponent<Weapon>();
        PlayerMovement playerMovement = GetComponent<PlayerMovement>();

        if (weapon != null && playerMovement != null)
        {
            playerMovement.SetWeaponWeight(weapon.GetWeight());
        }

        if (weapon != null &&
            _playerIdentity != null &&
            NetworkManager.Instance != null &&
            _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId)
        {
            NetworkManager.Instance.SendWeaponSwitch(weapon.GetWeaponId());
        }
    }

    public int GetSlotIndex(WeaponData data)
    {
        if (data == null) return 0;

        switch (data.weaponType)
        {
            case WeaponData.WeaponType.Pistol:
                return 1;
            case WeaponData.WeaponType.Knife:
                return 2;
            default:
                return 0;
        }
    }

    public void SetWeaponVisibility(bool visible, object requester = null)
    {
        bool changed = visibility.SetVisibleFor(requester ?? this, visible);
        if (IsHeldWeaponVisible && currentIndex == 4 && playerSpike != null && !playerSpike.hasSpike)
        {
            int fallback = FindFirstAvailableWeaponSlotExceptSpike();
            if (fallback != -1) { SwitchWeaponVisualOnlyBySlot(fallback); return; }
        }
        ApplySelectedWeaponVisibility();
        if (changed) RefreshWeaponHolderModel();
    }

    private void ApplySelectedWeaponVisibility()
    {
        bool visible = IsHeldWeaponVisible;
        for (int i = 0; i < items.Length; i++)
        {
            bool active = visible && i == currentIndex;
            if (items[i] && items[i].gameObject.activeSelf != active) items[i].gameObject.SetActive(active);
            if (tpWeaponObjects[i] && tpWeaponObjects[i].activeSelf != active) tpWeaponObjects[i].SetActive(active);
        }
    }

    private int FindFirstAvailableWeaponSlotExceptSpike()
    {
        for (int i = 0; i < items.Length; i++)
        {
            if (i == 4)
                continue;

            if (items[i] != null)
                return i;
        }

        return -1;
    }

    private void SwitchWeaponVisualOnlyBySlot(int slot)
    {
        if (slot < 0 || slot >= items.Length)
            return;

        // 현재 슬롯 갱신
        currentIndex = slot;

        // 1인칭 무기
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] != null)
                items[i].gameObject.SetActive(i == slot && IsHeldWeaponVisible);
        }

        // 기존 tpWeaponObjects는 스파이크 등 레거시용
        for (int i = 0; i < tpWeaponObjects.Length; i++)
        {
            if (tpWeaponObjects[i] != null)
                tpWeaponObjects[i].SetActive(i == slot && IsHeldWeaponVisible);
        }

        // ★ 실제 3인칭 WeaponHolder 갱신
        RefreshWeaponHolderModel();
        RefreshLocalInventoryHUD();
    }

    // Read the owned slots, not only the currently held item. Remote players never overwrite our HUD.
    public void RefreshLocalInventoryHUD()
    {
        bool local = PracticePlayerContext.For(this) != null ||
            (_playerIdentity != null && NetworkManager.Instance != null && _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId);
        if (!local || InGameUIManager.Instance == null) return;
        WeaponData DataAt(int slot) => items[slot] ? items[slot].GetComponent<Weapon>()?.Data : null;
        InGameUIManager.Instance.SetMainWeapon(DataAt(0));
        InGameUIManager.Instance.SetSubWeaponData(DataAt(1));
        InGameUIManager.Instance.SetKnifeData(DataAt(2));
        InGameUIManager.Instance.SetSelectedWeaponSlot(currentIndex);
    }

    private void RefreshWeaponHolderModel()
    {
        WeaponHolderModel holder =
            GetComponentInChildren<WeaponHolderModel>(true);

        if (holder == null)
            return;

        holder.RefreshNow();
    }

    public void ResetAllAmmo()
    {
        for (int i = 0; i <= 1; i++)
        {
            if (items[i] == null)
                continue;

            Weapon weapon = items[i].GetComponent<Weapon>();

            if (weapon == null)
                continue;

            weapon.ReloadFull();
        }

        if (items[1] != null)
            Switch(1);
        else if (items[2] != null)
            Switch(2);
    }

    public void ResetToDefault()
    {
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] != null)
            {
                Destroy(items[i].gameObject);
                items[i] = null;
            }

            if (tpWeaponObjects[i] != null)
            {
                Destroy(tpWeaponObjects[i]);
                tpWeaponObjects[i] = null;
            }
        }

        currentIndex = -1;
        items[0] = null;

        if (secondary != null)
            CreateStartingItem(secondary, 1);

        if (melee != null)
            CreateStartingItem(melee, 2);

        items[3] = null;

        if (spike != null)
        {
            GameObject obj = Instantiate(spike, itemHolder);
            obj.transform.localPosition = new Vector3(0.75f, -0.2f, 1f);
            obj.transform.localRotation = Quaternion.identity;

            Item item = obj.GetComponent<Item>();
            items[4] = item;
            obj.SetActive(false);

            if (tpItemHolder != null)
            {
                GameObject tpObj = Instantiate(spike, tpItemHolder);
                tpObj.transform.localPosition = Vector3.zero;
                tpObj.transform.localRotation = Quaternion.identity;
                DisableHeldWeaponPhysics(tpObj);
                tpWeaponObjects[4] = tpObj;
                tpObj.SetActive(false);
            }
        }

        if (items[1] != null)
            Switch(1);
        else if (items[2] != null)
            Switch(2);
    }

    bool IsAttackRestricted()
    {
        if (currentIndex < 0 || currentIndex >= items.Length)
            return true;

        if (items[currentIndex] == null)
            return true;

        if (RoundManager.Instance != null && !RoundManager.Instance.CanAttack)
            return true;

        return false;
    }

    public void EquipPrimaryWeapon(WeaponData weaponData)
    {
        if (weaponData == null)
            return;

        if (GetSlotIndex(weaponData) != 0)
            return;

        if (items[0] != null)
        {
            items[0].OnDrop();
            Destroy(items[0].gameObject);
            items[0] = null;
        }

        if (tpWeaponObjects[0] != null)
        {
            Destroy(tpWeaponObjects[0]);
            tpWeaponObjects[0] = null;
        }

        GameObject obj = SpawnWeaponObject(weaponData, weaponData.magSize, weaponData.maxReserveAmmo, null, 0);

        Item item = obj.GetComponent<Item>();
        items[0] = item;

        obj.SetActive(false);

        Switch(0);

        if (InGameUIManager.Instance != null)
            InGameUIManager.Instance.SetMainWeapon(weaponData);
    }

    public Weapon GetCurrentWeapon()
    {
        if (currentIndex < 0 || currentIndex >= items.Length)
            return null;

        if (items[currentIndex] == null)
            return null;

        return items[currentIndex].GetComponent<Weapon>();
    }

    public void SetWeaponAmmoFromServer(int weaponId, int magAmmo, int reserveAmmo)
    {
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null)
                continue;

            Weapon weapon = items[i].GetComponent<Weapon>();

            if (weapon == null)
                continue;

            if (weapon.GetWeaponId() != weaponId)
                continue;

            weapon.SetAmmo(magAmmo, reserveAmmo);
            return;
        }
    }

    public void PlayFireVisualFromServer(int weaponId)
    {
        Weapon currentWeapon = GetCurrentWeapon();

        if (currentWeapon == null)
            return;

        if (currentWeapon.GetWeaponId() != weaponId)
            return;

        currentWeapon.PlayFireVisualFromServer();
    }

    public void PlayKnifeAttackVisualFromServer()
    {
        if (currentIndex < 0 || currentIndex >= items.Length)
            return;

        Item currentItem = items[currentIndex];

        if (currentItem == null)
            return;

        Weapon currentWeapon = currentItem.GetComponent<Weapon>() ?? currentItem.GetComponentInChildren<Weapon>(true);

        if (currentWeapon == null || currentWeapon.GetWeaponType() != WeaponData.WeaponType.Knife)
            return;

        KnifeMotion knifeMotion = currentItem.GetComponent<KnifeMotion>() ?? currentItem.GetComponentInChildren<KnifeMotion>(true);

        GetComponent<WeaponPerformance>()?.Fired(currentWeapon);
        if (knifeMotion != null)
            knifeMotion.PlayAttackFromServer();
    }

    public void SetSpikeItemActive(bool value)
    {
        if (items[4] == null)
            return;

        if (!value && currentIndex == 4)
            Switch(1);

        items[4].gameObject.SetActive(false);
        if (tpWeaponObjects[4] != null)
            tpWeaponObjects[4].SetActive(false);
    }

    public void GiveSpike(GameObject spikePrefab)
    {
        if (items[4] != null)
            Destroy(items[4].gameObject);

        if (tpWeaponObjects[4] != null)
            Destroy(tpWeaponObjects[4]);

        GameObject obj = Instantiate(spikePrefab, itemHolder);
        DisableHeldWeaponPhysics(obj);
        obj.transform.localPosition = new Vector3(0.75f, -0.2f, 1f);
        obj.transform.localRotation = Quaternion.identity;

        Item item = obj.GetComponent<Item>();
        items[4] = item;
        obj.SetActive(false);

        if (tpItemHolder != null)
        {
            GameObject tpObj = Instantiate(spikePrefab, tpItemHolder);
            tpObj.transform.localPosition = Vector3.zero;
            tpObj.transform.localRotation = Quaternion.identity;
            DisableHeldWeaponPhysics(tpObj);
            tpWeaponObjects[4] = tpObj;
            tpObj.SetActive(false);
        }
    }

    public void RemoveSpike()
    {
        if (currentIndex == 4)
        {
            if (items[1] != null)
                Switch(1);
            else if (items[2] != null)
                Switch(2);
        }

        if (items[4] != null)
        {
            Destroy(items[4].gameObject);
            items[4] = null;
        }

        if (tpWeaponObjects[4] != null)
        {
            Destroy(tpWeaponObjects[4]);
            tpWeaponObjects[4] = null;
        }
    }

    public void DisableOnDeath()
    {
        CancelReload(false);

        remoteIsReloading = false;
        remoteReloadWeaponId = -1;

        SetWeaponVisibility(false);
        enabled = false;
    }

    public void EnableOnRespawn()
    {
        visibility.ResetForNewLife();
        enabled = true;
        ApplySelectedWeaponVisibility();
        RefreshWeaponHolderModel();
    }

    public void ApplyWeaponSwitchFromServer(int weaponId)
    {
        if (GetComponent<PlayerHP>()?.IsDead == true || GetComponent<PlayerDeathController>()?.IsDead == true) return;
        SwitchWeaponVisualOnly(weaponId);
        if (ClientMatchContext.State.IsDeathmatch && _playerIdentity != null &&
            NetworkManager.Instance != null && _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId)
        {
            var weapon = GetCurrentWeapon();
            weapon?.OnEquip();
            if (weapon != null) GetComponent<PlayerMovement>()?.SetWeaponWeight(weapon.GetWeight());
            RefreshLocalInventoryHUD();
        }
    }

    private void SwitchWeaponVisualOnly(int weaponId)
    {
        int foundSlot = -1;

        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null)
                continue;

            Weapon weapon = items[i].GetComponent<Weapon>();

            if (weapon == null)
                continue;

            bool selected = weapon.GetWeaponId() == weaponId;
            bool active = selected && IsHeldWeaponVisible;

            items[i].gameObject.SetActive(active);

            if (tpWeaponObjects[i] != null)
                tpWeaponObjects[i].SetActive(active);

            if (selected)
                foundSlot = i;
        }

        if (foundSlot != -1)
        {
            currentIndex = foundSlot;
            RefreshWeaponHolderModel();
        }
    }

    public void SetADSVisualFromServer(bool isADS)
    {
        Weapon currentWeapon = GetCurrentWeapon();

        if (currentWeapon == null)
            return;

        currentWeapon.SetADSVisualFromServer(isADS);
    }

    public void RemoveWeaponFromServer(int weaponId)
    {
        int slot = FindSlotByWeaponId(weaponId);

        if (slot == -1)
            return;

        bool wasCurrent = currentIndex == slot;

        if (items[slot] != null)
        {
            Destroy(items[slot].gameObject);
            items[slot] = null;
        }

        if (tpWeaponObjects[slot] != null)
        {
            Destroy(tpWeaponObjects[slot]);
            tpWeaponObjects[slot] = null;
        }

        bool local = _playerIdentity != null && NetworkManager.Instance != null &&
            _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;
        if (local && InGameUIManager.Instance != null)
        {
            if (slot == 0) InGameUIManager.Instance.SetMainWeapon(null);
            else if (slot == 1) InGameUIManager.Instance.SetSubWeapon(null);
            else if (slot == 2) InGameUIManager.Instance.SetKnife(null);
        }

        if (wasCurrent)
        {
            currentIndex = -1;

            int fallbackSlot = FindFirstAvailableWeaponSlotExceptSpike();

            if (fallbackSlot != -1)
                SwitchWeaponVisualOnlyBySlot(fallbackSlot);
        }
        RefreshLocalInventoryHUD();
    }

    private int FindSlotByWeaponId(int weaponId)
    {
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null)
                continue;

            Weapon weapon = items[i].GetComponent<Weapon>();

            if (weapon == null)
                continue;

            if (weapon.GetWeaponId() == weaponId)
                return i;
        }

        return -1;
    }

    public void ApplyWeaponPickupFromServer(int weaponId, int magAmmo, int reserveAmmo)
    {
        if (WeaponDropSpawner.Instance == null)
            return;

        WeaponData data = WeaponDropSpawner.Instance.GetWeaponData(weaponId);

        if (data == null)
            return;

        int slot = GetSlotIndex(data);

        if (slot < 0 || slot >= items.Length)
            return;

        if (items[slot] != null)
        {
            Destroy(items[slot].gameObject);
            items[slot] = null;
        }

        if (tpWeaponObjects[slot] != null)
        {
            Destroy(tpWeaponObjects[slot]);
            tpWeaponObjects[slot] = null;
        }

        GameObject obj = SpawnWeaponObject(data, magAmmo, reserveAmmo, null, slot);

        DisableHeldWeaponPhysics(obj);

        Item item = obj.GetComponent<Item>();

        if (item == null)
        {
            Destroy(obj);
            return;
        }

        items[slot] = item;

        obj.SetActive(false);

        SwitchWeaponVisualOnlyBySlot(slot);

        if (InGameUIManager.Instance != null)
            InGameUIManager.Instance.SetBulletText(magAmmo, reserveAmmo);
    }

    private void DisableHeldWeaponPhysics(GameObject obj)
    {
        if (obj == null)
            return;

        DroppedItem droppedItem = obj.GetComponent<DroppedItem>();
        if (droppedItem != null)
            Destroy(droppedItem);

        Rigidbody[] rigidbodies = obj.GetComponentsInChildren<Rigidbody>(true);

        foreach (Rigidbody rb in rigidbodies)
        {
            if (rb == null)
                continue;

            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.useGravity = false;
            rb.isKinematic = true;
        }

        Collider[] colliders = obj.GetComponentsInChildren<Collider>(true);

        foreach (Collider col in colliders)
        {
            if (col == null)
                continue;

            col.enabled = false;
        }
    }

    public void ApplyRoundResetInventoryFromServer(
        int currentWeaponId,
        int primaryWeaponId,
        int primaryMagAmmo,
        int primaryReserveAmmo,
        int primarySkinId,
        int pistolWeaponId,
        int pistolMagAmmo,
        int pistolReserveAmmo,
        int pistolSkinId,
        int knifeWeaponId,
        int knifeMagAmmo,
        int knifeReserveAmmo,
        int knifeSkinId)
    {
        visibility.ResetForNewLife();
        CancelReload(false);

        remoteIsReloading = false;
        remoteReloadWeaponId = -1;

        if (_playerIdentity == null)
            _playerIdentity = GetComponent<PlayerIdentity>();

        ClearWeaponSlotsForRoundReset();

        if (primaryWeaponId >= 0)
            CreateWeaponFromServerForRoundReset(primaryWeaponId, primaryMagAmmo, primaryReserveAmmo, primarySkinId);

        if (pistolWeaponId >= 0)
            CreateWeaponFromServerForRoundReset(pistolWeaponId, pistolMagAmmo, pistolReserveAmmo, pistolSkinId);

        if (knifeWeaponId >= 0)
            CreateWeaponFromServerForRoundReset(knifeWeaponId, knifeMagAmmo, knifeReserveAmmo, knifeSkinId);

        int currentSlot = FindSlotByWeaponId(currentWeaponId);

        bool isLocal = _playerIdentity != null &&
                      NetworkManager.Instance != null &&
                      _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;

        if (currentSlot != -1)
        {
            if (isLocal)
                Switch(currentSlot);
            else
                SwitchWeaponVisualOnlyBySlot(currentSlot);
        }
        else
        {
            int fallbackSlot = FindFirstAvailableWeaponSlotExceptSpike();

            if (fallbackSlot != -1)
            {
                if (isLocal)
                    Switch(fallbackSlot);
                else
                    SwitchWeaponVisualOnlyBySlot(fallbackSlot);
            }
            else
            {
                currentIndex = -1;
            }
        }

        UpdateBulletTextFromRoundResetData(
            currentWeaponId,
            primaryWeaponId, primaryMagAmmo, primaryReserveAmmo,
            pistolWeaponId, pistolMagAmmo, pistolReserveAmmo,
            knifeWeaponId, knifeMagAmmo, knifeReserveAmmo
        );

        RefreshWeaponHolderModel();
    }

    private void ClearWeaponSlotsForRoundReset()
    {
        for (int i = 0; i <= 3; i++)
        {
            if (items[i] != null)
            {
                Destroy(items[i].gameObject);
                items[i] = null;
            }

            if (tpWeaponObjects[i] != null)
            {
                Destroy(tpWeaponObjects[i]);
                tpWeaponObjects[i] = null;
            }
        }

        currentIndex = -1;

        bool isLocal = _playerIdentity != null &&
                      NetworkManager.Instance != null &&
                      _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;

        if (isLocal && InGameUIManager.Instance != null)
        {
            InGameUIManager.Instance.SetMainWeapon(null);
            InGameUIManager.Instance.SetSubWeapon(null);
            InGameUIManager.Instance.SetKnife(null);
            InGameUIManager.Instance.SetBulletText(0, 0);
        }
    }

    private void CreateWeaponFromServerForRoundReset(int weaponId, int magAmmo, int reserveAmmo, int skinId)
    {
        if (WeaponDropSpawner.Instance == null)
            return;

        WeaponData data = WeaponDropSpawner.Instance.GetWeaponData(weaponId);

        if (data == null)
            return;

        int slot = GetSlotIndex(data);

        if (slot < 0 || slot >= items.Length || slot == 4)
            return;

        if (items[slot] != null)
        {
            Destroy(items[slot].gameObject);
            items[slot] = null;
        }

        if (tpWeaponObjects[slot] != null)
        {
            Destroy(tpWeaponObjects[slot]);
            tpWeaponObjects[slot] = null;
        }

        GameObject obj = SpawnWeaponObject(data, magAmmo, reserveAmmo, skinId, slot);

        DisableHeldWeaponPhysics(obj);

        Item item = obj.GetComponent<Item>();

        if (item == null)
        {
            Destroy(obj);
            return;
        }

        items[slot] = item;

        obj.SetActive(false);

        bool isLocal = _playerIdentity != null &&
                      NetworkManager.Instance != null &&
                      _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;

        if (isLocal && InGameUIManager.Instance != null)
        {
            if (slot == 0)
                InGameUIManager.Instance.SetMainWeapon(data);
            else if (slot == 1)
                InGameUIManager.Instance.SetSubWeaponData(data);
            else if (slot == 2)
                InGameUIManager.Instance.SetKnifeData(data);
        }
    }

    private void UpdateBulletTextFromRoundResetData(
        int currentWeaponId,
        int primaryWeaponId, int primaryMagAmmo, int primaryReserveAmmo,
        int pistolWeaponId, int pistolMagAmmo, int pistolReserveAmmo,
        int knifeWeaponId, int knifeMagAmmo, int knifeReserveAmmo)
    {
        bool isLocal = _playerIdentity != null &&
                      NetworkManager.Instance != null &&
                      _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;

        if (!isLocal || InGameUIManager.Instance == null)
            return;

        if (currentWeaponId == primaryWeaponId)
        {
            InGameUIManager.Instance.SetBulletText(primaryMagAmmo, primaryReserveAmmo);
            return;
        }

        if (currentWeaponId == pistolWeaponId)
        {
            InGameUIManager.Instance.SetBulletText(pistolMagAmmo, pistolReserveAmmo);
            return;
        }

        if (currentWeaponId == knifeWeaponId)
        {
            InGameUIManager.Instance.SetBulletText(knifeMagAmmo, knifeReserveAmmo);
            return;
        }

        InGameUIManager.Instance.SetBulletText(0, 0);
    }

    public void ApplyPickedWeaponFromServer(WeaponData weaponData, int magAmmo, int reserveAmmo, int skinId = 0, bool notifySwitch = true)
    {
        if (weaponData == null)
            return;

        EquipWeaponByServerData(weaponData, magAmmo, reserveAmmo, skinId, notifySwitch);
    }

    private void EquipWeaponByServerData(WeaponData weaponData, int magAmmo, int reserveAmmo, int skinId = 0, bool notifySwitch = true)
    {
        int slot = GetSlotIndex(weaponData);

        if (slot < 0 || slot >= items.Length || slot == 4)
            return;

        if (items[slot] != null)
        {
            Destroy(items[slot].gameObject);
            items[slot] = null;
        }

        if (tpWeaponObjects[slot] != null)
        {
            Destroy(tpWeaponObjects[slot]);
            tpWeaponObjects[slot] = null;
        }

        GameObject obj = SpawnWeaponObject(weaponData, magAmmo, reserveAmmo, skinId, slot);

        DisableHeldWeaponPhysics(obj);

        Item item = obj.GetComponent<Item>();
        if (item == null)
        {
            Destroy(obj);
            return;
        }

        items[slot] = item;

        obj.SetActive(false);

        RefreshWeaponHolderModel();

        bool isLocal = _playerIdentity != null &&
                      NetworkManager.Instance != null &&
                      _playerIdentity.PlayerId == NetworkManager.Instance.MyPlayerId;

        if (isLocal)
        {
            if (notifySwitch) Switch(slot);
            else SwitchWeaponVisualOnlyBySlot(slot);

            if (InGameUIManager.Instance != null)
            {
                InGameUIManager.Instance.SetBulletText(magAmmo, reserveAmmo);

                if (slot == 0)
                    InGameUIManager.Instance.SetMainWeapon(weaponData);
                else if (slot == 1)
                    InGameUIManager.Instance.SetSubWeaponData(weaponData);
                else if (slot == 2)
                    InGameUIManager.Instance.SetKnifeData(weaponData);
            }
        }
        else
        {
            SwitchWeaponVisualOnlyBySlot(slot);
        }
    }

    public void RefreshCurrentWeaponAmmoFromServer()
    {
        if (_playerIdentity == null)
            _playerIdentity = GetComponent<PlayerIdentity>();

        if (_playerIdentity == null || NetworkManager.Instance == null)
            return;

        if (_playerIdentity.PlayerId != NetworkManager.Instance.MyPlayerId)
            return;

        Weapon currentWeapon = GetCurrentWeapon();

        if (currentWeapon == null)
            return;

        NetworkManager.Instance.SendWeaponSwitch(currentWeapon.GetWeaponId());
    }

    private void TryStartReload()
    {
        if (!GameplayActionPolicy.CanAct(this, GameplayAction.Reload)) return;
        if (WeaponActionBlocked()) return;
        if (isReloading)
            return;

        if (currentIndex < 0 || currentIndex >= items.Length)
            return;

        Item currentItem = items[currentIndex];

        if (currentItem == null)
            return;

        Weapon currentWeapon = currentItem.GetComponent<Weapon>();

        if (currentWeapon == null)
            return;

        if (currentWeapon.GetWeaponType() == WeaponData.WeaponType.Knife)
            return;

        if (!currentWeapon.CanReloadNow())
            return;

        int weaponId = currentWeapon.GetWeaponId();

        WeaponData weaponData = PracticePlayerContext.For(this) != null ? currentWeapon.Data : WeaponDropSpawner.Instance?.GetWeaponData(weaponId);

        if (weaponData == null || weaponData.reloadTime <= 0f)
            return;

        FPSCameraLook cameraLook = GetComponentInChildren<FPSCameraLook>(true);

        if (cameraLook != null)
            cameraLook.ForceExitADS();

        reloadCoroutine = StartCoroutine(
            ReloadRoutine(currentItem, weaponId, currentIndex, weaponData.reloadTime)
        );
    }

    private IEnumerator ReloadRoutine(Item reloadItem, int reloadWeaponId, int reloadSlot, float reloadTime)
    {
        reloadEndsAt = Time.time + reloadTime;
        isReloading = true;
        reloadingWeaponId = reloadWeaponId;
        reloadingWeaponObject = reloadItem != null ? reloadItem.gameObject : null;

        PlayReloadAnimation(reloadItem, reloadTime);

        if (PracticePlayerContext.For(this) == null && NetworkManager.Instance != null)
            NetworkManager.Instance.SendReloadVisual(reloadWeaponId, true);

        yield return new WaitForSeconds(reloadTime);

        if (!isReloading)
            yield break;

        bool sameWeapon = reloadSlot >= 0 &&
                          reloadSlot < items.Length &&
                          currentIndex == reloadSlot &&
                          items[reloadSlot] != null &&
                          items[reloadSlot] == reloadItem;

        if (!sameWeapon || WeaponActionBlocked())
        {
            FinishReloadState(false);
            yield break;
        }

        if (PracticePlayerContext.For(this) != null)
        {
            var trainingWeapon=reloadItem.GetComponent<Weapon>();
            if(trainingWeapon!=null)
            {
                // Real reload transfers reserve into the magazine; F5 is explicit resupply.
                int transfer=Mathf.Min(trainingWeapon.ReserveAmmo,Mathf.Max(0,trainingWeapon.MagazineCapacity-trainingWeapon.CurrentAmmo));
                trainingWeapon.SetAmmo(trainingWeapon.CurrentAmmo+transfer,trainingWeapon.ReserveAmmo-transfer);
            }
        }
        else if (NetworkManager.Instance != null)
            NetworkManager.Instance.SendReload();

        FinishReloadState(false);
    }

    private void FinishReloadState(bool restoreWeapon)
    {
        if (reloadingWeaponObject != null)
        {
            StopReloadAnimation(reloadingWeaponObject);

            if (restoreWeapon && !reloadingWeaponObject.activeSelf)
                reloadingWeaponObject.SetActive(IsHeldWeaponVisible);
        }

        if (PracticePlayerContext.For(this) == null && reloadingWeaponId >= 0 && NetworkManager.Instance != null)
        {
            NetworkManager.Instance.SendReloadVisual(reloadingWeaponId, false);
        }

        isReloading = false;
        reloadCoroutine = null;
        reloadingWeaponObject = null;
        reloadingWeaponId = -1;
    }

    public void CancelReload(bool restoreWeapon)
    {
        if (reloadCoroutine != null)
        {
            StopCoroutine(reloadCoroutine);
            reloadCoroutine = null;
        }

        if (isReloading || reloadingWeaponId >= 0)
        {
            FinishReloadState(restoreWeapon);
        }
        else
        {
            if (reloadingWeaponObject != null)
                StopReloadAnimation(reloadingWeaponObject);

            isReloading = false;
            reloadingWeaponObject = null;
            reloadingWeaponId = -1;
        }
    }

    public void SetReloadVisualFromServer(int weaponId, bool isReloadingValue)
    {
        if (GetComponent<PlayerDeathController>()?.IsDead == true || GetComponent<PlayerHP>()?.IsDead == true)
        {
            remoteIsReloading=false; remoteReloadWeaponId=-1;
            return;
        }
        int slot = FindSlotByWeaponId(weaponId);

        if (slot == -1)
            return;

        remoteIsReloading = isReloadingValue;
        remoteReloadWeaponId = isReloadingValue ? weaponId : -1;

        if (!IsCurrentlySpectated())
            return;

        if (slot != currentIndex || items[slot] == null)
            return;

        PlayerDeathController death = GetComponent<PlayerDeathController>() ?? GetComponentInChildren<PlayerDeathController>(true);

        if (death != null && death.IsDead)
            return;

        Item reloadItem = items[slot];

        if (!reloadItem.gameObject.activeSelf)
            reloadItem.gameObject.SetActive(IsHeldWeaponVisible);

        if (isReloadingValue)
            PlayReloadAnimation(reloadItem);
        else
            StopReloadAnimation(reloadItem);
    }

    public void RefreshRemoteReloadAnimation()
    {
        if (GetComponent<PlayerDeathController>()?.IsDead == true || GetComponent<PlayerHP>()?.IsDead == true) return;
        if (!IsCurrentlySpectated())
            return;

        if (currentIndex < 0 || currentIndex >= items.Length)
            return;

        Item currentItem = items[currentIndex];

        if (currentItem == null)
            return;

        if (!currentItem.gameObject.activeSelf)
            currentItem.gameObject.SetActive(IsHeldWeaponVisible);

        Weapon currentWeapon = currentItem.GetComponent<Weapon>() ?? currentItem.GetComponentInChildren<Weapon>(true);

        bool shouldPlayReload = remoteIsReloading &&
                                remoteReloadWeaponId >= 0 &&
                                currentWeapon != null &&
                                currentWeapon.GetWeaponId() == remoteReloadWeaponId;

        if (shouldPlayReload)
            PlayReloadAnimation(currentItem);
        else
            StopReloadAnimation(currentItem);
    }

    public void RefreshRemoteReloadVisual()
    {
        RefreshRemoteReloadAnimation();
    }

    private void PlayReloadAnimation(Item item, float reloadTime = -1f)
    {
        if (item == null)
            return;

        ARMotion motion = item.GetComponent<ARMotion>() ?? item.GetComponentInChildren<ARMotion>(true);

        if (motion == null)
            return;

        if (reloadTime <= 0f)
        {
            Weapon weapon = item.GetComponent<Weapon>() ?? item.GetComponentInChildren<Weapon>(true);
            if (weapon != null)
                reloadTime = weapon.GetWeaponReLoadTime();
        }

        if (reloadTime <= 0f)
            return;

        // The procedural pass owns the moving magazine. Avoid playing a second keyed magazine track.
        if (GetComponent<WeaponPerformance>()?.UsesRifleHands(item.GetComponent<Weapon>()) == true) return;
        motion.PlayReload(reloadTime);
    }

    private void StopReloadAnimation(Item item)
    {
        if (item == null)
            return;

        StopReloadAnimation(item.gameObject);
    }

    private void StopReloadAnimation(GameObject weaponObject)
    {
        if (weaponObject == null)
            return;

        ARMotion motion = weaponObject.GetComponent<ARMotion>() ?? weaponObject.GetComponentInChildren<ARMotion>(true);
        motion?.StopReload();
    }

    private bool IsCurrentlySpectated()
    {
        if (_playerIdentity == null)
            _playerIdentity = GetComponent<PlayerIdentity>();

        if (_playerIdentity == null || SpectatorManager.Instance == null)
            return false;

        return SpectatorManager.Instance.IsSpectating &&
               SpectatorManager.Instance.CurrentTargetPlayerId == _playerIdentity.PlayerId;
    }

    public bool IsLookingAtPickupItem()
    {
        return GetLookedDroppedItem() != null;
    }

    public bool TryPickupLookedItem()
    {
        DroppedItem target = GetLookedDroppedItem();

        if (target == null)
            return false;

        target.Pickup(this);
        return true;
    }

    private DroppedItem GetLookedDroppedItem()
    {
        Camera interactionCamera = GetInteractionCamera();

        if (interactionCamera == null)
            return null;

        Ray ray = new Ray(interactionCamera.transform.position, interactionCamera.transform.forward);

        if (!Physics.Raycast(ray, out RaycastHit hit, pickupRange, itemLayer, QueryTriggerInteraction.Ignore))
            return null;

        DroppedItem droppedItem = hit.collider.GetComponent<DroppedItem>() ?? hit.collider.GetComponentInParent<DroppedItem>();

        return droppedItem;
    }

    private Camera GetInteractionCamera()
    {
        PlayerCameraController cameraController = GetComponent<PlayerCameraController>() ?? GetComponentInChildren<PlayerCameraController>(true);

        if (cameraController != null && cameraController.PlayerCamera != null)
            return cameraController.PlayerCamera;

        return Camera.main;
    }

    private GameObject SpawnWeaponObject(WeaponData data, int magAmmo, int reserveAmmo, int? forcedSkinId = null, int slot = -1)
    {
        // 1인칭 무기만 생성
        GameObject fpObj =
            Instantiate(data.weaponPrefab, itemHolder);

        fpObj.transform.localPosition = Vector3.zero;
        fpObj.transform.localRotation = Quaternion.identity;

        Weapon weapon =
            fpObj.GetComponent<Weapon>();

        if (weapon != null)
        {
            weapon.Initialize(
                data,
                dropPoint,
                magAmmo,
                reserveAmmo
            );

            int skinId =
                forcedSkinId ??
                (skinLoadout != null
                    ? skinLoadout.GetSkinId(data.weaponId)
                    : 0);

            WeaponSkinDatabase database =
                skinDatabase != null
                    ? skinDatabase
                    : WeaponSkinDatabase.Instance;

            WeaponSkinData skin =
                (skinId > 0 && database != null)
                    ? database.GetById(
                        data.weaponId,
                        skinId
                    )
                    : null;

            weapon.ApplySkin(skin, data);
        }

        return fpObj;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (!Application.isPlaying || items == null) return;
        if (currentIndex >= 0 && currentIndex < items.Length && items[currentIndex] != null)
        {
            int targetIndex = currentIndex;
            currentIndex = -2;
            Switch(targetIndex);
            Debug.Log($"[EDITOR DEBUG] Inspector forced switch to Slot {targetIndex}");
        }
    }
#endif
}
