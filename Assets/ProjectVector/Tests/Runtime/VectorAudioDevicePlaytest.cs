#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// Explicit development-only hardware and authored-UI regression. Only this
// player's output meters are inspected; no audio recording or voice login.
public sealed class VectorAudioDevicePlaytest : MonoBehaviour
{
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        string path=Environment.GetEnvironmentVariable("VECTOR_AUDIO_DEVICE_QA");
        if(string.IsNullOrEmpty(path)||!Directory.Exists(path))return;
        var qa=new GameObject("Audio device verification").AddComponent<VectorAudioDevicePlaytest>();
        DontDestroyOnLoad(qa);qa.output=path;qa.StartCoroutine(qa.Run());
    }
    void Assert(bool value,string message){if(!value)throw new Exception(message);}
    IEnumerator Run()
    {
        var steps=Check();
        while(true)
        {
            bool more;
            try {more=steps.MoveNext();}
            catch(Exception ex){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+ex);Application.Quit(2);yield break;}
            if(!more)break;
            yield return steps.Current;
        }
        File.WriteAllText(Path.Combine(output,"result.txt"),"PASS: real hardware, offline device UI, input/output selection, all five game mixer buses routed to each physical output with positive per-process signal, inactive outputs silent, unplugged fallback, account profile round trip; no voice login or microphone capture");
        Application.Quit(0);
    }
    IEnumerator Check()
    {
        yield return new WaitForSecondsRealtime(2);
        var panel=VectorSettingsPanel.Instance;Assert(panel,"Authored settings exists");
        Assert(VectorVoiceChat.Instance?.Ready!=true,"Voice must be offline for this regression");
        panel.OpenSettings();panel.SelectTab(5);panel.RefreshAudioDevices();
        Assert(panel.inputDevice.interactable && panel.outputDevice.interactable,"Offline device buttons enabled");
        foreach(bool input in new[]{true,false})
        {
            var choices=VectorVoiceDevices.Choices(input);
            Assert(choices.Count>1,"Hardware device list is populated");
            foreach(var device in choices)Assert(!string.IsNullOrEmpty(device.Id)&&!string.IsNullOrEmpty(device.Name),"Device identity/name");
            var button=input?panel.inputDevice:panel.outputDevice;
            for(int i=0;i<choices.Count;i++)
            {
                string before=VectorVoiceDevices.NormalizeId(VectorVoiceDevices.PreferredId(input));
                button.onClick.Invoke();yield return null;panel.RefreshAudioDevices();
                Assert(VectorVoiceDevices.NormalizeId(VectorVoiceDevices.PreferredId(input))!=before,"Button changes selected hardware: "+input+" "+VectorGameAudioOutput.Error);
            }
            var hardware=choices.First(d=>d.Id.StartsWith("{"));
            VectorVoiceDevices.Save(input,hardware.Id);
            Assert(VectorVoiceDevices.SelectionLabel(input)==hardware.Name,"Selected device label");
            VectorVoiceDevices.Save(input,"unplugged-device-qa");
            Assert(VectorVoiceDevices.SelectionLabel(input).Contains("연결 안 됨"),"Disconnected/other PC fallback is explicit");
            Assert(VectorVoiceDevices.PreferredId(input)=="unplugged-device-qa","Fallback preserves saved preference");
            VectorVoiceDevices.Save(input,hardware.Id);
        }
        string profile=VectorSettingsProfile.Capture();
        Assert(VectorSettingsProfile.TryParse(profile,out var fields),"Device choices serialize into account profile");
        Assert(fields["InputDevice"].Length>0 && fields["OutputDevice"].Length>0,"Both selected devices persist");
        File.WriteAllText(Path.Combine(output,"profile.txt"),profile);
        Assert(VectorSettingsProfile.Apply(profile),"Account profile reload");
        // Exercise the actual Unity renderer, audio mixer and Windows device route.
        VectorSettingsData.Set("MasterVolume",30);VectorSettingsData.Set("MuteUnfocused",0);
        foreach(string key in VectorAudio.Keys)VectorSettingsData.Set(key,100);
        VectorSettingsData.ApplyRuntime();
        if(!FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Any(l=>l.isActiveAndEnabled))gameObject.AddComponent<AudioListener>();
        var source=gameObject.AddComponent<AudioSource>();source.volume=.06f;source.loop=true;source.spatialBlend=0;
        var clip=AudioClip.Create("Output routing verification",48000,1,48000,false);
        var samples=new float[48000];for(int i=0;i<samples.Length;i++)samples[i]=(float)Math.Sin(i*2*Math.PI*440/48000);
        clip.SetData(samples,0);source.clip=clip;source.Play();
        var hardwareOutputs=VectorVoiceDevices.Choices(false).Where(d=>d.Id.StartsWith("{")).ToArray();
        uint process=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        foreach(var device in hardwareOutputs)
        {
            VectorVoiceDevices.Save(false,device.Id);Assert(VectorGameAudioOutput.Error==null,"Windows route applied");
            yield return new WaitForSecondsRealtime(2);
            foreach(string key in VectorAudio.Keys)
            {
                VectorAudio.Route(source,key);source.Play();
                float peak=0;float until=Time.realtimeSinceStartup+3;
                while(peak<.0001f && Time.realtimeSinceStartup<until)
                {yield return new WaitForSecondsRealtime(.1f);peak=VectorWindowsAudioDevices.ProcessOutputPeak(device.Id,process);}
                File.AppendAllText(Path.Combine(output,"meters.txt"),device.Name+" | "+key+" | peak="+peak+Environment.NewLine);
                Assert(peak>.0001f,"Game audio reaches selected device: "+device.Name+" "+key);
                foreach(var other in hardwareOutputs.Where(d=>d.Id!=device.Id))
                    Assert(VectorWindowsAudioDevices.ProcessOutputPeak(other.Id,process)<.0001f,"Old output is silent");
            }
        }
        source.Stop();Destroy(source);Destroy(clip);
        Assert(VectorSettingsProfile.Apply(profile),"Restore account settings and output after switching");
        panel.RefreshAudioDevices();
        var scroll=panel.pages[5].GetComponentInChildren<ScrollRect>();
        Canvas.ForceUpdateCanvases();scroll.verticalNormalizedPosition=0;
        File.WriteAllText(Path.Combine(output,"devices.txt"),panel.voiceDevices.text);
        Debug.developerConsoleVisible=false;
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output,"audio-devices.png"));
        yield return new WaitForSecondsRealtime(1);
    }
}
#endif
