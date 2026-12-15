#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ShowcaseVerification
{
    const string Root = "Assets/ProjectVector/";
    static readonly string Output = Environment.GetEnvironmentVariable("VECTOR_FEEDBACK_PROOF") ?? Path.Combine(Path.GetTempPath(), "VectorShowcaseChecks");
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static object Call(object obj, string method, params object[] args) =>
        obj.GetType().GetMethod(method, Private).Invoke(obj, args);

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Debug.Log("SHOWCASE PASS " + name);
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        Directory.CreateDirectory(Output);
        Debug.Log("SHOWCASE OUTPUT " + Output);
        CombatPerformanceVerification.Run();
        VerifyShop();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var movement = new GameObject("Movement").AddComponent<PlayerMovement>();
        bool Ready(bool ground, float now, float dt) =>
            (bool)Call(movement,"CanJumpAfterLanding",ground,now,dt);
        Check(Ready(true,0,.01f) && !Ready(false,.4f,.4f) && !Ready(true,.5f,.01f)
            && !Ready(true,.74f,.01f) && Ready(true,.76f,.01f), "landing recovery");
        Check(!Ready(false,1,.015f) && Ready(true,1.02f,.02f), "step contact");
        foreach (var map in new[]{"TestMap","Desert","City","Construction"}) VerifyMap(map);
        Debug.Log("SHOWCASE COMPLETE");
    }

    static void VerifyShop()
    {
        EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var store = Object.FindFirstObjectByType<StorePanelUI>(FindObjectsInactive.Include);
        var round = new GameObject("RoundFixture").AddComponent<RoundManager>();
        RoundManager.Instance = round;
        TopInfoUI.Instance = Object.FindFirstObjectByType<TopInfoUI>(FindObjectsInactive.Include);
        Call(store,"Awake");
        round.OnServerPrepareStarted();
        store.Open();
        store.SetCreditDirect(9000);
        round.OnServerPrepareStarted();
        var money = ShopReadabilityAuthoring.Get<TMP_Text>(store,"playerCreditText");
        Check(store.IsOpen() && money.text == StorePanelUI.FormatBalance(9000) && money.fontSize >= 26,
            "purchase refresh and repeated preparation ticks keep store open");
        var board = new ScoreboardData {roomId=1,myTeam=0};
        for (int i=0;i<3;i++)
            board.members.Add(new ScoreboardMemberData {
                playerId=(uint)(i+1), nickname=new[]{"Vector","KSW","CJU"}[i], characterId=i,
                slotIndex=(byte)i, credits=new[]{9000,1800,900}[i],hasLoadout=true,hasLifeState=true,
                equipmentAlive=true, primaryWeaponId=i==0?9:-1,pistolWeaponId=0,knifeWeaponId=13,
                armor=i==0?76:0,maxArmor=i==0?100:0,ultimatePoints=4-i,ultimateRequired=7
            });
        EquipmentIconsAuthoring.Render(ShopReadabilityAuthoring.Get<GameObject>(store,"storePanelRoot"),Path.Combine(Output,"Shop.png"),
            clone=> {
                var team=clone.GetComponentInChildren<StoreTeamPanelUI>(true);
                team.Present(board,1,9000,null,true);
                Check(team.rows[0].credits.text==money.text,"team refresh preserves balance emphasis");
            });
        round.OnServerPrepareFinished();
        store.Open();
        Check(!store.IsOpen() && !round.IsBuyPhase, "combat closes store and blocks reopen");
        round.OnServerPrepareStarted();
        store.Open();
        var net = new GameObject("Network").AddComponent<NetworkManager>();
        typeof(NetworkManager).GetField("latestScoreboardData",Private).SetValue(net,board);
        typeof(NetworkManager).GetField("myPlayerId",Private).SetValue(net,1u);
        Call(net,"HandleTeamPurchaseResult",new byte[]{0,136,19,0,0});
        Check(board.members[0].credits==5000,"team payment updates scoreboard balance");
        var receipt=new byte[36];
        receipt[0]=1;
        BitConverter.GetBytes(4500).CopyTo(receipt,10);
        Call(net,"HandleStoreBuyResult",receipt);
        Check(board.members[0].credits==4500 && money.text==StorePanelUI.FormatBalance(4500),
            "purchase reply agrees with next team refresh");
        Call(net,"HandleRoundTimer",BitConverter.GetBytes((ushort)100));
        Check(!store.IsOpen() && !round.IsBuyPhase, "live timer closes store without final preparation packet");
        Call(store,"OnDestroy");
        RoundManager.Instance = null;
        TopInfoUI.Instance = null;
    }

    static void VerifyMap(string name)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var map = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Shared/Maps/Prefabs/"+name+".prefab"));
        var info = map.GetComponentInChildren<MapInfo>(true);
        if (info.barriers) info.barriers.SetActive(false);
        info.ApplyMatchSky();
        Physics.SyncTransforms();
        var camera = new GameObject("View").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.nearClipPlane = .03f;
        camera.fieldOfView = 68;
        camera.enabled = true;
        var light = new GameObject("Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(42,33,0);
        foreach (var spawn in info.attackSpawnPoints.Concat(info.defendSpawnPoints))
        for (int yaw=0; yaw<360; yaw+=15)
        {
            var origin = spawn.position + Vector3.up*1.45f;
            var rot = Quaternion.Euler(0,yaw,0);
            var dir = rot * Vector3.forward;
            if (!WeaponShotTrace.FirstHit(new Ray(origin,dir),25,~0,null,null,out var hit)
                || hit.distance<4 || Vector3.Dot(dir,hit.normal)>-.75f) continue;
            camera.transform.SetPositionAndRotation(origin,rot);
            var bullet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Shared/Weapons/Assets/Bullet/Bullet.prefab")).GetComponent<Bullet>();
            bullet.transform.position=origin;
            bullet.Init(null,100,880,dir,false,firedOrigin:origin+rot*new Vector3(.15f,-.15f,.65f));
            bullet.Advance(.05f);
            var mark=Object.FindFirstObjectByType<BulletHole>();
            var line=Object.FindObjectsByType<ShotFeedback>(FindObjectsSortMode.None).Select(f=>f.GetComponent<LineRenderer>()).FirstOrDefault(l=>l);
            Check(mark && line && bullet.HasFinished && Vector3.Distance(mark.transform.position,hit.point)<.01f
                && Vector3.Distance(line.GetPosition(1),hit.point)<.01f, name+" mark and trace endpoint");
            var rt = new RenderTexture(1280,720,24);
            var tex = new Texture2D(1280,720,TextureFormat.RGB24,false);
            camera.targetTexture=rt;
            var previous = RenderTexture.active;
            void Capture(string suffix)
            {
                camera.Render();
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,1280,720),0,0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(Output,name+suffix+".png"),tex.EncodeToPNG());
            }
            Capture("-trace");
            var traced = tex.GetPixels32();
            line.enabled=false;
            Capture("-mark");
            var marked = tex.GetPixels32();
            mark.gameObject.SetActive(false);
            Capture("-base");
            var clear = tex.GetPixels32();
            int pixels = 0, tracePixels = 0;
            for (int y=345;y<375;y++)
            for (int x=625;x<655;x++)
            {
                int index = y*1280+x;
                if (Math.Abs(marked[index].r-clear[index].r)>20) pixels++;
            }
            for (int index=0;index<traced.Length;index++)
                if (Math.Abs(traced[index].b-marked[index].b)>20 || Math.Abs(traced[index].r-marked[index].r)>20) tracePixels++;
            Check(pixels>2 && tracePixels>20,$"{name} visible mark pixels={pixels}, trace pixels={tracePixels}");
            mark.gameObject.SetActive(true);
            ShotFeedback.Spark(origin+rot*new Vector3(.6f,0,3),null);
            Capture("-spark");
            RenderTexture.active=previous;
            camera.targetTexture=null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            return;
        }
        throw new Exception(name+" no spawn wall found");
    }
}
#endif
