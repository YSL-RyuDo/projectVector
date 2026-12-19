using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Data binding only. Every graphic, slot, button and position is saved in the scene.
// These seasonal milestones are read-only views of server totals, not claimable rewards.
public sealed class CareerTabsPresentation : MonoBehaviour
{
    [Serializable] public sealed class Milestone
    {
        public string title, description;
        public int metric, target;
        public Button button;
        public Image icon, progress, medalEdge;
        public CareerMedal badge;
        public TMP_Text status;
    }
    [Serializable] public sealed class RankingRow
    {
        public Image surface, tier;
        public TMP_Text rate;
    }
    [Serializable] public sealed class MatchCard
    {
        public Image surface, artwork, accent;
        public TMP_Text summary;
    }
    [Serializable] public sealed class InventorySlot
    {
        public Transform root;
        public Image surface, icon;
        public TMP_Text quantity, fallback;
    }
    public Color ink = new Color32(39, 41, 45, 255), accent = new Color32(21, 126, 158, 255);
    public Sprite[] portraits, tiers;
    public RankingRow[] rankingRows;
    public TMP_Text rankingCount, rankingEmpty, ownRank;
    public MatchCard[] matchCards;
    public Image matchArtwork;
    public TMP_Text matchResult, matchDate, historyEmpty;
    public Sprite desertArtwork, cityArtwork, constructionArtwork, testArtwork;
    public TMP_Text friendlyCaption, opponentCaption, scoreGuide;
    public TMP_Text[] teamComparisons;
    public Image[] teamShares;
    public GameObject comparisonPanel;
    public Button rankedTab, accountTab;
    public TMP_Text achievementNotice;
    public Sprite[] accountIcons;
    bool account;
    readonly int[] shown = new int[8];
    readonly List<int> filtered = new();
    public Button previousBadges, nextBadges;
    public TMP_Text badgePage;
    int pageIndex;
    Sprite[] seasonIcons;

    // Matches the optional account section of SC_CareerOverview.
    static readonly (string title, string description, int target)[] lifetime = {
        ("첫 출전", "공개 경기 1회 완료", 1),
        ("승리의 주역", "일반전 10승 달성", 10),
        ("백 번째 처치", "누적 100회 처치", 100),
        ("팀의 조력자", "도움 50회 기록", 50),
        ("작전 개시", "스파이크 10회 설치", 10),
        ("상황 종료", "스파이크 5회 해제", 5),
        ("정밀 사격", "헤드샷으로 30회 처치", 30),
        ("개인전 도전자", "데스매치 5회 완료", 5)
    };
    public Transform inventoryGrid;
    public InventorySlot[] inventorySlots;
    public Button[] inventorySortButtons;
    public Image inventoryPreview, inventoryFallback;
    public TMP_Text inventoryCount, inventoryHint, inventoryMeta, inventoryEmpty;
    public Sprite starterBadge;
    public Milestone[] milestones;
    public TMP_Text milestoneSeason, milestoneSummary, milestoneTitle, milestoneDescription, milestoneValue, milestoneState;
    public Image milestoneIcon, milestoneProgress, detailMedal;
    public Button[] milestoneFilters;
    CareerOverviewData overview;
    CareerPanelController controller;
    int selectedMilestone, milestoneFilter;
    public CareerMedal detailBadge;
    public CareerInsights insights;
    bool bound;

    public void Bind(CareerPanelController owner)
    {
        controller = owner;
        if (bound) return;
        bound = true;
        insights?.Bind();
        previousBadges?.onClick.AddListener(() => ChangePage(-1));
        nextBadges?.onClick.AddListener(() => ChangePage(1));
        seasonIcons = milestones.Select(m => m.icon.sprite).ToArray();
        rankedTab?.onClick.AddListener(() => SwitchTrack(false));
        accountTab?.onClick.AddListener(() => SwitchTrack(true));
        for (int i = 0; i < milestones.Length; ++i)
        {
            int index = i; milestones[i].button.onClick.AddListener(() => SelectMilestone(index));
        }
        for (int i = 0; i < milestoneFilters.Length; ++i)
        {
            int index = i; milestoneFilters[i].onClick.AddListener(() => FilterMilestones(index));
        }
        for (int i = 0; i < inventorySortButtons.Length; ++i)
        {
            int index = i; inventorySortButtons[i].onClick.AddListener(() => controller.SortCareerInventory(index));
        }
    }

