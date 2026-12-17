using System.Collections.Generic;

public class MatchResultMemberData
{
    public MatchAppearanceData appearance;
    public byte outfitStyle;
    public uint playerId;
    public byte team;
    public byte slotIndex;
    public int characterId;
    public string nickname;

    public int kills;
    public int deaths;
    public int assists;

    public int firstHalfKills;
    public int firstHalfDeaths;
    public int firstHalfAssists;

    public int secondHalfKills;
    public int secondHalfDeaths;
    public int secondHalfAssists;

    public int overtimeKills;
    public int overtimeDeaths;
    public int overtimeAssists;

    public bool isMvp;
    public int freeCurrencyReward;
    public int victoryCurrencyReward;
    public int rankPointDelta;
    public int rankPointsBefore;
    public int rankPointsAfter;
    public int rankTierIdBefore;
    public int rankTierIdAfter;
    public ushort rankExpectedWinRatePermille;
    public byte rankModifierFlags;
    public int totalFreeCurrency;
    public int totalVictoryCurrency;
}

public class MatchAppearanceData
{
    public int playerIconId; // One selected ID: PlayerIcon/N and IconCard/iconN_card.
    public int logoBorderId;
    public int rankImageId;
    public int level;
    public ChipCraftPresetData preset;
}

public static class MatchResultCache
{
    public static string mapName;
    public static byte winnerTeam;
    public static byte scoreA;
    public static byte scoreB;
    public static byte matchType;

    public static readonly List<MatchResultMemberData> members = new();
    public static int freeCurrencyReward;
    public static int victoryCurrencyReward;
    public static int rankPointDelta;
    public static int rankPointsBefore;
    public static int rankPointsAfter;
    public static int rankTierIdBefore;
    public static int rankTierIdAfter;
    public static ushort rankExpectedWinRatePermille;
    public static byte rankModifierFlags;
    public static int totalFreeCurrency;
    public static int totalVictoryCurrency;

    public static bool hasExperience;
    public static int experienceReward, accountLevel, currentExp, requiredExp;
    public static string ExperienceLevelText(int fallbackLevel) => hasExperience
        ? $"Lv.{accountLevel}  ·  EXP +{experienceReward:N0}"
        : $"Lv.{fallbackLevel}";

    public static bool IsDeathmatch => matchType == 3;
    public static int LeadingKills { get { int best=0;foreach(var p in members)best=System.Math.Max(best,p.kills);return best; } }
    public static bool IsWinner(MatchResultMemberData p) => p!=null && (IsDeathmatch?p.kills==LeadingKills:p.team==winnerTeam && scoreA!=scoreB);
    public static string DeathmatchOutcome(uint playerId)
    {
        var me=members.Find(p=>p.playerId==playerId);
        if(!IsWinner(me))return "경기 종료";
        return members.FindAll(IsWinner).Count>1?"공동 우승":"우승";
    }

    public static void Clear()
    {
        hasExperience = false;
        experienceReward = accountLevel = currentExp = requiredExp = 0;
        mapName = null;
        winnerTeam = 0;
        scoreA = 0;
        scoreB = 0;
        matchType = 0;
        freeCurrencyReward = 0;
        victoryCurrencyReward = 0;
        rankPointDelta = 0;
        rankPointsBefore = 0;
        rankPointsAfter = 0;
        rankTierIdBefore = 0;
        rankTierIdAfter = 0;
        rankExpectedWinRatePermille = 0;
        rankModifierFlags = 0;
        totalFreeCurrency = 0;
        totalVictoryCurrency = 0;
        members.Clear();
    }
}

// EXP1 is appended after all six legacy result slots, regardless of memberCount.
// The trailer travels with result 133, including its existing reconnect journal.
public static class MatchResultExperience
{
    public const int TrailerOffset = 5 + 6 * 118;
    public const uint Tag = 0x31505845;
    public static bool Apply(byte[] body, uint localPlayerId)
    {
        if (body == null || body.Length < TrailerOffset + 124 || body[4] > 6 ||
            System.BitConverter.ToUInt32(body, TrailerOffset) != Tag) return false;
        for (int i = 0; i < body[4]; ++i)
        {
            int at = TrailerOffset + 4 + i * 20;
            uint id = System.BitConverter.ToUInt32(body, at);
            if (id != localPlayerId) continue;
            // Never show another participant's reward after reordered/invalid data.
            if (id != System.BitConverter.ToUInt32(body, 5 + i * 118)) return false;
            int award = System.BitConverter.ToInt32(body, at + 4);
            int level = System.BitConverter.ToInt32(body, at + 8);
            int current = System.BitConverter.ToInt32(body, at + 12);
            int required = System.BitConverter.ToInt32(body, at + 16);
            if (award < 0 || level < 1 || current < 0 || required < 1 || current >= required) return false;
            MatchResultCache.hasExperience = true;
            MatchResultCache.experienceReward = award;
            MatchResultCache.accountLevel = level;
            MatchResultCache.currentExp = current;
            MatchResultCache.requiredExp = required;
            return true;
        }
        return false; // Observer/legacy server: no account reward presentation.
    }
}
