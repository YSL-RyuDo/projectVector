using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Presentation is driven by the confirmed match events. Nothing here awards points.
public sealed class CombatMoments : MonoBehaviour
{
    public static CombatMoments Instance { get; private set; }
    public CanvasGroup badge, bearing, notice;
    public TMP_Text count, label, caption, callout;
    public HudShapeGraphic ring, gem;
    public VectorCrest wings;
    public Sprite[] faces;
    public Image speaker;
    public MatchLoadingPanelUI roster;
    public TMP_Text survivorLine;
    public RoundRadiance radiance;
    public AudioSource channel;
    public AudioClip[] chains;
    public AudioClip win, loss, clutch, ace;
    public ParticleSystem[] skills;

    readonly Dictionary<uint,byte> teams = new();
    readonly HashSet<uint> fallen = new();
    PlayerIdentity local;
    Camera view;
    public VitalEdge lowHealth;
    public AudioClip tension;
    PlayerHP vitals;
    bool finalDuel;
    static readonly Color32[] RoleColors={new(97,236,193,255),new(95,193,255,255),new(201,153,255,255),new(255,157,76,255)};
    static readonly string[] Duel={"한 명 남았어. 내가 갈게.","마지막 한 명, 집중해.","여기만 지키면 돼.","이제 단둘이네."};
    bool lastStanding, finished;
    int chain;
    public bool Ace {get;private set;}
    bool won;
    readonly HashSet<uint> eliminations=new();
    float badgeAge, noticeAge, bearingAge, endAge;
    AudioClip roundCue;
    float cueDelay;
    Transform banner;
    Vector3 originalScale, source;
    uint candidate;
    const float DirectionWindow = .23f;
    float fired, ambiguousUntil, confirmedUntil;
    static readonly Color Ice=new(.32f,.91f,1);
    static readonly Color Gold=new(1,.78f,.27f);
    static readonly string[] FollowUp={"그대로 밀고 가자.","흐름은 우리 쪽이야.","여긴 안전해.","속도를 올려 볼까?"};
    static readonly string[] Lines={"길을 열었어.","시야 확보.","여긴 내가 맡지.","다음은 어디야?"};

    static readonly string[] Survivor={"내가 길을 만들게.","천천히. 빈틈이 보여.","여기서 막아낼게.","아직 안 끝났어."};
    static readonly string[] Finish={"길이 열렸어!","예상대로야.","여긴 이제 안전해.","다 따라왔어?"};

    void Awake()
    {
        Instance=this;
        VectorAudio.Route(channel,"InterfaceVolume");
        MomentTrail.ClearMatch();
        ResetRound();
    }

    void OnDestroy()
    {
        if(Instance==this)Instance=null;
    }

    public void Begin(GameAllReadyData ready,Transform player,Camera camera)
    {
        local=player.GetComponentInChildren<PlayerIdentity>(true);
        view=camera;
        vitals=player.GetComponentInChildren<PlayerHP>(true);
        teams.Clear();
        foreach(var m in ready.members)if(m.team<2)teams[m.playerId]=m.team;
        ResetRound();
    }

    public void ResetRound()
    {
        if(banner)banner.localScale=originalScale;
        banner=null;
        roundCue=null;
        lastStanding=finished=finalDuel=false;
        if(lowHealth)lowHealth.enabled=false;
        fallen.Clear();
        eliminations.Clear();
        Ace=false;
        chain=0;
        candidate=0;
        ambiguousUntil=confirmedUntil=-1;
        badge.alpha=notice.alpha=bearing.alpha=0;
        badgeAge=noticeAge=bearingAge=10;
        MomentTrail.ResetLife();
    }

