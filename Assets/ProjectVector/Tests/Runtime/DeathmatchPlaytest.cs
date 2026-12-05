#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// Explicit six-process local QA. Never supplies damage, kills, HP, respawns or
// results. Mouse/keyboard events exercise the normal gameplay input and raycast.
// Fixture travel only stages encounters; the independent movement probe uses CC.
public sealed class DeathmatchPlaytest : MonoBehaviour
{
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Plan { public Vector3[] points; }
    string root, account; int index; bool finished; Keyboard keyboard; Mouse mouse;
    NetworkManager Net => NetworkManager.Instance;
    PlayerIdentity Me => Net ? Net.MyPlayer : null;
    uint Life => Net ? (uint)typeof(NetworkManager).GetField("deathmatchLife",Private).GetValue(Net) : 0;
    static string[] Accounts => Enumerable.Range(0,6).Select(i=>"dmqa"+i).ToArray();
    string PathFor(string suffix) => Path.Combine(root,account+suffix);
    void Write(string suffix,string value)
    {
        // Status is diagnostic; a monitor briefly reading it must not abort gameplay.
        for(int retry=0;retry<5;retry++) try {File.WriteAllText(PathFor(suffix),value);return;}
        catch(IOException) {System.Threading.Thread.Sleep(10);}
        if(suffix!=".status")throw new IOException("Unable to write QA checkpoint "+suffix);
    }
    void Stage(string value) {Debug.Log("[DM UNITY QA] "+account+" "+value);Write(".status",value);File.AppendAllText(PathFor(".events"),DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+" "+value+"\n");}
    bool All(string suffix)=>Accounts.All(a=>File.Exists(Path.Combine(root,a+suffix)));
    void Check(bool ok,string message){if(!ok)throw new InvalidOperationException("DM UNITY QA: "+message);}
    void Shot(string stage){ScreenCapture.CaptureScreenshot(PathFor("-"+stage+".png"));}
    void Finish(string message){if(finished)return;finished=true;Stage(message);Write(".done",message);Application.Quit(message.StartsWith("PASS")?0:2);}
    void Error(string message,string stack,LogType type){if(type==LogType.Exception || type==LogType.Assert){File.AppendAllText(PathFor(".exceptions"),message+"\n"+stack+"\n");Finish("FAIL: "+message);}}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot()
    {
        if(Environment.GetEnvironmentVariable("VECTOR_DM_QA")!="six-unity-deathmatch" || FindFirstObjectByType<DeathmatchPlaytest>())return;
        string user=Environment.GetEnvironmentVariable("VECTOR_DM_ACCOUNT"),output=Environment.GetEnvironmentVariable("VECTOR_DM_ROOT");
        if(!Accounts.Contains(user) || string.IsNullOrEmpty(output) || !Directory.Exists(output))return;
        var go=new GameObject("OptInDeathmatchPlaytest");DontDestroyOnLoad(go);
        var qa=go.AddComponent<DeathmatchPlaytest>();qa.root=output;qa.account=user;qa.index=Array.IndexOf(Accounts,user);
        Application.logMessageReceived+=qa.Error;qa.StartCoroutine(qa.Run());qa.StartCoroutine(qa.Watchdog());qa.StartCoroutine(qa.CaptureLoading());
    }
    IEnumerator CaptureLoading()
    {
        while(!DeathmatchView.Instance || !DeathmatchView.Instance.LoadingVisible || FindFirstObjectByType<MapIntroPresentation>()?.IsPlaying==true)yield return null;
        yield return new WaitForSecondsRealtime(.25f);
        Check(DeathmatchView.Instance.loadingCards.Length==6,"six loading cards");Shot("loading");
    }
    IEnumerator Watchdog(){yield return new WaitForSecondsRealtime(600);Finish("FAIL: overall timeout");}
    IEnumerator Wait(Func<bool> condition,string name,float timeout=90)
    {
        Stage(name);float end=Time.realtimeSinceStartup+timeout;
        while(!condition()){Check(Time.realtimeSinceStartup<end,"timeout "+name);if(finished)yield break;yield return null;}
    }
    void Keys(params Key[] keys){keyboard.MakeCurrent();InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));}
    void Fire(bool held){mouse.MakeCurrent();var state=new MouseState();if(held)state=state.WithButton(MouseButton.Left);InputSystem.QueueStateEvent(mouse,state);}
    IEnumerator Press(Key key,float duration=.2f){Keys(key);yield return new WaitForSecondsRealtime(duration);Keys();yield return new WaitForSecondsRealtime(.2f);}
    IEnumerator Click(){Fire(true);yield return new WaitForSecondsRealtime(.15f);Fire(false);yield return new WaitForSecondsRealtime(.2f);}
    void Aim(Vector3 point)
    {
        var control=Me.GetComponent<PlayerCameraController>();var cam=control.PlayerCamera;var look=control.CameraLook;
        for(int i=0;i<2;++i){var rot=Quaternion.LookRotation(point-cam.transform.position).eulerAngles;look.ResetLookRotation(rot.y);float pitch=Mathf.DeltaAngle(0,rot.x);typeof(FPSCameraLook).GetField("xRotation",Private).SetValue(look,pitch);look.transform.localRotation=Quaternion.Euler(pitch,0,0);if(cam.transform!=look.transform)cam.transform.localRotation=Quaternion.identity;}
    }
    Vector3 Ground(Vector3 p)
    {
        var hits=Physics.RaycastAll(p+Vector3.up*3,Vector3.down,8,~0,QueryTriggerInteraction.Ignore).Where(h=>!h.collider.GetComponentInParent<PlayerIdentity>() && h.normal.y>.65f).OrderBy(h=>Mathf.Abs(h.point.y-p.y)).ToArray();
        return hits.Length>0?hits[0].point+Vector3.up*.04f:p;
    }
    bool Free(Vector3 p)=>!Physics.OverlapCapsule(p+Vector3.up*.45f,p+Vector3.up*1.5f,.32f,~0,QueryTriggerInteraction.Ignore).Any(c=>!c.GetComponentInParent<PlayerIdentity>());
    bool Clear(Vector3 a,Vector3 b)=>!Physics.RaycastAll(a,b-a,Vector3.Distance(a,b),~0,QueryTriggerInteraction.Ignore).Any(h=>!h.collider.GetComponentInParent<PlayerIdentity>());
    Plan MakePlan()
    {
        Physics.SyncTransforms();var candidates=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Where(p=>p.PlayerId!=0).Select(p=>p.transform.position).ToArray();
        foreach(var center in candidates.OrderBy(p=>Vector3.Distance(p,Me.transform.position)))
        {
            var points=new System.Collections.Generic.List<Vector3>{Ground(center)};
            for(float radius=3;radius<=7 && points.Count<6;radius+=1)
            for(int a=0;a<24 && points.Count<6;++a){var p=Ground(center+Quaternion.Euler(0,a*15,0)*Vector3.forward*radius);if(Mathf.Abs(p.y-center.y)>.4f||!Free(p)||!Clear(center+Vector3.up*1.4f,p+Vector3.up*1.4f)||points.Any(q=>Vector3.Distance(q,p)<1.6f))continue;points.Add(p);}
            if(points.Count==6)return new Plan{points=points.ToArray()};
        }
        throw new InvalidOperationException("DM UNITY QA: no unobstructed six-player encounter fixture");
    }
    IEnumerator Position(Vector3 destination)
    {
        var me=Me;var movement=me.GetComponent<PlayerMovement>();var cc=me.GetComponent<CharacterController>();
        movement.enabled=false;cc.enabled=false;float until=Time.realtimeSinceStartup+60;
        while(Me && !me.GetComponent<PlayerHP>().IsDead && Vector3.Distance(me.transform.position,destination)>.06f)
        {
            Check(Time.realtimeSinceStartup<until,"fixture movement rejected");me.transform.position=Vector3.MoveTowards(me.transform.position,destination,5*Time.unscaledDeltaTime);
            var p=me.transform.position;Net.SendMoveState(p.x,p.y,p.z,me.transform.eulerAngles.y,0,1,false);yield return null;
        }
        if(me){cc.enabled=!me.GetComponent<PlayerHP>().IsDead;movement.enabled=true;}
        yield return new WaitForSecondsRealtime(.4f);
    }
    IEnumerator SettingsProbe()
    {
        yield return Press(Key.Escape,.08f);var panel=VectorSettingsPanel.Instance;
        Check(panel && panel.IsOpen && Cursor.visible,"Esc opens shared settings");
        panel.tabs[2].onClick.Invoke();panel.rows.Single(r=>r.key=="MouseSensitivity_General").slider.value=.7f;
        panel.tabs[5].onClick.Invoke();panel.rows.Single(r=>r.key=="MasterVolume").slider.value=40;
        Check(Mathf.Abs(AudioListener.volume-.4f)<.01f,"master audio applied immediately");
        foreach(var key in VectorAudio.Keys)
        {
            panel.rows.Single(r=>r.key==key).slider.value=25;
            Check(VectorAudio.Mixer.GetFloat(key,out float db) && Mathf.Abs(db-20*Mathf.Log10(.25f))<.01f,"mixer gain "+key+" db="+db+" setting="+VectorSettingsData.Get(key)+" sources="+string.Join(",",FindObjectsByType<VectorAudio>(FindObjectsInactive.Include,FindObjectsSortMode.None).Select(a=>a.name+":"+a.isActiveAndEnabled+":"+typeof(VectorAudio).GetField("started",Private)?.GetValue(a))));
        }
        Shot("settings-audio");
        yield return Press(Key.Escape,.08f);Check(!panel.IsOpen && !VectorSettingsPanel.BlocksInput && Cursor.lockState==CursorLockMode.Locked,"Esc restores gameplay cursor/input");
        var look=Me.GetComponent<PlayerCameraController>().CameraLook;float yaw=look.GetYaw();
        InputSystem.QueueDeltaStateEvent(mouse.delta,new Vector2(10,0));yield return new WaitForSecondsRealtime(.15f);
        Check(Mathf.Abs(Mathf.DeltaAngle(yaw,look.GetYaw())-1.4f)<.15f,"changed sensitivity affects actual mouse look");
        // Actual weapon sample through the native mixer; change gain during playback.
        var probe=new GameObject("Opt-in audio probe").AddComponent<AudioSource>();probe.clip=Me.GetComponent<PlayerItem>().GetCurrentWeapon().Data.gunSound;probe.loop=true;probe.volume=.15f;
        VectorAudio.Route(probe,"WeaponVolume");probe.Play();VectorSettingsData.Set("WeaponVolume",100);
        var samples=new float[1024];float audible=0,muted=0;
        for(int i=0;i<12;i++){yield return new WaitForSecondsRealtime(.05f);AudioListener.GetOutputData(samples,0);audible=Mathf.Max(audible,samples.Max(v=>Mathf.Abs(v)));}
        VectorSettingsData.Set("WeaponVolume",0);yield return new WaitForSecondsRealtime(.2f);
        for(int i=0;i<12;i++){yield return new WaitForSecondsRealtime(.05f);AudioListener.GetOutputData(samples,0);muted=Mathf.Max(muted,samples.Max(v=>Mathf.Abs(v)));}
        probe.Stop();Destroy(probe.gameObject);VectorSettingsData.Set("WeaponVolume",100);
        Check(audible>.00001f && muted<audible*.03f,"rendered audio attenuation audible="+audible+" muted="+muted);
        Check(!FindObjectsByType<VectorVoicePanel>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(p=>p.openButton.gameObject.activeInHierarchy||p.hudRows.Any(r=>r.activeInHierarchy)),"DM team voice UI hidden");
        Check(!VectorVoiceChat.Instance || (!VectorVoiceChat.Instance.Transmitting && string.IsNullOrEmpty(VectorVoiceChat.Instance.Channel)),"DM has no voice transmission/channel");
        Stage("SETTINGS_PASS Esc, sensitivity, category mixer/native audio, no team voice");
    }
    IEnumerator Run()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=20;QualitySettings.SetQualityLevel(0,true);
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        foreach(var device in InputSystem.devices.Where(d=>d.enabled&&(d is Keyboard||d is Mouse)).ToArray())InputSystem.DisableDevice(device);
        keyboard=InputSystem.AddDevice<Keyboard>();mouse=InputSystem.AddDevice<Mouse>();keyboard.MakeCurrent();mouse.MakeCurrent();
        yield return Wait(()=>Net && Net.IsConnected,"connected");
        Net.SendLogin(account,Environment.GetEnvironmentVariable("VECTOR_DM_PASSWORD"));
        Environment.SetEnvironmentVariable("VECTOR_DM_PASSWORD",null);
        yield return Wait(()=>Net.IsAuthenticated,"authenticated",20);
        FindFirstObjectByType<LoginUI>().OnClickEnter();
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby" && Net.MyPlayerId!=0 && LobbySocialController.Instance,"lobby");
        yield return new WaitForSecondsRealtime(2);
        var game=FindFirstObjectByType<GamePanelController>(FindObjectsInactive.Include);game.OpenPartyLobby();
        yield return new WaitForSecondsRealtime(.5f);
        game.OnClickNormalGameButton();var menu=FindFirstObjectByType<NormalModeMenu>(FindObjectsInactive.Include);
        Check(menu.IsOpen,"normal mode dropdown did not open");menu.deathmatchButton.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.5f);Check(menu.deathmatchCheck.activeSelf,"deathmatch row selection");Shot("mode");
        Write(".ready",Net.MyPlayerId.ToString());yield return Wait(()=>All(".ready"),"six rendered clients ready");
        game.OnClickTempGameStart();
        yield return Wait(()=>LobbySocialController.Instance.readyPanel.activeSelf,"match ready");
        LobbySocialController.Instance.acceptReady.onClick.Invoke();
        yield return Wait(()=>Me && FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Count(p=>p.PlayerId!=0)==6 && Life>0,"six actors spawned",120);
        Check(ClientMatchContext.State.IsDeathmatch,"wrong match mode");
        Check(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,"graphics disabled");
        Check(Me.GetComponent<PlayerCameraController>().PlayerCamera.enabled,"player camera disabled");
        Check(Me.GetComponent<PlayerCameraController>().PlayerCamera.transform.position.y-Me.transform.position.y>1,"camera buried at spawn");
        Check(!ClientMatchContext.State.AllowsSkills && !ClientMatchContext.State.AllowsArmor,"deathmatch restrictions");
        if(ClientMatchContext.State.CanSelectDeathmatchWeapon)Net.SendDeathmatchWeaponSelection(3);
        yield return Wait(()=>ClientMatchContext.State.Phase==ClientMatchPhase.Playing,"10-second preparation");
        yield return Wait(()=>Me.GetComponent<PlayerItem>().GetCurrentWeapon()!=null,"initial weapon",5);
        Stage("PLAYING map="+SceneManager.GetActiveScene().name+" renderer="+SystemInfo.graphicsDeviceName+" life="+Life);
        Shot("spawn");
        Check(Me.GetComponent<PlayerHP>().CurrentHP==100 && Me.GetComponent<PlayerHP>().CurrentBarrier==0,"initial HP/armor");
        var start=Me.transform.position;var look=Me.GetComponent<PlayerCameraController>().CameraLook;
        for(int direction=0;direction<4 && Vector3.Distance(start,Me.transform.position)<.3f;direction++)
        {look.ResetLookRotation(direction*90);yield return Press(Key.W,.7f);}
        Check(Vector3.Distance(start,Me.transform.position)>.3f,"W input did not move character");
        Stage("MOVE_PASS displacement="+Vector3.Distance(start,Me.transform.position));
        var weapon=Me.GetComponent<PlayerItem>().GetCurrentWeapon();Check(weapon.GetWeaponId()==3,"server-selected primary not equipped");int ammo=weapon.CurrentAmmo;
        Aim(Me.transform.position+Vector3.up*30);yield return Click();
        Check(weapon.CurrentAmmo<ammo,"mouse fire did not consume real ammunition");
        yield return Press(Key.R);yield return Wait(()=>!Me.GetComponent<PlayerItem>().IsReloading && weapon.CurrentAmmo==weapon.MagazineCapacity,"reload restored magazine",10);
        Check(!ClientMatchContext.CanOpenStore(false),"store open while alive");
        yield return SettingsProbe();
        Keys(Key.Tab);yield return new WaitForSecondsRealtime(.4f);
        Check(DeathmatchView.Instance && DeathmatchView.Instance.BoardVisible && DeathmatchView.Instance.VisibleRowCount==6,"Tab must show six ranked players: visible="+DeathmatchView.Instance?.BoardVisible+" rows="+DeathmatchView.Instance?.VisibleRowCount+" gameplay="+MatchManager.Instance.IsGameplayVisible+" key="+keyboard.tabKey.isPressed);Shot("scoreboard");
        Keys();yield return new WaitForSecondsRealtime(.3f);Check(!DeathmatchView.Instance.BoardVisible,"Tab release closes scoreboard");
        Write(".probed","movement/fire/reload/Tab");yield return Wait(()=>All(".probed"),"six gameplay input probes");
        if(index==0){var plan=MakePlan();File.WriteAllText(Path.Combine(root,"plan.json.tmp"),JsonUtility.ToJson(plan));File.Move(Path.Combine(root,"plan.json.tmp"),Path.Combine(root,"plan.json"));}
        yield return Wait(()=>File.Exists(Path.Combine(root,"plan.json")),"encounter plan");
        var encounter=JsonUtility.FromJson<Plan>(File.ReadAllText(Path.Combine(root,"plan.json")));
        if(index==0)yield return Shoot(encounter);else yield return RespawnTarget(encounter);
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Result" && MatchResultCache.members.Count==6,"six-player result",30);
        Check(MatchResultCache.matchType==3 && MatchResultCache.LeadingKills==30,"30-kill result");
        Check(MatchResultCache.hasExperience && MatchResultCache.experienceReward==(index==0?75:50),"XP result");
        Check(MatchResultCache.freeCurrencyReward==50 && MatchResultCache.rankPointDelta==0,"half currency / no ranked impact");
        var result=FindFirstObjectByType<ResultVictorySequence>();yield return new WaitForSecondsRealtime(1);result.ShowRewards();yield return new WaitForSecondsRealtime(.5f);
        Check(result.rewardPage.activeInHierarchy && result.pageFade.alpha>.95f && result.level.text.Contains("EXP +"+(index==0?75:50)),"visible earned XP");
        Shot("result");Stage("RESULT_PASS kills="+MatchResultCache.members.First(p=>p.playerId==Net.MyPlayerId).kills+" xp="+MatchResultCache.experienceReward);
        Write(".result","pass");yield return Wait(()=>All(".result"),"all six result scenes");yield return new WaitForSecondsRealtime(2);
        Net.SendResultLeave();yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby","return to lobby");
        yield return new WaitForSecondsRealtime(2);Shot("returned");yield return new WaitForSecondsRealtime(1);
        Finish("PASS: six Unity clients, actual rendered map, virtual W/fire/reload, real hit/HP/death/respawn, 30 kills, result/XP and lobby return");
    }
    IEnumerator RespawnTarget(Plan plan)
    {
        int deaths=0;uint life=Life;
        while(Me && SceneManager.GetActiveScene().name!="Result")
        {
            yield return Position(plan.points[index]);if(!Me)yield break;
            Write(".positioned",life.ToString());Shot(deaths==0?"encounter":"respawn");
            while(Me && !Me.GetComponent<PlayerHP>().IsDead && SceneManager.GetActiveScene().name!="Result")yield return null;
            if(!Me || SceneManager.GetActiveScene().name=="Result")break;
            float died=Time.realtimeSinceStartup;deaths++;Stage("DEAD life="+life);if(deaths==1)Shot("dead");
            yield return Wait(()=>ClientMatchContext.CanOpenStore(false)||ClientMatchContext.State.Phase==ClientMatchPhase.Ended||!Me,"death shop or match completion",1);
            if(!Me || ClientMatchContext.State.Phase==ClientMatchPhase.Ended || SceneManager.GetActiveScene().name=="Result")break;
            if(deaths==1)
            {
                yield return Press(Key.B,.05f);Check(StorePanelUI.Instance.IsOpen(),"B opens free death shop");
                var option=FindObjectsByType<StoreItemButton>(FindObjectsSortMode.None).First(b=>(int)typeof(StoreItemButton).GetField("itemId",Private).GetValue(b)==3);
                ((UnityEngine.UI.Button)typeof(StoreItemButton).GetField("button",Private).GetValue(option)).onClick.Invoke();
                Shot("death-shop");StorePanelUI.Instance.Close();
                yield return Press(Key.Escape,.05f);Check(VectorSettingsPanel.Instance.IsOpen,"Esc while dead");
                VectorSettingsPanel.Instance.tabs[5].onClick.Invoke();VectorSettingsPanel.Instance.rows.Single(r=>r.key=="SkillVolume").slider.value=30;
                Shot("dead-settings");
            }
            else Net.SendDeathmatchWeaponSelection(3);
            while(Me && Life==life && SceneManager.GetActiveScene().name!="Result")yield return null;
            if(!Me || SceneManager.GetActiveScene().name=="Result")break;
            float delay=Time.realtimeSinceStartup-died;Check(delay>=1.5f && delay<3.5f,"respawn delay "+delay);life=Life;
            yield return new WaitForSecondsRealtime(.2f);
            if(deaths==1)
            {
                Check(VectorSettingsPanel.Instance.IsOpen && Cursor.visible,"settings survives respawn");
                yield return Press(Key.Escape,.05f);Check(!VectorSettingsPanel.Instance.IsOpen && Cursor.lockState==CursorLockMode.Locked,"close settings after respawn");
                Stage("RESPAWN_SETTINGS_PASS free shop, Esc while dead, cursor restored after respawn");
            }
            Check(Me.GetComponent<PlayerCameraController>().PlayerCamera.transform.position.y-Me.transform.position.y>1,"camera buried after respawn");
            Check(Me.GetComponent<PlayerHP>().CurrentHP==100 && !Me.GetComponent<PlayerDeathController>().IsDead,"respawn HP/death state");
            var weapon=Me.GetComponent<PlayerItem>().GetCurrentWeapon();Check(weapon && weapon.CurrentAmmo==weapon.MagazineCapacity,"respawn magazine");
            Check(!SpectatorManager.Instance || !SpectatorManager.Instance.IsSpectating,"spectator did not stop");
            Check(Me.GetComponent<CharacterController>().enabled && Me.GetComponent<PlayerCameraController>().PlayerCamera.enabled,"respawn movement/camera");
            Stage("RESPAWN_PASS life="+life+" delay="+delay+" ammo="+weapon.CurrentAmmo);
        }
    }
    IEnumerator Shoot(Plan plan)
    {
        yield return Position(plan.points[0]);yield return Wait(()=>AllTargetsPositioned(),"all five targets positioned",60);Shot("encounter");
        float until=Time.realtimeSinceStartup+285;int frames=0;
        while(Me && SceneManager.GetActiveScene().name!="Result")
        {
            Check(Time.realtimeSinceStartup<until,"30 real kills timed out");var item=Me.GetComponent<PlayerItem>();var weapon=item.GetCurrentWeapon();
            if(item.IsReloading){Fire(false);yield return null;continue;}
            if(weapon.CurrentAmmo==0){Fire(false);yield return Press(Key.R);continue;}
            var cam=Me.GetComponent<PlayerCameraController>().PlayerCamera;Physics.SyncTransforms();
            var targets=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Where(p=>p.PlayerId!=Net.MyPlayerId && p.PlayerId!=0 && !p.GetComponent<PlayerHP>().IsDead).OrderBy(p=>Vector3.Distance(p.transform.position,Me.transform.position));
            Collider exposed=null;PlayerIdentity victim=null;
            foreach(var target in targets)
            foreach(var hit in target.GetComponentsInChildren<HitCollider>().OrderBy(h=>h.Part==HitPart.Head?0:1))
            {
                var collider=hit.GetComponent<Collider>();if(!collider || !collider.enabled || collider.isTrigger)continue;
                if(WeaponShotTrace.FirstHit(new Ray(cam.transform.position,collider.bounds.center-cam.transform.position),100,~0,Me,Me.transform,out var result) && result.collider.GetComponentInParent<PlayerIdentity>()==target){exposed=collider;victim=target;break;}
                if(exposed)break;
            }
            if(exposed){Aim(exposed.bounds.center);yield return Click();}else{Fire(false);yield return new WaitForSecondsRealtime(.1f);}
            if(Me && ++frames%40==0)
            {
                Stage("COMBAT live="+targets.Count()+" ammo="+weapon.CurrentAmmo);Shot("combat-"+frames);
                Fire(false);Keys(Key.Tab);yield return new WaitForSecondsRealtime(.3f);
                if(Me && SceneManager.GetActiveScene().name!="Result")
                {
                    var view=DeathmatchView.Instance;var rows=Net.GetDeathmatchStandings();
                    Check(view.BoardVisible && view.VisibleRowCount==6,"combat scoreboard visible");
                    Check(rows[0].playerId==Net.MyPlayerId && rows[0].kills>0,"live kill ranking");
                    Check(view.rowRanks[0].text=="1" && view.rowNames[0].text.Contains("[나]"),"leader row binding");
                    Shot("ranked-"+frames);
                }
                Keys();yield return new WaitForSecondsRealtime(.2f);
            }
        }
        Fire(false);
    }
    bool AllTargetsPositioned()=>Accounts.Skip(1).All(a=>File.Exists(Path.Combine(root,a+".positioned")));
}
#endif
