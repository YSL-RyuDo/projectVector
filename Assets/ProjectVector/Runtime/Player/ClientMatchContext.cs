using UnityEngine;
using UnityEngine.SceneManagement;

// 입력 처리와 미리 작성된 상점 UI가 같은 클라이언트 경기 상태를 공유한다.
public static class ClientMatchContext
{
    // Set only by the server's private-room pick snapshot, never by an absent player body.
    public static bool IsObserver { get; internal set; }
    public static bool VoiceBlocked => IsObserver || (NetworkManager.Instance && NetworkManager.Instance.ObserverSeat);
    public static ClientMatchState State { get; } = new ClientMatchState();
    public static MatchPresentationPolicy Presentation => MatchPresentationPolicy.Resolve(State,
        NetworkManager.Instance != null ? NetworkManager.Instance.LastMatchmakingMode : (byte)0,
        SceneNavigation.Current == ProjectVector.Core.ProjectScene.Match);

    public static bool AreTeammates(PlayerIdentity a,PlayerIdentity b) => a && b &&
        (a.PlayerId==b.PlayerId || (!State.IsDeathmatch && a.Team==b.Team));

    public static bool CanOpenStore(bool legacyBuyPhase)
    {
        var net = NetworkManager.Instance;
        return !IsObserver && Presentation.CanOpenStore(State, legacyBuyPhase, net != null && net.ReconnectBusy);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        // 도메인 리로드를 끈 상태로 Play에 진입해도 이전 경기 상태를 초기화한다.
        IsObserver = false;
        State.Reset();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 데스매치도 기존 경기 씬인 Game_TestVersion에서 상태를 유지한다.
        // 맵 추가 로드는 유지하고, 그 외 단일 씬으로 이동할 때는 초기화한다.
        if (mode == LoadSceneMode.Single && scene.name != "Game_TestVersion") { State.Reset(); IsObserver = false; }
    }
}
