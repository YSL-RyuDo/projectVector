using UnityEngine;

// One catalog for the lobby, ready room, profile editor and match results.
public sealed class ProfileArt : ScriptableObject
{
    [SerializeField] Sprite[] cards, icons, chips;
    static ProfileArt instance;
    static ProfileArt Art => instance ? instance : instance = Resources.Load<ProfileArt>("ProfileArt");
    public static Sprite Card(int id) => Art.cards[Mathf.Clamp(id, 0, 3)];
    public static Sprite Icon(int id) => Art.icons[Mathf.Clamp(id, 0, 3)];
    public static Sprite Chip(int id) => Art.chips[Mathf.Clamp(id, 0, 4)];
    public static readonly string[] Ranks = { "브론즈", "실버", "골드", "플래티넘", "다이아몬드", "마스터" };
}