    public void Clear()
    {
        insights?.SetTotals(null);
        insights?.ShowMatch(null);
        overview = null;
        account = false;
        pageIndex = selectedMilestone = milestoneFilter = 0;
        milestoneSeason.text = "시즌 기록 불러오는 중";
        milestoneSummary.text = "기록을 불러오면 진행도가 표시됩니다.";
        rankingCount.text = "랭킹 불러오는 중";
        rankingEmpty.gameObject.SetActive(true); rankingEmpty.text = "랭킹을 불러오는 중입니다.";
        ownRank.text = "내 순위는 현재 목록에 표시되면 강조됩니다.";
        RefreshMilestones();
    }

    public void ApplyOverview(CareerOverviewData data)
    {
        overview = data;
        insights?.SetTotals(data.combatByCharacter);
        if (data.accountAchievements?.Length != lifetime.Length) account = false;
        RefreshMilestones();
    }
    void SwitchTrack(bool allTime)
    {
        if (allTime && overview?.accountAchievements?.Length != lifetime.Length) return;
        account = allTime;
        pageIndex = selectedMilestone = milestoneFilter = 0;
        RefreshMilestones();
    }
    int Value(int metric)
    {
        if (overview == null) return 0;
        return Math.Max(0, metric switch { 0 => overview.rankedMatches, 1 => overview.wins, 2 => overview.kills,
            3 => overview.totalDamage, 4 => overview.mvpCount, _ => overview.roundsPlayed });
    }
    public void FilterMilestones(int filter)
    {
        pageIndex = 0;
        milestoneFilter = Mathf.Clamp(filter, 0, 2);
        RefreshMilestones();
    }
    void ChangePage(int direction)
    {
        pageIndex += direction;
        selectedMilestone = -1;
        RefreshMilestones();
    }