    // HP packets have no sender. Only consider a single recent remote shot
    // facing the local player. Keep the ordinary hit flash on ambiguous hits.
    public void ObserveFire(PlayerIdentity actor)
    {
        if(!local || !actor || finished || actor==local || actor.Team>1 ||
            (!ClientMatchContext.State.IsDeathmatch && actor.Team==local.Team))return;
        var delta=local.transform.position-actor.transform.position;
        delta.y=0;
        if(Vector3.Dot(delta.normalized,actor.transform.forward)<.9f)return;
        float now=Time.unscaledTime;
        if(candidate!=0 && candidate!=actor.PlayerId && now-fired<DirectionWindow)
            ambiguousUntil=now+DirectionWindow;
        candidate=actor.PlayerId;
        source=actor.transform.position;
        fired=now;
    }

    Vector3 origin;
    public void Damage(uint victim)
    {
        if(!local || !view || victim!=local.PlayerId || finished)return;
        float now=Time.unscaledTime;
        MomentTrail.MarkCombat(false);
        bool unique=candidate!=0 && now-fired<=DirectionWindow && now>=ambiguousUntil;
        candidate=0;
        if(now<confirmedUntil)return;
        // An earlier indicator must not point at the wrong player on a new hit.
        bearingAge=unique?0:10;
        if(unique)origin=source;
    }

    // These skill events include a confirmed target. Prefer their world origin
    // to a nearby fire notification, in either HP/event delivery order.
    public void ConfirmSkillHit(uint victim, Vector3 point)
    {
        if(!local || !view || finished || ClientMatchContext.State.IsDeathmatch ||
            victim!=local.PlayerId || fallen.Contains(victim))return;
        candidate=0;
        confirmedUntil=Time.unscaledTime+.10f;
        Vector3 delta=point-local.transform.position;
        delta.y=0;
        bearingAge=delta.sqrMagnitude>.01f?0:10;
        origin=point;
    }

    void Announce(string text)
    {
        callout.text=text;
        noticeAge=0;
    }

    public void Death(uint killer,uint victim,byte attackerTeam,byte victimTeam)
    {
        if(!local || (!ClientMatchContext.State.IsDeathmatch && local.Team>1) || finished || victim==0)return;
        bool solo=ClientMatchContext.State.IsDeathmatch;
        if(!solo && !fallen.Add(victim))return;
        if(!solo && killer==local.PlayerId && teams.TryGetValue(victim,out var victimSide) && victimSide!=local.Team)
            eliminations.Add(victim);
        if(victim==local.PlayerId)
        {
            chain=0;
            badgeAge=noticeAge=bearingAge=10;
            candidate=0;
            MomentTrail.ResetLife();
            return;
        }
        if(!fallen.Contains(local.PlayerId) && killer==local.PlayerId && killer!=victim && (solo || attackerTeam!=victimTeam))
        {
            chain++;
            badgeAge=0;
            int id=local.CharacterId;
            bool known=id>=0 && id<Lines.Length;
            speaker.enabled=known && id<faces.Length && faces[id];
            if(speaker.enabled)speaker.sprite=faces[id];
            Color signature=known?(Color)RoleColors[id]:Ice;
            var tint=chain==1?signature:chain==2?Color.Lerp(signature,Gold,.5f):Gold;
            ring.color=tint;
            ring.SetCharge(Mathf.Min(6,chain),6);
            gem.color=tint;
            count.text=chain.ToString();
            label.text=chain==1?"첫 처치":chain+"연속 처치";
            var lines=chain>=3?Finish:chain==2?FollowUp:Lines;
            caption.text=known?lines[id]:"";
            caption.color=Color.Lerp(tint,Color.white,.62f);
            label.color=tint;
            // Keep the attack of each confirmed cue audible without stacking six tails.
            channel.Stop();
            channel.PlayOneShot(chains[Mathf.Min(chain,chains.Length)-1],Mathf.Min(.52f,.35f+.028f*chain));
            MomentTrail.Save(chain,local.PlayerId);
        }
        if(solo || fallen.Contains(local.PlayerId) || (!lastStanding && victimTeam!=local.Team))return;
        int friends=0,opponents=0,initial=0;
        foreach(var entry in teams)
        {
            if(entry.Value==local.Team)initial++;
            if(fallen.Contains(entry.Key))continue;
            if(entry.Value==local.Team)friends++;else opponents++;
        }
        if(friends==1 && opponents==1 && initial>1 && !finalDuel)
        {
            finalDuel=lastStanding=true;
            int hero=local.CharacterId;
            survivorLine.text=(uint)hero<4 ? roster.CharacterName(hero)+"   "+Duel[hero] : "";
            Announce("최후의 1 대 1");
            if(tension && badgeAge>.5f)channel.PlayOneShot(tension,.26f);
        }
        else if(lastStanding)
        {
            if(opponents==0)noticeAge=10;
            else if(noticeAge<2.4f)callout.text="마지막 생존자    1 대 "+opponents;
        }
        else if(initial>1 && friends==1 && opponents>0)
        {
            lastStanding=true;
            int id=local.CharacterId;
            survivorLine.text=id>=0 && id<Survivor.Length ? roster.CharacterName(id)+"   "+Survivor[id] : "";
            Announce("마지막 생존자    1 대 "+opponents);
        }
    }

