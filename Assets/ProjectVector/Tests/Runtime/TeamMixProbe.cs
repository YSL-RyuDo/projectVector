#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using UnityEngine;

// Opt-in observer of the active listener's final mix. Never opens a device,
// routes an audio source or writes to the samples supplied by Unity.
public sealed class TeamMixProbe : MonoBehaviour
{
    public static TeamRecording Take;
    void OnAudioFilterRead(float[] data,int channels)
    {
        var capture=Volatile.Read(ref Take);
        if(capture!=null)capture.Audio(data,channels,AudioSettings.dspTime);
    }
}
public sealed class TeamRecording
{
    readonly string dir;
    readonly int rate;
    readonly float[] mix;
    readonly double start;
    readonly Texture2D frame;
    readonly StreamWriter times;
    int written,frameCount,last=-1;
    public TeamRecording(string path)
    {
        dir=path;
        Directory.CreateDirectory(dir);
        rate=AudioSettings.outputSampleRate;
        mix=new float[rate*2*75];
        frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        times=new StreamWriter(Path.Combine(path,"frames.tsv")){AutoFlush=true};
        Attach();
        start=AudioSettings.dspTime;
        File.WriteAllText(Path.Combine(dir,"rate"),rate.ToString());
        Volatile.Write(ref TeamMixProbe.Take,this);
    }
    public static void Attach()
    {
        foreach(var listener in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
            if(listener.isActiveAndEnabled && !listener.GetComponent<TeamMixProbe>())
                listener.gameObject.AddComponent<TeamMixProbe>();
    }
    public void Audio(float[] data,int channels,double dsp)
    {
        if(channels<1)return;
        int offset=2*(int)Math.Round((dsp-start)*rate);
        if(offset<0||offset>=mix.Length)return;
        if(Math.Abs(offset-written)<8)offset=written;
        for(int i=0;i<data.Length && offset+1<mix.Length;i+=channels)
        {
            mix[offset++]=data[i];
            mix[offset++]=data[i+(channels>1?1:0)];
        }
        Volatile.Write(ref written,offset);
    }
    public void Frame(Camera live=null)
    {
        double time=AudioSettings.dspTime-start;
        int tick=(int)Math.Round(time*30);
        if(tick<=last)return;
        last=tick;
        if(live)ViewCheckPlayer.RenderView(live,frame,true);
        else frame.ReadPixels(new Rect(0,0,frame.width,frame.height),0,0,false);
        string file=frameCount.ToString("D5")+".jpg";
        File.WriteAllBytes(Path.Combine(dir,file),frame.EncodeToJPG(93));
        times.WriteLine($"{file}\t{tick}\t{Volatile.Read(ref written)}");
        frameCount++;
    }
    public void Stop()
    {
        Interlocked.Exchange(ref TeamMixProbe.Take,null);
        times.Dispose();
        UnityEngine.Object.Destroy(frame);
        int samples=Math.Min(mix.Length,(int)((long)(last+1)*rate/30)*2);
        using(var file=File.Create(Path.Combine(dir,"unity.f32le"))){
            var block=new byte[16384];
            for(int p=0;p<samples*4;p+=block.Length){
                int n=Math.Min(block.Length,samples*4-p);
                Buffer.BlockCopy(mix,p,block,0,n);
                file.Write(block,0,n);
            }
        }
        Debug.Log($"[LIVE MIX] frames={frameCount} last={last} rate={rate} written={written}");
    }
}
#endif
