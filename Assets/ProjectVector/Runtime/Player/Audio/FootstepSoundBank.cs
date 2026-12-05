using System;
using UnityEngine;

public enum FootstepSurfaceKind { Stone, Metal, Wood, Grass, Sand }
[CreateAssetMenu(menuName="Project Vector/Footstep sound bank")]
public sealed class FootstepSoundBank : ScriptableObject
{
    public AudioClip[] stone, metal, wood, grass, sand;
    public AudioClip[] Clips(FootstepSurfaceKind kind) => kind switch {
        FootstepSurfaceKind.Metal => metal, FootstepSurfaceKind.Wood => wood,
        FootstepSurfaceKind.Grass => grass, FootstepSurfaceKind.Sand => sand, _ => stone };
    public static FootstepSurfaceKind Classify(string material)
    {
        string name = (material ?? "").ToLowerInvariant();
        if (name.Contains("metal") || name.Contains("steel") || name.Contains("scaffold")) return FootstepSurfaceKind.Metal;
        if (name.Contains("wood") || name.Contains("plank")) return FootstepSurfaceKind.Wood;
        if (name.Contains("grass") || name.Contains("foliage")) return FootstepSurfaceKind.Grass;
        if (name.Contains("sand") || name.Contains("desert")) return FootstepSurfaceKind.Sand;
        return FootstepSurfaceKind.Stone;
    }
}