    public bool Round(bool victory,Transform panel,bool surrender=false)
    {
        if(finished || ClientMatchContext.State.IsDeathmatch)return false;
        finished=true;
        noticeAge=bearingAge=10;
        banner=panel;
        if(banner)originalScale=banner.localScale;
        endAge=0;
        won=victory;
        Ace=victory && !surrender && eliminations.Count==3;
        bool rescued=victory && !surrender && lastStanding && local && !fallen.Contains(local.PlayerId);
        if(radiance)radiance.Trigger(victory,rescued,Ace);
        // Separate the final hit transient from the round stinger.
        roundCue = Ace && ace ? ace : rescued || Ace ? clutch : victory ? win : loss;
        // Give the final confirmed elimination its own transient before the round cue.
        cueDelay = Mathf.Max(0,.26f-badgeAge);
        return rescued;
    }

    public void Pulse(int role,Vector3 at)
    {
        if(ClientMatchContext.State.IsDeathmatch || role<0 || role>=skills.Length)return;
        var fx=skills[role];
        fx.transform.position=at;
        // World-space trajectories distinguish roles even with the same material.
        var particle=new ParticleSystem.EmitParams {applyShapeToPosition=false};
        int amount=role==2?24:32;
        for(int i=0;i<amount;i++)
        {
            float t=i/(float)amount;
            float angle=t*Mathf.PI*2;
            var radial=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            Vector3 origin,velocity;
            switch(role)
            {
                case 0: // expanding scan
                    origin=radial*.12f;velocity=radial*5.2f;
                    break;
                case 1: // double helix
                    float phase=angle*2;
                    radial=new Vector3(Mathf.Cos(phase),0,Mathf.Sin(phase));
                    origin=radial*.4f+Vector3.up*(t-.5f);
                    velocity=Vector3.Cross(Vector3.up,radial)*2+Vector3.up*1.2f;
                    break;
                case 2: // six rising posts
                    float a=(i/4)*Mathf.PI/3;
                    origin=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.43f;
                    velocity=Vector3.up*(1+(i%4)*1.4f);
                    break;
                default: // outward flare
                    origin=radial*.1f;
                    velocity=(radial+Vector3.up*Mathf.Sin(angle*3))*(i%2==0?6:3);
                    break;
            }
            particle.position=at+origin;
            particle.velocity=velocity;
            particle.startLifetime=role==1?.54f:.36f;
            particle.rotation=angle*Mathf.Rad2Deg;
            particle.startColor=Color.Lerp(fx.main.startColor.color,Color.white,i%4==0?.65f:.08f);
            particle.startSize=i%4==0?.105f:.071f;
            fx.Emit(particle,1);
            if(i%2==0)
            {
                // A short secondary contour, moving independently of the outer edge.
                particle.position=at+origin*.6f;
                particle.velocity=role==1 ? -velocity*.63f : velocity*.56f;
                particle.startLifetime*=.72f;
                particle.startSize*=.68f;
                particle.startColor=new Color(1,1,1,.76f);
                fx.Emit(particle,1);
            }
        }
    }