    // Each track keeps its original eight entries first. Further pages reuse their
    // server counters. Character challenges require the optional combat totals.
    static readonly (string title,int metric,int target)[] seasonal = {
        ("출발선",0,1), ("십전의 경험",0,10), ("승리의 감각",1,5), ("승리의 행진",1,10),
        ("첫 교전",2,1), ("돌파구",2,25), ("전투의 열기",3,10000), ("첫 MVP",4,1),
        ("전장 단골",0,50), ("백전노장",0,100), ("승부사",1,35), ("승리의 상징",1,50),
        ("전선 돌파",2,250), ("천 번의 처치",2,1000), ("집중 포화",3,50000), ("해결사",4,5),
        ("첫 라운드",5,1), ("전술 입문",5,50), ("전술 숙련",5,250), ("전술의 달인",5,1000),
        ("베테랑",0,200), ("백승의 기록",1,100), ("화력의 정점",3,250000), ("시즌의 주역",4,25)
    };
    static readonly (string title,int metric,int target)[] publicGames = {
        ("작전 적응",0,10), ("승리의 시작",1,1), ("첫 처치",2,1), ("첫 도움",3,1),
        ("첫 설치",4,1), ("첫 해제",5,1), ("첫 헤드샷",6,1), ("개인전 입문",7,1),
        ("작전 전문가",0,100), ("불패의 의지",1,50), ("천 번째 처치",2,1000), ("든든한 지원",3,250),
        ("거점 장악",4,50), ("위기 탈출",5,30), ("흔들림 없이",6,200), ("개인전 숙련",7,50)
    };
    static readonly string[] rankedGoals = { "경기 참여", "승리", "처치", "피해량", "MVP", "라운드 참여" };
    static readonly string[] publicGoals = { "경기 완료", "일반전 승리", "처치", "도움", "스파이크 설치", "스파이크 해제", "헤드샷 처치", "데스매치 완료" };
    static readonly string[] heroes = OutfitPalette.Heroes;
    static readonly (string title, string metric, int target, int icon)[] mastery = {
        ("출전","경기 완료",5,0), ("돌파","처치",50,2), ("지원","도움",20,3),
        ("화력","피해량",10000,6), ("기술","스킬 점수",1000,4), ("MVP","MVP",3,7)
    };
    int BadgeCount => account ? (overview?.combatByCharacter?.Length == heroes.Length ? 48 : 24) : 32;
    static readonly int[] rankedIcons = {0,2,4,6,7,1};
    int Icon(int id) => id < 8 ? id : !account ? rankedIcons[seasonal[id-8].metric]
        : id < 24 ? publicGames[id-8].metric : mastery[(id-24)/4].icon;
    int Progress(int id)
    {
        if (overview == null) return 0;
        if (!account) return Value(id < 8 ? milestones[id].metric : seasonal[id-8].metric);
        if (id < 24) return Math.Max(0,overview.accountAchievements[Icon(id)]);
        var row = overview.combatByCharacter[(id-24)%4];
        if (row == null) return 0;
        return ((id-24)/4) switch { 0=>row.matches, 1=>row.kills, 2=>row.assists, 3=>row.damage, 4=>row.skill, _=>row.mvp };
    }
    int Target(int id) => id < 8 ? (account ? lifetime[id].target : milestones[id].target)
        : !account ? seasonal[id-8].target : id < 24 ? publicGames[id-8].target : mastery[(id-24)/4].target;
    string Title(int id) => id < 8 ? (account ? lifetime[id].title : milestones[id].title)
        : !account ? seasonal[id-8].title : id < 24 ? publicGames[id-8].title : $"{heroes[id%4]} · {mastery[(id-24)/4].title}";
    string Goal(int id)
    {
        if (id < 8) return account ? lifetime[id].description : milestones[id].description;
        if (!account) return $"랭크 {rankedGoals[seasonal[id-8].metric]} {Target(id):N0} 달성";
        if (id < 24) return $"{publicGoals[Icon(id)]} {Target(id):N0}회 달성";
        return $"{heroes[id%4]} · 누적 {mastery[(id-24)/4].metric} {Target(id):N0} 달성";
    }
    void RefreshMilestones()
    {
        if (accountTab != null)
        {
            accountTab.interactable = overview?.accountAchievements?.Length == lifetime.Length;
            accountTab.image.color = account ? accent : ink;
            rankedTab.image.color = account ? ink : accent;
            achievementNotice.text = account ? "일반전 · 랭크전 · 데스매치 누적 기록  /  사용자 지정 경기 제외" :
                "랭크 시즌이 바뀌면 시즌 업적 진행도도 새로 시작합니다.";
        }
        filtered.Clear();
        int earned = 0;
        for (int id = 0; id < BadgeCount; ++id)
        {
            bool complete = overview != null && Progress(id) >= Target(id);
            if (complete) ++earned;
            if (milestoneFilter == 1 && complete || milestoneFilter == 2 && !complete) continue;
            filtered.Add(id);
        }
        int pages = Math.Max(1,(filtered.Count + shown.Length - 1)/shown.Length);
        pageIndex = Mathf.Clamp(pageIndex,0,pages-1);
        int start = pageIndex * shown.Length;
        int count = Math.Min(shown.Length,filtered.Count-start);
        Array.Fill(shown,-1);
        filtered.CopyTo(start,shown,0,count);
        if (badgePage) badgePage.text = $"{pageIndex+1} / {pages}";
        if (previousBadges) previousBadges.interactable = pageIndex > 0;
        if (nextBadges) nextBadges.interactable = pageIndex+1 < pages;
        if (overview != null)
        {
            milestoneSeason.text = account ? "계정 누적 업적" : $"{overview.seasonName} · 랭크 업적";
            milestoneSummary.text = $"달성 {earned} / {BadgeCount}";
        }
        for (int i = 0; i < milestones.Length; ++i)
        {
            var m = milestones[i];
            m.button.gameObject.SetActive(i < count);
            if (i >= count) { shown[i] = -1; continue; }
            int id = shown[i], value = Progress(id), target = Target(id);
            bool complete = overview != null && value >= target;
            m.button.transform.Find("Title").GetComponent<TMP_Text>().text = Title(id);
            if (seasonIcons != null) m.icon.sprite = account ? accountIcons[Icon(id)] : seasonIcons[Icon(id)];
            m.progress.fillAmount = overview == null ? 0 : Mathf.Clamp01((float)value / target);
            m.status.text = overview == null ? "—" : complete ? "달성" : $"{value:N0} / {target:N0}";
            m.status.color = complete ? accent : ink;
            m.badge?.Display(Icon(id), account, complete, id/8, account && id>=24 ? id%4 : -1);
            if (m.medalEdge != null) m.medalEdge.color = complete ? new Color32(222,161,56,255) : new Color32(94,129,157,255);
        }
        for (int i = 0; i < milestoneFilters.Length; ++i) milestoneFilters[i].image.color = i == milestoneFilter ? accent : ink;
        if (count == 0) { ShowMilestoneEmpty(); return; }
        SelectMilestone(Math.Max(0, Array.IndexOf(shown, selectedMilestone)));
    }
    void ShowMilestoneEmpty()
    {
        if (detailBadge != null) detailBadge.gameObject.SetActive(false);
        if (detailMedal != null) detailMedal.gameObject.SetActive(false);
        milestoneTitle.text = "표시할 업적이 없습니다"; milestoneDescription.text = "다른 필터를 선택해 주세요.";
        milestoneValue.text = "—"; milestoneState.text = ""; milestoneIcon.enabled = false; milestoneProgress.fillAmount = 0;
    }
    public void SelectMilestone(int index)
    {
        if (index < 0 || index >= milestones.Length) return;
        int id = shown[index];
        if (id < 0) return;
        selectedMilestone = id;
        int value = Progress(id), target = Target(id);
        milestoneTitle.text = Title(id);
        milestoneDescription.text = Goal(id)
            + (account ? "\n\n시즌이 바뀌어도 기록이 유지됩니다." : "\n\n현재 시즌의 랭크 경기 기록으로 계산됩니다.");
        if (detailBadge != null) detailBadge.Display(Icon(id), account, overview != null && value >= target, id/8, account && id>=24 ? id%4 : -1);
        else if (detailMedal != null)
        {
            detailMedal.gameObject.SetActive(true);
            detailMedal.color = milestones[index].medalEdge.color;
        }
        milestoneIcon.sprite = milestones[index].icon.sprite; milestoneIcon.enabled = true;
        milestoneValue.text = overview == null ? "—" : $"{value:N0} <size=24>/ {target:N0}</size>";
        milestoneProgress.fillAmount = overview == null ? 0 : Mathf.Clamp01((float)value / target);
        milestoneState.text = overview == null ? "기록 불러오는 중" : value >= target ? "달성 완료" : $"목표까지 {target - value:N0}";
        for (int i = 0; i < milestones.Length; ++i)
            milestones[i].button.image.color = i == index ? new Color32(255, 255, 255, 230) : new Color32(222, 224, 223, 170);
    }

