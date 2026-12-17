#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class StageAuthoring
{
    public static void BindShopSounds(GachaManager draw)
    {
        draw.gradeChimes = new[]{Clip("Seal"),Clip("Latch"),Clip("Catch")};
        draw.inspect = Clip("Inspect");
        draw.transit = Clip("Transit");
        draw.intake = Clip("Intake");
        draw.rareReveal = Clip("Reveal");
        EditorUtility.SetDirty(draw);
    }

    public static void SaveRewardAudio()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        Save("Lobby/Scenes/Lobby",()=>BindShopSounds(
            Object.FindFirstObjectByType<VectorShopPanel>(FindObjectsInactive.Include).sequence));
        Save("Match/Scenes/Game_TestVersion",()=>
        {
            var cues = Object.FindFirstObjectByType<CombatMoments>(FindObjectsInactive.Include);
            cues.ace = Clip("Ace");
            EditorUtility.SetDirty(cues);
        });
        Save("Results/Scenes/Result",()=>
        {
            var award = Object.FindFirstObjectByType<ResultVictorySequence>(FindObjectsInactive.Include).award;
            award.clip = Clip("Star");
            award.volume = .52f;
            EditorUtility.SetDirty(award);
        });
    }
}
#endif
