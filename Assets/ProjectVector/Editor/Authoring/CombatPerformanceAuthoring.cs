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
    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        AssetDatabase.Refresh();
        const string directory = "Assets/ProjectVector/Shared/Audio/Resources";
        const string path = directory + "/VectorFootsteps.asset";
        var bank = AssetDatabase.LoadAssetAtPath<FootstepSoundBank>(path);
        if (!bank) { bank = ScriptableObject.CreateInstance<FootstepSoundBank>(); AssetDatabase.CreateAsset(bank,path); }
        AudioClip[] Clips(string kind) => Enumerable.Range(1,4).Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/ProjectVector/Shared/Audio/Footsteps/{kind}{i}.wav")).ToArray();
        bank.stone=Clips("Stone");bank.metal=Clips("Metal");bank.wood=Clips("Wood");bank.sand=Clips("Sand");
        bank.grass = new[]{"f4eb0a209807fbb40bd0759085f6f882","c88f941f0652e8048be78e94b6879648","3a9cd2eed86bb634c9da9b5864798f87","80239785e252f734a942b4bd5c1b91e1"}
            .Select(id=>AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(id))).ToArray();
        foreach(FootstepSurfaceKind kind in Enum.GetValues(typeof(FootstepSurfaceKind)))
            if(bank.Clips(kind).Any(c=>!c)) throw new Exception("Missing footfall " + kind);
        EditorUtility.SetDirty(bank);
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
