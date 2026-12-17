using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Move the complete authored viewmodel, including both hands and held props.
// Restore before other pose writers so switching never accumulates an offset.
[DefaultExecutionOrder(-200)]
public sealed class FirstPersonEquipmentTransition : MonoBehaviour
{
    public Transform model;
    const float StowTime=.10f, DrawTime=.18f;
    PlayerItem inventory;
    Action commit;
    float started;
    int target=-1, observed=-1;
    bool applied, drawing, wasVisible;
    Vector3 basePosition;
    Quaternion baseRotation;
    public bool Busy { get; private set; }
    bool Local => PracticePlayerContext.For(this)!=null ||
        (NetworkManager.Instance && GetComponent<PlayerIdentity>()?.PlayerId==NetworkManager.Instance.MyPlayerId);
    PlayerMovement movement;
    PlayerCameraController cameras;
    float stepPhase, stepWeight, airTime, landing, inspectStart=-10;
    void Awake()
    {
        inventory=GetComponent<PlayerItem>();
        cameras=GetComponent<PlayerCameraController>();
        movement=GetComponent<PlayerMovement>();
    }

    // The root pose is restored before input and raycasts. Never move the camera
    // or either hand independently, even when the player interrupts inspection.
    void ApplyHandling(Weapon weapon)
    {
        var lens=cameras ? cameras.PlayerCamera : null;
        if(!lens || !movement || !weapon || !weapon.Data || weapon.IsAiming ||
           inventory.IsReloading || weapon.Data.weaponType==WeaponData.WeaponType.Knife ||
           ReportUI.OverlayBlocked || (SpectatorManager.Instance && SpectatorManager.Instance.IsSpectating))
        {
            ResetHandling();
            return;
        }
        bool grounded=movement.GetIsGrounded();
        float dt=Time.deltaTime;
        if(!grounded) airTime+=dt;
        else
        {
            if(airTime>.12f) landing=Mathf.Min(1,airTime*1.6f);
            airTime=0;
        }
        float speed=grounded ? Mathf.Min(movement.PlanarSpeed,6f) : 0;
        stepWeight=Mathf.MoveTowards(stepWeight,Mathf.Clamp01(speed/5f),dt*8);
        stepPhase=Mathf.Repeat(stepPhase+speed*dt*3.6f,Mathf.PI*2);
        landing=Mathf.MoveTowards(landing,0,dt*5);
        if(Keyboard.current!=null && Keyboard.current.yKey.wasPressedThisFrame &&
            GameplayActionPolicy.CanAct(this,GameplayAction.WeaponChange))
            inspectStart=Time.time;
        if(Time.time-inspectStart<1.64f && (VectorInput.Held("Fire") || VectorInput.Held("Aim") ||
            !GameplayActionPolicy.CanAct(this,GameplayAction.WeaponChange))) inspectStart=-10;
        float elapsed=Time.time-inspectStart;
        float reveal=Mathf.SmoothStep(0,1,elapsed/.32f)*Mathf.SmoothStep(1,0,(elapsed-1.28f)/.36f);
        if(stepWeight+landing+reveal<=0)return;
        float sway=stepWeight*Mathf.Sin(stepPhase);
        float roll=Mathf.Lerp(-17,-5,Mathf.SmoothStep(0,1,(elapsed-.45f)/.7f));
        basePosition=model.localPosition;
        baseRotation=model.localRotation;
        applied=true;
        var axis=lens.transform;
        var offset=new Vector3(.008f*sway-.052f*reveal,
            -.007f*stepWeight*Mathf.Abs(Mathf.Sin(stepPhase))-.032f*landing+.032f*reveal,-.018f*reveal);
        // Pivot around the grip region so long barrels stay in the frame.
        if(reveal>0)
            model.RotateAround(axis.position+axis.forward*.37f,axis.up,-32*reveal);
        model.RotateAround(axis.position,axis.forward,roll*reveal-.58f*sway);
        model.position+=axis.rotation*offset;
    }
    void ResetHandling(){stepWeight=landing=airTime=0;inspectStart=-10;}
    public void Request(int slot,Action change)
    {
        if(!model || !Local){change();return;}
        if(Busy && target==slot)return;
        target=slot;commit=change;started=Time.time;drawing=false;Busy=true;
        GetComponentInChildren<FPSCameraLook>()?.ForceExitADS();
    }
    void Restore()
    {
        if(!applied||!model)return;
        model.localPosition=basePosition;model.localRotation=baseRotation;applied=false;
    }
    void Update()
    {
        Restore();
        if(!Busy)return;
        if(!Local || !GameplayActionPolicy.CanAct(this,GameplayAction.WeaponChange,false)) { Cancel(); return; }
        if(!drawing && Time.time-started>=StowTime)
        {
            var action=commit;commit=null;action?.Invoke();
            observed=inventory.CurrentIndex;drawing=true;started=Time.time;
        }
        else if(drawing && Time.time-started>=DrawTime) { Busy=false;target=-1; }
    }
    public void ApplyViewOffset()
    {
        if(!model||!Local)return;
        // Inventory acknowledgements and skill recovery use the same draw,
        // while remaining authoritative and immediately updating their data.
        bool visible=inventory.CurrentIndex>=0 && inventory.CurrentIndex<inventory.Items.Length &&
            inventory.Items[inventory.CurrentIndex] && inventory.Items[inventory.CurrentIndex].gameObject.activeInHierarchy;
        var device=GetComponent<SpikeInteractionPresentation>();
        visible|=device && device.IsCarryingDevice;
        if(observed!=inventory.CurrentIndex || visible&&!wasVisible)
        {
            bool hadWeapon=observed>=0;
            observed=inventory.CurrentIndex;
            if(!Busy&&hadWeapon&&GameplayActionPolicy.CanAct(this,GameplayAction.WeaponChange,false))
            {drawing=true;started=Time.time;Busy=true;target=observed;}
        }
        wasVisible=visible;
        if(!Busy)
        {
            ApplyHandling(visible && !(device && device.IsCarryingDevice) ? inventory.GetCurrentWeapon() : null);
            return;
        }
        ResetHandling();
        float fraction=drawing?1-Mathf.SmoothStep(0,1,(Time.time-started)/DrawTime):Mathf.SmoothStep(0,1,(Time.time-started)/StowTime);
        basePosition=model.localPosition;baseRotation=model.localRotation;applied=true;
        var camera=GetComponent<PlayerCameraController>()?.PlayerCamera;
        if(camera)model.position+=camera.transform.rotation*new Vector3(.015f,-.34f,-.06f)*fraction;
        model.localRotation=baseRotation*Quaternion.Euler(10*fraction,0,0);
    }
    public void Cancel(){Restore();Busy=false;drawing=false;commit=null;target=-1;}
    void OnDisable(){Cancel();ResetHandling();}
}
