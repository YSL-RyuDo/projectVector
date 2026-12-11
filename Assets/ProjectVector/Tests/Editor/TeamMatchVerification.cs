#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TeamMatchVerification
{
    static readonly string[] Maps={"TestMap","Desert","City","Construction"};

    public static void RepairMapsAndBuildPlaytest()
    {
        foreach(var name in Maps)
        {
            var path=$"Assets/ProjectVector/Shared/Maps/Prefabs/{name}.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                if(root.GetComponentsInChildren<RoundManager>(true).Length==0)
                {
                    root.AddComponent<RoundManager>();
                    PrefabUtility.SaveAsPrefabAsset(root,path);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        BuildPlaytest();
    }

    static void VerifyMaps()
    {
        foreach(var name in Maps)
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Maps/Prefabs/{name}.prefab");
            var managers=map.GetComponentsInChildren<RoundManager>(true);
            if(managers.Length!=1 || !managers[0].enabled || !managers[0].gameObject.activeSelf)
                throw new Exception(name+" must contain exactly one enabled round manager");
        }
        Debug.Log("TEAM_MATCH_MAP_RULES_PASS: all four authored maps have round control");
    }

    public static void BuildPlaytest()
    {
        VerifyMaps();
        InGameUiVerification.VerifySaved();
        VerifyRoundHeaderPackets();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        DeathmatchIntegrationVerification.BuildPlaytest();
    }

    public static void BuildBoth()
    {
        BuildPlaytest();
        BuildRelease();
    }

    public static void BuildRelease()
    {
        VerifyMaps();
        InGameUiVerification.VerifySaved();
        VerifyRoundHeaderPackets();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        DeathmatchIntegrationVerification.Build();
    }

    static void VerifyRoundHeaderPackets()
    {
        var top=UnityEngine.Object.FindObjectsByType<TopInfoUI>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
        var previous=TopInfoUI.Instance;TopInfoUI.Instance=top;
        var probe=new GameObject("RoundPacketVerification");
        try
        {
            var network=probe.AddComponent<NetworkManager>();
            var receive=typeof(NetworkManager).GetMethod("HandleRoundReset",BindingFlags.Instance|BindingFlags.NonPublic);
            top.ApplyGameStartInfo();top.SetMyTeam(0);top.ApplyRoundRules(8,8);
            foreach(byte round in new byte[]{2,8,9,16,17,18})
            {
                receive.Invoke(network,new object[]{new byte[]{round,4,4,0}});
                var label=InGameUiAuthoring.Get<TMPro.TMP_Text>(top,"roundLabel").text;
                var role=InGameUiAuthoring.Get<TMPro.TMP_Text>(top,"ourTeamRoleText").text;
                bool attack=round<=8 || round>=17 && round%2==1;
                if(label!=(round<=16?$"ROUND  {round:00}":$"연장  {round-16}") || role!=(attack?"공격":"수비"))
                    throw new Exception("Server round reset did not update header/role: "+round);
            }
            Debug.Log("TEAM_ROUND_HEADER_PACKET_PASS: reset packet updates round, side swap and overtime label");
        }
        finally { UnityEngine.Object.DestroyImmediate(probe);TopInfoUI.Instance=previous; }
    }
}
#endif
