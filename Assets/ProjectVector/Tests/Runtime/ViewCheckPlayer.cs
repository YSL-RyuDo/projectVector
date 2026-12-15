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

    static void RenderView(Camera camera,Texture2D texture,bool ui)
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
