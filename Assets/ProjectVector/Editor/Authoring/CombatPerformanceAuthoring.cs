#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CombatPerformanceAuthoring
{
    public static void VerifyAndBuildPlaytest()
    {
        CombatPerformanceVerification.Run();
        SceneLifecycleVerification.RunAll();
        DeathmatchIntegrationVerification.Run();
        DeathmatchIntegrationVerification.BuildPlaytest();
    }
    internal static void AuthorFootsteps()
    {
        const string directory = "Assets/ProjectVector/Shared/Audio/Resources";
        const string path = directory + "/VectorFootsteps.asset";
        var bank = AssetDatabase.LoadAssetAtPath<FootstepSoundBank>(path);
        if (!bank) { bank = ScriptableObject.CreateInstance<FootstepSoundBank>(); AssetDatabase.CreateAsset(bank,path); }
        AudioClip[] Clips(string kind) => Enumerable.Range(1,kind=="Stone" || kind=="Sand" ? 6 : 5).Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/ProjectVector/Shared/Audio/Footsteps/{kind}{i}.wav")).ToArray();
        bank.stone=Clips("Stone");bank.metal=Clips("Metal");bank.wood=Clips("Wood");bank.sand=Clips("Sand");
        bank.grass=Clips("Grass");
        foreach(FootstepSurfaceKind kind in Enum.GetValues(typeof(FootstepSurfaceKind)))
            if(bank.Clips(kind).Any(c=>!c)) throw new Exception("Missing footfall " + kind);
        EditorUtility.SetDirty(bank);
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        AssetDatabase.Refresh();
        AuthorFootsteps();
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        var match=UnityEngine.Object.FindFirstObjectByType<MatchManager>(FindObjectsInactive.Include);
        if (!match) throw new Exception("Missing MatchManager");
        match.warmupEffects = new[]{"Bullet","BulletHole"}.Select(name=>AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Weapons/Assets/Bullet/{name}.prefab")).ToArray();
        if(match.warmupEffects.Any(p=>!p)) throw new Exception("Missing warmup prefab");
        EditorUtility.SetDirty(match);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        CombatPerformanceVerification.Run();
        ScannerOcclusionExport.Run();
        Debug.Log("COMBAT_PERFORMANCE_AUTHORING_PASS");
    }
}
#endif
