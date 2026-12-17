using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Reference video #2: banner -> server-awarded MVP -> local rank -> rewards -> table.
// Read-only cache presentation. Does not grant rewards, queue or leave a room.
public sealed class ResultVictorySequence : MonoBehaviour
{
    public enum Page { Banner, Character, Rank, Rewards, Details, Mvp }
    public GameObject overlay, rankPage, rewardPage, header, identityRoot;
    public CanvasGroup banner, curtain, pageFade;
    public TMP_Text bannerTitle, outcome, scoreA, scoreB, localName, mvpName, nextLabel;
    public TMP_Text combatReward, winReward, balance, kda, level;
    public Image profileIcon, card, rankBadge;
    public Button next, replay, viewMvp;
    public Button routeButton, closeRoute;
    public RawImage routePlan;
    public RouteHighlight route;
    public TMP_Text routeLabel;
    public AudioSource award;
    public TMP_Text playback;
    public Button prevClip,nextClip,pauseClip,rateClip;
    bool paused, slow;
    void ReplayClip(int change)
    {
        MomentTrail.Select(MomentTrail.Selection+change);
        route.elapsed=0;
        route.SetVerticesDirty();
        routeLabel.text=$"처치 동선   {MomentTrail.Selection+1} / {MomentTrail.Available}     {MomentTrail.Chain}연속 처치";
        if(prevClip)prevClip.interactable=nextClip.interactable=MomentTrail.Available>1;
        PlaybackLabels();
    }
    void PlaybackLabels()
    {
        if(!pauseClip)return;
        pauseClip.GetComponentInChildren<TMP_Text>().text=paused?"재생":"일시정지";
        rateClip.GetComponentInChildren<TMP_Text>().text=slow?"0.5x":"1.0x";
    }
    public TMP_Text featuredName;
    public ResultCharacterStage characterStage;
    public RankResultController rank;
    public MatchResultPresentation identityBinder;
    public GameObject mvpSpotlight;
    public Image honorPortrait;
    public Sprite[] honorFaces;
    public TMP_Text mvpSpotlightName, mvpSpotlightKda, mvpSpotlightCaption;
    public CanvasGroup mvpReveal;
    public Image[] featuredArt;
    public TMP_Text[] statValues;
    public TMP_Text honorTitle;
    public HonorsBackdrop honorBackground;
    public Color[] honorColors;
    public string[] heroNames;
    public RoundRadiance victoryLight,mvpLight;
    bool spotlightWin;
    public float mvpSeconds = 4.8f;
    public Page CurrentPage { get; private set; }
    public uint FeaturedPlayerId { get; private set; }
    private MatchResultMemberData me;
    private MatchResultMemberData matchMvp;
    private uint localId;
    private float elapsed;
    private bool ranked;
    private bool celebrate;
    private bool watchingMvp;
    private bool bound;
    private void Start()
    {
        BindControls();
        Show(NetworkManager.Instance != null ? NetworkManager.Instance.MyPlayerId : 0);
    }
    public void BindControls()
    {
        if (bound) return;
        bound = true;
        next.onClick.AddListener(Advance);
        replay.onClick.AddListener(Replay);
        if(routeButton)routeButton.onClick.AddListener(ShowRoute);
        if(prevClip)
        {
            prevClip.onClick.AddListener(()=>ReplayClip(-1));
            nextClip.onClick.AddListener(()=>ReplayClip(1));
            pauseClip.onClick.AddListener(()=>{paused=!paused; PlaybackLabels();});
            rateClip.onClick.AddListener(()=>{slow=!slow; PlaybackLabels();});
        }
        if(closeRoute)closeRoute.onClick.AddListener(HideRoute);
        viewMvp.onClick.AddListener(ToggleMvp);
        rank.Completed += ShowRewards;
    }
    private void OnDestroy() { if (rank != null) rank.Completed -= ShowRewards; }
    public void Replay() => Show(localId);
    void ShowRoute()
    {
        if(!MomentTrail.Plan || MomentTrail.Owner!=localId || MomentTrail.Count<2)return;
        routePlan.texture=MomentTrail.Plan;
        paused=slow=false;
        routePlan.gameObject.SetActive(true);
        ReplayClip(-MomentTrail.Selection);
    }
    void HideRoute()
    {
        if(routePlan)routePlan.gameObject.SetActive(false);
    }
    public void Show(uint playerId)
    {
        localId = playerId;
        HideRoute();
        if(routeButton)routeButton.gameObject.SetActive(false);
        me = MatchResultCache.members.FirstOrDefault(m => m.playerId == playerId && m.team < 2);
        var mvp = MatchResultCache.members.FirstOrDefault(m => m.isMvp && m.team < 2);
        matchMvp = mvp;
        // Spectators may watch the server's MVP; participants always see their own model first.
        var featured = me ?? mvp;
        FeaturedPlayerId = featured?.playerId ?? 0;
        watchingMvp = false;
        featuredName.richText = false;
        featuredName.text = featured == null ? "" : featured.nickname;
        viewMvp.gameObject.SetActive(mvp != null && me != null && mvp.playerId != me.playerId);
        viewMvp.GetComponentInChildren<TMP_Text>().text = "MVP 보기";
        ranked = me != null && MatchResultCache.matchType == 1;
        bool draw = !MatchResultCache.IsDeathmatch && MatchResultCache.scoreA == MatchResultCache.scoreB;
        bool won = MatchResultCache.IsWinner(me);
        outcome.text = bannerTitle.text = MatchResultCache.IsDeathmatch ? MatchResultCache.DeathmatchOutcome(playerId) : me == null ? "경기 종료" : draw ? "무승부" : won ? "승리" : "패배";
        scoreA.text = MatchResultCache.IsDeathmatch ? (me?.kills ?? 0).ToString() : MatchResultCache.scoreA.ToString(); scoreB.text = MatchResultCache.IsDeathmatch ? "30" : MatchResultCache.scoreB.ToString();
        localName.richText = mvpName.richText = false;
        localName.text = featured?.nickname ?? "";
        mvpName.text = mvp == null ? "" : $"MVP  {mvp.nickname}   {mvp.kills} / {mvp.deaths} / {mvp.assists}";
        kda.text = me == null ? "관전한 경기" : $"{me.kills}   /   {me.deaths}   /   {me.assists}";
        combatReward.text = me == null ? "—" : $"+{MatchResultCache.freeCurrencyReward:N0}";
        winReward.text = me == null ? "—" : $"+{MatchResultCache.victoryCurrencyReward:N0}";
        balance.text = me == null ? "" : $"보유 재화   {MatchResultCache.totalFreeCurrency:N0}  /  {MatchResultCache.totalVictoryCurrency:N0}";
        identityBinder.ApplyIdentity(featured?.appearance);
        var appearance = me?.appearance;
        profileIcon.sprite = appearance == null ? null : Resources.Load<Sprite>($"PlayerIcon/{appearance.playerIconId}");
        card.sprite = appearance == null ? null : Resources.Load<Sprite>($"IconCard/icon{appearance.playerIconId}_card");
        profileIcon.enabled = profileIcon.sprite != null; card.enabled = card.sprite != null;
        level.text = appearance == null && !MatchResultCache.hasExperience ? "" : MatchResultCache.ExperienceLevelText(appearance?.level ?? 1);
        celebrate = won || (me == null && mvp != null);
        characterStage.SelectMap(MatchResultCache.mapName);
        characterStage.Select(featured?.characterId ?? -1, false, featured?.outfitStyle ?? 0);
        replay.gameObject.SetActive(false); overlay.SetActive(true);
        SetPage(Page.Banner);
        if (MatchResultCache.members.Count == 0) ShowDetails();
    }
    private void Update()
    {
        if (CurrentPage == Page.Details)
        {
            if(routePlan && routePlan.gameObject.activeSelf)
            {
                if(Input.GetKeyDown(KeyCode.Escape)){ HideRoute();return; }
                float seconds=MomentTrail.Best[MomentTrail.Count-1].time-MomentTrail.Best[0].time;
                if(Input.GetKeyDown(KeyCode.Space)){paused=!paused;PlaybackLabels();}
                int direction=(Input.GetKeyDown(KeyCode.RightArrow)?1:0)-(Input.GetKeyDown(KeyCode.LeftArrow)?1:0);
                if(direction!=0)
                {
                    if(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                    {
                        route.elapsed=Mathf.Clamp(route.elapsed+.5f*direction,0,seconds);
                        route.SetVerticesDirty();
                    }
                    else ReplayClip(direction);
                }
                if(!paused)
                {
                    route.elapsed=(route.elapsed+Time.unscaledDeltaTime*(slow?.5f:1f))%(seconds+1.25f);
                    route.SetVerticesDirty();
                }
                if(playback)playback.SetText("{0:1} / {1:1} s",Mathf.Min(route.elapsed,seconds),seconds);
            }
            return;
        }
        Tick(Time.unscaledDeltaTime);
        if (Input.GetKeyDown(KeyCode.Escape)) ShowDetails();
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) Advance();
    }
    // Deterministic editor tests use this same transition path.
    public void Tick(float delta)
    {
        elapsed += Mathf.Max(0, delta);
        if (CurrentPage == Page.Banner)
        {
            float enter=Ease(elapsed/(celebrate?.42f:.74f));
            bannerTitle.characterSpacing=(1-enter)*(celebrate?22:6);
            bannerTitle.transform.localScale=Vector3.one*(1+(1-enter)*(celebrate?.13f:.04f));
            banner.alpha = Mathf.Clamp01(elapsed / .14f);
            curtain.alpha = Mathf.SmoothStep(0,1,(elapsed-1.32f)/.28f);
            if (elapsed >= 1.6f) BeginSpotlight();
        }
        else if (CurrentPage == Page.Mvp)
        {
            AnimateHonors();
            characterStage.SetFraming(Mathf.Lerp(.55f,1,Mathf.Clamp01((elapsed-.5f)/3.6f)));
            if(elapsed>=mvpSeconds) ShowProgress();
        }
        else if (CurrentPage == Page.Character)
        {
            curtain.alpha = 1 - Mathf.Clamp01(elapsed / .2f);
            characterStage.SetFraming((elapsed - 3.15f) / .85f);
            if (elapsed >= 4) ShowProgress();
        }
        else pageFade.alpha = Mathf.Clamp01(elapsed / .25f);
    }
    static float Ease(float t) => 1-Mathf.Pow(1-Mathf.Clamp01(t),3);
    void AnimateHonors()
    {
        // All final anchors and sizes are in Result.unity. Scale only the artwork.
        mvpReveal.alpha=1;
        curtain.alpha=1-Ease(elapsed/.38f);
        if(honorPortrait && honorPortrait.enabled)
            honorPortrait.transform.localScale=Vector3.one*(1+.14f*(1-Ease(elapsed/.72f))+.032f*Mathf.Clamp01(elapsed/mvpSeconds));
        float title=Ease((elapsed-.08f)/.52f);
        honorTitle.alpha=title;
        honorTitle.characterSpacing=(1-title)*10;
        mvpSpotlightName.alpha=Ease((elapsed-.24f)/.36f);
        mvpSpotlightCaption.alpha=mvpSpotlightName.alpha;
        for(int i=0;i<statValues.Length;i++)
            statValues[i].alpha=Ease((elapsed-.42f-i*.085f)/.36f);
    }
    private void SetPage(Page page)
    {
        CurrentPage = page; elapsed = 0;
        if(page==Page.Banner){
            bannerTitle.color=celebrate ? new Color32(199,255,246,255) : new Color32(255,212,207,255);
            if(victoryLight)victoryLight.Trigger(celebrate,false);
        }
        if(mvpSpotlight!=null) mvpSpotlight.SetActive(page==Page.Mvp);
        pageFade.gameObject.SetActive(page == Page.Rank || page == Page.Rewards);
        if (page == Page.Character) characterStage.Select(characterStage.SelectedCharacter, celebrate, (me ?? matchMvp)?.outfitStyle ?? 0);
        banner.gameObject.SetActive(page == Page.Banner);
        banner.alpha = page == Page.Banner ? 1 : 0;
        curtain.alpha = page == Page.Character ? 1 : 0;
        header.SetActive(page == Page.Rank || page == Page.Rewards);
        rankPage.SetActive(page == Page.Rank); rewardPage.SetActive(page == Page.Rewards);
        identityRoot.SetActive(page == Page.Rewards && identityBinder.equippedIdentity.activeSelf);
        nextLabel.text = page == Page.Banner || page == Page.Character ? "건너뛰기" : page == Page.Rewards ? "상세 결과" : "다음";
        pageFade.alpha = page == Page.Rank || page == Page.Rewards ? 0 : 1;
    }
    private void ShowProgress()
    {
        if(CurrentPage==Page.Mvp) RestoreLocalCharacter();
        characterStage.SetFraming(1);
        if (!ranked) { ShowRewards(); return; }
        SetPage(Page.Rank);
        if (Application.isPlaying) rank.BeginPresentation();
    }
    private void BeginSpotlight()
    {
        if(matchMvp==null || mvpSpotlight==null) { SetPage(Page.Character); return; }
        SetPage(Page.Mvp);
        spotlightWin=celebrate && (me==null || matchMvp.team==me.team || matchMvp.playerId==localId);
        if(mvpLight)mvpLight.Trigger(spotlightWin,true);
        if(award && Application.isPlaying && spotlightWin)
        {
            VectorAudio.Route(award,"InterfaceVolume");
            award.Play();
        }
        FeaturedPlayerId=matchMvp.playerId;
        characterStage.Select(matchMvp.characterId,true,matchMvp.outfitStyle);
        characterStage.SetFraming(.55f);
        featuredName.text="MVP  "+matchMvp.nickname;
        int hero=matchMvp.characterId;
        bool known=hero>=0 && hero<featuredArt.Length;
        for(int i=0;i<featuredArt.Length;i++)featuredArt[i].gameObject.SetActive(hero==i);
        honorPortrait=known?featuredArt[hero]:null;
        honorBackground.color=known?honorColors[hero]:Color.gray;
        mvpSpotlightName.richText=false;
        mvpSpotlightName.text=matchMvp.nickname;
        statValues[0].text=matchMvp.kills.ToString();
        statValues[1].text=matchMvp.deaths.ToString();
        statValues[2].text=matchMvp.assists.ToString();
        mvpSpotlightCaption.text=known?heroNames[hero]:"";
        AnimateHonors();
    }
    private void RestoreLocalCharacter()
    {
        var player=me??matchMvp;
        FeaturedPlayerId=player?.playerId??0;
        featuredName.text=player?.nickname??"";
        characterStage.Select(player?.characterId??-1,false,player?.outfitStyle??0);
    }
    public void ShowRewards() { characterStage.SetFraming(1); SetPage(Page.Rewards); }
    public void ToggleMvp()
    {
        var mvp = MatchResultCache.members.FirstOrDefault(m => m.isMvp && m.team < 2);
        if (CurrentPage != Page.Rewards || mvp == null || me == null) return;
        watchingMvp = !watchingMvp;
        var featured = watchingMvp ? mvp : me;
        FeaturedPlayerId = featured.playerId;
        featuredName.text = watchingMvp ? $"MVP  {featured.nickname}" : featured.nickname;
        characterStage.Select(featured.characterId, watchingMvp || celebrate,featured.outfitStyle);
        characterStage.SetFraming(1);
        viewMvp.GetComponentInChildren<TMP_Text>().text = watchingMvp ? "내 캐릭터" : "MVP 보기";
        // The right-hand rewards/identity remain the local account's actual settlement.
    }
    public void Advance()
    {
        switch (CurrentPage)
        {
            case Page.Banner: BeginSpotlight(); break;
            case Page.Mvp: ShowProgress(); break;
            case Page.Character: ShowProgress(); break;
            case Page.Rank: rank.AdvanceEmbedded(); break;
            case Page.Rewards: ShowDetails(); break;
        }
    }
    public void ShowDetails()
    {
        SetPage(Page.Details); characterStage.HideCharacters();
        if(routeButton)routeButton.gameObject.SetActive(me!=null && MomentTrail.Owner==localId &&
            MomentTrail.Plan && MomentTrail.Count>=2);
        overlay.SetActive(false); replay.gameObject.SetActive(MatchResultCache.members.Count > 0);
        if (Application.isPlaying)
            foreach (var motion in GetComponentInParent<ResultUI>().GetComponentsInChildren<AuthoredPanelMotion>())
                if (motion.name == "MvpText") motion.Play();
    }
}
