#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

// Only the opt-in standalone check build includes this listener tap.
// Capture Unity's own mix in an empty scene. No microphone or system capture.
public sealed class SpatialMixCapture : MonoBehaviour
{
    const int Seconds = 22;
    float[] stereo;
    int written;
    int sampleRate;
    void Awake()
    {
        sampleRate=AudioSettings.outputSampleRate;
        stereo=new float[Seconds*sampleRate*2];
    }

    void OnAudioFilterRead(float[] data,int channels)
    {
        if(stereo==null || channels<2)return;
        int end=written;
        for(int i=0;i<data.Length && end<stereo.Length;i+=channels)
        {
            stereo[end++]=data[i];
            stereo[end++]=data[i+1];
        }
        Volatile.Write(ref written,end);
    }

    static void Verify(bool success,string label)
    {
        if(!success)throw new InvalidOperationException("VIEWS FAIL acoustic "+label);
    }

    static GameObject Obstacle(string name,Vector3 pos,Vector3 size)
    {
        var obj=new GameObject(name);
        obj.transform.position=pos;
        obj.AddComponent<BoxCollider>().size=size;
        return obj;
    }

    float Energy(int start,int end,int channel)
    {
        double sum=0;
        for(int i=start+channel;i<end;i+=2)sum+=stereo[i]*stereo[i];
        return (float)Math.Sqrt(sum);
    }

    void Export(string file,int start,int end)
    {
        float peak=.00001f;
        for(int i=start;i<end;i++)peak=Mathf.Max(peak,Mathf.Abs(stereo[i]));
        using var writer=new BinaryWriter(File.Create(file));
        int bytes=2*(end-start);
        writer.Write(0x46464952);writer.Write(36+bytes);writer.Write(0x45564157);
        writer.Write(0x20746D66);writer.Write(16);writer.Write((short)1);writer.Write((short)2);
        writer.Write(sampleRate);writer.Write(sampleRate*4);writer.Write((short)4);writer.Write((short)16);
        writer.Write(0x61746164);writer.Write(bytes);
        // One gain for the entire recording preserves relative level differences.
        for(int i=start;i<end;i++)writer.Write((short)(stereo[i]/peak*26500));
    }

    public static IEnumerator Check(string output)
    {
        var prior=SceneManager.GetActiveScene();
        var test=SceneManager.CreateScene("Acoustic verification");
        SceneManager.SetActiveScene(test);
        yield return SceneManager.UnloadSceneAsync(prior);
        foreach(var old in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))old.Stop();
        foreach(var old in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))old.enabled=false;
        foreach(var old in Camera.allCameras)if(old.CompareTag("MainCamera"))old.tag="Untagged";
        var ear=new GameObject("Test listener");
        ear.tag="MainCamera";
        var camera=ear.AddComponent<Camera>();
        camera.clearFlags=CameraClearFlags.SolidColor;
        ear.AddComponent<AudioListener>();
        AudioListener.pause=false;
        AudioListener.volume=1;
        var recorder=ear.AddComponent<SpatialMixCapture>();
        yield return new WaitForSecondsRealtime(.35f);
        var bank=Resources.Load<FootstepSoundBank>("VectorFootsteps");
        var actor=new GameObject("Test walker");
        var source=actor.AddComponent<AudioSource>();
        actor.AddComponent<FootstepManager>();
        source.clip=bank.stone[0];
        source.playOnAwake=false;
        var wall=Obstacle("Wall",new Vector3(0,0,2),new Vector3(4,5,.2f));
        var slab=Obstacle("Slab",new Vector3(0,2,1),new Vector3(8,.2f,8));
        var places=new[]{
            new Vector3(-3,0,2),new Vector3(3,0,2),new Vector3(0,0,4),
            new Vector3(0,0,12),new Vector3(0,0,24),new Vector3(0,0,4),
            new Vector3(0,0,4),new Vector3(0,3.2f,2.4f),new Vector3(0,3.2f,2.4f),
            new Vector3(0,0,38)};
        var labels=new[]{"left","right","4m","12m","24m","edge","wall","slab","open stairs","38m"};
        var levels=new float[places.Length];
        bool panning=true;
        int start=Volatile.Read(ref recorder.written);
        for(int i=0;i<places.Length;i++)
        {
            actor.transform.position=places[i];
            wall.SetActive(i==5||i==6);
            wall.transform.position=new Vector3(i==5?1.88f:0,0,2);
            slab.SetActive(i==7);
            Physics.SyncTransforms();
            VectorAudio.Route(source,"FootstepVolume");
            var emitter=source.GetComponent<VectorAcousticEmitter>();
            var path=i==5?VectorAcousticEmitter.PathKind.Edge:i==6?VectorAcousticEmitter.PathKind.Wall:
                i==7?VectorAcousticEmitter.PathKind.Floor:VectorAcousticEmitter.PathKind.Clear;
            Verify(emitter.Path==path,"pre-play "+labels[i]+" got "+emitter.Path);
            float gain=source.volume;
            var low=actor.GetComponent<AudioLowPassFilter>().cutoffFrequency;
            int before=Volatile.Read(ref recorder.written);
            for(int j=0;j<2;j++)
            {
                VectorAudio.Route(source,"FootstepVolume");
                source.PlayOneShot(bank.stone[j]);
                yield return new WaitForSecondsRealtime(.49f);
            }
            int after=Volatile.Read(ref recorder.written);
            float left=recorder.Energy(before,after,0), right=recorder.Energy(before,after,1);
            if(i==0)panning &= left>right*1.2f;
            if(i==1)panning &= right>left*1.2f;
            levels[i]=Mathf.Sqrt(left*left+right*right);
            Debug.Log($"MIX {labels[i]} gain={gain:F2} cutoff={low:F0}Hz L={left:F5} R={right:F5} from={(before-start)*.5f/recorder.sampleRate:F3}");
        }
        int finish=Volatile.Read(ref recorder.written);
        if(finish>start)recorder.Export(System.IO.Path.Combine(output,"UnityMix.wav"),start,finish);
        Verify(finish>start && levels[2]>.0001f,"listener output");
        Verify(panning,"left/right");
        Verify(levels[2]>levels[3] && levels[3]>levels[4] && levels[9]<levels[4]*.1f,"distance curve");
        Verify(levels[2]>levels[5] && levels[5]>levels[6] && levels[6]>levels[7] && levels[8]>levels[7],"edge/wall/floor/open");

        actor.transform.position=places[2];
        source.volume=.8f;
        source.loop=true;
        VectorAudio.Route(source,"FootstepVolume");
        source.Play();
        var secondary=actor.AddComponent<AudioSource>();
        secondary.spatialBlend=1;secondary.volume=.2f;secondary.clip=source.clip;secondary.loop=true;
        VectorAudio.Route(secondary,"SkillVolume");
        secondary.Play();
        wall.SetActive(true);
        Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.46f);
        Verify(Mathf.Abs(source.volume-.36f)<.02f && Mathf.Abs(secondary.volume-.09f)<.01f,"shared filter distinct gains");
        wall.SetActive(false);
        yield return new WaitForSecondsRealtime(.46f);
        Verify(Mathf.Abs(source.volume-.8f)<.02f && Mathf.Abs(secondary.volume-.2f)<.01f,"live opening");
        source.Stop();secondary.Stop();
        Debug.Log("VIEWS mix pass");
    }
}
#endif
