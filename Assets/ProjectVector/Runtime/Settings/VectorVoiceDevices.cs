using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Services.Vivox;
using UnityEngine;

// Device discovery and saved preference are independent of voice membership.
public static class VectorVoiceDevices
{
    static readonly List<VectorWindowsAudioDevices.Device>[] cache={new(),new()};
    static readonly string[] errors=new string[2];
    static readonly float[] refreshAt={-1,-1};
    public static string PreferenceKey(bool input)=>"VectorVoice."+(input?"InputDevice":"OutputDevice");
    public static string PreferredId(bool input)=>PlayerPrefs.GetString(PreferenceKey(input),"");
    public static string NormalizeId(string id)=>string.IsNullOrEmpty(id)?VectorWindowsAudioDevices.SystemDefault:id;
    public static IReadOnlyList<VectorWindowsAudioDevices.Device> Choices(bool input)
    {
        int slot=input?0:1;
        if(input && VectorVoiceChat.Instance?.DevicesReady==true)
        {
            var voice=VivoxService.Instance;
            return voice.AvailableInputDevices.Select(d=>new VectorWindowsAudioDevices.Device(d.DeviceID,LocalName(d.DeviceID,d.DeviceName))).ToArray();
        }
        if(Time.realtimeSinceStartup>=refreshAt[slot])
        {
            refreshAt[slot]=Time.realtimeSinceStartup+1;
            cache[slot]=VectorWindowsAudioDevices.Read(input,out errors[slot]);
        }
        return cache[slot];
    }
    static string LocalName(string id,string name)
    {
        if(id==VectorWindowsAudioDevices.SystemDefault)return "시스템 기본";
        if(id==VectorWindowsAudioDevices.CommunicationsDefault)return "통신 기본";
        return name;
    }
    public static string SelectionLabel(bool input)
    {
        var choices=Choices(input);var selected=choices.FirstOrDefault(d=>d.Id==NormalizeId(PreferredId(input)));
        if(selected!=null)return selected.Name;
        if(choices.Count==0)return errors[input?0:1]??(input?"연결된 마이크 없음":"연결된 출력 장치 없음");
        return "저장한 장치 연결 안 됨 · "+choices[0].Name;
    }
    public static void Cycle(bool input)
    {
        if(!NetworkManager.CanEditAccountSettings)return;
        if(VectorVoiceChat.Instance){VectorVoiceChat.Instance.CycleDevice(input);return;}
        var next=Next(input);if(next!=null)Save(input,next.Id);
    }
    public static VectorWindowsAudioDevices.Device Next(bool input)
    {
        var choices=Choices(input);if(choices.Count==0)return null;
        int current=choices.ToList().FindIndex(d=>d.Id==NormalizeId(PreferredId(input)));
        return choices[(current+1)%choices.Count];
    }
    public static void Save(bool input,string id)
    {
        if(!input&&!VectorGameAudioOutput.Apply(id))return;
        PlayerPrefs.SetString(PreferenceKey(input),id);PlayerPrefs.Save();
        NetworkManager.Instance?.AccountSettings?.Flush();
    }
}