    public void ApplyRanking(CareerRankingPageData page, string myUserId)
    {
        var entries = page.entries ?? new List<CareerRankingEntryData>();
        rankingCount.text = $"{(page.rankingType == 0 ? "시즌 랭크" : "캐릭터 활약")} · {Math.Max(0, page.totalEntries):N0}명";
        rankingEmpty.gameObject.SetActive(entries.Count == 0); rankingEmpty.text = "조건에 맞는 플레이어가 없습니다.";
        var mine = entries.FirstOrDefault(e => !string.IsNullOrEmpty(myUserId) && e.userId == myUserId);
        ownRank.text = mine == null ? "현재 페이지에 내 순위가 없습니다." : $"내 순위  {mine.position:N0}위    ·    {mine.nickname}    ·    {mine.wins:N0}승";
        for (int i = 0; i < rankingRows.Length; ++i)
        {
            var row = rankingRows[i]; bool has = i < entries.Count;
            row.tier.enabled = has && page.rankingType == 0 && entries[i].rankImageId >= 0 && entries[i].rankImageId < tiers.Length;
            if (!has) continue;
            var e = entries[i]; if (row.tier.enabled) row.tier.sprite = tiers[e.rankImageId];
            row.rate.text = e.rankedMatches > 0 ? $"{Mathf.Clamp01((float)e.wins / e.rankedMatches) * 100:F0}%" : "—";
            row.surface.color = e == mine ? new Color32(177, 28, 61, 48) : i % 2 == 0 ? new Color32(255, 255, 255, 155) : new Color32(192, 195, 196, 140);
        }
    }

