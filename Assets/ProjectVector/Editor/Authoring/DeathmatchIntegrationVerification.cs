#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
public static class DeathmatchIntegrationVerification
{
    static void Check(bool condition,string message) {if(!condition)throw new Exception(message);}
    public static void Run()
    {
        VerifyInitialSpawns();
        VerifyEyeHeight();
        VerifyExperience();
        // Authoring is a separate explicit step; validation must not rewrite the saved UI.
        EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity");
        var menu=Object.FindObjectsByType<NormalModeMenu>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
        Check(menu.panel && menu.deathmatchButton && menu.demolitionButton && menu.controller,"Missing saved dropdown reference");
        Check(menu.panel.transform.parent==menu.transform,"Dropdown must sit below General");
        menu.Select(true);Check(menu.deathmatchCheck.activeSelf&&!menu.demolitionCheck.activeSelf,"Deathmatch selection");
        menu.Select(false);Check(!menu.deathmatchCheck.activeSelf&&menu.demolitionCheck.activeSelf,"Demolition selection");
        var state=new ClientMatchState();state.BeginMatch(ClientMatchMode.Deathmatch,5);
        Check(state.ApplySnapshot(5,1,ClientMatchPhase.Preparing,ClientLifeState.Alive,true),"Initial state");
        Check(state.CanSelectDeathmatchWeapon&&!state.AllowsSkills&&!state.AllowsArmor&&!state.AllowsTeamPurchases,"DM restrictions");
        Check(state.ApplySnapshot(5,2,ClientMatchPhase.Playing,ClientLifeState.Alive,true)&&!state.CanSelectDeathmatchWeapon,"Live store lock");
        Check(state.ApplySnapshot(5,3,ClientMatchPhase.Playing,ClientLifeState.WaitingForRespawn,true)&&state.CanSelectDeathmatchWeapon,"Death store");
        Check(!state.ApplySnapshot(5,2,ClientMatchPhase.Preparing,ClientLifeState.Alive,true),"Stale update");
        MatchResultCache.Clear();MatchResultCache.matchType=3;
        MatchResultCache.members.Add(new MatchResultMemberData {playerId=1,kills=17,deaths=8});
        MatchResultCache.members.Add(new MatchResultMemberData {playerId=2,kills=17,deaths=3});
        Check(MatchResultCache.IsWinner(MatchResultCache.members[0])&&MatchResultCache.IsWinner(MatchResultCache.members[1]),"Tied kills must share victory");
        MatchResultCache.Clear();
        Capture(menu);
        Debug.Log("DEATHMATCH_CLIENT_VERIFY_PASS: saved menu references, selection, phase/store restrictions, stale states, shared victory");
    }
    static void VerifyEyeHeight()
    {
        foreach(var name in new[] { "Initiator", "Controller", "Sentinel", "Entry" })
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Characters/Prefabs/{name}/{name}.prefab");
            var actor=Object.Instantiate(prefab);var move=actor.GetComponent<PlayerMovement>();
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            // Reproduce the pre-Start network respawn path in Edit mode.
            typeof(PlayerMovement).GetMethod("Awake",flags).Invoke(move,null);
            var look=actor.GetComponentInChildren<FPSCameraLook>(true);var authored=look.transform.localPosition;
            move.ResetAfterRespawn(30);
            Check(Vector3.Distance(look.transform.localPosition,authored)<.001f && authored.y>0,"Pre-Start respawn eye height: "+name);
            Object.DestroyImmediate(actor);
        }
        Debug.Log("DEATHMATCH_EYE_HEIGHT_PASS: all four characters preserve authored camera before Start");
    }
    static void VerifyInitialSpawns()
    {
        foreach (var name in new[] { "TestMap", "Desert", "Construction", "City" })
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Maps/Prefabs/{name}.prefab").GetComponent<MapInfo>();
            ClientMatchContext.State.BeginMatch(ClientMatchMode.Deathmatch, 99);
            for(int i=0;i<6;i++)
                Check(MatchManager.GetInitialSpawnPoint(map,(byte)(i%2),(byte)(i/2),i)==map.deathmatchSpawnPoints[i],name+" initial DM actor anchor");
            ClientMatchContext.State.BeginMatch(ClientMatchMode.Standard, 100);
            for(int i=0;i<6;i++)
                Check(MatchManager.GetInitialSpawnPoint(map,(byte)(i%2),(byte)(i/2),i)==map.GetTeamSlotSpawnPoint((byte)(i%2),(byte)(i/2)),name+" demolition spawn regression");
        }
        ClientMatchContext.State.Reset();
        Debug.Log("DEATHMATCH_INITIAL_SPAWN_PASS: all four maps, six actors, demolition unchanged");
    }
    static void VerifyExperience()
    {
        // Golden packet emitted by server Tests/MatchExperienceTests.cpp.
        // Keep it versioned so client verification also runs on a fresh checkout.
        var packet = File.ReadAllBytes(Path.Combine(Application.dataPath, "ProjectVector/Editor/Authoring/MatchExperienceResult.bytes"));
        Check(packet.Length == 841 && BitConverter.ToUInt16(packet, 2) == 133, "Production result fixture");
        var body = packet.Skip(4).ToArray();
        uint local = BitConverter.ToUInt32(body, 5);
        MatchResultCache.Clear();
        Check(MatchResultExperience.Apply(body, local), "Production XP trailer");
        Check(MatchResultCache.experienceReward == 150 && MatchResultCache.accountLevel == 2 &&
            MatchResultCache.currentExp == 50 && MatchResultCache.requiredExp == 150, "Normal victory XP/level");
        EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Results/Scenes/Result.unity");
        var result = Object.FindObjectsByType<ResultVictorySequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
        Check(result.level && result.balance, "Saved result reward references");
        result.level.text = MatchResultCache.ExperienceLevelText(1);
        Check(result.level.GetPreferredValues(result.level.text).x <= result.level.rectTransform.rect.width, "XP text fits authored level field");
        MatchResultCache.Clear();
        Check(!MatchResultCache.hasExperience && MatchResultCache.experienceReward == 0, "Clear stale XP");
        Check(!MatchResultExperience.Apply(body.Take(713).ToArray(), local), "Legacy result compatibility");
        Check(!MatchResultExperience.Apply(body.Take(body.Length-1).ToArray(), local), "Truncated trailer");
        Check(!MatchResultExperience.Apply(body, uint.MaxValue), "Observer cannot receive XP");
        body[4] = 7; Check(!MatchResultExperience.Apply(body, local), "Invalid member count");
        Debug.Log("MATCH_EXPERIENCE_CLIENT_PASS: production wire, local reward, level-up, legacy/truncated/observer packets, reset and authored text fit");
    }
    static void Capture(NormalModeMenu menu)
    {
        menu.controller.GetComponent<NavigationPanelController>().SelectLobbyMainMenu(LobbyMainMenu.Game);
        typeof(GamePanelController).GetMethod("ShowTempGameRoomPanel",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(menu.controller,null);
        for(Transform t=menu.transform;t;t=t.parent)t.gameObject.SetActive(true);
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var modeType=typeof(GamePanelController).GetNestedType("GameMode",System.Reflection.BindingFlags.NonPublic);
        typeof(GamePanelController).GetMethod("SelectGameMode",flags).Invoke(menu.controller,new[]{Enum.Parse(modeType,"Deathmatch")});
        Object.FindObjectsByType<LobbySocialController>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single().RefreshParty();
        menu.Toggle();
        var canvas=menu.GetComponentInParent<Canvas>().rootCanvas;
        var camera=new GameObject("VerificationCamera").AddComponent<Camera>();
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.53f,.57f,.61f);
        camera.cullingMask=1<<5;camera.orthographic=true;
        var rt=new RenderTexture(1920,1080,24);camera.targetTexture=rt;
        canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
        Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1920,1080),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(),"VectorDeathmatchMode.png"),image.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;Object.DestroyImmediate(image);Object.DestroyImmediate(rt);Object.DestroyImmediate(camera.gameObject);
        // Verification changes are not saved over the authored scene.
    }
    public static void BuildPlaytest()
    {
        var company=PlayerSettings.companyName;var product=PlayerSettings.productName;
        try
        {
            // Isolate local PlayerPrefs from the user's ordinary client accounts.
            PlayerSettings.companyName="ProjectVector QA";PlayerSettings.productName="DeathmatchSixClientQA";
            var output=Environment.GetEnvironmentVariable("VECTOR_PLAYTEST_OUTPUT") ?? Path.Combine(Path.GetTempPath(),"VectorDeathmatchPlaytest","ProjectVector.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development|BuildOptions.CompressWithLz4});
            Check(report.summary.result==BuildResult.Succeeded,"Playtest build failed: "+report.summary.result);
            Debug.Log("DEATHMATCH_SIX_CLIENT_BUILD_PASS: "+output);
        }
        finally {PlayerSettings.companyName=company;PlayerSettings.productName=product;AssetDatabase.SaveAssets();}
    }
    public static void Build()
    {
        Run();
        EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity");
        var output=Path.Combine(Path.GetTempPath(),"VectorDeathmatchPlayer","ProjectVector.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),locationPathName=output,target=BuildTarget.StandaloneWindows64,options=BuildOptions.CleanBuildCache});
        Check(report.summary.result==BuildResult.Succeeded,"Player build failed: "+report.summary.result);
        Debug.Log("DEATHMATCH_PLAYER_BUILD_PASS: "+output);
    }
}
#endif
