// One presentation policy; authoritative match/life state remains ClientMatchState.
public sealed class MatchPresentationPolicy
{
    public static readonly MatchPresentationPolicy Teams = new(false);
    public static readonly MatchPresentationPolicy Deathmatch = new(true);
    public static MatchPresentationPolicy For(bool deathmatch) => deathmatch ? Deathmatch : Teams;
    public static MatchPresentationPolicy Resolve(ClientMatchState state, byte pendingMode, bool inMatch) =>
        For(state.IsDeathmatch || (state.MatchId == 0 && inMatch && pendingMode == 3));
    MatchPresentationPolicy(bool freeForAll) { FreeForAll = freeForAll; }
    public bool FreeForAll { get; }
    public bool ShowTeams => !FreeForAll;
    public bool TeamVoice => !FreeForAll;
    public bool SkipCharacterPick => FreeForAll;
    public bool ShowTeamEquipment => !FreeForAll;
    public int ParticipantCount => 6;
    public string ModeLabel => FreeForAll ? "데스매치 / 6인 개인전" : "3 대 3";
    public string Role(bool self, bool attack) => FreeForAll ? (self ? "나" : "적") : (attack ? "선 공격" : "선 수비");
    public bool CanOpenStore(ClientMatchState state, bool legacyBuyPhase, bool reconnecting) =>
        FreeForAll ? !reconnecting && state.CanSelectDeathmatchWeapon : legacyBuyPhase;
}
