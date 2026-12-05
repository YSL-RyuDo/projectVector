#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

public static class VectorAudioDeviceVerification
{
    public static void VerifyAndBuild()
    {
        BuildPlaytest();
        VectorAudioAuthoring.VerifyRelease();
    }
    public static void BuildPlaytest()
    {
        if(!Application.isBatchMode)throw new Exception("Explicit batch only");
        foreach(bool input in new[]{true,false})
        {
            var devices=VectorWindowsAudioDevices.Read(input,out string error);
            if(error!=null || devices.Count==0)throw new Exception(error??"No local audio devices for verification");
            Debug.Log("AUDIO_DEVICE_ENUM_PASS "+(input?"input ":"output ")+string.Join(" | ",devices.Select(d=>d.Name)));
        }
        const string path="Assets/ProjectVector/Shared/UI/Settings/VectorSettings.prefab";
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            var panel=root.GetComponent<VectorSettingsPanel>();
            panel.inputDevice.GetComponentInChildren<TMP_Text>().text="마이크 입력 장치 변경";
            panel.outputDevice.GetComponentInChildren<TMP_Text>().text="게임 소리 출력 장치 변경";
            panel.voiceDevices.text="마이크 입력 장치 확인 중\n게임 소리 출력 장치 확인 중";
            PrefabUtility.SaveAsPrefabAsset(root,path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        DeathmatchIntegrationVerification.BuildPlaytest();
    }
}
#endif
