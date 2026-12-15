#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;

// Opt-in development probe. Uses local sockets and temporary world objects only.
public sealed class CombatRuntimeVerification : MonoBehaviour
{
    string root; bool finished;
    NetworkClient client;
    TcpListener listener;
    TcpClient peer;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if(Environment.GetEnvironmentVariable("VECTOR_COMBAT_QA")!="local-combat-runtime")return;
        string root=Environment.GetEnvironmentVariable("VECTOR_COMBAT_QA_ROOT");
        if(string.IsNullOrEmpty(root)||!Directory.Exists(root))return;
        var go=new GameObject("OptInCombatRuntimeVerification");DontDestroyOnLoad(go);
        var qa=go.AddComponent<CombatRuntimeVerification>();qa.root=root;
        Application.logMessageReceived+=qa.Error;qa.StartCoroutine(qa.Run());qa.StartCoroutine(qa.Watchdog());
    }
    void Log(string text){Debug.Log(text);File.AppendAllText(Path.Combine(root,"runtime.txt"),text+"\n");}
    void Check(bool ok,string message){if(!ok)throw new InvalidOperationException("COMBAT_RUNTIME: "+message);}
    void Error(string text,string stack,LogType type){if(type==LogType.Exception||type==LogType.Assert)Finish(false,text+"\n"+stack);}
    void Finish(bool success,string text)
    {
        if(finished)return;finished=true;client?.Close();peer?.Close();listener?.Stop();
        Log((success?"COMBAT_RUNTIME_PASS ":"COMBAT_RUNTIME_FAIL ")+text);Application.Quit(success?0:2);
    }
    IEnumerator Watchdog(){yield return new WaitForSecondsRealtime(90);Finish(false,"timeout");}
    IEnumerator Until(Func<bool> test,float seconds=5)
    {
        float end=Time.realtimeSinceStartup+seconds;
        while(!test()){Check(Time.realtimeSinceStartup<end,"condition timeout");yield return null;}
    }
    static byte[] Packet(int n){var p=new byte[8];Buffer.BlockCopy(BitConverter.GetBytes((ushort)8),0,p,0,2);Buffer.BlockCopy(BitConverter.GetBytes((ushort)65000),0,p,2,2);Buffer.BlockCopy(BitConverter.GetBytes(n),0,p,4,4);return p;}
    IEnumerator Run()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
        for(int warm=0;warm<30;warm++)yield return null;
        listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;
        client=new NetworkClient(async (socket,host,p)=>{await Task.Delay(1500);await socket.ConnectAsync(host,p);});
        int frame=Time.frameCount;float started=Time.realtimeSinceStartup;
        var accepted=listener.AcceptTcpClientAsync();var connected=client.ConnectAsync("127.0.0.1",port,3000);
        yield return Until(()=>connected.IsCompleted);
        Log("CONNECT_OBSERVED result="+connected.Result+" frames="+(Time.frameCount-frame)+" seconds="+(Time.realtimeSinceStartup-started));
        Check(connected.Result&&Time.frameCount-frame>=8,"render frames while connection pending");
        peer=accepted.Result;Log("CONNECT_FRAMES_PASS frames="+(Time.frameCount-frame)+" seconds="+(Time.realtimeSinceStartup-started));
        var received=new ConcurrentQueue<int>();client.OnPacket=(kind,body)=>received.Enqueue(BitConverter.ToInt32(body,0));
        Task transport=Task.Run(async ()=>{
            var stream=peer.GetStream();var packet=new byte[8];
            for(int i=0;i<200;i++){
                int n=0;while(n<8){int read=await stream.ReadAsync(packet,n,8-n);if(read==0)throw new IOException("EOF");n+=read;}
                if(BitConverter.ToInt32(packet,4)!=i)throw new IOException("FIFO changed");
                await stream.WriteAsync(packet,0,1);await Task.Delay(1);await stream.WriteAsync(packet,1,2);await stream.WriteAsync(packet,3,5);
            }
        });
        var watch=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<200;i++)client.Send(Packet(i));watch.Stop();
        Check(watch.ElapsedMilliseconds<100,"send queue stalls main thread");
        yield return Until(()=>received.Count==200||transport.IsFaulted);
        Check(!transport.IsFaulted,"transport task "+transport.Exception);
        for(int i=0;i<200;i++){Check(received.TryDequeue(out int n)&&n==i,"fragmented receive order");}
        Log("TCP_FIFO_PASS 200 fragmented packets; enqueue_ms="+watch.ElapsedMilliseconds);
        client.Close();peer.Close();peer=null;
        // Close and retry before the old delayed attempt finishes: old workers cannot close the new connection.
        var old=client.ConnectAsync("127.0.0.1",port,3000);yield return new WaitForSecondsRealtime(.1f);client.Close();
        accepted=listener.AcceptTcpClientAsync();var retry=client.ConnectAsync("127.0.0.1",port,3000);
        yield return Until(()=>retry.IsCompleted&&old.IsCompleted);
        Check(retry.Result&&!old.Result&&client.IsConnected,"cancel/retry isolation");peer=accepted.Result;
        client.Close();peer.Close();peer=null;
        frame=Time.frameCount;var timeout=client.ConnectAsync("127.0.0.1",port,300);
        yield return Until(()=>timeout.IsCompleted);Check(!timeout.Result&&!client.IsConnecting&&Time.frameCount-frame>=4,"timeout without render stall");
        Log("CONNECT_CANCEL_RETRY_TIMEOUT_PASS");client.Close();listener.Stop();

        var template=new GameObject("QA projectile template");template.transform.position=Vector3.one*5000;
        template.AddComponent<TrailRenderer>();template.AddComponent<Bullet>().enabled=false;template.SetActive(false);
        CombatEffectPool.Prewarm(template,32);int created=CombatEffectPool.Created;
        for(int wave=0;wave<8;wave++){
            for(int i=0;i<32;i++){
                var go=CombatEffectPool.Rent(template,new Vector3(i,5000,0),Quaternion.identity);
                var bullet=go.GetComponent<Bullet>();bullet.InitVisual(go.transform.position+Vector3.forward,Vector3.up,false,1000);
                Check(!bullet.HasFinished&&bullet.LastImpactCollider==null,"pool resets shot state");
                bullet.Advance(.1f);Check(bullet.HasFinished,"pooled visual completes");
            }
            yield return null;yield return null;
        }
        Check(CombatEffectPool.Created==created,"warm burst creates additional projectiles");
        // Simulate unload of cached inactive effects and ensure the next warmup replaces them.
        foreach(var item in FindObjectsByType<CombatEffectPool>(FindObjectsInactive.Include,FindObjectsSortMode.None))Destroy(item.gameObject);
        yield return null;CombatEffectPool.Prewarm(template,32);
        Check(CombatEffectPool.Created==created+32,"warmup repairs destroyed scene entries");
        Log("PROJECTILE_POOL_PASS 256 shots, no additional instances after warmup, reset and scene-unload reuse");Destroy(template);

        foreach(var cam in Camera.allCameras)if(cam.CompareTag("MainCamera"))cam.tag="Untagged";
        var camera=new GameObject("QA acoustic listener").AddComponent<Camera>();camera.tag="MainCamera";camera.transform.position=new Vector3(0,500,0);
        var source=new GameObject("QA spatial source").AddComponent<AudioSource>();source.transform.position=new Vector3(0,500,10);
        source.clip=AudioClip.Create("QA spatial tone",48000,1,24000,false);source.loop=true;source.spatialBlend=1;source.volume=.8f;
        VectorAudio.Route(source,"FootstepVolume");source.Play();var emitter=source.GetComponent<VectorAcousticEmitter>();
        yield return new WaitForSecondsRealtime(.4f);Check(!emitter.Occluded&&source.volume>.7f,"clear spatial sound");
        var second=source.gameObject.AddComponent<AudioSource>();second.clip=source.clip;second.loop=true;second.spatialBlend=1;second.volume=.2f;
        VectorAudio.Route(second,"SkillVolume");second.Play();
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=new Vector3(0,500,5);wall.transform.localScale=new Vector3(10,10,1);Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.5f);Check(emitter.Occluded&&source.volume<.5f&&source.GetComponent<AudioLowPassFilter>().cutoffFrequency<4000,"wall attenuation/filter");
        Check(second.volume>.07f&&second.volume<.11f,"second source keeps its own base gain");
        camera.transform.position=new Vector3(0,495,5);source.transform.position=new Vector3(0,505,5);wall.transform.localScale=new Vector3(10,1,10);Physics.SyncTransforms();
        yield return new WaitForSecondsRealtime(.3f);Check(emitter.Occluded,"floor blocks sound between levels");
        Destroy(wall);yield return new WaitForSecondsRealtime(.5f);Check(!emitter.Occluded&&source.volume>.7f,"sound restored when unobstructed");
        Log("SPATIAL_AUDIO_PASS clear/wall/floor/removal with live volume and low-pass");
        source.Stop();Destroy(source.gameObject);Destroy(camera.gameObject);
        var bank=Resources.Load<FootstepSoundBank>("VectorFootsteps");
        foreach(FootstepSurfaceKind kind in Enum.GetValues(typeof(FootstepSurfaceKind)))Check(bank&&bank.Clips(kind).Length>=5,"five or more clips for "+kind);
        var footObject=new GameObject("QA footfall actor");var footAudio=footObject.AddComponent<AudioSource>();var foot=footObject.AddComponent<FootstepManager>();
        foreach(FootstepSurfaceKind kind in Enum.GetValues(typeof(FootstepSurfaceKind)))
        {
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(50,499.8f,0);floor.transform.localScale=new Vector3(100,.2f,100);floor.AddComponent<FootstepSurface>().kind=kind;
            footObject.transform.position=new Vector3(50,500,0);foot.enabled=false;foot.enabled=true;Physics.SyncTransforms();
            foot.UpdateMotion(true,false,false,0);footObject.transform.position+=Vector3.right*1.3f;foot.UpdateMotion(true,true,false,2);
            Check(footAudio.isPlaying&&Mathf.Abs(footAudio.pitch-1)<.03f,"walking footfall "+kind);
            var selected=(FootstepSurfaceKind)typeof(FootstepManager).GetField("surface",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(foot);
            Check(selected==kind,"ground material selects "+kind);
            yield return new WaitForSecondsRealtime(.25f);
            footObject.transform.position+=Vector3.right*1.8f;foot.UpdateMotion(true,true,false,5);Check(Mathf.Abs(footAudio.pitch-1.04f)<.03f,"running cadence");
            yield return new WaitForSecondsRealtime(.25f);
            footObject.transform.position+=Vector3.right;foot.UpdateMotion(true,true,true,1);Check(Mathf.Abs(footAudio.pitch-.92f)<.03f,"crouching footfall");
            foot.UpdateMotion(false,false,false,0);yield return new WaitForSecondsRealtime(.2f);foot.UpdateMotion(true,false,false,0);Check(Mathf.Abs(footAudio.pitch-.86f)<.03f,"landing footfall");
            Destroy(floor);yield return null;
        }
        Destroy(footObject);Log("FOOTFALL_RUNTIME_PASS five authored materials, walking/running/crouching/landing audio");
        Finish(true,"connection, FIFO, pooling, spatial audio, surface/action footfalls");
    }
}
#endif
