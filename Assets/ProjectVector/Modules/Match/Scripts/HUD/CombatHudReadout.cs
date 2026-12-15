using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CombatHudReadout : MonoBehaviour
{
    public TMP_Text health,armor,healthState,ammoState,reserve;
    public TMP_Text[] skillStates = new TMP_Text[4];
    public Graphic[] skillStateBackings = new Graphic[4];
    public HudShapeGraphic ultimateArc;
    public TMP_Text chargeText;
    public Image healthAccent,armorIcon;
    public GameObject reloadRoot;
    public GameObject ammoRoot;
    public TMP_Text reloadText;
    public CanvasGroup skillGroup;
    public EquipmentIconCatalog icons;
    public TMP_Text movementState;
    private TMP_Text magazine;
    private int ammo, spare, capacity;
    private int lastTenths = -1;
    private PlayerMovement movement;
    private PlayerHP vitals;
    private PlayerIdentity subject;
    private float nextFind;
    private static readonly Color Ice=new(.67f,.90f,1), Danger=new(1,.38f,.37f), Gold=new(1,.81f,.43f);

    public void PresentHealth(int hp,int shield,int maxHp,int maxShield)
    {
        hp=Mathf.Clamp(hp,0,Mathf.Max(1,maxHp));shield=Mathf.Clamp(shield,0,Mathf.Max(0,maxShield));
        bool low=hp>0 && hp<=maxHp*.3f;
        health.text=hp.ToString();health.color=low?Danger:Color.white;
        armor.text=shield.ToString();armor.color=shield>0?Ice:new Color(.61f,.66f,.71f);
        healthState.text=hp==0?"사망":low?"체력 위험":"체력";healthState.color=low?Danger:new Color(.78f,.84f,.89f);
        if(healthAccent)healthAccent.color=low?Danger:Ice;
        if(armorIcon && icons){armorIcon.sprite=icons.Armor(maxShield>50?1:0);armorIcon.color=shield>0?Ice:new Color(.47f,.53f,.60f);}
    }
    public void PresentAmmo(int current, int remaining, TMP_Text counter = null)
    {
        ammo = current;
        spare = remaining;
        if (counter) magazine = counter;
        if (reserve) reserve.text = remaining.ToString();
        RefreshMagazine(reloadRoot && reloadRoot.activeSelf);
    }

    public static bool IsLowAmmo(int count, int size) =>
        count > 0 && size > 0 && count <= Mathf.Max(1, size / 5);

    public static int ReloadTenths(float remaining) =>
        remaining < 0f ? -1 : Mathf.Max(1, Mathf.CeilToInt(remaining * 10f));

    private void RefreshMagazine(bool reloading)
    {
        bool empty = ammo == 0;
        bool low = IsLowAmmo(ammo, capacity);
        if (magazine) magazine.color = reloading ? Color.white : empty ? Danger : low ? Gold : Color.white;
        if (!ammoState) return;
        ammoState.text = reloading ? "재장전" : empty ? (spare > 0 ? "탄창 비어 있음" : "탄약 없음")
            : low ? "잔탄 부족" : "잔탄";
        ammoState.color = reloading ? Gold : empty ? Danger : low ? Gold : new Color(.78f,.84f,.89f);
    }

    public void PresentReload(bool reloading, float remaining = -1f, int magazineSize = 0)
    {
        capacity = magazineSize;
        if (reloadRoot && reloadRoot.activeSelf != reloading) reloadRoot.SetActive(reloading);
        // Spectators only receive an on/off signal. Never estimate their completion time.
        int tenths = reloading ? ReloadTenths(remaining) : -1;
        if (reloadText && lastTenths != tenths)
        {
            if (tenths < 0) reloadText.text = "재장전 중";
            else reloadText.SetText("재장전 중   {0:1}초", tenths * .1f);
            lastTenths = tenths;
        }
        RefreshMagazine(reloading);
    }

    public void PresentMovement(bool slowed, bool stunned)
    {
        if (!movementState) return;
        var badge = movementState.transform.parent.gameObject;
        bool visible = slowed || stunned;
        if (badge.activeSelf != visible) badge.SetActive(visible);
        if (!visible) return;
        movementState.text = stunned ? "기절" : "이동 둔화";
        movementState.color = stunned ? Danger : Gold;
    }
    public void PresentSkills(bool spectating=false,bool blocked=false)
    {
        for(int i=0;i<skillStates.Length;i++)if(skillStates[i])
        {
            var slot=(SkillSlot)i;bool ready=SkillInventoryState.CanUse(slot),used=SkillInventoryState.IsUsed(slot);
            skillStates[i].text=spectating?"관전":used?"사용 완료":blocked?"사용 불가":ready?(i==3?"준비 완료":""):i==3?"충전 중":"미보유";
            if(i<skillStateBackings.Length && skillStateBackings[i])skillStateBackings[i].enabled=skillStates[i].text.Length>0;
            skillStates[i].color=ready && !blocked?Ice:new Color(.68f,.72f,.77f);
        }
        var spectate=SpectatorManager.Instance;
        var net=NetworkManager.Instance;
        var member=spectating && spectate && net?net.CurrentScoreboard?.members.Find(m=>m.playerId==spectate.CurrentTargetPlayerId && m.team==net.CurrentScoreboard.myTeam):null;
        if(spectating) {
            bool known=member!=null && member.hasLoadout;
            int points=known?member.ultimatePoints:0, required=known?member.ultimateRequired:7;
            if(ultimateArc){ultimateArc.SetCharge(points,required);ultimateArc.color=known && points>=required?Gold:Ice;}
            if(chargeText)chargeText.text=known?$"{points} / {required}":"—";
            if(skillStates.Length>3 && skillStates[3])skillStates[3].text=known?(points>=required?"준비 완료":"충전 중"):"관전";
            if(skillGroup)skillGroup.alpha=.92f;
            return;
        }
        if(ultimateArc){ultimateArc.SetCharge(spectating?0:SkillInventoryState.UltimatePoints,SkillInventoryState.UltimateRequired);ultimateArc.color=SkillInventoryState.CanUse(SkillSlot.X)?Gold:Ice;}
        if(chargeText)chargeText.text=spectating||!SkillInventoryState.HasUltimateState?"—":$"{SkillInventoryState.UltimatePoints} / {SkillInventoryState.UltimateRequired}";
        if(skillGroup)skillGroup.alpha=(spectating||blocked) ? .88f : 1;
    }
    void Update()
    {
        var net=NetworkManager.Instance;if(!net){ClearSubject();return;}
        bool spectating=SpectatorManager.Instance && SpectatorManager.Instance.IsSpectating;
        uint id=spectating?SpectatorManager.Instance.CurrentTargetPlayerId:net.MyPlayerId;
        if (subject && subject.PlayerId != id) { ClearSubject(); nextFind = 0f; }
        if (!subject && Time.unscaledTime >= nextFind)
        {
            nextFind = Time.unscaledTime + .5f;
            foreach (var p in FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None))
            {
                if (p.PlayerId != id) continue;
                subject = p;
                movement = p.GetComponent<PlayerMovement>();
                vitals = p.GetComponent<PlayerHP>();
                break;
            }
        }
        if (!subject) { ClearSubject(); return; }
        bool alive = !vitals || !vitals.IsDead;
        bool showEffects = !spectating && alive && movement;
        PresentMovement(showEffects && movement.IsSlowed, showEffects && movement.IsServerStunned);
        var item=subject.GetComponent<PlayerItem>();
        var weapon=item?item.GetCurrentWeapon():null;
        bool hasMagazine = weapon && weapon.GetWeaponType() != WeaponData.WeaponType.Knife;
        if (ammoRoot) ammoRoot.SetActive(hasMagazine);
        bool reloading = alive && hasMagazine && (spectating ? item.IsRemoteReloading : item.IsReloading);
        PresentReload(reloading, reloading && !spectating ? item.ReloadRemaining : -1f,
            hasMagazine ? weapon.MagazineCapacity : 0);
        bool blocked=!spectating && !GameplayActionPolicy.CanAct(subject,GameplayAction.Skill,false);
        PresentSkills(spectating,blocked);
    }
    void ClearSubject()
    {
        subject = null;
        movement = null;
        vitals = null;
        PresentMovement(false, false);
        PresentReload(false);
    }
    void OnDisable() => ClearSubject();
}
