#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.EventSystems;
using System.Collections.Generic;

// Compiled only into the local check build. Exercise the shipped scenes with
// scripted server responses, without connecting to or changing a live account.
public sealed class ViewCheckPlayer : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static T Get<T>(object o,string name) => (T)o.GetType().GetField(name,Private).GetValue(o);
    static void Require(bool ok,string label) { if(!ok) throw new Exception("VIEWS FAIL "+label); }
    static string output;
    int errors;
    float deadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Run()
    {
        var args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,"-verify-views");
        if(i<0) return;
        output=args[i+1];
        Directory.CreateDirectory(output);
        var network=NetworkManager.Instance;
        Require(network,"Network bootstrap");
        network.enabled=false; // before Start and the external connection
        typeof(NetworkManager).GetField("myPlayerId",Private).SetValue(network,1u);
        var runner=new GameObject("ViewCheck").AddComponent<ViewCheckPlayer>();
        DontDestroyOnLoad(runner.gameObject);
        Application.runInBackground=true;
        runner.deadline=Time.realtimeSinceStartup+480;
        Application.logMessageReceived+=runner.Log;
        runner.StartCoroutine(runner.Verify());
    }
    void Update()
    {
        if(Time.realtimeSinceStartup>deadline) { Debug.LogError("VIEWS timeout"); Application.Quit(3); }
    }
    void Log(string text,string stack,LogType type)
    {
        if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) errors++;
        if(type==LogType.Exception && (text.Contains("VIEWS FAIL") || stack.Contains(nameof(ViewCheckPlayer)))) Application.Quit(2);
    }
    static Camera view;

    static bool HasImage(Texture2D texture)
    {
        for (int y=50;y<texture.height;y+=90)
            for (int x=50;x<texture.width;x+=120)
                if (texture.GetPixel(x,y).maxColorComponent>.15f) return true;
        return false;
    }

    // Keep the overlay independent of the world depth buffer, just as it is on
    // the player display. A canvas attached to the perspective camera can clip
    // through the first-person mesh, even at a very small plane distance.
    static Camera hudCamera;
    static Camera GetHudCamera(int height)
    {
        if(!hudCamera)
        {
            var go=new GameObject("ViewCheckOverlayCamera");
            go.hideFlags=HideFlags.HideAndDontSave;
            go.transform.position=new Vector3(-10000,-10000,-10000);
            hudCamera=go.AddComponent<Camera>();
            hudCamera.enabled=false;
            hudCamera.orthographic=true;
            hudCamera.nearClipPlane=.1f;
            hudCamera.farClipPlane=10;
            hudCamera.cullingMask=~0; // authored children can use different layers
            var data=hudCamera.GetUniversalAdditionalCameraData();
            hudCamera.clearFlags=CameraClearFlags.SolidColor;
            hudCamera.allowHDR=false;
            hudCamera.allowMSAA=false;
            data.renderPostProcessing=false;
            data.renderShadows=false;
        }
        hudCamera.orthographicSize=height*.5f;
        return hudCamera;
    }

    // Same two-background coverage calculation as RankedCaptureTest. URP can
    // clear the destination for a second camera, and UI shaders differ in how
    // they write alpha. Render the live HUD twice in the same frame instead.
    static readonly bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
    static readonly float[] decode=Enumerable.Range(0,256)
        .Select(i=>linear ? Mathf.GammaToLinearSpace(i/255f) : i/255f).ToArray();
    static readonly byte[] encode=Enumerable.Range(0,65536)
        .Select(i=>(byte)Mathf.RoundToInt(255*(linear ? Mathf.LinearToGammaSpace(i/65535f) : i/65535f))).ToArray();

    static byte Composite(byte world,byte dark,byte light)
    {
        if(dark==0 && light==255) return world;
        if(dark==light) return dark;
        float value=decode[dark]+decode[world]*Mathf.Clamp01(decode[light]-decode[dark]);
        return encode[Mathf.RoundToInt(65535*Mathf.Clamp01(value))];
    }

    internal static void RenderView(Camera camera,Texture2D texture,bool ui)
    {
        var overlays=FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Where(c=>ui && c.isActiveAndEnabled && c.isRootCanvas && c.renderMode==RenderMode.ScreenSpaceOverlay)
            .Select(c=>new {canvas=c,cam=c.worldCamera,plane=c.planeDistance}).ToArray();
        var previous=RenderTexture.active;
        var target=camera.targetTexture;
        var hud=overlays.Length>0 ? GetHudCamera(texture.height) : null;
        var rt=RenderTexture.GetTemporary(texture.width,texture.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        void Read(Camera source)
        {
            source.Render();
            RenderTexture.active=rt;
            texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
        }
        try
        {
            camera.targetTexture=rt;
            if(hud) hud.targetTexture=rt;
            foreach(var item in overlays)
            {
                item.canvas.enabled=false;
                item.canvas.renderMode=RenderMode.ScreenSpaceCamera;
                item.canvas.worldCamera=hud;
                item.canvas.planeDistance=1;
            }
            Read(camera);
            if(hud)
            {
                var world=texture.GetPixels32();
                foreach(var item in overlays) item.canvas.enabled=true;
                Canvas.ForceUpdateCanvases();
                hud.backgroundColor=Color.black;
                Read(hud);
                var dark=texture.GetPixels32();
                hud.backgroundColor=Color.white;
                Read(hud);
                var light=texture.GetPixels32();
                for(int i=0;i<world.Length;i++)
                {
                    var a=dark[i]; var b=light[i];
                    if(a.r==0 && a.g==0 && a.b==0 && b.r==255 && b.g==255 && b.b==255) continue;
                    var w=world[i];
                    world[i]=new Color32(Composite(w.r,a.r,b.r),Composite(w.g,a.g,b.g),Composite(w.b,a.b,b.b),255);
                }
                texture.SetPixels32(world);
            }
            texture.Apply(false);
        }
        finally
        {
            camera.targetTexture=target;
            if(hud) hud.targetTexture=null;
            foreach(var item in overlays)
            {
                item.canvas.worldCamera=item.cam;
                item.canvas.planeDistance=item.plane;
                item.canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                item.canvas.enabled=true;
            }
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    internal static void CaptureLiveView(string file,Camera camera)
    {
        var frame=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        try
        {
            RenderView(camera,frame,true);
            Require(HasImage(frame),"blank live frame "+file);
            File.WriteAllBytes(file,frame.EncodeToPNG());
        }
        finally { Destroy(frame); }
    }

    static void Shot(string key,Camera observer=null)
    {
        var screenshot=ScreenCapture.CaptureScreenshotAsTexture();
        if(observer || !HasImage(screenshot))
        {
            Debug.Log("VIEWS offscreen "+key);
            if(!observer && !key.EndsWith("-pick") && !key.EndsWith("-solo") && !key.EndsWith("-teams") && MiniMapCamera.Instance && !MiniMapCamera.Instance.TacticalPlan)
            {
                var minimap=MiniMapCamera.Instance.Camera;
                Require(minimap.isActiveAndEnabled && minimap.targetTexture,"mini camera "+key);
                minimap.Render();
            }
            RenderView(observer?observer:view,screenshot,!observer);
        }
        Require(HasImage(screenshot),"black frame "+key);
        File.WriteAllBytes(Path.Combine(output,key+".png"),screenshot.EncodeToPNG());
        Destroy(screenshot);
        Debug.Log("VIEWS screenshot "+key);
    }
    static readonly bool Film = Environment.GetCommandLineArgs().Contains("-film-showcase");
    static IEnumerator FilmFrames(string clip,int first,int count,Camera cam,bool ui,Action<int> before=null)
    {
        var dir=Directory.CreateDirectory(Path.Combine(output,clip));
        float previous=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/30;
        var image=new Texture2D(1920,1080,TextureFormat.RGB24,false);
        var end=new WaitForEndOfFrame();
        try
        {
            for(int i=0;i<count;i++)
            {
                yield return null;
                yield return end;
                before?.Invoke(i);
                RenderView(cam,image,ui);
                File.WriteAllBytes(Path.Combine(dir.FullName,(first+i).ToString("D4")+".jpg"),image.EncodeToJPG(97));
            }
        }
        finally { Time.captureDeltaTime=previous;Destroy(image); }
    }

    static IEnumerator FilmReload(int role)
    {
        var item=view.GetComponentInParent<PlayerItem>();
        foreach(int id in role==0 ? new[]{8,0,11} : new[]{8})
        {
            var data=WeaponDropSpawner.Instance.GetWeaponData(id);
            item.ApplyPickedWeaponFromServer(data,data.magSize-1,data.maxReserveAmmo,notifySwitch:false);
            yield return new WaitForSeconds(.8f);
            Require(item.GetCurrentWeapon().Data==data,"reload selection");
            string key="Reload-"+role+"-"+id;
            var rig=item.GetComponentInChildren<ArmADS>();
            var rest=rig.transform.localPosition;
            int stop=10+Mathf.CeilToInt(data.reloadTime*30);
            // No authenticated local input in this player. Feed the normal reload
            // visual state and sample the same FP animation with and without the sleeve pass.
            // Unity caches skinned meshes within a frame. Run two complete animations
            // to compare the authored sleeve against the adjusted first-person pose.
            var shoulder=typeof(ArmADS).GetField("leftShoulder",Private);
            var bone=(Transform)shoulder.GetValue(rig);
            Require(bone,"left shoulder "+key);
            foreach(bool corrected in role==0 && Environment.GetCommandLineArgs().Contains("-compare-sleeve") ? new[]{false,true} : new[]{true})
            {
                try
                {
                    shoulder.SetValue(rig,corrected ? bone : null);
                    yield return FilmFrames(corrected?key:key+"-raw",0,stop+24,view,true,i=>{
                        if(i==10 || i==stop)item.SetReloadVisualFromServer(id,i==10);
                        if(i==18)Require(item.IsRemoteReloading && (rig.transform.localPosition-rest).sqrMagnitude>.0001f,"reload started "+key);
                        if(i>20 && i<stop && corrected)
                            Require(view.WorldToViewportPoint(bone.position).y<0,"shoulder offscreen "+key);
                    });
                }
                finally { shoulder.SetValue(rig,bone); }
                Require(!item.IsRemoteReloading && (rig.transform.localPosition-rest).sqrMagnitude<.001f,"reload restored "+key);
                yield return new WaitForSeconds(.35f);
            }
            Debug.Log("RELOAD FILM PASS "+key);
        }
    }

    static IEnumerator FilmSurface(string key)
    {
        var info=FindFirstObjectByType<MapInfo>();
        var weapon=view.GetComponentInParent<PlayerItem>().GetCurrentWeapon();
        var prefab=Get<GameObject>(weapon,"bulletPrefab");
        Require(info && prefab,"surface scene "+key);
        Physics.SyncTransforms();
        foreach(var spawn in info.attackSpawnPoints.Concat(info.defendSpawnPoints))
        for(int yaw=0;yaw<360;yaw+=15)
        {
            var origin=spawn.position+Vector3.up*1.45f;
            var rot=Quaternion.Euler(0,yaw,0);
            var dir=rot*Vector3.forward;
            if(!WeaponShotTrace.FirstHit(new Ray(origin,dir),25,~0,null,null,out var hit)
                ||hit.distance<4 || Vector3.Dot(dir,hit.normal)>-.75f || hit.collider.GetComponentInParent<PlayerItem>())continue;
            var cam=new GameObject("Surface check").AddComponent<Camera>();
            cam.enabled=false;cam.fieldOfView=68;cam.nearClipPlane=.03f;
            cam.transform.SetPositionAndRotation(origin,rot);
            yield return FilmFrames(key,0,66,cam,false,i=>{
                if(i!=12 && i!=25 && i!=32 && i!=39)return;
                var delta=rot*Vector3.right*(i==12?0:i==25?-.052f:i==32?.045f:.083f);
                var ray=(dir+delta).normalized;
                var shot=CombatEffectPool.Rent(prefab,origin,rot).GetComponent<Bullet>();
                shot.Init(null,100,880,ray,false,firedOrigin:origin+rot*new Vector3(.15f,-.15f,.65f));
                shot.Advance(.05f);
                if(i==12)Require(shot.HasFinished && Vector3.Distance(hit.point,shot.LastImpactPoint)<.01f,"first contact "+key);
            });
            Destroy(cam.gameObject);
            Debug.Log("VIEWS FILM "+key);
            yield break;
        }
        Require(false,"no visible surface "+key);
    }

    static void Reply(string method,byte[] body)
    {
        typeof(NetworkManager).GetMethod(method,Private).Invoke(NetworkManager.Instance,new object[]{body});
    }
    static void Click(Button button)
    {
        Require(button && button.isActiveAndEnabled && button.IsInteractable(),"button "+button);
        Canvas.ForceUpdateCanvases();
        var rect=(RectTransform)button.transform;
        var canvas=button.GetComponentInParent<Canvas>().rootCanvas;
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var pointer=new PointerEventData(EventSystem.current) {
            position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center))
        };
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer,hits);
        if(hits.Count==0 || hits[0].gameObject.GetComponentInParent<Button>()!=button)
            Debug.LogError($"VIEWS blocked {button.name} at {pointer.position}, hit {hits.FirstOrDefault().gameObject}");
        button.onClick.Invoke();
    }
    static readonly string[] RoleIds={"Initiator","Controller","Sentinel","Duelist"};
    static readonly string[] CharacterNames={"한별","세린","하은","도희"};

    IEnumerator CheckPick(PickManager pick,string key,int id)
    {
        ClientMatchContext.State.BeginMatch(ClientMatchMode.Standard,42);
        var state=new PickStateData{roomId=42,mapName=key,remainingSeconds=20};
        state.members.Add(new PickTeamMemberData{playerId=1,isMe=true,nickname="Preview",hoverCharacterId=-1,lockedCharacterId=-1});
        pick.OnRecvPickState(state);
        FindFirstObjectByType<MapIntroPresentation>(FindObjectsInactive.Include).Finish();
        pick.OnRecvPickTimer(PickPhase.PICKING,20);
        yield return null;
        var button=Get<PickCharacterButtonUI[]>(pick,"characterButtons")[id];
        Require(button.transform.Find("CharacterLabel").GetComponent<TMPro.TMP_Text>().text==CharacterNames[id],"pick strip name "+id);
        Click(Get<Button>(button,"button"));
        yield return new WaitForSecondsRealtime(.4f);
        var info=pick.GetCharacterData(id);
        var logo=Get<Image>(pick,"characterRoleImage");
        Require(logo.isActiveAndEnabled && logo.sprite.name==RoleIds[id]+"_Logo","role emblem "+id);
        Require(Get<TMPro.TMP_Text>(pick,"characterNameText").text==CharacterNames[id] &&
            Get<TMPro.TMP_Text>(pick,"characterRoleText").text==info.roleName,"two distinct header labels "+id);
        var skills=new[]{info.cSkill,info.qSkill,info.eSkill,info.xSkill};
        for(int n=0;n<4;n++)
        {
            int slot=(n+id+1)%4;
            string k="cqex"[slot].ToString();
            Click(Get<Button>(pick,k+"Button"));
            yield return null;
            var icon=Get<Image>(pick,k+"Image");
            Require(icon.isActiveAndEnabled && icon.sprite.name==RoleIds[id]+"_"+k.ToUpperInvariant() &&
                Get<TMPro.TMP_Text>(pick,"skillInfoText").text==skills[slot].skillDescription,"skill preview "+id+" "+k);
        }
        yield return new WaitForEndOfFrame();
        view=Camera.main ? Camera.main : FindObjectsByType<Camera>(FindObjectsSortMode.None).First(c=>c.enabled && !c.targetTexture);
        Shot(key+"-pick");
        Debug.Log("VIEWS verified pick "+RoleIds[id]);
    }

    IEnumerator CheckMatchArt(PickManager pick,int id,string key)
    {
        var data=pick.GetCharacterData(id);
        var hud=InGameUIManager.Instance;
        var skills=new[]{data.cSkill,data.qSkill,data.eSkill,data.xSkill};
        Require(SkillInventoryState.Character==data,"local character for store "+id);
        for(int i=0;i<4;i++)
        {
            var icon=Get<Image>(hud,"cqex"[i]+"SkillImage");
            Require(icon.isActiveAndEnabled && icon.sprite==skills[i].skillIcon,"HUD art "+id+" "+i);
        }
        Require(Get<Image>(hud,"charImage").sprite==data.characterImage,"HUD face "+id);
        var table=new ScoreboardData{roomId=1,firstHalfRounds=8,secondHalfRounds=9};
        for(int i=0;i<6;i++)
            table.members.Add(new ScoreboardMemberData{playerId=(uint)i+1,team=(byte)(i/3),slotIndex=(byte)(i%3),
                characterId=(i+id)%4,nickname="Player"+(i+1),hasLifeState=true,equipmentAlive=true,credits=1800});
        typeof(NetworkManager).GetField("latestScoreboardData",Private).SetValue(NetworkManager.Instance,table);
        var store=StorePanelUI.Instance;
        Require(store.IsOpen(),"automatic first buy "+key);
        store.Close();
        RoundManager.Instance.OnServerPrepareStarted();
        Require(!store.IsOpen(),"prepare tick kept shop closed");
        yield return new WaitForEndOfFrame();
        Shot(key+"-skills");
        var meshRoot=view.transform.parent;
        var meshes=meshRoot.GetComponentsInChildren<Renderer>(true)
            .Where(r=>r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        var flags=meshes.Select(r=>r.forceRenderingOff).ToArray();
        Require(meshRoot.name=="CameraRoot" && meshes.Any(r=>r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff),"visible local model before shop");
        store.TryOpen();
        yield return null;
        yield return new WaitForEndOfFrame();
        Require(store.IsOpen(),"store open "+id);
        var buttons=FindObjectsByType<StoreSkillButton>(FindObjectsSortMode.None);
        Require(buttons.Length==4,"four store skills");
        foreach(var b in buttons)
        {
            var icon=Get<Image>(b,"skillIcon");
            Require(icon.isActiveAndEnabled && icon.sprite==skills[(int)b.Slot].skillIcon,"store skill "+id+" "+b.Slot);
        }
        Require(Get<Image>(store,"playerCharacterImage").sprite==data.characterImage,"shop portrait "+id);
        Require(meshes.All(r=>!r || r.forceRenderingOff),"shop suppressed local meshes "+id);
        // Exercise the normal server phase handlers. Do not dismiss the store manually.
        RoundManager.Instance.OnServerPrepareStarted();
        store.SetCreditDirect(1800);
        yield return new WaitForEndOfFrame();
        Require(store.IsOpen() && Get<TMPro.TMP_Text>(store,"playerCreditText").text==StorePanelUI.FormatBalance(1800),
            "shop open and balance after preparation refresh "+key);
        Shot(key+"-shop");
        if(Film && id==0)
            yield return FilmFrames("store",0,90,view,true,i=>{
                if(i%30==0)TopInfoUI.Instance.SetTimer((ushort)(3-i/30));
                if(i==30)
                {
                    var receipt=new byte[5];
                    BitConverter.GetBytes(900).CopyTo(receipt,1);
                    Reply("HandleTeamPurchaseResult",receipt);
                }
                if(i>=32)
                    Require(Get<TMPro.TMP_Text>(store,"playerCreditText").text==StorePanelUI.FormatBalance(900),
                        "updated team purchase balance persisted");
                Require(store.IsOpen(),"store during buy");
            });
        Reply("HandleRoundTimer",System.BitConverter.GetBytes((ushort)100));
        Require(!store.IsOpen() && !RoundManager.Instance.IsBuyPhase,"server phase closed shop "+key);
        yield return null;
        yield return new WaitForEndOfFrame();
        Require(meshes.Select((r,i)=>!r || r.forceRenderingOff==flags[i]).All(v=>v),"restored local model "+id);
        Shot(key+"-closed");
        if(Environment.GetCommandLineArgs().Contains("-film-reload"))
        {
            var ammo=GameObject.Find("AmmoReadout");
            Require(ammo && ammo.GetComponentInParent<Canvas>().rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay,"ammo overlay "+id);
            yield return FilmReload(id);
            Require(ammo.GetComponentInParent<Canvas>().rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay,"ammo overlay restored "+id);
        }
        if(Film)
        {
            if(id==0)yield return FilmFrames("store",90,54,view,true,i=>{
                if(i==30)Reply("HandleRoundTimer",BitConverter.GetBytes((ushort)99));
            });
            yield return FilmSurface(key);
        }
        Debug.Log("VIEWS shop open/close restored "+meshes.Length+" meshes for "+RoleIds[id]);
        if(id==0)
        {
            var board=InGameScoreboardUI.Instance;
            Require(board,"normal scoreboard restored after solo loading");
            board.OnRecvScoreboardUpdate(table);
            yield return null;
            board.Open();
            Canvas.ForceUpdateCanvases();
            Require(board.IsOpen(),"scoreboard open");
            var faces=board.GetComponentsInChildren<Image>().Where(a=>a.sprite && a.sprite.name.EndsWith("Picker"));
            Require(faces.Select(f=>f.sprite).Distinct().Count()==4,"scoreboard portraits");
            Shot(key+"-scoreboard");
            board.Close();
        }
        store.TryOpen();
        Require(!store.IsOpen(),"no buying after timer");
        var tools=MatchTools.Instance;
        Require(tools && tools.catalog,"scene references");
        tools.enabled=false;
        tools.ShowBrief(true);
        yield return null;
        yield return new WaitForEndOfFrame();
        Require(tools.brief.activeInHierarchy && tools.face.preserveAspect && tools.face.sprite==tools.illustrations[id] && tools.skills.All(i=>i.sprite) &&
                tools.gear.Any(i=>i.enabled && i.sprite),"F1 data "+key);
        Shot(key+"-guide");
        tools.ShowBrief(false);
        tools.enabled=true;
        if(id==0 && ToolsCheck)
        {
            var local=NetworkManager.Instance.MyPlayer;
            var roster=new GameAllReadyData{roomId=1};
            for(uint i=1;i<=6;i++)roster.members.Add(new GameReadyMemberData{playerId=i,team=(byte)((i-1)/3)});
            tools.Bind(roster,local.transform);
            var fx=CombatMoments.Instance;
            fx.Begin(roster,local.transform,view);
            var settings=VectorSettingsPanel.Instance;
            settings.OpenFromEscape();
            yield return null;
            yield return new WaitForEndOfFrame();
            var button=settings.settings.GetComponent<SurrenderButton>();
            Require(button && !button.button.interactable && !tools.CanStart && !tools.Send(0),"early vote blocked");
            Shot("vote-locked");
            settings.Close();
            RoundManager.Instance.OnServerRoundReset(4,2,1);
            Require(!tools.CanStart,"last locked round");
            RoundManager.Instance.OnServerRoundReset(5,2,2);
            RoundManager.Instance.OnServerPrepareFinished();
            TopInfoUI.Instance.SetCurrentRoundRole(5);
            TopInfoUI.Instance.SetScoreByTeam(2,2);
            // Allow the round reset and phase announcement to finish before pausing.
            yield return new WaitForSecondsRealtime(4.2f);
            settings.OpenSettings();
            Require(!button.button.gameObject.activeSelf,"non-pause settings cannot propose");
            settings.Close();
            settings.OpenFromEscape();
            yield return null;
            yield return new WaitForEndOfFrame();
            Require(button.button.gameObject.activeInHierarchy && button.button.interactable && tools.CanStart,"vote available");
            Shot("vote-esc");
            Click(button.button);
            Require(button.label.text.Contains("찬성"),"confirm click");
            settings.Close();
            tools.ReceiveVote(new byte[]{1,0,0,0,5,1,2,0,18});
            yield return null;
            yield return new WaitForEndOfFrame();
            Require(tools.ballot.activeInHierarchy && tools.voteTitle.text.Contains("2 / 3"),"vote open");
            Shot("vote");
            tools.ReceiveVote(new byte[]{1,0,0,0,5,2,2,0,18});
            Require(tools.voteTitle.text=="항복 무산","vote rejected");
            yield return null;
            yield return new WaitForEndOfFrame();
            Shot("vote-rejected");
            tools.Bind(roster,local.transform);
            tools.ReceiveVote(new byte[]{1,0,0,0,5,3,3,1,0});
            yield return null;
            yield return new WaitForEndOfFrame();
            Require(tools.voteTitle.text=="전원 찬성","vote passed");
            Shot("vote-passed");
            tools.Bind(roster,local.transform);
            foreach(string kind in new[]{"victory","ace","clutch","loss"})
            {
                fx.ResetRound();
                if(kind=="ace")for(uint i=4;i<=6;i++)fx.Death(1,i,0,1);
                if(kind=="clutch"){fx.Death(4,2,1,0);fx.Death(4,3,1,0);}
                byte a=(byte)(kind=="loss"?2:3), b=(byte)(5-a);
                TopInfoUI.Instance.SetGameDescription("라운드 종료");
                TopInfoUI.Instance.SetScoreByTeam(a,b);
                CombatFeedbackUI.Instance.ShowRoundResult(0,(byte)(kind=="loss"?1:0),RoundWinReason.ATTACK_ELIMINATION,a,b);
                Require(fx.Ace==(kind=="ace") && fx.radiance.enabled==(kind!="loss"),"event "+kind);
                yield return FilmFrames(kind,0,49,view,true);
            }
            CombatFeedbackUI.Instance.ResetAll();
        }
        RoundManager.Instance.OnServerRoundReset(2,1,0);
        Require(store.IsOpen(),"next round reopens");
        store.Close();
        RoundManager.Instance.OnServerRoundReset(2,1,0);
        Require(!store.IsOpen(),"same round reset kept closed");
        RoundManager.Instance.OnServerPrepareFinished();
        Debug.Log("VIEWS verified HUD and store "+RoleIds[id]);
    }

    IEnumerator CheckBriefing(string key)
    {
        var loading=FindFirstObjectByType<MatchLoadingPanelUI>(FindObjectsInactive.Include);
        var intro=FindFirstObjectByType<MapIntroPresentation>(FindObjectsInactive.Include);
        var dm=DeathmatchView.Instance;
        Require(loading && intro && dm,"loading scene references");
        var disabled=new List<GameObject>();
        for(var t=loading.transform.parent;t;t=t.parent)if(!t.gameObject.activeSelf)disabled.Add(t.gameObject);
        foreach(var go in disabled)go.SetActive(true);
        var panel=loading.presentation;
        view=new GameObject("Loading capture").AddComponent<Camera>();
        view.enabled=false;
        view.cullingMask=LayerMask.GetMask("UI");
        var data=new MatchLoadingInfoData{roomId=42,defenseTeam=1};
        string[] names={"Preview","Ripple","North","Rook","Wave","Flint"};
        for(int i=0;i<6;i++)
            (i<3?data.attackMembers:data.defenseMembers).Add(new MatchLoadingMemberData
                {nickname=names[i],playerId=(uint)i+1,characterId=i%4,slotIndex=(byte)(i%3)});
        intro.Begin(new PickStateData{mapName=key,roomId=42});
        intro.Finish();
        foreach(bool solo in new[]{true,false})
        {
            ClientMatchContext.State.BeginMatch(solo?ClientMatchMode.Deathmatch:ClientMatchMode.Standard,42);
            loading.Show(data);
            yield return new WaitForSecondsRealtime(.8f);
            yield return new WaitForEndOfFrame();
            Require(dm.loadingRoot.activeInHierarchy==solo && dm.normalLoadingRoot.activeInHierarchy!=solo,"mode roots "+key);
            Require(dm.normalBoardHost.activeSelf!=solo,"mode scoreboard visibility "+key);
            var env=solo?panel.soloEnvironment:panel.teamEnvironment;
            Require(env.isActiveAndEnabled && env.texture && env.texture.name==key+" Briefing","map backdrop "+key);
            var faces=solo?dm.loadingPortraits:panel.portraits;
            Require(faces.Length==6 && faces.All(x=>x.isActiveAndEnabled && x.sprite && x.sprite.name.Contains("Illustration")),"six portraits "+key);
            if(solo)Require(dm.loadingRoles.Count(x=>x.text.StartsWith("나"))==1,"one local card");
            var labels=solo?dm.loadingRoles:panel.roles;
            for(int i=0;i<6;i++)Require(labels[i].text.EndsWith(CharacterNames[i%4]),"card name "+i);
            var series=solo?dm.loadingCards:panel.cards;
            for(int i=0;i<6;i++){
                var number=series[i].transform.Find("Serial").GetComponent<TMPro.TMP_Text>();
                Require(number.text==(i+1).ToString("00") && number.rectTransform.anchoredPosition.y>255,"card serial "+i);
            }
            Shot(key+(solo?"-solo":"-teams"));
            loading.Hide();
        }
        ClientMatchContext.State.Reset();
        foreach(var go in disabled)go.SetActive(false);
        Destroy(view.gameObject);
    }

    IEnumerator VerifyLobbyChat()
    {
        var chat = FindFirstObjectByType<ChatPanelController>(FindObjectsInactive.Include);
        Require(chat, "Lobby chat");
        var panel = Get<GameObject>(chat, "_chatPanel");
        var toggle = Get<GameObject>(chat, "_chatButton");
        var content = Get<Transform>(chat, "ChatSlotContent");
        var wasOpen = panel.activeSelf;
        var wasVisible = toggle.activeSelf;
        panel.SetActive(true);
        toggle.SetActive(false);
        chat.SetRoomChatContext(LobbyRoomChatKind.None, 0, "");
        chat.OnClickLobbyTab();
        chat.OnRecvLobbyChat(2, "루나", "같이 일반전 하실 분 계신가요?");
        chat.OnRecvLobbyChat(3, "리오", "저요! 지금 접속 중인 친구가 한 명 더 있는데 같이 초대해도 괜찮을까요? 금방 들어올 수 있어요.");
        chat.OnRecvLobbyChat(2, "루나", "좋아요. 준비되면 알려 주세요!");
        yield return new WaitForSecondsRealtime(.6f);
        yield return new WaitForEndOfFrame();
        Require(content.childCount == 3 && !Get<Button>(chat, "roomTabButton").gameObject.activeSelf, "Lobby channel");
        var line = (RectTransform)content.GetChild(1);
        var next = (RectTransform)content.GetChild(2);
        Require(line.rect.height > 30 && line.anchoredPosition.y + line.rect.yMin > next.anchoredPosition.y + next.rect.yMax, "Multiline message spacing");
        Shot("chat-lobby");
        chat.SetRoomChatContext(LobbyRoomChatKind.ReadyRoom, 10, "");
        chat.OnClickRoomTab();
        chat.OnRecvRoomChat(0, 3, "리오", "준비 완료!");
        yield return null;
        yield return new WaitForEndOfFrame();
        Require(content.childCount == 1 && Get<Button>(chat, "roomTabButton").image.sprite == Get<Sprite>(chat, "tabSelectedSprite"), "Room chat");
        Shot("chat-room");
        chat.OpenFriendChat(3, "리오");
        chat.OnRecvFriendChat(3, 1, "리오", "초대 보냈어요.");
        yield return null;
        yield return new WaitForEndOfFrame();
        Require(content.childCount == 1 && Get<Button>(chat, "friendsTabButton").image.sprite == Get<Sprite>(chat, "tabSelectedSprite"), "Friend chat");
        Shot("chat-friend");
        chat.SetRoomChatContext(LobbyRoomChatKind.None, 0, "");
        chat.OnClickLobbyTab();
        yield return null;
        Require(content.childCount == 3, "Lobby chat history");
        if (Environment.GetCommandLineArgs().Contains("-chat-only"))
        {
            for (int i = 1; i <= 24; i++)
                chat.OnRecvLobbyChat(2, "루나", $"스크롤 확인 {i}");
            yield return null;
            yield return new WaitForEndOfFrame();
            var scroll = content.GetComponentInParent<ScrollRect>();
            Require(scroll && scroll.verticalScrollbar && scroll.verticalScrollbar.gameObject.activeInHierarchy
                && scroll.verticalScrollbar.size < 1 && scroll.verticalNormalizedPosition < .01f, "Chat scrollbar and latest message");
            Shot("chat-scroll");
        }
        panel.SetActive(wasOpen);
        toggle.SetActive(wasVisible);
        yield return null;
    }

    static readonly bool ToolsCheck=Environment.GetCommandLineArgs().Contains("-verify-kit");
    IEnumerator Verify()
    {
        yield return null;
        if(SceneManager.GetActiveScene().name=="Login" && !Environment.GetCommandLineArgs().Contains("-mix-only"))
        {
            view=Camera.main;
            if(!view)view=FindFirstObjectByType<Camera>();
            yield return new WaitForEndOfFrame();
            var ui=FindFirstObjectByType<LoginUI>();
            var pairs=new[]{"City","Desert","Construction","TestMap"};
            var actors=new[]{"Controller","Initiator","Sentinel","Duelist"};
            Require(ui.artwork.Length==4 && ui.backdrop && ui.backdrop.sprite,"login artwork bindings");
            int startup=Array.FindIndex(ui.artwork,item=>item.map==ui.backdrop.sprite);
            Require(startup>=0,"startup artwork");
            Debug.Log("VIEWS login startup "+pairs[startup]);
            bool allPairs=Environment.GetCommandLineArgs().Contains("-login-views");
            for(int n=0;n<(allPairs?4:1);n++)
            {
                int i=(startup+n)%4;
                if(n>0)
                {
                    typeof(LoginUI).GetMethod("ShowArtwork",Private).Invoke(ui,new object[]{i});
                    yield return new WaitForEndOfFrame();
                }
                void CheckPair(){
                    var hero=ui.artwork[i].character;
                    Require(ui.backdrop.sprite.name==pairs[i]+" Still" && hero.isActiveAndEnabled &&
                        hero.sprite.name.StartsWith(actors[i]+"Illustration") && !hero.raycastTarget &&
                        ui.artwork.Count(item=>item.character.isActiveAndEnabled)==1,"login pair "+pairs[i]);
                }
                CheckPair();
                string suffix=allPairs?"-"+pairs[i]:"";
                Shot("login"+suffix);
                ui.SetMode(LoginMode.Register);
                yield return new WaitForEndOfFrame();
                CheckPair();
                Require(ui.nicknameInput.isActiveAndEnabled && ui.confirmPasswordInput.isActiveAndEnabled,"register fields");
                Shot("register"+suffix);
                ui.SetMode(LoginMode.Login);
                CheckPair();
                Require(!ui.nicknameInput.gameObject.activeSelf && !ui.confirmPasswordInput.gameObject.activeSelf,"login fields");
            }
            if(allPairs){
                Debug.Log("VIEWS login artwork complete errors="+errors);
                Application.Quit(errors==0?0:2);
                yield break;
            }
        }
        if(Environment.GetCommandLineArgs().Contains("-mix-only"))
        {
            yield return SpatialMixCapture.Check(output);
            Debug.Log("VIEWS audio only errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-practice-test"))
        {
            yield return CheckPractice();
            Debug.Log("VIEWS Practice errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-train-test"))
        {
            yield return CheckTrain();
            Debug.Log("VIEWS Train errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-outfit-arms"))
        {
            yield return CheckArms();
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-match-characters") || Environment.GetCommandLineArgs().Contains("-honors"))
        {
            yield return CheckMatches();
            yield break;
        }
        yield return SceneManager.LoadSceneAsync("Lobby");
        yield return null;
        var lobby=LobbyManager.Instance;
        lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Lobby);
        lobby.Profile.OnRecvLobbyEnter("Preview",1,0,100,0,0,0);
        if(Environment.GetCommandLineArgs().Contains("-check-lobby-nav"))
        {
            view=Camera.main ? Camera.main : Get<Camera>(lobby.Lobby,"lobbyCamera");
            var navigation=lobby.Navigation;
            var menus=new[]{LobbyMainMenu.Character,LobbyMainMenu.Game,LobbyMainMenu.Career,LobbyMainMenu.Store,LobbyMainMenu.Lobby};
            yield return null;
            foreach(var menu in menus)
            {
                Click(Get<Button>(navigation,menu.ToString().ToLowerInvariant()+"MainButton"));
                yield return null;
                yield return new WaitForEndOfFrame();
                Require(navigation.currentLobbyMainMenu==menu,"Open "+menu);
                foreach(var tab in menus)
                {
                    if(tab==LobbyMainMenu.Game) continue;
                    var prefix=tab.ToString().ToLowerInvariant();
                    var icon=Get<Button>(navigation,prefix+"MainButton").image;
                    var expected=Get<Sprite>(navigation,prefix+(tab==menu?"SelectedSprite":"NormalSprite"));
                    Require(expected && icon.overrideSprite==expected,"Navigation sprite "+tab+" in "+menu);
                    Require(expected.rect.size==icon.rectTransform.rect.size,"Navigation dimensions "+tab+" in "+menu);
                }
                Shot("Tab"+menu);
            }
            Debug.Log("VIEWS lobby navigation errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-verify-lobby-polish"))
        {
            view=Camera.main ? Camera.main : Get<Camera>(lobby.Lobby,"lobbyCamera");
            typeof(NetworkManager).GetField("myUserId",Private).SetValue(NetworkManager.Instance,"fullmatch0");
            // Reuse the actual TCP responses captured by CareerAchievementsIntegration.
            byte[] Packet(string key)=>File.ReadAllBytes(Path.Combine(output,key+".bin"));
            var pass=FindFirstObjectByType<VectorEventPass>(FindObjectsInactive.Include);
            pass.Open();
            yield return null;
            pass.ApplyState(Packet("pass"));
            yield return new WaitForEndOfFrame();
            Require(pass.illustration.sprite==pass.rewardArt && pass.rewardButtons[0].interactable,"Pass availability");
            Shot("Pass");
            pass.ShowQuests();
            yield return new WaitForEndOfFrame();
            Require(pass.illustration.sprite==pass.questArt,"Quest page");
            Shot("Quests");
            pass.Close();
            lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Store);
            yield return null;
            VectorShopPanel.Receive(Packet("shop"));
            var nav=FindFirstObjectByType<VectorShopNavigation>();
            yield return new WaitForEndOfFrame();
            Require(nav.CurrentPage==0 && nav.recommendationScroll.verticalNormalizedPosition>.99f,"Shop start");
            Shot("Shop");
            nav.SelectPage(4);
            yield return null;
            yield return new WaitForEndOfFrame();
            Require(nav.products.Count(slot=>slot.root.activeInHierarchy && slot.icon.sprite)==82,"Shop catalog");
            Shot("Catalog");
            var shopData=VectorShopState.Parse(Packet("shop"));
            Require(Math.Abs(shopData.items.Sum(item=>shopData.Chance(item))-100)<.00001,"Odds total");
            Require(Math.Abs(shopData.Chance(shopData.items.Single(i=>i.id==1001))-5d/17)<.00001,"Weapon odds");
            nav.Filter(0);
            Require(nav.products.Count(slot=>slot.root.activeInHierarchy)==16,"Outfit filter");
            yield return new WaitForEndOfFrame();
            Shot("DyeCatalog");
            foreach (var product in nav.products.Where(slot=>slot.itemId<1000))
            {
                product.root.GetComponent<Button>().onClick.Invoke();
                Require(nav.shop.preview.ColoredSlots>0 && nav.shop.description.text.Contains(
                    shopData.items.Single(i=>i.id==product.itemId).DisplayName),"Catalog binding "+product.itemId);
                nav.shop.CloseDialogs();
                yield return null;
            }
            nav.Filter(-1);
            nav.OpenProduct(1001);
            var modelView = nav.shop.preview;
            var productPivot = Get<GameObject>(modelView,"pivot").transform;
            Require(productPivot.localScale.x < 1, "Preview entrance");
            yield return new WaitForSecondsRealtime(.4f);
            yield return new WaitForEndOfFrame();
            void VerifyVisible(string key, VectorShopPreview preview = null)
            {
                var rt = Get<RenderTexture>(preview ? preview : modelView,"texture");
                var old = RenderTexture.active;
                var sample = new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
                RenderTexture.active = rt;
                sample.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                RenderTexture.active = old;
                var visible = sample.GetPixels32().Count(x=>x.a>128);
                Debug.Log("VIEWS model "+key+" opaque pixels="+visible+" camera="+Get<Camera>(preview ? preview : modelView,"previewCamera").transform.position);
                Destroy(sample);
                Require(visible>5000 && visible<rt.width*rt.height*.95f,"Preview surface "+key);
            }
            Shot("PreviewIntro");
            yield return new WaitForSecondsRealtime(.8f);
            yield return new WaitForEndOfFrame();
            Require(Mathf.Approximately(productPivot.localScale.x,1), "Preview scale");
            Shot("Preview");
            VerifyVisible("Preview");
            var gesture = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                { delta = Vector2.right*90, scrollDelta = Vector2.up*2, clickCount = 2 };
            var beforeTurn = productPivot.localRotation;
            modelView.OnDrag(gesture);
            modelView.OnScroll(gesture);
            yield return null;
            yield return new WaitForEndOfFrame();
            Require(Quaternion.Angle(beforeTurn,productPivot.localRotation)>40 && productPivot.localScale.x>1.1f,"Rotation and zoom");
            modelView.OnPointerClick(gesture);
            Require(productPivot.localScale.x<1,"Double click reset");
            nav.shop.SelectReward(103);
            yield return new WaitForSecondsRealtime(1.4f);
            yield return new WaitForEndOfFrame();
            Require(!productPivot && Get<GameObject>(modelView,"pivot"),"Preview replacement");
            Require(modelView.ColoredSlots>0,"Serin material");
            Shot("CharacterPreview");
            VerifyVisible("CharacterPreview");
            if (Environment.GetCommandLineArgs().Contains("-film-preview"))
            {
                int frame = 0;
                foreach (int item in new[]{1001,103,1102})
                {
                    nav.shop.SelectReward(item);
                    yield return FilmFrames("ShopFilm",frame,60,view,true,i=>
                    {
                        if(i>=32 && i<55)
                        {
                            gesture.delta = Vector2.right * 5;
                            modelView.OnDrag(gesture);
                        }
                    });
                    frame += 60;
                }
            }
            foreach (int item in new[]{100,101,102})
            {
                nav.shop.SelectReward(item);
                yield return new WaitForSecondsRealtime(1.1f);
                yield return new WaitForEndOfFrame();
                Require(modelView.ColoredSlots>0,"Color material "+item);
                Shot("Character"+item);
                VerifyVisible("Character"+item);
            }
            nav.shop.CloseDialogs();
            Require(!Get<GameObject>(modelView,"stage"),"Preview release");
            bool haveRoll = File.Exists(Path.Combine(output,"colorRoll.bin"));
            if (haveRoll)
            {
                var rollBytes = Packet("colorRoll");
                var roll = VectorShopState.Parse(rollBytes);
                var drop = roll.items.Single(x=>x.id==roll.rewards.Single().item);
                Require(drop.OutfitId>=0 && !roll.rewards[0].duplicate,"Color reward");
                var shopType = typeof(VectorShopPanel);
                shopType.GetField("pendingSince",Private).SetValue(nav.shop,Time.unscaledTime);
                shopType.GetField("pending",Private).SetValue(nav.shop,roll.request);
                VectorShopPanel.Receive(rollBytes);
                var seq = nav.shop.sequence;
                IEnumerator RecordDraw(string key, int frames = 120, Action<int> step = null)
                {
                    int channels = AudioSettings.speakerMode switch
                    {
                        AudioSpeakerMode.Mono => 1, AudioSpeakerMode.Quad => 4,
                        AudioSpeakerMode.Surround => 5, AudioSpeakerMode.Mode5point1 => 6,
                        AudioSpeakerMode.Mode7point1 => 8, _ => 2
                    };
                    Debug.Log($"VIEWS {key.ToLowerInvariant()} mix {AudioSettings.outputSampleRate} Hz {channels} channels");
                    using var audio = new BinaryWriter(File.Create(Path.Combine(output,key+".f32")));
                    AudioRenderer.Start();
                    try
                    {
                        yield return FilmFrames(key,0,frames,view,true,i=>
                        {
                            // Hidden players can skip automatic camera renders. Refresh the active feed before reading the HUD.
                            if (seq.CurrentPhase == GachaManager.Phase.Warp || seq.CurrentPhase == GachaManager.Phase.RingHits)
                            {
                                var chamber = Get<Camera>(seq,"output");
                                Require(chamber.isActiveAndEnabled && chamber.targetTexture == seq.overlay.GetComponent<RawImage>().texture, "Chamber camera feed");
                                chamber.Render();
                            }
                            if (seq.revealPreview.isActiveAndEnabled) Get<Camera>(seq.revealPreview,"previewCamera").Render();
                            step?.Invoke(i);
                            int samples = AudioRenderer.GetSampleCountForCaptureFrame() * channels;
                            using var mix = new Unity.Collections.NativeArray<float>(samples,Unity.Collections.Allocator.Temp);
                            AudioRenderer.Render(mix);
                            for (int j=0; j<samples; j++) audio.Write(mix[j]);
                        });
                    }
                    finally { AudioRenderer.Stop(); }
                }
                float timeout = Time.realtimeSinceStartup + 25;
                if (Environment.GetCommandLineArgs().Contains("-film-myth"))
                {
                    while (seq.CurrentPhase != GachaManager.Phase.Materialize && Time.realtimeSinceStartup < timeout)
                        yield return null;
                    Require(seq.CurrentPhase == GachaManager.Phase.Materialize,"Myth entrance");
                    Require(seq.revealSound && seq.revealSound.outputAudioMixerGroup && seq.intake &&
                        seq.inspect && seq.transit && seq.gradeChimes.All(c=>c) && seq.rareReveal.name=="Reveal","Shop mix");
                    // Record the Unity mix alongside the offscreen frames, without any OS inputs.
                    yield return RecordDraw("Myth");
                    timeout = Time.realtimeSinceStartup + 10;
                }
                while (!seq.AwaitingAdvance && Time.realtimeSinceStartup < timeout) yield return null;
                Require(seq.AwaitingAdvance && seq.revealPreview.ColoredSlots>0 &&
                    NetworkManager.Instance.OwnsOutfit(drop.OutfitId,drop.skin),"Gacha color ownership");
                Get<Camera>(seq.revealPreview,"previewCamera").Render();
                yield return new WaitForEndOfFrame();
                Shot("ColorDraw");
                seq.Skip();
                yield return null;
                yield return new WaitForEndOfFrame();
                Require(!nav.shop.resultPanel.activeSelf && !seq.IsPlaying && !seq.overlay.activeSelf,"Single myth confirmed");
                Shot("ColorConfirmed");
                nav.shop.CloseDialogs();
                bool outfitsOnly = Environment.GetCommandLineArgs().Contains("-outfit-gallery");
                bool checkSummary = Environment.GetCommandLineArgs().Contains("-check-summary");
                if (checkSummary || Environment.GetCommandLineArgs().Contains("-weapon-receipts"))
                {
                    // Replay the shop response handler without a transaction or a network connection.
                    foreach (var ids in new[]{new[]{1904}, new[]{1802}, new[]{1004}, new[]{2204}, new[]{1004,1102,1205,1302,1403,1504,1602,1704,1806,1903}})
                    {
                        if (checkSummary && ids[0] != 1802 && ids[0] != 1004) continue;
                        var sample = VectorShopState.Parse(rollBytes);
                        sample.rewards.Clear();
                        foreach (int id in ids)
                        {
                            sample.owned.Add(id);
                            bool duplicate = ids.Length == 1 && id == 1004;
                            sample.rewards.Add(new VectorShopReward {item=id,duplicate=duplicate,refund=duplicate ? 30 : 0});
                        }
                        shopType.GetField("pendingSince",Private).SetValue(nav.shop,Time.unscaledTime);
                        shopType.GetField("pending",Private).SetValue(nav.shop,sample.request);
                        shopType.GetMethod("Apply",Private).Invoke(nav.shop,new object[]{sample});
                        float limit = Time.realtimeSinceStartup + 18;
                        if (!checkSummary && ids.Length==1 && (ids[0]==1904 || ids[0]==1802))
                        {
                            while (seq.CurrentPhase==GachaManager.Phase.Prepare && Time.realtimeSinceStartup<limit) yield return null;
                            Require(seq.CurrentPhase==GachaManager.Phase.Warp,"Weapon draw started");
                            yield return RecordDraw(ids[0]==1904 ? "Weapon" : "Rare",168);
                        }
                        else if (ids.Length>1) seq.ShowAll();
                        else seq.Skip();
                        while (!nav.shop.resultPanel.activeInHierarchy && Time.realtimeSinceStartup<limit) yield return null;
                        yield return new WaitForEndOfFrame();
                        var store=nav.shop;
                        Require(seq.CurrentPhase==GachaManager.Phase.Summary && seq.RevealedMythCount==0,"Weapon summary");
                        if (ids.Length==1)
                        {
                            var item=sample.items.Single(x=>x.id==ids[0]);
                            Require(!store.resultGrid.activeSelf && store.weaponReceipt.isActiveAndEnabled &&
                                store.receiptGrade.text.Contains(item.GradeName) && store.receiptName.text==item.DisplayName &&
                                store.receiptStatus.text.Contains(sample.rewards[0].duplicate ? "+30" : "신규 획득"),"Single weapon receipt");
                            yield return new WaitForSecondsRealtime(1.1f);
                            yield return new WaitForEndOfFrame();
                            var feed=Get<Camera>(store.weaponReceipt,"previewCamera");
                            Require(feed && feed.targetTexture.IsCreated() && !store.receiptName.isTextTruncated,"Weapon model");
                            Shot("Weapon"+ids[0]);
                            Click(store.receiptConfirm);
                            Require(!store.resultPanel.activeSelf && !seq.IsPlaying && !Get<GameObject>(store.weaponReceipt,"stage"),"Weapon confirm");
                            if (checkSummary && ids[0]==1802)
                            {
                                var database=store.skins;
                                try
                                {
                                    store.skins=null;
                                    shopType.GetMethod("ShowResults",Private).Invoke(store,new object[]{sample.rewards});
                                    yield return null;
                                    yield return new WaitForEndOfFrame();
                                    Require(store.receiptFallback.isActiveAndEnabled && store.receiptFallback.sprite==store.Icon(item) &&
                                        !store.resultGrid.activeSelf && !store.receiptHint.isActiveAndEnabled &&
                                        !store.weaponReceipt.isActiveAndEnabled,"Single icon fallback");
                                    Shot("MissingModel");
                                    Click(store.receiptConfirm);
                                    Require(!store.resultPanel.activeSelf,"Fallback confirm");
                                }
                                finally { store.skins=database; }
                            }
                            continue;
                        }
                        Require(!store.weaponReceipt.isActiveAndEnabled && store.resultSlots.Count(slot=>slot.root.activeInHierarchy)==ids.Length,"Weapon grid");
                        for(int i=0;i<ids.Length;i++)
                        {
                            var item=sample.items.Single(x=>x.id==ids[i]);
                            var slot=nav.shop.resultSlots[i];
                            Require(slot.icon.sprite && slot.icon.sprite==nav.shop.Icon(item) &&
                                slot.label.text.Contains(item.DisplayName) && slot.acquisition.text.Contains("NEW") &&
                                slot.rarity.color==VectorShopPanel.GradeColors[item.grade],"Weapon card "+item.id);
                        }
                        Shot("WeaponTen");
                        nav.shop.CloseDialogs();
                    }
                }
                if (checkSummary || Environment.GetCommandLineArgs().Contains("-multi-draw"))
                {
                    var ids = new[]{1904,1802,1901,102,1004,1702,1904,2204,1502,2003};
                    var next = seq.overlay.transform.Find("SkipButton").GetComponent<Button>();
                    foreach (var mode in checkSummary ? new[]{"Direct"} : new[]{"Full","Skip","Direct"})
                    {
                        var batch = VectorShopState.Parse(rollBytes);
                        batch.rewards.Clear();
                        foreach (var id in ids)
                        {
                            bool repeat = batch.rewards.Any(x => x.item==id);
                            batch.owned.Add(id);
                            batch.rewards.Add(new VectorShopReward {item=id,duplicate=repeat,refund=repeat ? 30 : 0});
                        }
                        shopType.GetField("pendingSince",Private).SetValue(nav.shop,Time.unscaledTime);
                        shopType.GetField("pending",Private).SetValue(nav.shop,batch.request);
                        shopType.GetMethod("Apply",Private).Invoke(nav.shop,new object[]{batch});
                        int seen = 0, settled = 0;
                        // Allow the newly enabled canvas to complete its first layout before hit testing.
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        if (mode == "Direct")
                        {
                            Click(seq.showAll);
                            yield return new WaitForSecondsRealtime(.5f);
                        }
                        else
                        {
                            if (mode == "Skip") Click(next);
                            float limit = Time.realtimeSinceStartup + 3;
                            while (seq.CurrentPhase == GachaManager.Phase.Prepare && Time.realtimeSinceStartup<limit) yield return null;
                            yield return RecordDraw(mode,mode=="Full" ? 714 : 162, frame =>
                            {
                                if (seq.CurrentPhase==GachaManager.Phase.Summary) return;
                                Require(!nav.shop.resultPanel.activeInHierarchy,"No early summary");
                                if (seq.CurrentPhase!=GachaManager.Phase.Materialize) return;
                                if (mode=="Skip" && seq.Position==3 && !seq.AwaitingAdvance)
                                {
                                    Click(seq.showAll);
                                    return;
                                }
                                if (!seq.AwaitingAdvance || ++settled<19) return;
                                settled=0;
                                var item=batch.items.Single(x=>x.id==ids[seen]);
                                Require(seq.Position==seen+1 && !string.IsNullOrEmpty(seq.CurrentTitle.text) &&
                                    item.DisplayName.Contains(seq.CurrentTitle.text) && !seq.CurrentTitle.isTextTruncated,"Draw order "+seen);
                                Require(seq.positionLabel.text.StartsWith(seq.Position.ToString("00")) &&
                                    (seq.weaponStage.isActiveAndEnabled == (item.kind!=0)),"Stage "+seen);
                                if (seen==6) Require(seq.weaponStatus.text.Contains("+30"),"Duplicate refund");
                                Debug.Log($"VIEWS {mode} {seq.Position} id={item.id} frame={frame}");
                                ++seen;
                                Click(next);
                            });
                        }
                        Require(seq.CurrentPhase==GachaManager.Phase.Summary && !seq.overlay.activeSelf &&
                            nav.shop.resultGrid.activeInHierarchy && seen==(mode=="Full"?10:mode=="Skip"?2:0),"Summary "+mode+" "+seen);
                        for (int i=0;i<ids.Length;i++)
                        {
                            var slot=nav.shop.resultSlots[i];
                            var item=batch.items.Single(x=>x.id==ids[i]);
                            Require(slot.root.activeInHierarchy && slot.icon.sprite==nav.shop.Icon(item) &&
                                slot.label.text.Contains(item.DisplayName) && slot.acquisition.text.Contains(i==6?"+30":"NEW"),"Summary order "+i);
                        }
                        yield return new WaitForEndOfFrame();
                        Shot(mode+"Results");
                        if (checkSummary)
                        {
                            foreach (int card in new[]{1,3,6})
                            {
                                Click(nav.shop.resultSlots[card].root.GetComponent<Button>());
                                yield return new WaitForSecondsRealtime(2.25f);
                                yield return new WaitForEndOfFrame();
                                var product = batch.items.Single(x => x.id==ids[card]);
                                Require(nav.shop.receiptName.text==product.DisplayName && nav.shop.weaponReceipt.isActiveAndEnabled &&
                                    !nav.shop.resultGrid.activeSelf && !nav.shop.receiptFallback.isActiveAndEnabled &&
                                    (card!=6 || nav.shop.receiptStatus.text.Contains("+30")),"Detail "+card);
                                VerifyVisible("Detail"+card,nav.shop.weaponReceipt);
                                Shot("Detail"+card);
                                Click(nav.shop.receiptConfirm);
                                yield return null;
                                yield return new WaitForEndOfFrame();
                                Require(nav.shop.resultGrid.activeInHierarchy && seq.IsPlaying && !nav.shop.weaponReceipt.isActiveAndEnabled,"Back to results");
                            }
                            Shot("ReturnedResults");
                        }
                        Click(nav.shop.resultGrid.transform.Find("CloseButton").GetComponent<Button>());
                        Require(!nav.shop.resultPanel.activeSelf && !seq.IsPlaying,"Return to shop");
                    }
                }
                if (outfitsOnly || Environment.GetCommandLineArgs().Contains("-shop-gallery"))
                {
                    var resolve = (Func<VectorShopItem,GameObject>)shopType.GetMethod("ResolveModel",Private)
                        .CreateDelegate(typeof(Func<VectorShopItem,GameObject>),nav.shop);
                    var manifest = new List<string>();
                    foreach (var item in roll.items.OrderBy(x=>x.kind).ThenBy(x=>x.id))
                    {
                        var prefab = resolve(item);
                        Require(prefab,"Missing preview prefab "+item.id);
                        manifest.Add($"{item.id}|{item.DisplayName}|{item.grade}|{item.model}|{item.skin}|{prefab.name}");
                        if (item.grade != 0 || (outfitsOnly && item.kind != 0)) continue;
                        seq.Play(new[]{new VectorShopReward{item=item.id}},roll.items,resolve,()=>{});
                        seq.Skip();
                        float limit = Time.realtimeSinceStartup + 12;
                        while (!seq.AwaitingAdvance && Time.realtimeSinceStartup < limit) yield return null;
                        Require(seq.AwaitingAdvance && !string.IsNullOrEmpty(seq.CurrentTitle.text) &&
                            item.DisplayName.Contains(seq.CurrentTitle.text) && !seq.CurrentTitle.isTextTruncated,"Myth title "+item.id);
                        Require(item.kind != 0 || seq.CurrentPreview.ColoredSlots>0,"Dye "+item.id);
                        Get<Camera>(seq.CurrentPreview,"previewCamera").Render();
                        yield return new WaitForEndOfFrame();
                        Shot("Myth"+item.id);
                        VerifyVisible("Myth"+item.id,seq.CurrentPreview);
                        seq.Skip();
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        nav.shop.CloseDialogs();
                    }
                    File.WriteAllLines(Path.Combine(output,"catalog.txt"),manifest);
                    if (!outfitsOnly) nav.OpenProduct(1001);
                    foreach (var item in roll.items.Where(x=>!outfitsOnly && x.kind==1))
                    {
                        nav.shop.SelectReward(item.id);
                        yield return new WaitForSecondsRealtime(1.04f);
                        yield return new WaitForEndOfFrame();
                        Require(nav.shop.description.text.Contains(item.DisplayName),"Skin name "+item.id);
                        VerifyVisible("Item"+item.id);
                        Shot("Item"+item.id);
                    }
                    nav.shop.CloseDialogs();
                }
                if (Environment.GetCommandLineArgs().Contains("-verify-myth-set"))
                {
                    var resolve = (Func<VectorShopItem,GameObject>)shopType.GetMethod("ResolveModel",Private)
                        .CreateDelegate(typeof(Func<VectorShopItem,GameObject>),nav.shop);
                    var set = new[] { 103,100,101,1701 }.Select(id=>new VectorShopReward {item=id}).ToArray();
                    bool done = false;
                    seq.Play(set,roll.items,resolve,()=>done=true);
                    seq.Skip();
                    foreach (var reward in set)
                    {
                        float limit = Time.realtimeSinceStartup + 12;
                        yield return null;
                        while (!seq.AwaitingAdvance && Time.realtimeSinceStartup < limit) yield return null;
                        var item = roll.items.Single(x=>x.id==reward.item);
                        Require(seq.AwaitingAdvance && item.DisplayName.Contains(seq.CurrentTitle.text) &&
                            !string.IsNullOrEmpty(seq.CurrentTitle.text) && !seq.CurrentTitle.isTextTruncated,"Reward title "+reward.item);
                        var cam = Get<Camera>(seq.CurrentPreview,"previewCamera");
                        Require(cam && cam.orthographic && (item.kind!=0 || seq.CurrentPreview.ColoredSlots>0),
                            "Reward model "+reward.item);
                        cam.Render();
                        yield return new WaitForEndOfFrame();
                        Shot("Myth"+item.id);
                        Click(seq.overlay.transform.Find("SkipButton").GetComponent<Button>());
                    }
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Require(done && seq.RevealedMythCount==set.Length,"All myth rewards advanced");
                    nav.shop.CloseDialogs();
                }
                VectorShopPanel.Receive(Packet("shop"));
            }
            Click(Get<Button>(lobby.Navigation,"characterMainButton"));
            yield return new WaitForSecondsRealtime(.5f);
            var owner = lobby.Navigation.GetComponent<CharacterPanelController>();
            var wardrobe = owner.wardrobe;
            bool verifyMastery=File.Exists(Path.Combine(output,"mastery.bin"));
            if(verifyMastery)
            {
                for(int lv=1;lv<=50;lv++)
                {
                    int threshold=HeroMastery.Floor(lv);
                    Require(HeroMastery.Level(threshold)==lv && (lv==1 || HeroMastery.Level(threshold-1)==lv-1),"Mastery boundary "+lv);
                }
                Reply("ReceiveMastery",Packet("mastery"));
            }
            void Costume(string key,byte[] fallback) => Reply("ReceiveWardrobe",haveRoll ? Packet(key) : fallback);
            Costume("empty",new byte[]{0,0,0,0,0,0});
            var surface = Get<RawImage>(owner,"previewRawImage");
            Color32[] SampleModel()
            {
                var old = RenderTexture.active;
                RenderTexture.active = (RenderTexture)surface.texture;
                var copy = new Texture2D(surface.texture.width,surface.texture.height,TextureFormat.RGBA32,false);
                copy.ReadPixels(new Rect(0,0,copy.width,copy.height),0,0);
                var pixels = copy.GetPixels32();
                RenderTexture.active = old;
                Destroy(copy);
                return pixels;
            }
            for (int h=0;h<4;h++)
            {
                owner.SelectCharacter(h);
                yield return new WaitForSecondsRealtime(.3f);
                yield return new WaitForEndOfFrame();
                if(verifyMastery)
                {
                    Require(wardrobe.mastery.isActiveAndEnabled && wardrobe.mastery.level.text.StartsWith("Lv."+
                        HeroMastery.Level(NetworkManager.Instance.MasteryPoints[h])+" "),"Mastery shown "+h);
                    if(h==3)Require(wardrobe.mastery.fill.fillAmount==1 && wardrobe.mastery.level.text.Contains("50"),"Master cap");
                }
                Shot("Basic"+h);
                var beforeColor = SampleModel();
                var art = Get<Image>(owner,"preview2DImage").sprite;
                foreach(int style in new[]{2,3,4,1})
                {
                Require(!wardrobe.choices.activeSelf, "No duplicate wardrobe");
                if (style == 2) owner.ClickPresetButton();
                Click(Get<Button[]>(wardrobe.selection,"skinButtons")[style]);
                yield return new WaitForSecondsRealtime(.25f);
                yield return new WaitForEndOfFrame();
                Require(wardrobe.ChangedSlots>0 && !wardrobe.presetApply.interactable,"Preview only "+h);
                Shot("Outfit"+h+"-"+style);
                var afterColor = SampleModel();
                int diff = 0;
                for(int pixel=0;pixel<afterColor.Length;pixel++)
                {
                    var a=beforeColor[pixel]; var b=afterColor[pixel];
                    if (a.a>128 && b.a>128 && Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>64) diff++;
                }
                Debug.Log("VIEWS recolored pixels "+h+" "+diff);
                Require(diff>500,"Visible recolor "+h+"-"+style);
                }
                owner.OnPresetBackButton();
                owner.ToggleDimensionView();
                Require(!wardrobe.choices.activeInHierarchy && Get<Image>(owner,"preview2DImage").sprite==art,"Keep artwork");
                owner.ToggleDimensionView();
            }
            Costume("allOwned",new byte[]{0,255,0,0,0,0,255,0});
            Require(wardrobe.presetApply.interactable,"Acquisition refresh");
            owner.ClickPresetButton();
            Click(wardrobe.presetApply);
            owner.OnPresetBackButton();
            Require(!wardrobe.presetApply.interactable,"Pending equip");
            Costume("equipped",new byte[]{0,15,8,2,3,0});
            Costume("restart",new byte[]{0,15,8,0,0,0});
            owner.SelectCharacter(3);
            Require(!wardrobe.presetApply.interactable && wardrobe.presetApplyText.text=="장착 중","Equip refresh");
            yield return new WaitForSecondsRealtime(.35f);
            yield return new WaitForEndOfFrame();
            Shot("Wardrobe");
            owner.ClickPresetButton();
            yield return new WaitForEndOfFrame();
            Require(wardrobe.selection.SelectedIndex==1 && wardrobe.presetTitle.text=="체리","Preset sync");
            Shot("OutfitPreset");
            var skinRows = Get<Button[]>(wardrobe.selection,"skinButtons");
            for(int i=4;i>=0;--i)
            {
                skinRows[i].onClick.Invoke();
                Require(wardrobe.selection.SelectedIndex==i && wardrobe.presetTitle.text==
                    (i==0?"기본 색상":OutfitPalette.Names[OutfitPalette.Index(3,i)]),"Preset row "+i);
            }
            Require(wardrobe.presetApply.interactable,"Restore default");
            Click(wardrobe.presetApply);
            Costume("restored",new byte[]{0,15,0,1,3,0});
            Require(!wardrobe.presetApply.interactable && wardrobe.selection.SelectedIndex==0,"Default synced");
            owner.OnPresetBackButton();
            lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Career);
            yield return null;
            var career=FindFirstObjectByType<CareerPanelController>();
            var tabs=FindFirstObjectByType<CareerTabsPresentation>(FindObjectsInactive.Include);
            career.OnAchievementsButton();
            Reply("HandleCareerOverview",Packet("overview"));
            yield return null;
            Require(tabs.accountTab.isActiveAndEnabled && tabs.accountTab.interactable,"Account track");
            tabs.accountTab.onClick.Invoke();
            tabs.milestones[2].button.onClick.Invoke();
            yield return new WaitForEndOfFrame();
            Require(tabs.milestoneValue.text.StartsWith("21 "),"Cross-season kill progress");
            Shot("Achievements");
            Require(tabs.milestoneSummary.text.EndsWith(" / 48"),"48 account achievements");
            for(int i=0;i<5;i++) tabs.nextBadges.onClick.Invoke();
            yield return new WaitForEndOfFrame();
            Require(!tabs.nextBadges.interactable && tabs.badgePage.text=="6 / 6","Last mastery page");
            Shot("Mastery");
            tabs.previousBadges.onClick.Invoke();
            Require(tabs.badgePage.text=="5 / 6","Previous mastery page");
            tabs.rankedTab.onClick.Invoke();
            yield return new WaitForEndOfFrame();
            Require(tabs.badgePage.text=="1 / 4" && tabs.milestoneSummary.text.EndsWith(" / 32"),"32 season achievements");
            Shot("RankedBadges");
            career.OnCareerRecordButton();
            Reply("HandleCareerMatchHistory",Packet("history"));
            yield return new WaitForEndOfFrame();
            Require(tabs.matchArtwork.sprite==tabs.cityArtwork && tabs.matchCards[3].artwork.enabled,"History packet");
            var insights = tabs.insights;
            Require(insights.columns.Count(x=>x.bar.enabled)==13 && insights.columns[3].reason.text=="폭파","Round history");
            Shot("History");
            var rows = Get<System.Collections.Generic.List<Transform>>(career,"_matchMapRows");
            rows[1].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForEndOfFrame();
            Require(insights.columns.Count(x=>x.bar.enabled)==5 && insights.columns[4].reason.text=="항복","Surrender round");
            Shot("Surrender");
            rows[2].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Require(insights.columns.All(x=>!x.bar.enabled),"Deathmatch reset");
            rows[3].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Require(insights.caption.text=="라운드 기록 없음","Old match reset");
            insights.open.onClick.Invoke();
            yield return new WaitForEndOfFrame();
            Require(insights.dashboard.activeInHierarchy && insights.cards[1].scores[1].text=="150" && insights.cards[2].kda.text=="—","Character aggregates");
            Shot("Characters");
            insights.close.onClick.Invoke();
            Require(!insights.dashboard.activeSelf,"Back to history");
            insights.ShowMatch(new CareerMatchData{myTeam=1,rounds="BbBbBbBbBbBbBbBbDdd"});
            insights.next.onClick.Invoke();
            Require(insights.columns[0].score.text=="9:9" && insights.columns[1].score.text=="10:9" && !insights.next.gameObject.activeSelf,"Overtime page");
            insights.previous.onClick.Invoke();
            Require(insights.columns[0].score.text=="0:1" && !insights.previous.gameObject.activeSelf,"Overtime back");
            Debug.Log("VIEWS lobby polish errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        if(Environment.GetCommandLineArgs().Contains("-verify-tabs"))
        {
            view=Camera.main ? Camera.main : Get<Camera>(lobby.Lobby,"lobbyCamera");
            var options=VectorSettingsPanel.Instance;
            options.OpenSettings();
            yield return null;
            yield return new WaitForEndOfFrame();
            var voteButton=options.settings.GetComponent<SurrenderButton>().button.gameObject;
            Require(!voteButton.activeSelf && !options.MatchPauseOpen,"lobby settings no vote");
            Shot("settings-lobby");
            options.Close();
            options.OpenFromEscape();
            yield return null;
            Require(!voteButton.activeSelf && !options.MatchPauseOpen,"lobby escape no vote");
            options.Close();
            yield return null;
            yield return null;
            Click(Get<Button>(lobby.Navigation,"characterMainButton"));
            yield return new WaitForSecondsRealtime(.5f);
            var lib=lobby.Navigation.GetComponent<CharacterPanelController>();
            lib.ClickPresetButton();
            yield return null;
            yield return new WaitForEndOfFrame();
            var tabs=Get<Button[]>(lib,"presetTabs");
            var active=Get<Sprite[]>(lib,"activeTabs");
            foreach(int i in new[]{3,4,5,6,7,1,2,0,3})
            {
                Click(tabs[i]);
                yield return null;
                yield return new WaitForEndOfFrame();
                Require(tabs[i].image.overrideSprite==active[i],"tab "+i);
                if(i==3 || i==4 || i==2)Shot("preset-"+i);
            }
            Debug.Log("VIEWS tabs errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        var panel=lobby.Lobby;
        var bg=Get<GameObject>(panel,"backgroundSelectPopup");
        var chars=Get<GameObject>(panel,"characterSelectPopup");
        var camera=Get<Camera>(panel,"lobbyCamera");
        view=camera;
        yield return VerifyLobbyChat();
        if (Environment.GetCommandLineArgs().Contains("-chat-only"))
        {
            yield return new WaitForEndOfFrame();
            Shot("chat-closed");
            Debug.Log("VIEWS chat only errors=" + errors);
            Application.Quit(errors == 0 ? 0 : 2);
            yield break;
        }
        var presets=Get<LobbyBackgroundPreset[]>(panel,"backgroundPresets");
        var buttons=bg.transform.parent.GetComponentsInChildren<Button>(true);
        var changeBg=buttons.Single(b=>b.name=="BackgroundChangeButton");
        var changeChar=buttons.Single(b=>b.name=="CharacterChangeButton");
        var end=new WaitForEndOfFrame();
        for(int i=0;i<4;i++)
        {
            if(i>0)
            {
                Click(changeChar);
                var body=new byte[26]; body[0]=4; body[2]=(byte)(i-1);
                for(int n=0;n<4;n++){ body[6+n*5]=(byte)n; body[10+n*5]=1; }
                Reply("HandleLobbyCharacterList",body);
                yield return null;
                yield return end;
                Require(chars.activeInHierarchy && !bg.activeSelf && !chars.GetComponent<Image>().enabled,"character popup");
                if(i==1) Shot("character-menu");
                var slots=chars.GetComponentsInChildren<Button>();
                Require(slots.Length==4,"character list");
                Click(slots[i]);
                yield return null;
                Reply("HandleLobbyCharacterSelectResult",new byte[]{1,(byte)i,0,0,0});
            }
            yield return end;
            var model=Get<GameObject>(panel,"currentCharacter");
            var animator=model.GetComponentInChildren<Animator>();
            Require(model && animator && !chars.activeSelf,"model "+i);
            Shot("first-"+i);
            var bones=model.GetComponentsInChildren<SkinnedMeshRenderer>()
                .SelectMany(r=>r.bones).Where(b=>b).Distinct().ToArray();
            yield return new WaitForSecondsRealtime(.42f);
            yield return end;
            var rotations=bones.Select(b=>b.localRotation).ToArray();
            var clip=animator.GetCurrentAnimatorClipInfo(0).OrderByDescending(c=>c.weight).FirstOrDefault().clip;
            float time=animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            yield return new WaitForSecondsRealtime(.7f);
            yield return end;
            float delta=animator.GetCurrentAnimatorStateInfo(0).normalizedTime-time;
            int moving=bones.Where((b,j)=>Quaternion.Angle(b.localRotation,rotations[j])>.15f).Count();
            Debug.Log($"VIEWS pose {i} {model.name} clip={clip?.name} speed={delta} bones={bones.Length} moving={moving}");
            Shot("idle-"+i);
            if(!clip || delta<=0 || moving<2) Debug.LogError("VIEWS idle animation missing "+i);
            Click(changeBg);
            yield return null;
            yield return end;
            Require(bg.activeInHierarchy && !chars.activeSelf && !bg.GetComponent<Image>().enabled,"background popup");
            var choices=bg.GetComponentsInChildren<Button>();
            Require(choices.Length==4 && choices.All(b=>b.image.sprite),"background sprites");
            if(i==0) Shot("background-menu");
            int next=(i+1)%4;
            Click(choices[next]);
            yield return null;
            Reply("HandleLobbyBackgroundSelectResult",new byte[]{1,(byte)next,0,0,0});
            yield return end;
            Require(!bg.activeSelf && Vector3.Distance(camera.transform.position,presets[next].cameraPosition)<.01f,"background "+next);
            Shot("preset-"+next);
        }
        Click(changeBg);
        yield return null;
        Click(changeChar);
        yield return null;
        Require(!bg.activeSelf && chars.activeSelf,"exclusive character");
        Click(changeBg);
        yield return null;
        Require(bg.activeSelf && !chars.activeSelf,"exclusive background");
        Click(changeBg);
        var characterTab=Get<Button>(lobby.Navigation,"characterMainButton");
        int equippedId=lobby.Profile.currentlobbyCharacterId;
        Click(characterTab);
        yield return new WaitForSecondsRealtime(.35f);
        yield return end;
        var library=lobby.Navigation.GetComponent<CharacterPanelController>();
        var detail=Get<GameObject>(library,"detail");
        var characters=Get<CharacterData[]>(library,"characters");
        Require(detail.activeInHierarchy && !detail.transform.parent.Find("Roster") &&
                library.CurrentPreviewCharacterId==equippedId,"direct character tab");
        Shot("character-open");
        Click(characters[2].selectButton);
        yield return new WaitForSecondsRealtime(.5f);
        yield return end;
        Require(library.CurrentPreviewCharacterId==2,"sentinel selection");
        var preview=Get<RawImage>(library,"previewRawImage");
        var selectedCamera=library.ObjectSpawnPoint.parent.GetComponentInChildren<Camera>(true);
        var currentModel=Get<GameObject>(library,"currentSpawnedModel");
        Require(currentModel && currentModel.activeInHierarchy && preview.isActiveAndEnabled && selectedCamera.isActiveAndEnabled &&
            selectedCamera.targetTexture==preview.texture,"3D detail has active camera, model and output");
        Debug.Log($"VIEWS preview {currentModel.name} mask={selectedCamera.cullingMask} layer={currentModel.layer} renderers={currentModel.GetComponentsInChildren<Renderer>().Count(r=>r.enabled)}");
        Shot("character-detail");
        var check=new Texture2D(128,128,TextureFormat.RGBA32,false);
        var saved=RenderTexture.active;
        RenderTexture.active=selectedCamera.targetTexture;
        check.ReadPixels(new Rect((preview.texture.width-128)/2,(preview.texture.height-128)/2,128,128),0,0);
        check.Apply();
        RenderTexture.active=saved;
        Require(check.GetPixels32().Count(p=>p.a>100)>500,"character actually visible on preview texture");
        Destroy(check);
        var artPreview=Get<Image>(library,"preview2DImage");
        var switchView=artPreview.transform.parent.Find("Preview Change Button").GetComponent<Button>();
        Click(switchView);
        foreach(int id in new[]{2,1,0,3})
        {
            var data=characters[id];
            if(id!=2)Click(data.selectButton);
            yield return new WaitForSecondsRealtime(.24f);
            yield return end;
            Require(artPreview.isActiveAndEnabled && artPreview.sprite && artPreview.sprite==data.characterSprite &&
                    !preview.gameObject.activeSelf && library.CurrentPreviewCharacterId==id,"full illustration "+id);
            var role=new[]{"Initiator","Controller","Sentinel","Duelist"}[id];
            Require(artPreview.sprite.texture.name==role+"Illustration" && artPreview.preserveAspect,"art source "+id);
            Require(Get<Image>(library,"jobPortrait").sprite.name==role+"_Logo","role logo "+id);
            Require(Get<TMPro.TMP_Text>(library,"characterNameText").text==new[]{"한별","세린","하은","도희"}[id] &&
                Get<TMPro.TMP_Text>(library,"roleLabel").text==data.roleName,"character identity "+id);
            var images=Get<Image[]>(library,"skillImages");
            var descriptions=new[]{data.qSkillDesc,data.wSkillDesc,data.eSkillDesc,data.rSkillDesc};
            Require(images.Length==4,"four skills");
            for(int k=0;k<4;k++)
            {
                int slot=(k+id+1)%4;
                var icon=images[slot];
                Require(icon.isActiveAndEnabled && icon.sprite.name==role+"_"+"QCEX"[slot],"skill symbol "+id+" "+slot);
                Click(icon.GetComponentInParent<Button>());
                yield return null;
                yield return end;
                Require(Get<TMPro.TMP_Text>(library,"skillDescText").text==descriptions[slot] &&
                        icon.color!=Color.white,"skill selection "+id+" "+slot);
            }
            Debug.Log("VIEWS verified art, logo and four skill clicks "+role);
            Shot("art-"+id);
        }
        Click(switchView);
        yield return null;
        Require(!artPreview.gameObject.activeSelf && preview.isActiveAndEnabled,"3D restored");
        lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Lobby);
        yield return null;
        Click(characterTab);
        yield return null;
        Require(lobby.Profile.currentlobbyCharacterId==equippedId && library.CurrentPreviewCharacterId==equippedId &&
            preview.isActiveAndEnabled && !artPreview.gameObject.activeSelf,"reopen without equipping");
        lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Lobby);
        Debug.Log("VIEWS lobby done");
        if(Environment.GetCommandLineArgs().Contains("-lobby-only"))
        {
            Debug.Log("VIEWS lobby errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        yield return CheckMatches();
    }

    static void CheckDye(GameObject model,string palette)
    {
        var block=new MaterialPropertyBlock();
        foreach(var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            for(int i=0;i<r.sharedMaterials.Length;i++)
            {
                r.GetPropertyBlock(block,i);
                if(block.GetTexture("_BaseMap") is RenderTexture tex && tex.name.EndsWith("_"+palette))return;
            }
        }
        Require(false,"Dye missing "+model.name+" "+palette);
    }

    IEnumerator CheckPractice()
    {
        yield return SceneManager.LoadSceneAsync("WeaponTest");
        yield return null;
        var range=FindFirstObjectByType<PracticeRangeController>();
        range.persistRecords=false;
        range.loadout.SelectCharacter(1);
        while(range.loadout.Switching)yield return null;
        range.loadout.EquipWeapon(Array.FindIndex(range.loadout.weapons,gun=>gun && gun.weaponId==range.rifle.weaponId));
        range.loadout.Confirm();
        yield return new WaitForSecondsRealtime(1);
        var s=range.spawner;
        s.headOnly=true;
        s.realisticHealth=true;
        range.SetMode(0);
        range.FreePractice();
        s.Advance(2);
        s.Advance(.2f);
        s.RecordShot();s.RegisterDamage(5,0,1);
        Require(s.FirstHits==0,"Head-only ignores body");
        s.RecordShot();s.RegisterDamage(5,1,2);
        s.Advance(.1f);
        s.RecordShot();s.RegisterDamage(5,1,3);
        Require(s.FirstHits==1 && Mathf.Abs(s.MeanFirstHit-.2f)<.001f,"First hit once per target");
        s.RecordShot();s.RegisterDamage(1000,1,4);
        s.Advance(3);s.Advance(3);s.Advance(.1f);
        s.RecordShot();s.RegisterDamage(5,1,5);
        Require(s.FirstHits==2 && Mathf.Abs(s.MeanFirstHit-.15f)<.001f && Mathf.Abs(s.BestFirstHit-.1f)<.001f,"First hit mean and fastest");
        view=range.player.GetComponent<PlayerCameraController>().PlayerCamera;
        yield return new WaitForEndOfFrame();
        Shot("Practice");
        var grip=range.player.GetComponent<FirstPersonEquipmentTransition>();
        Require(grip && grip.model,"Practice weapon rig");
        typeof(FirstPersonEquipmentTransition).GetField("inspectStart",Private).SetValue(grip,Time.time-.5f);
        yield return null;
        yield return new WaitForEndOfFrame();
        Shot("Inspect");
        Require(Get<bool>(grip,"applied"),"Inspect pose");
        range.Retry();
        Require(s.FirstHits==0 && s.BestFirstHit==0,"Practice reset");
    }

    IEnumerator CheckTrain()
    {
        yield return SceneManager.LoadSceneAsync("Lobby");
        yield return null;
        var lobby=LobbyManager.Instance;
        lobby.Profile.OnRecvLobbyEnter("Preview",1,0,100,0,0,0);
        lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Game);
        var menu=FindFirstObjectByType<NormalModeMenu>(FindObjectsInactive.Include);
        var game=menu.controller;
        view=Get<Camera>(lobby.Lobby,"lobbyCamera");
        game.OnClickNormalGameButton();
        Require(menu.IsOpen && menu.trainButton.isActiveAndEnabled,"Freight row");
        menu.trainButton.onClick.Invoke();
        Require(game.SelectedQueueId==4 && !menu.IsOpen && menu.trainCheck.activeSelf,"Freight selection");
        yield return new WaitForSecondsRealtime(.6f);
        game.OnClickNormalGameButton();
        yield return new WaitForEndOfFrame();
        Shot("TrainQueue");
        menu.deathmatchButton.onClick.Invoke();
        Require(game.SelectedQueueId==3 && menu.deathmatchCheck.activeSelf,"Deathmatch selection");
        game.OnClickNormalGameButton();
        menu.demolitionButton.onClick.Invoke();
        Require(game.SelectedQueueId==0 && menu.demolitionCheck.activeSelf,"Demolition selection");
        var rules=FindFirstObjectByType<RoomRulesPanelUI>(FindObjectsInactive.Include);
        Require(rules && Get<Button>(rules,"trainButton"),"Train rules link");
        var parents=rules.GetComponentsInParent<Transform>(true);
        for(int i=parents.Length-1;i>=1;--i) parents[i].gameObject.SetActive(true);
        rules.Show("Train");
        yield return new WaitForEndOfFrame();
        view=Get<Camera>(LobbyManager.Instance.Lobby,"lobbyCamera");
        Shot("TrainRules");
        GameMapId selected=GameMapId.TestMap;
        rules.OnMapSelected=map=>selected=map;
        Get<Button>(rules,"trainButton").onClick.Invoke();
        Require(selected==GameMapId.Train,"Train map id");
        yield return SceneManager.LoadSceneAsync("Game_TestVersion");
        yield return null;
        var match=MatchManager.Instance;
        yield return match.PrepareMap("Train");
        Require(match.MapPrepared,"Train loaded");
        var roster=new GameAllReadyData {mapName="Train",roomId=11,prepareSeconds=10};
        for(int i=0;i<6;i++)roster.members.Add(new GameReadyMemberData{
            playerId=(uint)(i+1),userId="check"+i,nickname="check"+i,team=(byte)(i/3),slotIndex=(byte)(i%3),characterId=i%3});
        match.OnRecvGameAllReady(roster);
        yield return new WaitForSecondsRealtime(3);
        view=Get<PlayerCameraController>(match,"localPlayerCameraController").PlayerCamera;
        var train=FindFirstObjectByType<PayloadTrainController>();
        Require(train && train.Online && match.TrainHud,"Online train");
        var net=typeof(NetworkManager).GetMethod("HandlePacket",Private);
        void Frame(uint seq,float progress,byte stage,byte motion,byte winner=255)
        {
            var bytes=new byte[32];bytes[0]=11;
            BitConverter.GetBytes(seq).CopyTo(bytes,4);
            BitConverter.GetBytes(progress).CopyTo(bytes,8);
            BitConverter.GetBytes(stage==0?10f:stage==1?900f:stage==2?3f:0f).CopyTo(bytes,12);
            BitConverter.GetBytes(stage==3?1f:stage==0?0f:.43f).CopyTo(bytes,16);
            if(stage==1){bytes[27]=1;bytes[31]=1;}
            bytes[24]=stage;bytes[25]=motion;bytes[26]=winner;
            net.Invoke(NetworkManager.Instance,new object[]{(ushort)450,bytes});
        }
        Require(RoundManager.Instance && RoundManager.Instance.IsBuyPhase,"Train buy phase");
        Frame(1,.5f,0,0);
        if(StorePanelUI.Instance && StorePanelUI.Instance.IsOpen())StorePanelUI.Instance.Close();
        yield return new WaitForEndOfFrame();
        var gates=train.GetComponentInParent<MapInfo>().barriers;
        Require(gates && gates.activeInHierarchy && match.TrainHud.pickups.Length==26,"Train gates and supplies");
        var countdown=Get<TMPro.TMP_Text>(match.TrainHud,"prepCountdownText");
        Require(countdown.text=="10" && countdown.textInfo.characterCount==2 && countdown.textInfo.characterInfo[0].isVisible,"Train visible countdown");
        Shot("TrainPrep");
        RoundManager.Instance.OnServerPrepareFinished();
        Frame(2,.55f,1,2);
        Frame(1,.5f,0,0);
        yield return new WaitForSecondsRealtime(.35f);
        Require(train.State==PayloadTrainController.PushState.MovingToB &&
            Mathf.Abs(Mathf.InverseLerp(train.StopDistanceA,train.StopDistanceB,train.Progress)-.55f)<.001f,"Train sync");
        yield return new WaitForEndOfFrame();
        Require(!gates.activeInHierarchy && !match.TrainHud.pickups[0].activeSelf && match.TrainHud.BoostedSlots==1,"Train departure and supplies");
        Shot("TrainLive");
        Require(MiniMapCamera.Instance.TacticalPlan.name=="Train","Train plan");
        MiniMapManager.Instance.ToggleMiniMap();
        yield return null;
        yield return new WaitForEndOfFrame();
        Shot("TrainMap");
        MiniMapManager.Instance.ToggleMiniMap();
        var eye=train.LocomotiveA.position;
        var lens=new GameObject("Track survey").AddComponent<Camera>();
        lens.transform.position=eye+new Vector3(12,9,12);
        lens.transform.LookAt(eye);
        Shot("TrainTrack",lens);
        Destroy(lens.gameObject);
        Frame(3,.31f,1,1);
        yield return null;
        yield return new WaitForEndOfFrame();
        Shot("TrainB");
        Frame(4,.31f,2,3);
        yield return null;
        yield return new WaitForEndOfFrame();
        Shot("TrainOvertime");
        var revive=new byte[28];revive[0]=11;revive[4]=1;
        BitConverter.GetBytes(180f).CopyTo(revive,16);
        BitConverter.GetBytes(174.0715f).CopyTo(revive,8);
        BitConverter.GetBytes(189.8305f).CopyTo(revive,12);
        net.Invoke(NetworkManager.Instance,new object[]{(ushort)451,revive});
        yield return new WaitForSecondsRealtime(.45f);
        var inventory=Get<Transform>(match,"localPlayerTransform").GetComponent<PlayerItem>();
        Require(inventory.GetCurrentWeapon() && inventory.GetCurrentWeapon().Data.weaponId==0,"Train respawn pistol");
        Frame(5,1,3,5,0);
        yield return new WaitForEndOfFrame();
        Require(!RoundManager.Instance.CanAttack && train.State==PayloadTrainController.PushState.ReachedB,"Train settled");
        yield return new WaitForSecondsRealtime(.7f);
        Shot("TrainEnd");
    }

    IEnumerator CheckArms()
    {
        yield return SceneManager.LoadSceneAsync("Lobby");
        yield return null;
        var lobby = LobbyManager.Instance;
        lobby.Navigation.SelectLobbyMainMenu(LobbyMainMenu.Lobby);
        lobby.Profile.OnRecvLobbyEnter("Preview",1,0,100,0,0,0);
        var panel=lobby.Lobby;
        panel.ApplyCharacter(1);
        panel.ApplyBackgroundPreset(0);
        Reply("ReceiveWardrobe",new byte[]{0,2,2,0,0,0});
        yield return new WaitForSecondsRealtime(3.5f);
        yield return new WaitForEndOfFrame();
        CheckDye(Get<GameObject>(panel,"currentCharacter"),"로즈 쿼츠");
        Shot("SerinLobby",Get<Camera>(panel,"lobbyCamera"));
        yield return SceneManager.LoadSceneAsync("Game_TestVersion");
        yield return null;
        var picker=FindFirstObjectByType<PickManager>(FindObjectsInactive.Include);
        yield return CheckPick(picker,"TestMap",1);
        Require(Get<GameObject>(picker,"currentPreviewModel").activeInHierarchy,"Selected player visible on map stage");
        CheckDye(Get<GameObject>(picker,"currentPreviewModel"),"로즈 쿼츠");
        yield return SceneManager.LoadSceneAsync("Game_TestVersion");
        yield return null;
        var match=MatchManager.Instance;
        yield return match.PrepareMap("TestMap");
        var ready=new byte[39+6*110+6];
        ready[0]=1; ready[36]=15; ready[38]=6;
        Packet.WriteFixedString(ready,4,"TestMap",32);
        var result=new byte[5+6*118];
        result[1]=9; result[2]=6; result[4]=6;
        for (int i=0;i<6;i++)
        {
            int hero=new[]{1,0,2,3,1,0}[i];
            int at=39+110*i, row=5+118*i;
            ready[at]=result[row]=(byte)(1+i);
            Packet.WriteFixedString(ready,at+4,"QA"+i,20);
            Packet.WriteFixedString(ready,at+24,"QA"+i,20);
            Packet.WriteFixedString(result,row+10,"QA"+i,20);
            ready[at+44]=result[row+4]=(byte)(i/3);
            ready[at+45]=result[row+5]=(byte)(i%3);
            ready[at+46]=result[row+6]=(byte)hero;
            ready[699+i]=(byte)(i==4?4:i%4+1);
            result[row+30]=(byte)(18-i*2);
            result[row+34]=4;
            result[row+38]=3;
            result[row+78]=(byte)(i==0?1:0);
        }
        Reply("HandleGameAllReady",ready);
        yield return new WaitForSecondsRealtime(3);
        if(StorePanelUI.Instance.IsOpen()) StorePanelUI.Instance.Close();
        yield return new WaitForSecondsRealtime(.5f);
        view=Get<PlayerCameraController>(match,"localPlayerCameraController").PlayerCamera;
        var players=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None);
        var local=players.Single(x=>x.PlayerId==1);
        Require(players.Count(x=>x.PlayerId>=1 && x.PlayerId<=6)==6,"Six players");
        CheckDye(local.gameObject,"로즈 쿼츠");
        CheckDye(players.Single(x=>x.PlayerId==5).gameObject,"제이드");
        foreach(var identity in players.Where(x=>x.PlayerId>=1 && x.PlayerId<=6))
        {
            var arm=identity.GetComponent<PlayerMovement>().FirstPersonOutfitRoot;
            Require(arm,"Arm rig "+identity.CharacterId);
            var sentinel = identity.CharacterId == 2;
            var sleeves = arm.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(x => sentinel ? x.name == "SM_Centinel_Arms" : x.name == "Arm1" || x.name == "Arm2").ToArray();
            Require(sentinel ? sleeves.Length == 1 : sleeves.Length >= 2,"Sleeve count "+identity.CharacterId);
            int equipped = ready[699+(int)identity.PlayerId-1];
            void CheckArms(int style)
            {
                var block = new MaterialPropertyBlock();
                foreach(var sleeve in sleeves)
                {
                    sleeve.GetPropertyBlock(block,0);
                    if (sentinel)
                    {
                        var second = new MaterialPropertyBlock();
                        sleeve.GetPropertyBlock(second,1);
                        Require(second.GetTexture("_BaseMap") == block.GetTexture("_BaseMap"), "Sentinel sleeve material mismatch");
                    }
                    var texture = block.GetTexture("_BaseMap");
                    Require(style == 0 ? texture == sleeve.sharedMaterial.GetTexture("_BaseMap")
                        : texture is RenderTexture rt && rt.name.EndsWith("_"+OutfitPalette.Names[OutfitPalette.Index(identity.CharacterId,style)]),
                        $"Arm dye {identity.CharacterId}/{style} {sleeve.name}");
                }
            }
            CheckArms(equipped);
            for(int style=0;style<=4;style++)
            {
                OutfitPalette.Apply(identity.gameObject,identity.CharacterId,style);
                CheckArms(style);
            }
            OutfitPalette.Apply(identity.gameObject,identity.CharacterId,equipped);
        }
        foreach (int style in new[]{1,2,3,4,0})
        {
            if(style!=1) OutfitPalette.Apply(local.gameObject,1,style);
            yield return new WaitForSecondsRealtime(.17f);
            yield return new WaitForEndOfFrame();
            Shot("SerinArm"+style,view);
        }
        Debug.Log("VIEWS Controller arm styles verified");
        var gun=local.GetComponent<PlayerItem>().GetCurrentWeapon();
        Require(gun && gun.Data,"Active weapon");
        var data=gun.Data;
        float rest=Weapon.MovementSpread(data,false,0,5,true);
        float walk=Weapon.MovementSpread(data,false,2,5,true);
        float run=Weapon.MovementSpread(data,false,5,5,true);
        Require(rest==data.hipFireSpread && walk>rest && run>walk &&
            Weapon.MovementSpread(data,false,0,5,false)>=run,"Movement spread");
        Debug.Log($"VIEWS spread {data.name} {rest} {walk} {run}");
        var report=ReportUI.Instance;
        Require(report,"Combat report");
        report.Open();
        report.ApplyData(new List<CombatReportRawEntry> {
            new CombatReportRawEntry{opponentId=4,nickname="QA3",hpDamage=63,barrierDamage=25,bodyHits=2,sourceId=8},
            new CombatReportRawEntry{opponentId=4,nickname="QA3",hpDamage=100,barrierDamage=50,headHits=1,sourceId=9,direction=1}
        },4,false);
        Require(Get<TMPro.TextMeshProUGUI>(report,"damageSummaryText").text.Contains("63"),"HP breakdown");
        yield return new WaitForEndOfFrame();
        Shot("Report");
        report.CloseAndReset();
        var fx=CombatMoments.Instance;
        var hp=local.GetComponentInChildren<PlayerHP>(true);
        Reply("HandleRoundTimer",new byte[]{39,0});
        yield return new WaitForSecondsRealtime(4.1f);
        void Health(int player,int value)
        {
            var state=new byte[20];
            state[0]=(byte)player;
            state[4]=(byte)value;
            state[12]=100;
            Reply("HandleHPUpdate",state);
        }
        if (Environment.GetCommandLineArgs().Contains("-reward-mix"))
        {
            Require(fx.chains.Length==6 && fx.chains.All(c=>c && c.length<.6f) && fx.win && fx.loss &&
                fx.clutch && fx.ace && fx.ace!=fx.clutch, "Award audio bindings");
            int channels = AudioSettings.speakerMode switch
            {
                AudioSpeakerMode.Mono => 1, AudioSpeakerMode.Quad => 4,
                AudioSpeakerMode.Surround => 5, AudioSpeakerMode.Mode5point1 => 6,
                AudioSpeakerMode.Mode7point1 => 8, _ => 2
            };
            Debug.Log($"VIEWS combat mix {AudioSettings.outputSampleRate} Hz {channels} channels");
            using var audio = new BinaryWriter(File.Create(Path.Combine(output,"Combat.f32")));
            var step = Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            AudioRenderer.Start();
            try
            {
                var endFrame = new WaitForEndOfFrame();
                fx.ResetRound();
                for(int i=0;i<261;i++)
                {
                    yield return null;
                    switch(i)
                    {
                        case 8: fx.Death(1,4,0,1); break;
                        case 27: fx.Death(1,5,0,1); break;
                        case 45: fx.Death(1,6,0,1); fx.Round(true,null);
                            Require(fx.Ace && Get<AudioClip>(fx,"roundCue")==fx.ace,"Ace sound"); break;
                        case 99: fx.ResetRound(); fx.Round(false,null);
                            Require(Get<AudioClip>(fx,"roundCue")==fx.loss,"Defeat sound"); break;
                        case 137: fx.ResetRound(); fx.Round(true,null);
                            Require(Get<AudioClip>(fx,"roundCue")==fx.win,"Win sound"); break;
                        case 185: fx.ResetRound(); fx.Death(4,2,1,0); fx.Death(4,3,1,0); break;
                        case 203: Require(fx.Round(true,null) && Get<AudioClip>(fx,"roundCue")==fx.clutch,"Clutch sound"); break;
                    }
                    yield return endFrame;
                    int samples = AudioRenderer.GetSampleCountForCaptureFrame()*channels;
                    using var mix = new Unity.Collections.NativeArray<float>(samples,Unity.Collections.Allocator.Temp);
                    AudioRenderer.Render(mix);
                    for(int j=0;j<samples;j++) audio.Write(mix[j]);
                }
            }
            finally { AudioRenderer.Stop(); Time.captureDeltaTime=step; }
            fx.ResetRound();
            MomentTrail.ClearMatch();
            Debug.Log("VIEWS combat mix verified");
        }
        Health(1,18);
        for(uint id=2;id<=5;id++)match.SetPlayerDeadVisual(id,true);
        fx.ResetRound();
        fx.Death(4,2,1,0);
        fx.Death(4,3,1,0);
        yield return new WaitForSecondsRealtime(.4f);
        MomentTrail.MarkCombat(true);
        fx.Death(1,4,0,1);
        yield return new WaitForSecondsRealtime(.55f);
        MomentTrail.MarkCombat(false);
        fx.Death(1,5,0,1);
        yield return new WaitForSecondsRealtime(.42f);
        Require(hp.CurrentHP==18 && fx.lowHealth.enabled && fx.callout.text.Contains("1 대 1"),"Low health and duel");
        yield return new WaitForEndOfFrame();
        Shot("Duel");
        Health(1,100);
        yield return new WaitForEndOfFrame();
        Require(!fx.lowHealth.enabled,"Health restored");
        fx.ResetRound();
        yield return new WaitForSecondsRealtime(.5f);
        fx.Death(1,4,0,1);
        Require(MomentTrail.Best.Take(MomentTrail.Count).Any(p=>p.fired) &&
            MomentTrail.Best.Take(MomentTrail.Count).Any(p=>p.damaged),"Replay combat cues");
        Require(MomentTrail.Available>=2 && MomentTrail.Chain==2,"Best chain and second clip");
        Reply("HandleMatchResultDetail",result);
        float waitEnd=Time.realtimeSinceStartup+15;
        while(SceneManager.GetActiveScene().name!="Result" && Time.realtimeSinceStartup<waitEnd) yield return null;
        yield return new WaitForSecondsRealtime(2.25f);
        yield return new WaitForEndOfFrame();
        var honors=FindFirstObjectByType<ResultVictorySequence>();
        Require(honors && honors.FeaturedPlayerId==1 && MatchResultCache.members[4].outfitStyle==4,"Result roster");
        CheckDye(honors.characterStage.models[1],"로즈 쿼츠");
        honors.characterStage.stageCamera.Render();
        view=Camera.main ? Camera.main : honors.characterStage.stageCamera;
        Require(honors.award && honors.award.clip && honors.award.clip.name=="Star" &&
            honors.award.clip.length<2 && honors.award.outputAudioMixerGroup,"MVP sound route");
        Shot("SerinMvp");
        honors.Advance();
        yield return new WaitForSecondsRealtime(.9f);
        yield return new WaitForEndOfFrame();
        CheckDye(honors.characterStage.models[1],"로즈 쿼츠");
        honors.characterStage.stageCamera.Render();
        Shot("SerinRewards");
        honors.Advance();
        yield return new WaitForSecondsRealtime(.55f);
        yield return new WaitForEndOfFrame();
        Click(honors.routeButton);
        yield return new WaitForSecondsRealtime(.35f);
        yield return new WaitForEndOfFrame();
        Click(honors.pauseClip);
        Click(honors.rateClip);
        float held=honors.route.elapsed;
        yield return new WaitForSecondsRealtime(.3f);
        Require(honors.route.elapsed==held,"Paused highlight");
        Click(honors.nextClip);
        Require(MomentTrail.Selection==1 && MomentTrail.Chain==1,"Second clip");
        Click(honors.prevClip);
        Click(honors.pauseClip);
        Require(honors.rateClip.GetComponentInChildren<TMPro.TMP_Text>().text=="0.5x","Half speed button");
        yield return new WaitForSecondsRealtime(.42f);
        yield return new WaitForEndOfFrame();
        Require(MomentTrail.Selection==0 && honors.route.elapsed>0 && honors.route.elapsed<.4f,"Half speed");
        Shot("Playback");
        Click(honors.closeRoute);
        yield return SceneManager.LoadSceneAsync("Game_TestVersion");
        yield return null;
        ClientMatchContext.State.BeginMatch(ClientMatchMode.Standard,1);
        ClientMatchContext.IsObserver=true;
        typeof(NetworkManager).GetField("myPlayerId",Private).SetValue(NetworkManager.Instance,(uint)7);
        yield return MatchManager.Instance.PrepareMap("TestMap");
        Reply("HandleGameAllReady",ready);
        yield return new WaitForSecondsRealtime(2f);
        for(int i=1;i<=6;i++)
        {
            var ammo=new byte[16];
            ammo[0]=(byte)i;
            ammo[4]=8;
            ammo[8]=12;
            ammo[12]=36;
            Reply("HandleAmmoUpdate",ammo);
            Health(i,100-i*6);
        }
        var spec=SpectatorManager.Instance;
        Require(spec.TargetCount==6 && spec.ObserveSlot(3),"Six observer seats");
        Require(spec.ToggleFlight() && spec.FreeView,"Flight");
        view=Get<Camera>(spec,"myCamera");
        view.transform.position+=Vector3.up*5;
        view.transform.rotation=Quaternion.Euler(22,view.transform.eulerAngles.y,0);
        var saved=view.transform.position;
        Require(spec.Bookmark(0,true) && spec.ObserveSlot(0) && !spec.FreeView,"Follow after save");
        Require(spec.Bookmark(0,false) && spec.FreeView && Vector3.Distance(saved,view.transform.position)<.01f,"Restore angle");
        yield return new WaitForSecondsRealtime(.3f);
        yield return new WaitForEndOfFrame();
        Require(!Get<UnityEngine.UI.Image>(InGameUIManager.Instance,"charImage").gameObject.activeInHierarchy,"Director hides player HUD");
        Shot("FreeCamera");
        Require(spec.ObserveSlot(5) && !spec.FreeView && spec.CurrentTargetPlayerId==6,"Back to B3");
        yield return new WaitForSecondsRealtime(.3f);
        yield return new WaitForEndOfFrame();
        Require(Get<UnityEngine.UI.Image>(InGameUIManager.Instance,"charImage").gameObject.activeInHierarchy,"Player HUD restored");
        Shot("ObserverB3");
        Require(spec.ToggleAutoFollow(),"Enable director");
        Health(2,40);
        yield return new WaitForEndOfFrame();
        Require(spec.CurrentTargetPlayerId==2,"Director switches on HP loss");
        Health(4,36);
        yield return new WaitForEndOfFrame();
        Require(spec.CurrentTargetPlayerId==2,"Director holds camera");
        Shot("Director");
        Require(spec.ObserveSlot(5) && !spec.AutoFollow,"Manual override");
        Debug.Log("VIEWS PASS duel, vitals, playback, observer flight and recall");
        Debug.Log("VIEWS Lobby, pick, match and MVP verified");
    }

    IEnumerator CheckMatches()
    {
        var end=new WaitForEndOfFrame();
        bool characterCheck=Environment.GetCommandLineArgs().Contains("-match-characters");
        int remoteId=0;
        foreach(var key in new[]{"TestMap","City","Construction","Desert"})
        {
            yield return SceneManager.LoadSceneAsync("Game_TestVersion");
            yield return null;
            var match=MatchManager.Instance;
            var picking=FindFirstObjectByType<PickManager>(FindObjectsInactive.Include);
            Require(picking && Get<PickCharacterData[]>(picking,"characters").All(c=>c.characterImage.name.EndsWith("Picker")),"match selection art");
            if(characterCheck)yield return CheckPick(picking,key,remoteId);
            yield return CheckBriefing(key);
            yield return match.PrepareMap(key);
            Require(match.MapPrepared,"prepared "+key);
            var data=new GameAllReadyData { mapName=key, roomId=1, prepareSeconds=15 };
            data.members.Add(new GameReadyMemberData {playerId=1,userId="Preview",nickname="Preview",characterId=remoteId});
            data.members.Add(new GameReadyMemberData {playerId=2,userId="Model",nickname="Model",team=1,characterId=remoteId});
            match.OnRecvGameAllReady(data);
            if(!characterCheck && StorePanelUI.Instance.IsOpen())StorePanelUI.Instance.Close();
            yield return new WaitForSecondsRealtime(5.3f);
            view=Get<PlayerCameraController>(match,"localPlayerCameraController").PlayerCamera;
            if(characterCheck)
            {
                yield return end;
                yield return CheckMatchArt(picking,remoteId,key);
                remoteId++;
                continue;
            }
            var manager=MiniMapManager.Instance;
            var controller=MiniMapCamera.Instance;
            Require(manager && controller && controller.TacticalPlan && controller.TacticalPlan.name==key,"plan "+key);
            Require(Get<Transform>(manager,"_localPlayerTransform"),"registered player "+key);
            manager.ShowHUDMiniMap();
            manager.ToggleMiniMap();
            yield return null;
            yield return end;
            var image=Get<RectTransform>(manager,"_overlayMarkerContainer").GetComponent<RawImage>();
            Require(image.isActiveAndEnabled && image.texture==controller.TacticalPlan,"visible "+key);
            Shot(key+"-map");
            controller.SetLocalRoundRole(1);
            yield return null;
            yield return end;
            Shot(key+"-reverse");
            controller.SetSmokeHeading(37);
            yield return null;
            yield return end;
            Require(controller.Camera.orthographicSize>controller.PlanRadius,"rotation "+key);
            manager.ToggleMiniMap();
            yield return null;
            yield return end;
            Require(!controller.IsOverlayMode && !image.gameObject.activeInHierarchy && Get<RectTransform>(manager,"_miniMapHUD").gameObject.activeInHierarchy,"close "+key);
            var hud=Get<RectTransform>(manager,"_hudMarkerContainer").GetComponent<RawImage>();
            Require(hud.isActiveAndEnabled && hud.texture==controller.TacticalPlan,"hud texture "+key);
            Shot(key+"-hud");
            Require(match.GetCharacterSpriteForUI(remoteId).name.EndsWith("Picker"),"HUD character portraits");
            if(key=="City")
            {
                var spectate=FindFirstObjectByType<SpectatorHUD>(FindObjectsInactive.Include);
                spectate.enabled=false;
                spectate.Present(new ScoreboardMemberData {playerId=3,nickname="North",characterId=2,
                    hasLoadout=true,ultimatePoints=4,ultimateRequired=6},null,2,false);
                yield return null;
                yield return end;
                Require(spectate.root.activeInHierarchy && spectate.portrait.sprite==match.GetCharacterSpriteForUI(2),"spectator portrait");
                Shot("spectator");
                spectate.root.SetActive(false);
                spectate.enabled=true;
            }
            Debug.Log("VIEWS map done "+key);

            var remote=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Single(p=>p.PlayerId==2);
            var observer=new GameObject("Check remote pose").AddComponent<Camera>();
            observer.enabled=false;
            var t=remote.transform;
            observer.transform.SetPositionAndRotation(t.position+t.forward*2.45f+Vector3.up,Quaternion.LookRotation(-t.forward));
            observer.fieldOfView=52;
            Shot("player-"+remoteId+"-start",observer);
            var rig=remote.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r=>r.bones).Where(b=>b).Distinct().ToArray();
            var initial=rig.Select(b=>b.localRotation).ToArray();
            yield return new WaitForSecondsRealtime(.6f);
            yield return end;
            Shot("player-"+remoteId,observer);
            var count=rig.Where((b,j)=>Quaternion.Angle(b.localRotation,initial[j])>.1f).Count();
            Debug.Log($"VIEWS remote {remoteId} bones={rig.Length} moving={count}");
            Require(count>=2,"remote pose "+remoteId);
            var map=FindFirstObjectByType<MapInfo>();
            var ambient=Get<AudioSource>(map,"ambience");
            Require(ambient && ambient.clip.name==key && ambient.isPlaying && ambient.loop,"ambience "+key);
            Require(Get<UnityEngine.Rendering.Volume>(map,"atmosphere").isActiveAndEnabled,"grading "+key);
            var center=controller.PlanCenter;
            var eye=center+new Vector3(0,controller.PlanRadius*.77f,controller.PlanRadius*.78f);
            observer.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
            observer.fieldOfView=72;
            Shot(key+"-skyline",observer);
            observer.transform.SetPositionAndRotation(center+new Vector3(0,8,0),Quaternion.Euler(3,25,0));
            Shot(key+"-district",observer);
            Destroy(observer.gameObject);
            var m=CombatMoments.Instance;
            Require(m && m.channel && m.chains.All(c=>c),"combat bindings");
            var me=Get<Transform>(manager,"_localPlayerTransform");
            var foot=me.GetComponentInChildren<FootstepManager>(true);
            var bank=Resources.Load<FootstepSoundBank>("VectorFootsteps");
            Require(foot && bank.stone.Length==6 && bank.metal.Length==5,"footstep bank");
            var emit=typeof(FootstepManager).GetMethod("EmitStep",Private);
            Require((bool)emit.Invoke(foot,new object[]{Time.time+1}),"footfall "+key);
            Debug.Log("VIEWS surface "+key+" "+Get<FootstepSurfaceKind>(foot,"surface")+" ambient="+ambient.clip.name);
            if(key=="Desert")Require(Get<FootstepSurfaceKind>(foot,"surface")==FootstepSurfaceKind.Sand,"desert surface");
            data.members.Add(new GameReadyMemberData{playerId=3,team=0});
            data.members.Add(new GameReadyMemberData{playerId=4,team=1});
            m.Begin(data,me,view);
            yield return new WaitForSecondsRealtime(.52f);
            remote.transform.LookAt(me.position);
            var other=new GameObject("Second source").AddComponent<PlayerIdentity>();
            other.Team=1;other.PlayerId=4;
            other.transform.position=me.position+Vector3.right*5;
            other.transform.LookAt(me.position);
            m.ObserveFire(remote);
            m.ObserveFire(other);
            m.Damage(1);
            Require(Get<float>(m,"bearingAge")>1,"ambiguous direction suppressed");
            m.ConfirmSkillHit(1,other.transform.position);
            m.Damage(1);
            Require(Get<float>(m,"bearingAge")==0 && Get<Vector3>(m,"origin")==other.transform.position,"confirmed direction");
            Destroy(other.gameObject);
            m.ResetRound();
            yield return new WaitForSecondsRealtime(.55f);
            if(key=="Desert")
            {
                // Feed synthetic local positions to the same sampler without moving the network player.
                m.enabled=false;
                MomentTrail.ResetLife();
                for(int j=0;j<=12;j++)
                {
                    MomentTrail.Sample(me.position+new Vector3(j-12,0,0),90);
                    yield return new WaitForSecondsRealtime(.105f);
                }
                m.enabled=true;
            }
            remote.transform.LookAt(me.position);
            m.ObserveFire(remote);
            m.Damage(1);
            m.Death(2,3,1,0);
            m.Death(1,2,0,1);
            m.Death(1,2,0,1);
            Require(m.wings && m.wings.streak,"streak crest");
            m.Pulse(remoteId,view.transform.position+view.transform.forward*3);
            Require(m.skills[remoteId].particleCount>0,"role burst "+remoteId);
            yield return new WaitForSecondsRealtime(.105f);
            yield return end;
            Require(m.bearing.alpha>0 && m.badge.alpha>0 && m.notice.alpha>0 && m.count.text=="1","direction, last standing, unique kill");
            Require(m.speaker.enabled && m.speaker.sprite==m.faces[remoteId] && m.survivorLine.text.Contains(CharacterNames[remoteId]),"character cue "+key);
            Shot(key+"-action");
            if(key=="Desert")
            {
                m.enabled=false;
                for(int j=1;j<=9;j++)
                {
                    MomentTrail.Sample(me.position+new Vector3(0,0,j),0);
                    yield return new WaitForSecondsRealtime(.105f);
                }
                m.enabled=true;
            }
            m.Death(1,4,0,1);
            yield return new WaitForSecondsRealtime(.26f);
            yield return end;
            Require(m.count.text=="2" && MomentTrail.Chain==2 && MomentTrail.Plan,"multi-kill and trail");
            Shot(key+"-chain");
            CombatFeedbackUI.Instance.ShowRoundResult(0,0,RoundWinReason.ATTACK_ELIMINATION,2,1);
            yield return new WaitForSecondsRealtime(.55f);
            yield return end;
            Require(m.radiance && m.radiance.isActiveAndEnabled,"clutch light");
            Shot(key+"-round");
            if(key=="TestMap"){
                m.ResetRound();
                CombatFeedbackUI.Instance.ShowRoundResult(0,0,RoundWinReason.ATTACK_ELIMINATION,3,1);
                yield return new WaitForSecondsRealtime(.46f);
                yield return end;
                Require(m.radiance.isActiveAndEnabled,"victory light");
                Shot("victory");
            }
            if(key=="City")
            {
                m.ResetRound();
                CombatFeedbackUI.Instance.ShowRoundResult(0,1,RoundWinReason.DEFENSE_TIME_OUT,2,2);
                yield return new WaitForSecondsRealtime(.55f);
                yield return end;
                Require(!m.radiance.enabled,"no victory effect on loss");
                Shot("defeat");
            }
            Debug.Log("VIEWS combat pass "+key);
            remoteId++;
        }
        if(characterCheck && !ToolsCheck)
        {
            Debug.Log("VIEWS match character errors="+errors);
            Application.Quit(errors==0?0:2);
            yield break;
        }
        MatchResultCache.members.Clear();
        MatchResultCache.mapName="Desert";
        MatchResultCache.matchType=0;
        MatchResultCache.winnerTeam=0;
        MatchResultCache.scoreA=9;
        MatchResultCache.scoreB=7;
        for(int i=0;i<6;i++) MatchResultCache.members.Add(new MatchResultMemberData {
            playerId=(uint)(i+1),team=(byte)(i/3),slotIndex=(byte)(i%3),characterId=i%4,
            nickname=i==0?"Preview":"Player"+i,kills=18-i*2,deaths=4+i,assists=3,isMvp=i==0
        });
        yield return SceneManager.LoadSceneAsync("Result");
        yield return null;
        if(ToolsCheck){
            var awards=FindFirstObjectByType<ResultVictorySequence>();
            view=Camera.main ? Camera.main : awards.characterStage.stageCamera;
            awards.enabled=false;
            awards.Show(1);
            yield return FilmFrames("awards",0,108,view,true,i=>{
                awards.Tick(1f/30);
                if(awards.characterStage.stageCamera.isActiveAndEnabled)awards.characterStage.stageCamera.Render();
            });
        }else yield return new WaitForSecondsRealtime(2.25f);
        yield return end;
        var sequence=FindFirstObjectByType<ResultVictorySequence>();
        view=Camera.main ? Camera.main : sequence.characterStage.stageCamera;
        Require(sequence.CurrentPage==ResultVictorySequence.Page.Mvp && sequence.FeaturedPlayerId==1,"MVP spotlight");
        // The hidden swap chain also skips the stage camera's render texture.
        Require(sequence.characterStage.stageCamera.isActiveAndEnabled && sequence.characterStage.models[0].activeInHierarchy,"stage model");
        sequence.characterStage.stageCamera.Render();
        Require(sequence.honorPortrait.isActiveAndEnabled && sequence.honorPortrait.sprite==sequence.honorFaces[0],"MVP portrait");
        Shot("mvp");
        if(ToolsCheck){
            var heroData=MatchResultCache.members[0];
            var oldName=heroData.nickname;
            var original=heroData.kills;
            for(int id=0;id<4;id++){
                if(id>0){
                    heroData.characterId=id;
                    heroData.nickname=id==2?"프로젝트벡터테스트플레이어":"Player"+id;
                    heroData.kills=id==2?103:18;
                    sequence.Show(1);
                    sequence.Advance();
                    sequence.Tick(1.2f);
                }
                yield return null;
                yield return end;
                Canvas.ForceUpdateCanvases();
                Require(sequence.honorPortrait.sprite==sequence.honorFaces[id] &&
                    sequence.featuredArt.Count(p=>p.isActiveAndEnabled)==1,"honor art "+id);
                Require(sequence.statValues[0].text==heroData.kills.ToString() &&
                    sequence.statValues[1].text=="4" && sequence.statValues[2].text=="3","separate scores");
                Require(!sequence.honorTitle.isTextTruncated && sequence.honorTitle.textInfo.characterCount==3 && sequence.honorTitle.textInfo.characterInfo[2].isVisible && !sequence.mvpSpotlightName.isTextTruncated,"MVP layout "+id);
                if(id>0)Shot("mvp-"+id);
            }
            heroData.nickname=oldName;
            heroData.characterId=0;
            heroData.kills=original;
            sequence.Show(1);
        }
        sequence.ShowDetails();
        yield return null;
        yield return end;
        sequence.characterStage.stageCamera.Render();
        Shot("summary");
        if(ToolsCheck && VectorSettingsPanel.Instance){
            var options=VectorSettingsPanel.Instance;
            options.OpenFromEscape();
            yield return null;
            Require(!options.MatchPauseOpen && !options.settings.GetComponent<SurrenderButton>().button.gameObject.activeSelf,"results no vote");
            options.Close();
        }
        if(ToolsCheck){Debug.Log("VIEWS kit errors="+errors);Application.Quit(errors==0?0:2);yield break;}
        Click(sequence.routeButton);
        var best=MomentTrail.Best.Take(MomentTrail.Count).ToArray();
        Require(best.Count(p=>p.elimination)==2 && Vector2.Distance(best.First().uv,best.Last().uv)>.05f,"two route markers with movement");
        yield return new WaitForSecondsRealtime(best.Last().time-best.First().time+.2f);
        yield return end;
        Require(sequence.routePlan.gameObject.activeInHierarchy && sequence.routePlan.texture==MomentTrail.Plan,"trail open");
        Shot("trail");
        Click(sequence.closeRoute);
        Require(!sequence.routePlan.gameObject.activeSelf,"trail close");
        Debug.Log("VIEWS results pass");
        yield return SpatialMixCapture.Check(output);
        Debug.Log("VIEWS complete errors="+errors);
        Application.Quit(errors==0?0:2);
    }
}
#endif
