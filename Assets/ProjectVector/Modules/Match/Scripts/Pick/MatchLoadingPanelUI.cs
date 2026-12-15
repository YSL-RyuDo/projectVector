using UnityEngine;

[System.Serializable]
public class MatchLoadingCharacterViewData
{
    public int characterId;
    public string characterName;
    public Sprite characterSprite;
}

public class MatchLoadingPanelUI : MonoBehaviour
{
    [SerializeField] private GameObject rootPanel;

    [SerializeField] private MatchLoadingSlotUI[] attackSlots;
    [SerializeField] private MatchLoadingSlotUI[] defenseSlots;

    [Header("Character Table")]
    [SerializeField] private MatchLoadingCharacterViewData[] characterTable;

    [Header("Rank Table")]
    [SerializeField] private Sprite[] rankSprites;

    private MatchLoadingInfoData cachedData;
    public MatchLoadingPresentation presentation;

    private void Awake()
    {
        if (rootPanel == null)
            rootPanel = gameObject;
    }

    public void Show(MatchLoadingInfoData data)
    {
        cachedData = data; // 데이터 캐싱

        Debug.Log("[MATCH LOADING PANEL] Show called");

        if (rootPanel == null)
            rootPanel = gameObject;

        rootPanel.SetActive(true);
        gameObject.SetActive(true);
        if (presentation != null) presentation.Present(data, this);

        ClearAll();

        Debug.Log(
            $"[MATCH LOADING DATA] roomId={data.roomId}, " +
            $"attackCount={data.attackMembers.Count}, " +
            $"defenseCount={data.defenseMembers.Count}"
        );

        for (int i = 0; i < data.attackMembers.Count && i < attackSlots.Length; i++)
        {
            MatchLoadingMemberData member = data.attackMembers[i];
            ApplySlot(attackSlots[i], member, "ATTACK", i);
        }

        for (int i = 0; i < data.defenseMembers.Count && i < defenseSlots.Length; i++)
        {
            MatchLoadingMemberData member = data.defenseMembers[i];
            ApplySlot(defenseSlots[i], member, "DEFENSE", i);
        }
    }

    public void OnMatchStart()
    {
        Debug.Log("[MATCH LOADING PANEL] OnMatchStart ignored. Use SC_GAME_ALL_READY instead.");
    }

    private void ApplySlot(
    MatchLoadingSlotUI slot,
    MatchLoadingMemberData member,
    string teamName,
    int index)
    {
        if (slot == null)
        {
            Debug.LogError($"[MATCH SLOT ERROR] {teamName}[{index}] slot is null");
            return;
        }

        MatchLoadingCharacterViewData characterData = GetCharacterData(member.characterId);
        Sprite rankSprite = GetRankSprite(member.rankImageId);

        string characterName = "";
        Sprite characterSprite = null;

        if (characterData != null)
        {
            characterName = characterData.characterName;
            characterSprite = characterData.characterSprite;
        }

        Debug.Log(
            $"[MATCH SLOT] team={teamName}, index={index}, " +
            $"slot={slot.gameObject.name}, " +
            $"nickname={member.nickname}, " +
            $"characterId={member.characterId}, " +
            $"characterName={characterName}, " +
            $"characterSprite={(characterSprite != null ? characterSprite.name : "NULL")}, " +
            $"rankImageId={member.rankImageId}, " +
            $"rankSprite={(rankSprite != null ? rankSprite.name : "NULL")}"
        );

        slot.SetData(
            characterSprite,
            characterName,
            ClientMatchContext.Presentation.FreeForAll
                ? (member.playerId == NetworkManager.Instance?.MyPlayerId ? "[나] " : "[적] ") + member.nickname
                : member.nickname,
            rankSprite
        );
    }

    private void ClearAll()
    {
        if (attackSlots != null)
        {
            for (int i = 0; i < attackSlots.Length; i++)
            {
                if (attackSlots[i] != null)
                    attackSlots[i].Clear();
            }
        }

        if (defenseSlots != null)
        {
            for (int i = 0; i < defenseSlots.Length; i++)
            {
                if (defenseSlots[i] != null)
                    defenseSlots[i].Clear();
            }
        }
    }

    public string CharacterName(int id)
    {
        if (id < 0 || characterTable == null) return "";
        foreach (var entry in characterTable)
            if (entry != null && entry.characterId == id) return entry.characterName ?? "";
        return "";
    }

    private MatchLoadingCharacterViewData GetCharacterData(int characterId)
    {
        if (characterTable == null)
            return null;

        for (int i = 0; i < characterTable.Length; i++)
        {
            MatchLoadingCharacterViewData data = characterTable[i];

            if (data == null)
                continue;

            if (data.characterId == characterId)
                return data;
        }

        Debug.LogError($"[MATCH CHARACTER TABLE ERROR] characterId={characterId} not found");
        return null;
    }

    private Sprite GetRankSprite(int rankImageId)
    {
        if (rankSprites == null)
            return null;

        if (rankImageId < 0 || rankImageId >= rankSprites.Length)
        {
            Debug.LogWarning($"[MATCH RANK TABLE WARNING] invalid rankImageId={rankImageId}");
            return null;
        }

        return rankSprites[rankImageId];
    }

    public void Hide()
    {
        if (rootPanel != null)
            rootPanel.SetActive(false);
        else
            gameObject.SetActive(false);
    }
}
