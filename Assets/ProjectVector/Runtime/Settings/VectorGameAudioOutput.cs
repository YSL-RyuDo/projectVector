using System;
using UnityEngine;

// Owned by the existing persistent settings panel, not by a team voice session.
public static class VectorGameAudioOutput
{
    static VectorWindowsAudioOutput route;
    static string applied="not applied";
    static float refreshAt;
    public static string Error {get;private set;}
    public static bool Apply(string preference)
    {
        if(!Application.isPlaying || (Application.platform!=RuntimePlatform.WindowsPlayer && Application.platform!=RuntimePlatform.WindowsEditor))return true;
        try
        {
            string endpoint=VectorWindowsAudioDevices.ResolveOutput(preference);
            if(route!=null && applied==endpoint){Error=null;return true;}
            route??=new VectorWindowsAudioOutput();route.Apply(endpoint);applied=endpoint;Error=null;return true;
        }
        catch(Exception ex)
        {
            Error="출력 장치를 적용하지 못했습니다. 다시 선택해 주세요.";
            Debug.LogWarning("Game audio output: "+ex.Message);return false;
        }
    }
    public static void Refresh()
    {
        if(Time.realtimeSinceStartup<refreshAt)return;
        refreshAt=Time.realtimeSinceStartup+2;
        Apply(VectorVoiceDevices.PreferredId(false));
    }
    public static void Release(){route?.Dispose();route=null;applied="not applied";}
}