    void LateUpdate()
    {
        float dt=Time.unscaledDeltaTime;
#if VECTOR_VIEW_CHECK
        if(Time.captureDeltaTime>0)dt=Time.captureDeltaTime;
#endif
        if(roundCue && (cueDelay-=dt)<=0){
            channel.PlayOneShot(roundCue,!won ? .24f : Ace ? .48f : lastStanding ? .43f : .39f);
            roundCue=null;
        }
        bool blocked=(InGameScoreboardUI.Instance && InGameScoreboardUI.Instance.IsOpen()) || ReportUI.OverlayBlocked;
        if(lowHealth)
        {
            float hp=vitals?vitals.CurrentHP/(float)Mathf.Max(1,vitals.MaxHP):1;
            bool visible=!blocked && !finished && local && view && hp>0 && hp<=.30f &&
                !fallen.Contains(local.PlayerId) && ClientMatchContext.State.Life!=ClientLifeState.WaitingForRespawn &&
                !(SpectatorManager.Instance && SpectatorManager.Instance.IsSpectating) &&
                !(StorePanelUI.Instance && StorePanelUI.Instance.IsOpen()) &&
                !(MiniMapCamera.Instance && MiniMapCamera.Instance.IsOverlayMode);
            lowHealth.enabled=visible;
            if(visible)
            {
                float pulse=Mathf.Pow(.5f+.5f*Mathf.Sin(Time.unscaledTime*(finalDuel?9:7)),3);
                lowHealth.canvasRenderer.SetAlpha(.11f+(.30f-hp)*.35f+.11f*pulse);
            }
        }
        if(local && view && !finished && ClientMatchContext.State.Life!=ClientLifeState.WaitingForRespawn && !fallen.Contains(local.PlayerId) && !(SpectatorManager.Instance && SpectatorManager.Instance.IsSpectating))
            MomentTrail.Sample(local.transform.position,view.transform.eulerAngles.y);
        badgeAge+=dt;noticeAge+=dt;bearingAge+=dt;
        badge.alpha=blocked?0:Mathf.Clamp01((1.9f-badgeAge)*3.5f);
        if(badge.alpha>0){
            float pop=Mathf.Exp(-badgeAge*9)*Mathf.Sin(badgeAge*25);
            badge.transform.localScale=Vector3.one*(1+.18f*pop);
            count.transform.localScale=Vector3.one*(1+.49f*pop);
            gem.rectTransform.localRotation=Quaternion.Euler(0,0,180*Mathf.SmoothStep(0,1,badgeAge/.42f));
            if(wings)wings.Play(chain,badgeAge,ring.color);
            ring.rectTransform.localRotation=Quaternion.Euler(0,0,65*Mathf.Exp(-badgeAge*11));
        }
        notice.alpha=blocked?0:Mathf.Clamp01((2.4f-noticeAge)*3);
        if(notice.alpha>0)notice.transform.localScale=Vector3.one*Mathf.SmoothStep(.9f,1,noticeAge/.19f);
        bearing.alpha=blocked||!local||!view||(SpectatorManager.Instance && SpectatorManager.Instance.IsSpectating)?0:Mathf.Clamp01((.72f-bearingAge)*2.4f);
        if(bearing.alpha>0){
            bearing.transform.localScale=Vector3.one*(1+.19f*Mathf.Exp(-bearingAge*13));
            Vector3 toward=origin-local.transform.position;
            float yaw=Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg;
            bearing.transform.localRotation=Quaternion.Euler(0,0,view.transform.eulerAngles.y-yaw);
        }
        if(banner && endAge<1.1f){
            endAge+=dt;
            float t=1-Mathf.Clamp01(endAge/(won?.36f:.62f));
            banner.localScale=originalScale*(1+(won?.14f:-.04f)*t*t*t);
        }
    }
}