    public static string Outcome(CareerMatchData match)
    {
        if(!match.isDeathmatch)return match.winnerTeam>1?"무승부":match.winnerTeam==match.myTeam?"승리":"패배";
        var me=match.players?.Find(p=>p.userId==NetworkManager.Instance?.MyUserId);
        if(me==null)return "경기 종료";
        int best=match.players.Max(p=>p.kills);
        if(me.kills!=best)return "경기 종료";
        return match.players.Count(p=>p.kills==best)>1?"공동 우승":"우승";
    }
    static string Date(long unix)
    {
        if (unix <= 0) return "날짜 정보 없음";
        try { return DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString("yyyy.MM.dd  HH:mm"); }
        catch (ArgumentOutOfRangeException) { return "날짜 정보 없음"; }
    }
    Sprite MapArt(string name) => name?.Trim().ToLowerInvariant() switch
    {
        "desert" => desertArtwork, "city" => cityArtwork, "construction" => constructionArtwork,
        "testmap" => testArtwork, _ => null
    };
    Color ResultColor(CareerMatchData match) => Outcome(match) switch
    {
        "승리" or "우승" or "공동 우승" => new Color32(55, 101, 88, 255),
        "패배" => accent, _ => ink
    };
    public void ApplyHistory(List<CareerMatchData> matches)
    {
        int count = matches?.Count ?? 0;
        if (count == 0) insights?.ShowMatch(null);
        historyEmpty.gameObject.SetActive(count == 0);
        if (scoreGuide != null) scoreGuide.gameObject.SetActive(count > 0);
        if (count == 0 && comparisonPanel != null) comparisonPanel.SetActive(false);
        for (int i = 0; i < matchCards.Length; ++i)
        {
            if (i >= count) continue;
            var m = matches[i]; var card = matchCards[i];
            card.artwork.sprite = MapArt(m.mapName); card.artwork.enabled = card.artwork.sprite != null;
            card.summary.text = m.isDeathmatch ? $"데스매치 · {m.durationSeconds/60:D2}:{m.durationSeconds%60:D2}\n<size=17>{Date(m.startedAtUnix)}</size>" : $"{(m.myTeam == 0 ? m.scoreA : m.scoreB)} : {(m.myTeam == 0 ? m.scoreB : m.scoreA)}   ·   {m.durationSeconds / 60:D2}:{m.durationSeconds % 60:D2}\n<size=17>{Date(m.startedAtUnix)}</size>";
            card.accent.color = ResultColor(m);
        }
        if (count == 0)
        {
            matchArtwork.enabled = false; matchResult.text = "경기 기록 없음"; matchDate.text = "경기를 완료하면 전적을 확인할 수 있습니다.";
        }
    }
    public void SelectMatch(CareerMatchData match, int index, List<Transform> friendly, List<Transform> opponents, List<CareerMatchPlayerData> friendlyPlayers, List<CareerMatchPlayerData> enemyPlayers)
    {
        insights?.ShowMatch(match);
        matchResult.text = match.isDeathmatch ? $"데스매치 · {Outcome(match)}" : $"{Outcome(match)}   {(match.myTeam == 0 ? match.scoreA : match.scoreB)} : {(match.myTeam == 0 ? match.scoreB : match.scoreA)}";
        matchResult.color = ResultColor(match);
        matchDate.text = Date(match.startedAtUnix);
        matchArtwork.sprite = MapArt(match.mapName); matchArtwork.enabled = matchArtwork.sprite != null;
        for (int i = 0; i < matchCards.Length; ++i) matchCards[i].surface.color = i == index ? Color.white : new Color32(209, 212, 211, 230);
        if (scoreGuide != null)
        {
            friendlyCaption.text = match.isDeathmatch ? "개인전" : "우리 팀";
            opponentCaption.text = match.isDeathmatch ? "" : "상대 팀";
            scoreGuide.text = match.isDeathmatch ? "개인전에서는 스킬을 사용할 수 없습니다." :
                "공격   일반 피해 + 처치 × 100      스킬   스킬 피해 + 사용 × 20 + 궁극기 × 50      협력   도움 × 50 + 설치·해제 × 100";
        }
        if (comparisonPanel != null)
        {
            comparisonPanel.SetActive(true);
            if (match.isDeathmatch)
            {
                var all = match.players;
                int bestKills = all?.Count > 0 ? all.Max(p => p.kills) : 0;
                int bestDamage = all?.Count > 0 ? all.Max(p => p.damage) : 0;
                int bestAssists = all?.Count > 0 ? all.Max(p => p.assists) : 0;
                teamComparisons[0].text = $"최다 처치   {bestKills}";
                teamComparisons[1].text = $"최고 피해량   {bestDamage:N0}";
                teamComparisons[2].text = $"최다 도움   {bestAssists}";
                foreach (var bar in teamShares) bar.transform.parent.gameObject.SetActive(false);
            }
            else
            {
                Compare(0, "공격", friendlyPlayers.Sum(p => p.attackScore), enemyPlayers.Sum(p => p.attackScore));
                Compare(1, "스킬", friendlyPlayers.Sum(p => p.skillScore), enemyPlayers.Sum(p => p.skillScore));
                Compare(2, "협력", friendlyPlayers.Sum(p => p.teamworkScore), enemyPlayers.Sum(p => p.teamworkScore));
            }
        }
        BindPortraits(friendly, friendlyPlayers, match.isDeathmatch ? ink : new Color32(83,127,111,255));
        BindPortraits(opponents, enemyPlayers, match.isDeathmatch ? ink : accent);
    }
    void Compare(int i, string category, int ours, int theirs)
    {
        teamComparisons[i].text = $"<color=#245C56>{ours:N0}</color>     {category}     <color=#A11E42>{theirs:N0}</color>";
        var bar = teamShares[i];
        bar.transform.parent.gameObject.SetActive(ours + theirs > 0);
        bar.fillAmount = ours + theirs > 0 ? ours / (float)(ours + theirs) : 0f;
    }
    void BindPortraits(List<Transform> rows, List<CareerMatchPlayerData> players, Color stripe)
    {
        for (int i = 0; i < rows.Count && i < (players?.Count ?? 0); ++i)
        {
            var marker = rows[i].Find("TeamStripe");
            if (marker != null) marker.GetComponent<Image>().color = stripe;
            var image = rows[i].Find("Image").GetComponent<Image>(); int id = players[i].characterId;
            image.enabled = id >= 0 && id < portraits.Length; image.sprite = image.enabled ? portraits[id] : null;
        }
    }

