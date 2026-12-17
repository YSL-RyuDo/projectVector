using UnityEngine;
using UnityEngine.InputSystem;

// Local to the private observer's match scene. No movement or gameplay input is sent.
public partial class SpectatorManager
{
    struct Angle { public Vector3 position; public Quaternion rotation; public float fov; }
    readonly Angle[] angles=new Angle[3];
    public bool FreeView { get; private set; }
    public bool CleanFeed { get; private set; }
    public string DirectorStatus { get; private set; }
    float messageEnd;
    public bool AutoFollow { get; private set; }
    float nextCut;
    uint focus;
    float focusUntil;

    public bool ToggleAutoFollow()
    {
        if(!isSpectating || !ClientMatchContext.IsObserver || FreeView)return false;
        AutoFollow=!AutoFollow;
        nextCut=0;focus=0;
        Message(AutoFollow?"자동 중계":"수동 중계");
        return true;
    }

    // A health loss is an authoritative engagement cue. Do not guess the
    // shooter from proximity, or turn ordinary dead players into directors.
    public void OnEngagement(uint player)
    {
        if(!AutoFollow || FreeView || !isSpectating || !ClientMatchContext.IsObserver ||
            Time.unscaledTime<nextCut || ReportUI.OverlayBlocked)return;
        focus=player;
        focusUntil=Time.unscaledTime+.45f;
    }

    void FollowEngagement()
    {
        if(!AutoFollow || FreeView || focus==0 || ReportUI.OverlayBlocked)return;
        uint subject=focus;
        focus=0;
        if(Time.unscaledTime>focusUntil)return;
        for(int i=0;i<targets.Count;i++)
        {
            if(targets[i].PlayerId!=subject)continue;
            currentIndex=i;
            nextCut=Time.unscaledTime+2.6f;
            break;
        }
    }

    void Message(string message)
    {
        DirectorStatus=message;
        messageEnd=Time.unscaledTime+1.6f;
    }

    public bool ToggleFlight()
    {
        if (!ClientMatchContext.IsObserver || !isSpectating || !myCamera) return false;
        if (FreeView)
        {
            FreeView=false;
            DirectorStatus=null;
            FollowTarget();
            return true;
        }
        AutoFollow=false; focus=0;
        RestoreSpectatorTarget();
        DroneModeUIController.Instance?.SetSpectatorDroneViewUI(false);
        FreeView=true;
        myCamera.cullingMask=(myCamera.cullingMask | (1<<14)) & ~(1<<15);
        myCamera.nearClipPlane=.05f;
        myCamera.fieldOfView=65;
        myCamera.transform.position+=Vector3.up*.85f;
        MiniMapCamera.Instance?.SetTarget(myCamera.transform);
        MiniMapManager.Instance?.RegisterDirector(myCamera);
        return true;
    }

    public bool Bookmark(int i,bool save)
    {
        if(!ClientMatchContext.IsObserver || !isSpectating || !myCamera || (uint)i>=3)return false;
        var lens=myCamera.transform;
        if(save)
        {
            angles[i]=new Angle { position=lens.position,rotation=lens.rotation,fov=myCamera.fieldOfView };
            Message($"시점 {7+i} 저장");
            return true;
        }
        var angle=angles[i];
        if(angle.fov<=0){ Message("빈 슬롯"); return false; }
        if(!FreeView)ToggleFlight();
        lens.SetPositionAndRotation(angle.position,angle.rotation);
        myCamera.fieldOfView=angle.fov;
        Message($"시점 {7+i}");
        return true;
    }

    bool DirectorInput()
    {
        if(Time.unscaledTime>=messageEnd)DirectorStatus=null;
        var keys=Keyboard.current;
        if(keys==null || !myCamera || ReportUI.OverlayBlocked || InGameChatUI.IsChatOpen ||
            (MiniMapCamera.Instance && MiniMapCamera.Instance.IsOverlayMode) ||
            (InGameScoreboardUI.Instance && InGameScoreboardUI.Instance.IsOpen()))return FreeView;
        if(keys.gKey.wasPressedThisFrame)ToggleAutoFollow();
        if(keys.vKey.wasPressedThisFrame)CleanFeed=!CleanFeed;
        if(keys.fKey.wasPressedThisFrame)ToggleFlight();
        for(int i=0;i<3;i++)
            if(keys[(Key)((int)Key.Digit7+i)].wasPressedThisFrame) Bookmark(i,keys.ctrlKey.isPressed);
        if(!FreeView)return false;
        for(int i=0;i<6;i++)
            if(keys[(Key)((int)Key.Digit1+i)].wasPressedThisFrame && ObserveSlot(i))return true;
        float Axis(Key pos,Key neg) => (keys[pos].isPressed?1:0)-(keys[neg].isPressed?1:0);
        var lens=myCamera.transform;
        var mouse=Mouse.current;
        if(mouse!=null)
        {
            var movement=mouse.delta.ReadValue()*.105f;
            var e=lens.eulerAngles;
            lens.rotation=Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0,e.x)-movement.y,-89,89),e.y+movement.x,0);
            myCamera.fieldOfView=Mathf.Clamp(myCamera.fieldOfView-mouse.scroll.ReadValue().y*.025f,28,92);
        }
        var direction=lens.forward*Axis(Key.W,Key.S)+lens.right*Axis(Key.D,Key.A)+Vector3.up*Axis(Key.E,Key.Q);
        lens.position+=direction.normalized*((keys.shiftKey.isPressed?16f:5f)*Mathf.Min(.05f,Time.unscaledDeltaTime));
        SaveLastSpectatorView();
        return true;
    }
}
