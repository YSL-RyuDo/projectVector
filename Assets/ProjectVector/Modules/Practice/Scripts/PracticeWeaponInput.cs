using TMPro;
using UnityEngine;

// Presentation/statistics bridge only. Weapon.OnUse owns input, ADS, recoil, spread and bullets.
public sealed class PracticeWeaponInput : MonoBehaviour
{
    public PlayerItem inventory;
    public PracticeRangeController range;
    public Camera aimCamera;
    public TMP_Text ammo, hitMarker;
    public AudioSource sound;
    public WeaponRecoil recoil;
    public int Fired { get; private set; }
    private Weapon shownWeapon;
    private int shownAmmo, shownReserve, shownTenths;
    private bool shownInfinite;
    private void OnEnable()
    {
        shownWeapon = null;
        if (hitMarker) hitMarker.gameObject.SetActive(false);
    }
    private void Update()
    {
        var weapon=inventory.GetCurrentWeapon();
        if(weapon==null || weapon.Data==null)
        {
            shownWeapon = null;
            ammo.text=inventory.CurrentIndex==4?"디바이스":"";
            return;
        }
        int tenths = inventory.IsReloading ? CombatHudReadout.ReloadTenths(inventory.ReloadRemaining) : -1;
        if (shownWeapon == weapon && shownAmmo == weapon.CurrentAmmo && shownReserve == weapon.ReserveAmmo
            && shownTenths == tenths && shownInfinite == range.infiniteAmmo) return;
        shownWeapon = weapon;
        shownAmmo = weapon.CurrentAmmo;
        shownReserve = weapon.ReserveAmmo;
        shownInfinite = range.infiniteAmmo;
        shownTenths = tenths;
        if (tenths >= 0) ammo.SetText("재장전 중   {0:1}초", tenths * .1f);
        else if (weapon.Data.weaponType == WeaponData.WeaponType.Knife) ammo.text = weapon.Data.name;
        else if (shownInfinite) ammo.text = $"{weapon.Data.name}   ∞";
        else
        {
            string hint = shownAmmo == 0 ? (shownReserve > 0 ? "탄창 비어 있음" : "탄약 없음")
                : CombatHudReadout.IsLowAmmo(shownAmmo, weapon.MagazineCapacity) ? "잔탄 부족" : "";
            ammo.text = $"{weapon.Data.name}   {shownAmmo} / {shownReserve}";
            if (hint.Length > 0) ammo.text += $"   <color=#FFCF6E>{hint}</color>";
        }
    }
    public void RecordShot(){++Fired;range.spawner.RecordShot();}
    public bool TryFire()
    {
        int before=Fired;
        inventory.GetCurrentWeapon()?.OnUse();
        return Fired>before;
    }
    // Compatibility for the preserved legacy test player, not the active Game prefab.
    public void SetADS(bool value)=>GetComponentInChildren<FPSCameraLook>()?.SetADSFromServer(value);
}