    Sprite InventoryArt(CareerInventoryEntryData item) => item is CareerPanelController.CollectionEntry entry ? entry.art : item.iconId == 0 ? starterBadge : null;
    public void ApplyInventory(List<CareerInventoryEntryData> items, int sort, int offset = 0)
    {
        inventoryCount.text = $"보유 {items.Count:N0}종";
        inventoryEmpty.gameObject.SetActive(items.Count == 0);
        for (int i = 0; i < inventorySortButtons.Length; ++i) inventorySortButtons[i].image.color = i == sort ? accent : ink;
        for (int i = 0; i < inventorySlots.Length; ++i)
        {
            bool has = offset + i < items.Count; var slot = inventorySlots[i]; slot.root.gameObject.SetActive(has);
            if (!has) continue;
            var entry = items[offset + i];
            slot.icon.sprite = InventoryArt(entry); slot.icon.enabled = slot.icon.sprite != null;
            slot.fallback.text = slot.icon.enabled ? "" : entry.itemName;
            slot.quantity.text = $"×{entry.quantity:N0}";
        }
        if (items.Count == 0)
        {
            inventoryPreview.enabled = false; inventoryFallback.enabled = false;
            inventoryHint.text = "보유 아이템 없음"; inventoryMeta.text = "";
        }
    }
    public void SelectInventory(CareerInventoryEntryData item, int index)
    {
        inventoryPreview.sprite = InventoryArt(item); inventoryPreview.enabled = inventoryPreview.sprite != null;
        inventoryFallback.enabled = false;
        inventoryHint.text = inventoryPreview.enabled
            ? item.itemId == 1 && item.itemName == "Career Starter Badge" ? "커리어 시작 배지" : item.itemName
            : "미리보기 이미지 없음";
        inventoryMeta.text = item is CareerPanelController.CollectionEntry ? "프로필  /  칩 크래프트" : $"보유 수량    {item.quantity:N0}\n\n획득일    {Date(item.acquiredAtUnix)}";
        for (int i = 0; i < inventorySlots.Length; ++i)
            inventorySlots[i].surface.color = i == index ? new Color32(21, 126, 158, 255) : ink;
    }
}
