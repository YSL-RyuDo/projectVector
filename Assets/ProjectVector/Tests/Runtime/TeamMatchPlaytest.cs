#if UNITY_EDITOR || DEVELOPMENT_BUILD || VECTOR_VIEW_CHECK
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Six rendered clients, ordinary server timers and win conditions. Only input and
// encounter travel are scripted; damage, round results and rewards are never injected.
public sealed class TeamMatchPlaytest : MonoBehaviour
{
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static bool ObserverCheck => Environment.GetEnvironmentVariable("VECTOR_TEAM_OBSERVER")=="private";
    static readonly string[] Accounts = Enumerable.Range(0,ObserverCheck ? 7 : 6).Select(i=>"teamqa"+i).ToArray();
    [Serializable] sealed class Plan { public Vector3[] points; }
    string root, account; int index, mode, selected; byte team; bool finished;
    Keyboard keyboard; Mouse mouse;
    NetworkManager Net => NetworkManager.Instance;
    PlayerIdentity Me => Net ? Net.MyPlayer : null;
    RoundManager Round => RoundManager.Instance;
    ScoreboardData Board => Field<ScoreboardData>(Net,"latestScoreboardData");
    ScoreboardMemberData Own => Board?.members.Find(p=>p.playerId==Net.MyPlayerId);
    static T Field<T>(object obj,string name)=>(T)obj.GetType().GetField(name,Private).GetValue(obj);
    static void Call(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,Private).Invoke(obj,args);
    string PathFor(string suffix)=>Path.Combine(root,account+suffix);
    void Write(string suffix,string value) { for(int i=0;i<5;i++)try{File.WriteAllText(PathFor(suffix),value);return;}catch(IOException){System.Threading.Thread.Sleep(10);}throw new IOException(suffix); }
    void Stage(string value){Debug.Log("[TEAM UNITY QA] "+account+" "+value);Write(".status",value);File.AppendAllText(PathFor(".events"),DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+" "+value+"\n");}
    void Check(bool value,string label){if(!value)throw new InvalidOperationException("TEAM UNITY QA: "+label);}
    bool All(string suffix)=>Accounts.All(a=>File.Exists(Path.Combine(root,a+suffix)));
    void Shot(string name)
    {
        string path=PathFor("-"+name+".png");
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
        if(mode==4)
        {
            var camera=FreightCamera();
            if(!camera)camera=FindObjectsByType<Camera>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .FirstOrDefault(c=>!c.targetTexture && c.gameObject.activeInHierarchy);
            if(camera){ViewCheckPlayer.CaptureLiveView(path,camera);return;}
        }
#endif
        ScreenCapture.CaptureScreenshot(path);
    }
    void Finish(string value){if(finished)return;finished=true;Stage(value);Write(".done",value);Application.Quit(value.StartsWith("PASS")?0:2);}
    void Error(string value,string stack,LogType kind){if(kind==LogType.Exception || kind==LogType.Assert){File.AppendAllText(PathFor(".exceptions"),value+"\n"+stack);Finish("FAIL: "+value);}}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot()
    {
        if(Environment.GetEnvironmentVariable("VECTOR_TEAM_QA")!="six-unity-full-match" || FindFirstObjectByType<TeamMatchPlaytest>())return;
        var user=Environment.GetEnvironmentVariable("VECTOR_TEAM_ACCOUNT");var output=Environment.GetEnvironmentVariable("VECTOR_TEAM_ROOT");
        if(!Accounts.Contains(user)||!Directory.Exists(output)||!int.TryParse(Environment.GetEnvironmentVariable("VECTOR_TEAM_MODE"),out int mode)||mode<0||(mode>1&&mode!=4))return;
        var obj=new GameObject("OptInTeamMatchPlaytest");DontDestroyOnLoad(obj);var qa=obj.AddComponent<TeamMatchPlaytest>();
        qa.account=user;qa.root=output;qa.mode=mode;qa.index=Array.IndexOf(Accounts,user);
        Application.logMessageReceived+=qa.Error;qa.StartCoroutine(qa.Run());qa.StartCoroutine(qa.Watchdog());
    }
    IEnumerator Watchdog(){yield return new WaitForSecondsRealtime(1800);Finish("FAIL: overall timeout");}
    IEnumerator Wait(Func<bool> condition,string label,float timeout=90){Stage(label);float end=Time.realtimeSinceStartup+timeout;while(!condition()){Check(Time.realtimeSinceStartup<end,"timeout "+label);yield return null;}}
    void Keys(params Key[] keys){keyboard.MakeCurrent();InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));}
    void Fire(bool held){mouse.MakeCurrent();var state=new MouseState();if(held)state=state.WithButton(MouseButton.Left);InputSystem.QueueStateEvent(mouse,state);}
    IEnumerator Press(Key key,float duration=.15f){Keys(key);yield return new WaitForSecondsRealtime(duration);Keys();yield return new WaitForSecondsRealtime(.15f);}
    IEnumerator Click(){Fire(true);yield return new WaitForSecondsRealtime(.13f);Fire(false);yield return new WaitForSecondsRealtime(.18f);}
    void Aim(Vector3 point)
    {
        var control=Me.GetComponent<PlayerCameraController>();var cam=control.PlayerCamera;var look=control.CameraLook;
        for(int i=0;i<2;i++){var rot=Quaternion.LookRotation(point-cam.transform.position).eulerAngles;look.ResetLookRotation(rot.y);float pitch=Mathf.DeltaAngle(0,rot.x);typeof(FPSCameraLook).GetField("xRotation",Private).SetValue(look,pitch);look.transform.localRotation=Quaternion.Euler(pitch,0,0);if(cam.transform!=look.transform)cam.transform.localRotation=Quaternion.identity;}
    }
    Vector3 Ground(Vector3 p)
    {
        var hits=Physics.RaycastAll(p+Vector3.up*3,Vector3.down,8,~0,QueryTriggerInteraction.Ignore).Where(h=>!h.collider.GetComponentInParent<PlayerIdentity>()&&h.normal.y>.65f).OrderBy(h=>Mathf.Abs(h.point.y-p.y)).ToArray();
        return hits.Length>0?hits[0].point+Vector3.up*.04f:p;
    }
    bool Free(Vector3 p)=>!Physics.OverlapCapsule(p+Vector3.up*.45f,p+Vector3.up*1.5f,.32f,~0,QueryTriggerInteraction.Ignore).Any(c=>!c.GetComponentInParent<PlayerIdentity>());
    bool Clear(Vector3 a,Vector3 b)=>!Physics.RaycastAll(a,b-a,Vector3.Distance(a,b),~0,QueryTriggerInteraction.Ignore).Any(h=>!h.collider.GetComponentInParent<PlayerIdentity>());
    Plan MakePlan()
    {
        Physics.SyncTransforms();
        foreach(var center in FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Where(p=>p.PlayerId!=0).Select(p=>p.transform.position))
        {
            var points=new System.Collections.Generic.List<Vector3>{Ground(center)};
            for(float radius=3;radius<=8&&points.Count<6;radius++)for(int a=0;a<24&&points.Count<6;a++)
            {var p=Ground(center+Quaternion.Euler(0,a*15,0)*Vector3.forward*radius);if(Mathf.Abs(p.y-center.y)>.4f||!Free(p)||!Clear(center+Vector3.up*1.4f,p+Vector3.up*1.4f)||points.Any(q=>Vector3.Distance(q,p)<1.6f))continue;points.Add(p);}
            if(points.Count==6)return new Plan{points=points.ToArray()};
        }
        throw new InvalidOperationException("No unobstructed six-player encounter fixture");
    }
    IEnumerator Position(Vector3 destination)
    {
        var me=Me;var movement=me.GetComponent<PlayerMovement>();var cc=me.GetComponent<CharacterController>();movement.enabled=false;cc.enabled=false;
        float end=Time.realtimeSinceStartup+60;
        while(Me&&!me.GetComponent<PlayerHP>().IsDead&&Vector3.Distance(me.transform.position,destination)>.06f)
        {Check(Time.realtimeSinceStartup<end,"fixture movement rejected");me.transform.position=Vector3.MoveTowards(me.transform.position,destination,5*Time.unscaledDeltaTime);var p=me.transform.position;Net.SendMoveState(p.x,p.y,p.z,me.transform.eulerAngles.y,0,1,false);yield return null;}
        if(me){cc.enabled=!me.GetComponent<PlayerHP>().IsDead;movement.enabled=true;}yield return new WaitForSecondsRealtime(.4f);
    }
    IEnumerator PrivateRoom(GamePanelController game)
    {
        RoomStateData Room() => Field<RoomStateData>(game,"currentRoomState");
        string invitation = Path.Combine(root,"teamqa0.room");
        if(index == 0)
        {
            Net.SendRoomCreate();
            yield return Wait(()=>Room()!=null,"private room");
            Call(game,"OnClickRoomSlot",RoomSlotTeam.Observer,(byte)0);
            Call(game,"OnClickConfirmSlotChange");
            yield return Wait(()=>Net.ObserverSeat,"observer seat",12);
            Write(".room",Room().roomId.ToString());
            yield return Wait(()=>Room().canStart && Room().members.Count==7,"six occupied seats");
            yield return new WaitForSecondsRealtime(1);
            Shot("room");
            yield return new WaitForSecondsRealtime(.4f);
            Call(game,"OnClickRoomGameStart");
        }
        else
        {
            yield return Wait(()=>File.Exists(invitation),"invitation");
            yield return new WaitForSecondsRealtime(.2f*index);
            Net.SendRoomEnter(uint.Parse(File.ReadAllText(invitation)));
        }
        yield return Wait(()=>PickManager.Instance && Field<PickStateData>(PickManager.Instance,"currentState")!=null,"private draft",45);
        var pick=PickManager.Instance;
        PickStateData State() => Field<PickStateData>(pick,"currentState");
        if(index!=0)
        {
            Check(State().members.Count==3 && !ClientMatchContext.IsObserver,"team-only draft");
            yield return Wait(()=>!Field<bool>(pick,"isInputLockedByPhase"),"pick unlock",26);
            int choice=(State().members.Single(x=>x.isMe).slotIndex+(State().myTeam==RoomSlotTeam.B?1:0))%4;
            Call(pick,"OnClickCharacter",choice);
            yield return Wait(()=>State().members.Any(x=>x.isMe && x.hoverCharacterId==choice),"preview",8);
            yield return new WaitForSecondsRealtime(index*.75f);
            Call(pick,"OnClickSelect");
            yield return Wait(()=>State().members.All(x=>x.isLocked),"team locked",15);
            yield return Wait(()=>Me && Round && MatchManager.Instance.IsGameplayVisible,"player spawn",90);
            Check(Me.CharacterId==choice && !ClientMatchContext.IsObserver,"player identity");
            yield return Wait(()=>File.Exists(Path.Combine(root,"teamqa0.done")),"observer verified",90);
        }
        else
        {
            Check(ClientMatchContext.IsObserver && State().members.Count==6 && !State().members.Any(x=>x.isMe),"observer draft");
            yield return Wait(()=>State().members.Count(x=>x.isLocked)>=2,"mixed draft",32);
            Shot("draft");
            yield return Wait(()=>State().members.All(x=>x.isLocked),"six locks",16);
            yield return new WaitForSecondsRealtime(.35f);
            Shot("locked");
            yield return Wait(()=>ObserverView.Instance.live.activeInHierarchy && Board?.members.Count==6 && SpectatorManager.Instance.TargetCount==6,"observer spawn",90);
            yield return new WaitForSecondsRealtime(5.3f);
            Check(!Me && !ClientMatchContext.CanOpenStore(true) && !MatchTools.Instance.ShowProposal && Board.myTeam==2,"read only");
            Check(!FindObjectsByType<VectorVoicePanel>(FindObjectsSortMode.None).Any(p=>p.openButton.gameObject.activeInHierarchy),"no voice");
            var seats=ObserverView.Instance.Seats;
            bool On(int i) => SpectatorManager.Instance.CurrentTargetPlayerId==seats[i].actor.PlayerId;
            for(int i=0;i<6;i++)
            {
                yield return Press((Key)((int)Key.Digit1+i));
                Check(On(i),"direct seat "+i);
                if(i==1 || i==4) Shot("team"+i);
            }
            yield return Press(Key.Space);
            Check(On(2),"swap B to A");
            yield return Press(Key.Space);
            Check(On(5),"swap A to B");
            yield return Click();
            Check(On(0),"mouse wrap");
            Keys(Key.Tab);
            yield return new WaitForSecondsRealtime(.45f);
            Check(InGameScoreboardUI.Instance.IsOpen(),"scoreboard");
            Shot("board");
            yield return new WaitForSecondsRealtime(.3f);
            Keys();
            yield return Wait(()=>Round.currentState==RoundManager.RoundState.MainRound,"live round",38);
            yield return new WaitForSecondsRealtime(1);
            Shot("live");
            yield return new WaitForSecondsRealtime(.5f);
            int completed=Net.CompletedReconnects;
            Net.RetryReconnect();
            yield return Wait(()=>Net.CompletedReconnects>completed && !Net.ReconnectBusy,"observer reconnect",50);
            yield return Wait(()=>ObserverView.Instance && ObserverView.Instance.live.activeInHierarchy &&
                SpectatorManager.Instance.TargetCount==6 && Board?.myTeam==2,"restored roster",10);
            Check(ClientMatchContext.IsObserver && !Me && ClientMatchContext.VoiceBlocked,"restored read-only viewer");
            yield return new WaitForSecondsRealtime(5.5f);
            yield return Press(Key.Digit6);
            Check(SpectatorManager.Instance.CurrentTargetPlayerId==ObserverView.Instance.Seats[5].actor.PlayerId,"restored B feed");
            Shot("restored");
            yield return new WaitForSecondsRealtime(.5f);
        }
        Finish("PASS private observer");
    }

    IEnumerator Run()
    {
        bool review=Environment.GetEnvironmentVariable("VECTOR_TEAM_RENDER_REVIEW")=="full-hd";
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=20;QualitySettings.SetQualityLevel(0,true);
        InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        foreach(var d in InputSystem.devices.Where(d=>d.enabled&&(d is Keyboard||d is Mouse)).ToArray())InputSystem.DisableDevice(d);
        keyboard=InputSystem.AddDevice<Keyboard>();mouse=InputSystem.AddDevice<Mouse>();
        yield return Wait(()=>Net&&Net.IsConnected,"connected");Net.SendLogin(account,Environment.GetEnvironmentVariable("VECTOR_TEAM_PASSWORD"));Environment.SetEnvironmentVariable("VECTOR_TEAM_PASSWORD",null);
        yield return Wait(()=>Net.IsAuthenticated,"authenticated",20);FindFirstObjectByType<LoginUI>().OnClickEnter();
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby"&&Net.MyPlayerId!=0&&LobbySocialController.Instance,"lobby");yield return new WaitForSecondsRealtime(2);
        var game=FindFirstObjectByType<GamePanelController>(FindObjectsInactive.Include);game.OpenPartyLobby();yield return new WaitForSecondsRealtime(.5f);
        if(ObserverCheck){ yield return PrivateRoom(game); yield break; }
        if(mode==1)game.OnClickRankGameButton();else{game.OnClickNormalGameButton();var menu=FindFirstObjectByType<NormalModeMenu>(FindObjectsInactive.Include);Check(menu.IsOpen,"normal dropdown");(mode==4?menu.trainButton:menu.demolitionButton).onClick.Invoke();Check(game.SelectedQueueId==mode,"normal queue mode");}
        Write(".ready",Net.MyPlayerId.ToString());yield return Wait(()=>All(".ready"),"six clients queued mode="+mode);game.OnClickTempGameStart();
        yield return Wait(()=>LobbySocialController.Instance.readyPanel.activeSelf,"match acceptance");LobbySocialController.Instance.acceptReady.onClick.Invoke();
        yield return Wait(()=>PickManager.Instance&&Field<PickStateData>(PickManager.Instance,"currentState")!=null,"character selection");
        var pick=PickManager.Instance;Check(!ClientMatchContext.Presentation.SkipCharacterPick,"team mode skipped selection");
        yield return Wait(()=>!Field<bool>(pick,"isInputLockedByPhase"),"selection input unlocked",20);
        var members=Field<PickStateData>(pick,"currentState").members.OrderBy(p=>p.playerId).ToArray();int slot=Array.FindIndex(members,p=>p.isMe);
        Check(members.Length==3 && Net.ReadyCardAppearances.Count==6,"three allies / six accepted identities");selected=slot;
        Call(pick,"OnClickCharacter",selected);yield return Wait(()=>Field<PickStateData>(pick,"currentState").members.Any(p=>p.isMe&&p.hoverCharacterId==selected),"server confirms hover",5);
        if(mode==4)
        {
            yield return new WaitForSecondsRealtime(.45f);
            var draft=FindFirstObjectByType<PickSelectionPresentation>();
            Check(draft.objective.text.Contains("15분") && draft.mapLabel.text=="열차 호송","freight pick labels");
        }
        Shot("pick");Call(pick,"OnClickSelect");yield return Wait(()=>Field<PickStateData>(pick,"currentState").members.All(p=>p.isLocked),"all allies locked",12);
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
        if(Environment.GetEnvironmentVariable("VECTOR_TEAM_SURRENDER")=="five"){
            yield return Wait(()=>Me && Round && Round.IsBuyPhase && MatchManager.Instance.IsGameplayVisible,"match spawn",120);
            yield return SurrenderMatch();
            yield break;
        }
#endif
        if(mode==4)
        {
            Check(Net.CurrentMatchMap=="Train","freight roster");
            StartCoroutine(CaptureLoading());
            yield return Wait(()=>Me && Round && Round.IsBuyPhase && MatchManager.Instance.IsGameplayVisible,"freight preparation",120);
            var match=MatchManager.Instance;
            var train=FindFirstObjectByType<PayloadTrainController>();
            var gates=train.GetComponentInParent<MapInfo>().barriers;
            Check(Me.CharacterId==selected && gates.activeInHierarchy && train.Online && match.TrainHud,"freight spawn");
            if(StorePanelUI.Instance && StorePanelUI.Instance.IsOpen())StorePanelUI.Instance.Close();
            yield return new WaitForSecondsRealtime(.4f);
            Shot("departure");
            yield return Wait(()=>Round.currentState==RoundManager.RoundState.MainRound,"freight live",18);
            Check(!gates.activeInHierarchy && !Round.IsBuyPhase && MiniMapCamera.Instance.TacticalPlan.name=="Train","freight gates");
            yield return new WaitForEndOfFrame();
            Shot("freight");
            Write(".live",Me.Team.ToString());
            yield return Wait(()=>All(".live"),"six live clients",15);
            yield return FreightFinish(train);
            yield break;
        }
        var slots=Field<TeamPickSlotUI[]>(pick,"teamPickSlots");var view=Field<PickInteractionView>(pick,"interactionView");
        if(slot==0)Field<Button>(slots[members[1].slotIndex],"changeButton").onClick.Invoke();
        yield return Wait(()=>Field<PickActionsState>(pick,"actionState").members.Any(p=>p.exchangeId!=0),"exchange request",5);
        Check(view.exchangePanel.activeSelf==(slot<2),"exchange popup isolation");if(slot==1){yield return new WaitForSecondsRealtime(1);view.acceptButton.onClick.Invoke();}
        yield return Wait(()=>Field<PickActionsState>(pick,"actionState").members.All(p=>p.exchangeId==0),"exchange confirmed",5);
        selected=slot==0?1:slot==1?0:2;Check(Field<PickStateData>(pick,"currentState").members.Single(p=>p.isMe).lockedCharacterId==selected,"exchanged character binding");
        Stage("PICK_PASS preview/lock/exchange character="+selected);StartCoroutine(CaptureLoading());
        yield return Wait(()=>Me&&Round&&Round.IsBuyPhase&&MatchManager.Instance.IsGameplayVisible,"six-player match spawn",120);
        team=Me.Team;Check(Me.CharacterId==selected,"selected character actually spawned");Check(!ClientMatchContext.State.IsDeathmatch&&ClientMatchContext.State.AllowsSkills&&ClientMatchContext.State.AllowsArmor,"team rules");
        bool reviewCamera=review&&team==0&&Me.SlotIndex==0;
        if(reviewCamera)
        {
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
            int pc=Array.IndexOf(QualitySettings.names,"PC");if(pc>=0)QualitySettings.SetQualityLevel(pc,true);
            yield return Wait(()=>Screen.width==1920&&Screen.height==1080,"native Full HD rendering",5);
            var pipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Check(pipeline&&Mathf.Approximately(pipeline.renderScale,1f),"Full HD 100 percent render scale");
            Write(".graphics.json","{\"width\":"+Screen.width+",\"height\":"+Screen.height+",\"renderScale\":"+pipeline.renderScale.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"quality\":\""+QualitySettings.names[QualitySettings.GetQualityLevel()]+"\"}");
        }
        Check(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,"rendered player required");Shot("spawn");
        int[] winners=mode==1?new[]{0,1,0,1,0,1,0,1,0,1,0,1,0,1,0,1,0,0}:new[]{0,1,0,0,0,0,0,0,0,0};
        for(int round=1;round<=winners.Length;round++)
        {
            if(round>1)yield return Wait(()=>Round&&Round.IsBuyPhase,"round "+round+" reset",15);
            yield return new WaitForSecondsRealtime(.4f);
            Check(Me&&!Me.GetComponent<PlayerHP>().IsDead&&Me.GetComponent<PlayerHP>().CurrentHP==100,"round health reset");
            Check(Me.CharacterId==selected&&Me.Team==team,"round preserves character/team");
            int attack=round<=8?0:round<=16?1:(round-17)%2;var map=FindFirstObjectByType<MapInfo>();
            string expectedRound=round<=16?$"ROUND  {round:00}":$"연장  {round-16}";
            Check(Field<TMPro.TMP_Text>(TopInfoUI.Instance,"roundLabel").text==expectedRound,"round header follows server round "+round);
            Check(Field<TMPro.TMP_Text>(TopInfoUI.Instance,"ourTeamRoleText").text==(team==attack?"공격":"수비"),"top HUD side follows server round");
            var spawn=map.GetSpawnPoint((byte)(team==attack?0:1),Me.SlotIndex);
            Check(spawn&&Vector3.Distance(Me.transform.position,spawn.position)<1.6f,"round "+round+" spawn/side swap");
            Check(Me.GetComponent<PlayerCameraController>().PlayerCamera.transform.position.y-Me.transform.position.y>1,"camera at eye height");
            if(VectorSettingsPanel.Instance&&VectorSettingsPanel.Instance.IsOpen){Check(Cursor.visible,"settings survived reset");yield return Press(Key.Escape);}
            Check(Me.GetComponent<CharacterController>().enabled&&!SpectatorManager.Instance.IsSpectating,"movement/spectator reset");
            if(round==1||round==9||round>=17)Check(Own.credits==(round>=17?6000:800),"side/overtime starting credits "+Own.credits);
            yield return Buy(round);yield return Wait(()=>Round.currentState==RoundManager.RoundState.MainRound,"round "+round+" combat",30);
            Check(!map.barriers.activeSelf&&!ClientMatchContext.CanOpenStore(false),"buy end barriers and shop");
            if(round==1)yield return InputProbe();
            if(round==2)yield return Objective();else yield return Fight(round,winners[round-1]);
            yield return Wait(()=>SceneManager.GetActiveScene().name=="Result"||Round.currentState==RoundManager.RoundState.RoundEnd,"round "+round+" server result",20);
            var legacy=Field<GameObject>(CombatFeedbackUI.Instance,"roundResultPanel").transform.Find("ResultBackground");
            Check(!legacy.gameObject.activeSelf && !legacy.gameObject.activeInHierarchy,"no legacy white box at round end");
            Keys();Fire(false);Stage("ROUND_PASS round="+round+" expectedWinner="+winners[round-1]);Shot("round-"+round);
            if(review&&round==2)
            {
                if(reviewCamera)
                {
                    Shot("fullhd-round-end");yield return new WaitForSecondsRealtime(.3f);
                    Keys(Key.Tab);yield return new WaitForSecondsRealtime(.3f);
                    Check(InGameScoreboardUI.Instance.IsOpen()&&!Field<GameObject>(CombatFeedbackUI.Instance,"roundResultPanel").activeSelf,"round result does not cover the Tab scoreboard");
                    Shot("fullhd-scoreboard");yield return new WaitForSecondsRealtime(.3f);Keys();yield return new WaitForSecondsRealtime(.2f);
                    Check(Field<GameObject>(CombatFeedbackUI.Instance,"roundResultPanel").activeSelf,"round result returns until its original timeout");
                }
                Write(".review","pass");yield return Wait(()=>All(".review"),"all visual-review clients complete");
                Finish("PASS: Full HD visual review only; two real rounds, no full-match settlement claim");yield break;
            }
            if(round<winners.Length)
            {
                Check(SceneManager.GetActiveScene().name!="Result","premature match end round="+round);
                if(round==1)yield return Press(Key.Escape);
            }
        }
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Result"&&MatchResultCache.members.Count==6,"six result members",25);
        Check(MatchResultCache.matchType==mode&&MatchResultCache.scoreA==(mode==1?10:9)&&MatchResultCache.scoreB==(mode==1?8:1),"final mode/score");
        var mine=MatchResultCache.members.Single(p=>p.playerId==Net.MyPlayerId);bool won=mine.team==0;
        Check(MatchResultCache.hasExperience&&MatchResultCache.experienceReward==(won?150:100),"full normal/ranked XP");
        Check(MatchResultCache.freeCurrencyReward==100,"full currency");
        Check(mode==1?(won?mine.rankPointDelta>0:mine.rankPointDelta<=0):mine.rankPointDelta==0,"rank settlement isolation");
        var sequence=FindFirstObjectByType<ResultVictorySequence>();yield return new WaitForSecondsRealtime(1);sequence.ShowRewards();yield return new WaitForSecondsRealtime(.5f);Shot("result");
        Stage("RESULT_PASS mode="+mode+" score="+MatchResultCache.scoreA+":"+MatchResultCache.scoreB+" xp="+MatchResultCache.experienceReward+" rank="+mine.rankPointsBefore+"->"+mine.rankPointsAfter);
        Write(".result","pass");yield return Wait(()=>All(".result"),"all results");Net.SendResultLeave();
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby","lobby return");yield return new WaitForSecondsRealtime(2);Shot("returned");yield return new WaitForSecondsRealtime(1);
        Finish("PASS: mode="+mode+" six rendered clients, pick/exchange, shop, real fire, spectator, objective, side swap, full match, rewards, lobby");
    }
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
    TeamRecording recording;
    IEnumerator RecordGame()
    {
        var end=new WaitForEndOfFrame();
        while(recording!=null){
            yield return end;
            if(mode==4){
                var cam=FreightCamera();
                if(cam)recording?.Frame(cam);
            }else recording?.Frame();
        }
    }
    void AttachMix(Scene scene,LoadSceneMode mode){if(recording!=null)TeamRecording.Attach();}
    IEnumerator SurrenderMatch()
    {
        team=Me.Team;
        bool focus=Me.SlotIndex==0;
        Stage($"SPAWN team={team} slot={Me.SlotIndex} id={Me.PlayerId} hero={Me.CharacterId} listener={FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length}");
        Check(team<2 && !ClientMatchContext.State.IsDeathmatch,"team lobby");
        string side=team==0?"concede":"winner";
        for(int r=1;r<=5;r++){
            yield return Wait(()=>Round && Round.RoundNumber==r && Round.IsBuyPhase,"round "+r+" prepare",156);
            Check(MatchTools.Instance && MatchTools.Instance.Unlocked==(r==5),"surrender gating round "+r);
            yield return new WaitForSecondsRealtime(1);
            if(StorePanelUI.Instance && StorePanelUI.Instance.IsOpen())yield return Press(Key.B);
            if(r==1){
                Shot("spawn");
                yield return Press(Key.Escape);
                var settings=VectorSettingsPanel.Instance;
                var locked=settings.settings.GetComponent<SurrenderButton>().button;
                Check(settings.IsOpen && locked.gameObject.activeInHierarchy && !locked.interactable,"early surrender disabled");
                yield return Press(Key.Escape);
                if(focus){
                    Screen.SetResolution(1600,900,FullScreenMode.Windowed);
                    yield return new WaitForSecondsRealtime(1);
                    var test=new TeamRecording(Path.Combine(root,side+"-test"));
                    for(int n=0;n<18;n++){yield return new WaitForEndOfFrame();test.Frame();}
                    test.Stop();
                    Stage($"CAPTURE_CHECK {side} {Screen.width}x{Screen.height} audio={AudioSettings.outputSampleRate}");
                }
            }
            if(r<5)yield return Wait(()=>Round.currentState==RoundManager.RoundState.MainRound,"round "+r+" live",40);
        }
        if(focus){
            Application.targetFrameRate=45;
            recording=new TeamRecording(Path.Combine(root,side));
            SceneManager.sceneLoaded+=AttachMix;
            StartCoroutine(RecordGame());
        }
        Write(".fifth",side);
        yield return Wait(()=>All(".fifth"),"six clients entered round five",15);
        var tools=MatchTools.Instance;
        if(team==0 && focus){
            yield return new WaitForSecondsRealtime(1.8f);
            yield return Press(Key.Escape);
            var options=VectorSettingsPanel.Instance;
            var action=options.settings.GetComponent<SurrenderButton>();
            Check(options.MatchPauseOpen && action.button.isActiveAndEnabled && action.button.interactable,"vote unlocked");
            yield return new WaitForSecondsRealtime(1.5f);
            action.button.onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.25f);
            action.button.onClick.Invoke();
            Stage("PROPOSED via ESC");
        }
        if(team==0){
            yield return Wait(()=>tools.ballot.activeInHierarchy,"team ballot",18);
            if(!focus){
                yield return new WaitForSecondsRealtime(Me.SlotIndex==1?2:4);
                yield return Press(Key.F5);
                Stage("VOTE F5");
            }
        }
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Result" && MatchResultCache.members.Count==6,"settled result",65);
        Check(MatchResultCache.winnerTeam==1 && MatchResultCache.scoreA==0 && MatchResultCache.scoreB==9,"server result");
        var seq=FindFirstObjectByType<ResultVictorySequence>();
        Check(seq!=null,"sequence");
        yield return Wait(()=>seq.CurrentPage==ResultVictorySequence.Page.Mvp,"MVP",10);
        var star=MatchResultCache.members.Single(x=>x.isMvp);
        Check(seq.FeaturedPlayerId==star.playerId && !seq.mvpSpotlightCaption.text.Contains("/"),"server MVP without self suffix");
        Stage("MVP "+star.nickname+" "+seq.mvpSpotlightCaption.text);
        if(focus){
            int listeners=FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(a=>a.isActiveAndEnabled);
            Stage($"AUDIO_RESULT listeners={listeners} cue={seq.award.isPlaying} dsp={AudioSettings.dspTime}");
            Check(listeners==1 && (team==0 || seq.award.isPlaying),"result listener or victory cue");
        }
        yield return new WaitForSecondsRealtime(3.1f);
        Check(seq.CurrentPage==ResultVictorySequence.Page.Mvp && seq.next.interactable,"next visible");
        seq.next.onClick.Invoke();
        if(mode==1){
            yield return Wait(()=>seq.CurrentPage==ResultVictorySequence.Page.Rank,"rank progress",6);
            yield return new WaitForSecondsRealtime(3);
            if(seq.CurrentPage==ResultVictorySequence.Page.Rank)seq.next.onClick.Invoke();
        }
        yield return Wait(()=>seq.CurrentPage==ResultVictorySequence.Page.Rewards,"rewards",15);
        Stage($"REWARDS XP={MatchResultCache.experienceReward} credits={MatchResultCache.freeCurrencyReward}");
        yield return new WaitForSecondsRealtime(3.8f);
        seq.next.onClick.Invoke();
        yield return Wait(()=>seq.CurrentPage==ResultVictorySequence.Page.Details,"details",5);
        yield return new WaitForSecondsRealtime(3.3f);
        Write(".table","ok");
        yield return Wait(()=>All(".table"),"six detailed results",35);
        FindFirstObjectByType<ResultUI>().OnClickLeave();
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby","lobby",40);
        yield return new WaitForSecondsRealtime(2);
        if(focus){
            SceneManager.sceneLoaded-=AttachMix;
            var take=recording;recording=null;
            take.Stop();
        }
        Finish("PASS: round 5 surrender / MVP / next / rewards / details / lobby");
    }
#endif

    Camera FreightCamera()
    {
        if(Me){
            var camera=Me.GetComponent<PlayerCameraController>().PlayerCamera;
            if(camera && (camera.isActiveAndEnabled || !Me.GetComponent<PlayerHP>().IsDead))return camera;
        }
        var stage=FindFirstObjectByType<ResultCharacterStage>();
        if(stage && stage.stageCamera && stage.stageCamera.isActiveAndEnabled)stage.stageCamera.Render();
        return Camera.main ? Camera.main : Camera.allCameras.FirstOrDefault(c=>!c.targetTexture);
    }

    void BeginClip(string clip)
    {
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
        if(Environment.GetEnvironmentVariable("VECTOR_FREIGHT_FILM")!="1")return;
        recording=new TeamRecording(Path.Combine(root,clip));
        SceneManager.sceneLoaded+=AttachMix;
        StartCoroutine(RecordGame());
#endif
    }
    void EndClip()
    {
#if VECTOR_VIEW_CHECK && !UNITY_EDITOR
        if(recording==null)return;
        SceneManager.sceneLoaded-=AttachMix;
        var take=recording;recording=null;
        take.Stop();
#endif
    }

    IEnumerator Travel(Vector3 goal,Vector3 look)
    {
        float deadline=Time.realtimeSinceStartup+50;
        var actor=Me;
        actor.GetComponent<PlayerMovement>().enabled=false;
        actor.GetComponent<CharacterController>().enabled=false;
        while(Vector3.Distance(actor.transform.position,goal)>.02f)
        {
            Check(Time.realtimeSinceStartup<deadline,"freight travel");
            var p=Vector3.MoveTowards(actor.transform.position,goal,5*Mathf.Min(.1f,Time.unscaledDeltaTime));
            actor.transform.position=p;
            Aim(look);
            Net.SendMoveState(p.x,p.y,p.z,actor.transform.eulerAngles.y,0,1,false);
            yield return null;
        }
        // Resume production movement and its stationary pose heartbeat.
        // Hit validation depends on the timestamp of the rendered target.
        actor.GetComponent<CharacterController>().enabled=true;
        actor.GetComponent<PlayerMovement>().enabled=true;
        yield return new WaitForSecondsRealtime(.45f);
    }

    IEnumerator GunTest(PlayerIdentity target,bool covered,int retries=2)
    {
        Physics.SyncTransforms();
        var camera=Me.GetComponent<PlayerCameraController>().PlayerCamera;
        var weapon=Me.GetComponent<PlayerItem>().GetCurrentWeapon();
        var hp=target.GetComponent<PlayerHP>();
        var center=target.GetComponentsInChildren<HitCollider>()
            .Where(h=>h.Part==HitPart.Body).Select(h=>h.GetComponent<Collider>())
            .Where(c=>c && c.enabled && !c.isTrigger).OrderByDescending(c=>c.bounds.size.y).First();
        var point=center.bounds.center;
        Check(WeaponShotTrace.FirstHit(new Ray(camera.transform.position,point-camera.transform.position),60,~0,Me,Me.transform,out var hit),"freight shot trace");
        Stage($"trace cover={covered} first={hit.collider.name} from={Me.transform.position} to={point}");
        Check(covered ? hit.collider.GetComponentInParent<PayloadTrainController>()!=null :
            hit.collider.GetComponentInParent<PlayerIdentity>()==target,"freight line of sight");
        Aim(point);
        int before=hp.CurrentHP,ammo=weapon.CurrentAmmo;
        yield return new WaitForSecondsRealtime(.22f);
        Aim(point);
        yield return Click();
        yield return new WaitForSecondsRealtime(.4f);
        Stage($"shot covered={covered} ammo={ammo}->{weapon.CurrentAmmo} target={target.PlayerId} health={before}->{hp.CurrentHP}");
        Check(weapon.CurrentAmmo<ammo,"freight weapon fired");
        if(covered)Check(hp.CurrentHP==before,"freight blocks incoming fire");
        else if(hp.CurrentHP==before && retries>0)
            yield return GunTest(target,false,retries-1);
        else Check(hp.CurrentHP<before,"exposed hit confirmed");
    }

    IEnumerator FreightCombat(PayloadTrainController train)
    {
        team=Me.Team;
        bool blue=team==0;
        int lane=Me.SlotIndex;
        var target=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None)
            .Single(p=>p.PlayerId!=0 && p.Team!=team && p.SlotIndex==lane);
        var hp=Me.GetComponent<PlayerHP>();
        var supplies=MatchManager.Instance.TrainHud.pickups;
        var med=supplies[20].transform.position;med.y=0;
        Vector3 side=train.LocomotiveA.right*(blue?1:-1);
        Vector3 center=train.LocomotiveA.position;
        Vector3 start=lane==0?center+side*4.55f:
            med+new Vector3(blue?7:1,0,lane==1?1.9f:6.1f);
        Stage($"encounter team={team} lane={lane} start={start}");
        yield return Travel(start,lane==0?center+Vector3.up*1.3f:med+Vector3.up);
        Write(".station","ready");
        yield return Wait(()=>All(".station"),"all encounter positions",65);
        yield return Press(Key.Digit2);
        yield return new WaitForSecondsRealtime(.7f);
        Aim(target.transform.position+Vector3.up*1.2f);
        if(lane==0)
        {
            center=train.LocomotiveA.position+train.LocomotiveA.forward*2.2f;
            yield return Travel(center+side*3.12f,center+Vector3.up*1.35f);
            yield return Wait(()=>train.State==PayloadTrainController.PushState.Contested,"train contested",8);
            Shot("contest");
            if(blue)BeginClip("cover");
            yield return new WaitForSecondsRealtime(1);
            yield return GunTest(target,true);
            yield return new WaitForSecondsRealtime(.45f);
            if(!blue)yield return Travel(center+side*4.55f,center+Vector3.up*1.25f);
            yield return Wait(()=>train.State==PayloadTrainController.PushState.MovingToB,"moving shield",8);
            float previous=train.Progress;
            if(blue){
                yield return GunTest(target,true);
                Check(Mathf.Abs(train.Progress-previous)>.3f,"locomotive in motion");
                Shot("cover");
            }
            yield return Wait(()=>train.LocomotiveA.position.x<center.x-9.4f,"clear after train passed",11);
            Aim(target.transform.position+Vector3.up*1.2f);
            yield return new WaitForSecondsRealtime(.42f);
            yield return GunTest(target,false);
            yield return Wait(()=>hp.CurrentHP<100,"incoming fire after cover",6);
            yield return new WaitForSecondsRealtime(.8f);
            Shot("exposed");
            if(blue){
                var enemy=target.GetComponent<PlayerHP>();
                for(int i=0;i<6 && !enemy.IsDead;i++)yield return GunTest(target,false);
                Check(enemy.IsDead,"confirmed train kill");
                yield return new WaitForSecondsRealtime(1.2f);
                Shot("kill");
            }else{
                BeginClip("respawn");
                yield return Wait(()=>hp.IsDead,"train death",14);
                float died=Time.realtimeSinceStartup;
                yield return Wait(()=>!hp.IsDead && hp.CurrentHP==hp.MaxHP,"full train respawn",9);
                float delay=Time.realtimeSinceStartup-died;
                Stage($"respawn after {delay:F2}s health={hp.CurrentHP}");
                Check(delay>4.5f && delay<6.5f && Vector3.Distance(Me.transform.position,center)>15,"timed spawn");
                yield return new WaitForSecondsRealtime(1.8f);
                Shot("revived");
            }
            EndClip();
        }
        else
        {
            if(!blue && lane==1)BeginClip("healing");
            yield return new WaitForSecondsRealtime(1);
            yield return GunTest(target,false);
            yield return Wait(()=>hp.CurrentHP<100,"received enemy fire",6);
            if(lane==1){
                if(blue){
                    for(int i=0;i<2;i++){
                        yield return new WaitForSecondsRealtime(.25f);
                        yield return GunTest(target,false);
                    }
                    Write(".volley","done");
                }else{
                    yield return Wait(()=>Directory.GetFiles(root,"*.volley").Length==1,"volley complete",12);
                    yield return new WaitForSecondsRealtime(.6f);
                    int initial=hp.CurrentHP;
                    int armor=hp.CurrentBarrier;
                    Check(initial>0 && initial<100 && supplies[20].activeSelf,"injured, pickup present");
                    var cam=Me.GetComponent<PlayerCameraController>().PlayerCamera;
                    var from=cam.transform.rotation;
                    var look=Quaternion.LookRotation(med+Vector3.up*.32f-cam.transform.position);
                    for(float t=0;t<1;t+=Time.unscaledDeltaTime*1.55f){
                        Aim(cam.transform.position+Quaternion.Slerp(from,look,t)*Vector3.forward*3);
                        yield return null;
                    }
                    Aim(med+Vector3.up*.32f);
                    yield return new WaitForSecondsRealtime(1);
                    Shot("injured");
                    yield return Travel(med,med+Vector3.up*.3f);
                    yield return Wait(()=>!supplies[20].activeSelf && hp.CurrentHP==Mathf.Min(initial+50,hp.MaxHP),"server heal and despawn",6);
                    Check(hp.CurrentBarrier==armor,"armor preserved");
                    Stage($"medkit hp={initial}->{hp.CurrentHP} armor={armor}");
                    Aim(target.transform.position+Vector3.up);
                    Shot("healed");
                    yield return new WaitForSecondsRealtime(1.6f);
                    EndClip();
                }
            }
        }
        yield return Wait(()=>!supplies[20].activeSelf,"pickup hidden on all clients",20);
        Write(".combat","pass");
        yield return Wait(()=>All(".combat"),"all six exchanged fire",45);
    }

    // Two regulation-length matches. Park out of range, establish a record, then reverse.
    // All observations are replicated TrainFrames, not locally advanced game state.
    IEnumerator FreightClock(PayloadTrainController train,bool extra)
    {
        var hud=MatchManager.Instance.TrainHud;
        bool driver=Me.SlotIndex==0,blue=Me.Team==0;
        bool leader=blue==extra;
        bool camera=blue && driver;
        string clip=extra?"overtime":"distance";
        Me.GetComponent<PlayerMovement>().enabled=false;
        Me.GetComponent<CharacterController>().enabled=false;
        float clockStart=Time.realtimeSinceStartup,entered=-1,draining=-1;
        bool filming=false,firstLoss=false,reset=false,sawContest=false,stopped=false,earlyContest=false;
        float record=extra?.13f:.095f;
        int checkpoint=900;
        Application.targetFrameRate=10;
        int slot=Me.SlotIndex;
        Check(hud.Remaining>890,"full regulation clock");
        while(train && Round && !hud.Finished)
        {
            float now=Time.realtimeSinceStartup,remaining=hud.Remaining;
            Check(now-clockStart<945,"freight clock stalled");
            if(!hud.InOvertime && remaining<checkpoint)
            {
                Stage($"regulation left={remaining:F1} A={hud.BestA:F4} B={hud.BestB:F4}");
                checkpoint-=120;
            }
            if(remaining<95)Application.targetFrameRate=camera?30:12;
            if(!filming && remaining<17)
            {
                filming=true;
                Stage($"closing {clip} A={hud.BestA:F4} B={hud.BestB:F4}");
                if(camera)BeginClip(clip);
            }
            bool push;
            if(hud.InOvertime)
            {
                if(entered<0)
                {
                    entered=now;
                    Stage($"overtime start {train.State} grace={remaining:F2}");
                    Shot("overtime");
                }
                sawContest|=train.State==PayloadTrainController.PushState.Contested;
                float seconds=now-entered;
                push=leader ? seconds<1.4f : seconds<3 || seconds>=5.7f && seconds<8.5f;
                if(!firstLoss && remaining<3.9f)
                {
                    firstLoss=true;
                    Stage($"overtime detached grace={remaining:F2}");
                    Shot("grace");
                }
                if(firstLoss && !reset && remaining>=4.98f)
                {
                    reset=true;
                    Stage($"overtime recovered grace={remaining:F2}");
                    Shot("rejoined");
                }
                if(reset && draining<0 && remaining<4.95f)
                {
                    draining=now-(5-remaining);
                    Stage($"final grace started remaining={remaining:F2}");
                }
            }
            else
            {
                // B records the longer push in regulation. In the second game A leads
                // while B pushes back and both enter the zone before time runs out.
                float best=blue ? hud.BestA : hud.BestB;
                push=leader ? (remaining<87 && best<record) || (extra && remaining<5) :
                    (extra ? remaining<23 : remaining<46 && best<.044f);
                // Both rosters contest first. Rotate the lead escort between slots.
                if(remaining>100)
                {
                    push=remaining<820 && remaining>790;
                    if(remaining<=790 && leader)
                        push=(slot==2 && remaining<700 && best<.032f)
                            || (slot==1 && remaining<430 && best<.063f);
                    if(!earlyContest && remaining<815 && train.State==PayloadTrainController.PushState.Contested)
                    {
                        earlyContest=true;
                        Stage("six-player contest");
                        Shot("contest");
                    }
                }
                else push &= driver;
                if(!stopped && remaining<8)
                {
                    stopped=true;
                    Stage($"closing position={train.Progress:F2} {train.State} A={hud.BestA:F4} B={hud.BestB:F4}");
                    Shot("record");
                }
            }
            {
                var car=train.LocomotiveA;
                float gap=push?2.87f:5.85f;
                var target=car.position+car.right*(blue?gap:-gap)+car.forward*(6-slot*4);
                target.y=0;
                var at=Vector3.MoveTowards(Me.transform.position,target,5*Mathf.Min(.18f,Time.unscaledDeltaTime));
                Me.transform.position=at;
                Aim(car.position-car.forward*4+Vector3.up*1.5f);
                Net.SendMoveState(at.x,at.y,at.z,Me.transform.eulerAngles.y,0,1,false);
            }
            yield return null;
        }
        float elapsed=Time.realtimeSinceStartup-draining;
        Stage($"judged {clip} A={hud.BestA:F5} B={hud.BestB:F5} graceElapsed={(draining<0?0:elapsed):F2}");
        Check(hud.Finished && train.State==PayloadTrainController.PushState.Idle,"non-terminal train settlement");
        Check(extra ? sawContest && reset && draining>0 && elapsed>4.55f && elapsed<5.6f && hud.BestA>hud.BestB :
            entered<0 && hud.BestB>hud.BestA && hud.BestA>.03f && Mathf.InverseLerp(train.StopDistanceA,train.StopDistanceB,train.Progress)>.51f,
            "regulation record / overtime reset and grace");
        Check(Field<TMPro.TMP_Text>(hud,"resultReasonText").text.Contains("거리 판정"),"distance label");
    }

    IEnumerator FreightFinish(PayloadTrainController train)
    {
        // As in Position(), only travel is scripted. No client sets the
        // train pose, progress, clock, result, HP, or rewards.
        var actor=Me;
        bool blue=actor.Team==0;
        bool driver=actor.SlotIndex==0 && blue;
        var eye=actor.GetComponent<PlayerCameraController>().PlayerCamera;
        foreach(var car in new[]{train.LocomotiveA,train.LocomotiveB})
            Check(car.GetComponentsInChildren<MeshRenderer>().Any(r=>r.enabled && (eye.cullingMask&(1<<r.gameObject.layer))!=0),"locomotive visible to gameplay camera");
        string scenario=Environment.GetEnvironmentVariable("VECTOR_FREIGHT_END");
        bool timed=scenario=="overtime" || scenario=="distance";
        bool aWon=scenario!="distance";
        if(timed)yield return FreightClock(train,scenario=="overtime");
        else
        {
            yield return FreightCombat(train);
            yield return FreightDelivery(train,actor,driver);
        }
        yield return new WaitForSecondsRealtime(.85f);
        var sight=Field<GameObject>(InGameUIManager.Instance,"crosshairObject");
        Check(!sight || !sight.activeInHierarchy,"clear end screen");
        Shot("terminal");
        yield return FreightResults(blue,aWon);
    }

    IEnumerator FreightDelivery(PayloadTrainController train,PlayerIdentity actor,bool driver)
    {
        if(driver){
            actor.GetComponent<PlayerMovement>().enabled=false;
            actor.GetComponent<CharacterController>().enabled=false;
        }
        Stage("pushing freight");
        float timeout=Time.realtimeSinceStartup+260;
        bool pushed=false,filming=false;
        while(train && Round && Round.currentState!=RoundManager.RoundState.GameOver)
        {
            Check(Time.realtimeSinceStartup<timeout,"freight did not reach terminal");
            if(driver && !filming && Mathf.InverseLerp(train.StopDistanceA,train.StopDistanceB,train.Progress)>.978f){
                filming=true;
                BeginClip("finish");
            }
            if(!pushed && train.State==PayloadTrainController.PushState.MovingToB &&
                Mathf.InverseLerp(train.StopDistanceA,train.StopDistanceB,train.Progress)>.72f)
            {
                pushed=true;
                Stage("freight advancing");
                Shot("push");
            }
            if(driver)
            {
                var loco=train.LocomotiveA;
                var target=loco.position+loco.right*2.82f+loco.forward*6;
                var p=Vector3.MoveTowards(actor.transform.position,target,5*Mathf.Min(.12f,Time.unscaledDeltaTime));
                actor.transform.position=p;
                if((p-loco.position).sqrMagnitude>1)Aim(loco.position-loco.forward*4+Vector3.up*1.45f);
                Net.SendMoveState(p.x,p.y,p.z,actor.transform.eulerAngles.y,0,1,false);
            }
            yield return null;
        }
        Check(pushed && train && train.State==PayloadTrainController.PushState.ReachedB,"train objective outcome");
    }

    IEnumerator FreightResults(bool blue,bool aWon)
    {
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Result" && MatchResultCache.members.Count==6,"freight settlement",40);
        var mine=MatchResultCache.members.Single(p=>p.playerId==Net.MyPlayerId);
        Check(MatchResultCache.matchType==4 && MatchResultCache.winnerTeam==(aWon?0:1) && MatchResultCache.scoreA==(aWon?1:0) &&
              MatchResultCache.scoreB==(aWon?0:1) && mine.rankPointDelta==0 && mine.team==(blue?0:1),"freight score and rank");
        Check(MatchResultCache.hasExperience && MatchResultCache.experienceReward==(blue==aWon?150:100),"freight settlement XP");
        yield return Wait(()=>FindFirstObjectByType<ResultVictorySequence>(),"MVP presentation",15);
        var sequence=FindFirstObjectByType<ResultVictorySequence>();
        yield return new WaitForSecondsRealtime(3);
        Check(sequence.CurrentPage==ResultVictorySequence.Page.Mvp && sequence.next.interactable,"freight MVP");
        Check(sequence.characterStage.SelectedMap==4 && sequence.characterStage.maps[4].activeInHierarchy &&
            !sequence.characterStage.maps[0].activeInHierarchy,"train result stage");
        Shot("mvp");
        sequence.next.onClick.Invoke();
        yield return Wait(()=>sequence.CurrentPage==ResultVictorySequence.Page.Rewards &&
            sequence.FeaturedPlayerId==Net.MyPlayerId,"freight personal rewards",5);
        yield return new WaitForSecondsRealtime(1);
        Shot("rewards");
        yield return new WaitForSecondsRealtime(1.5f);
        sequence.next.onClick.Invoke();
        yield return Wait(()=>sequence.CurrentPage==ResultVictorySequence.Page.Details,"freight details",5);
        yield return new WaitForSecondsRealtime(.5f);
        Shot("details");
        yield return new WaitForSecondsRealtime(1.2f);
        EndClip();
        Write(".result",MatchResultCache.experienceReward.ToString());
        yield return Wait(()=>All(".result"),"all six freight rewards",35);
        FindFirstObjectByType<ResultUI>().OnClickLeave();
        yield return Wait(()=>SceneManager.GetActiveScene().name=="Lobby","freight return",40);
        yield return new WaitForSecondsRealtime(2);
        Shot("returned");
        yield return new WaitForSecondsRealtime(1);
        Finish("PASS Train 3v3 queue, contest, "+(aWon?"1-0":"0-1")+", rewards and lobby");
    }

    IEnumerator CaptureLoading()
    {
        yield return Wait(()=>FindFirstObjectByType<MatchLoadingPresentation>()&&FindFirstObjectByType<MatchLoadingPresentation>().cards.All(c=>c.nickname.text!="" && c.identity.alpha>.99f && c.gameObject.activeInHierarchy),"six loading cards",mode==4?75:30);
        var view=FindFirstObjectByType<MatchLoadingPresentation>();Check(view.cards.Length==6&&!view.mapTitle.text.Contains("데스매치"),"team loading layout");
        if(mode==4)
        {
            Check(view.teamALabel.text=="A팀" && view.teamBLabel.text=="B팀","freight teams");
            yield return new WaitForSecondsRealtime(.3f);
        }
        Shot("loading");
    }
    IEnumerator Buy(int round)
    {
        yield return Press(Key.B);Check(StorePanelUI.Instance.IsOpen(),"B opens preparation shop");
        var items=FindObjectsByType<StoreItemButton>(FindObjectsSortMode.None);
        var pistol=items.First(b=>b.ItemType==StoreItemButton.StoreItemType.Weapon&&b.ItemId==1);
        if(!pistol.IsOwned&&Own.credits>=pistol.Price){int before=Own.credits;Field<Button>(pistol,"button").onClick.Invoke();yield return Wait(()=>Own.pistolWeaponId==1,"pistol purchase",5);Check(Own.credits==before-pistol.Price,"charged pistol price");}
        var armor=items.First(b=>b.ItemType==StoreItemButton.StoreItemType.Armor&&b.ItemId==0);
        if(Me.GetComponent<PlayerHP>().CurrentBarrier==0&&Own.credits>=armor.Price){Field<Button>(armor,"button").onClick.Invoke();yield return Wait(()=>Me.GetComponent<PlayerHP>().CurrentBarrier>0,"armor purchase",5);}
        if(round==1){Shot("shop");yield return new WaitForSecondsRealtime(.3f);}StorePanelUI.Instance.Close();yield return Press(Key.Digit2);
        yield return Wait(()=>Me.GetComponent<PlayerItem>().GetCurrentWeapon()?.GetWeaponId()==1,"purchased pistol equipped",5);
    }
    IEnumerator InputProbe()
    {
        var start=Me.transform.position;for(int i=0;i<4&&Vector3.Distance(start,Me.transform.position)<.3f;i++){Me.GetComponent<PlayerCameraController>().CameraLook.ResetLookRotation(i*90);yield return Press(Key.W,.6f);}
        Check(Vector3.Distance(start,Me.transform.position)>.3f,"real W movement");
        var weapon=Me.GetComponent<PlayerItem>().GetCurrentWeapon();int ammo=weapon.CurrentAmmo;Aim(Me.transform.position+Vector3.up*40);yield return Click();Check(weapon.CurrentAmmo<ammo,"real fire ammo");
        yield return Press(Key.R);yield return Wait(()=>!Me.GetComponent<PlayerItem>().IsReloading&&weapon.CurrentAmmo==weapon.MagazineCapacity,"reload",10);
        Keys(Key.Tab);yield return new WaitForSecondsRealtime(.3f);var board=InGameScoreboardUI.Instance;
        Check(Field<GameObject>(board,"rootPanel").activeInHierarchy&&Board.members.Count==6,"Tab six-player scoreboard");Check(Field<ScoreboardRowUI[]>(board,"ourTeamRows").Length==3&&Field<ScoreboardRowUI[]>(board,"enemyTeamRows").Length==3,"3v3 team rows");Shot("scoreboard");Keys();
        yield return Press(Key.Escape);Check(VectorSettingsPanel.Instance.IsOpen,"Esc settings");var p=Me.transform.position;Keys(Key.W,Key.Space);yield return new WaitForSecondsRealtime(.5f);Keys();Check(Vector3.Distance(p,Me.transform.position)<.2f,"settings blocks movement");yield return Press(Key.Escape);
        Check(!VectorSettingsPanel.BlocksInput&&Cursor.lockState==CursorLockMode.Locked,"settings closes/restores input");
        Check(FindObjectsByType<VectorVoicePanel>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(v=>v.openButton.gameObject.activeInHierarchy),"team voice controls available");Stage("INPUT_PASS movement/fire/reload/Tab/Esc/team voice UI");
        Write(".probed","pass");yield return Wait(()=>All(".probed"),"six input probes");
    }
    IEnumerator Fight(int round,int winner)
    {
        string file=Path.Combine(root,"plan-"+round+".json");if(index==0){File.WriteAllText(file+".tmp",JsonUtility.ToJson(MakePlan()));File.Move(file+".tmp",file);}
        yield return Wait(()=>File.Exists(file),"round "+round+" encounter plan",10);var plan=JsonUtility.FromJson<Plan>(File.ReadAllText(file));yield return Position(plan.points[index]);
        Write(".positioned-"+round,"ready");yield return Wait(()=>All(".positioned-"+round),"six actors positioned",65);
        if(round==1)Shot("encounter");bool shooter=Me.Team==winner&&Me.SlotIndex==0;
        if(shooter)
        {
            var ally=FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).First(p=>p.PlayerId!=Me.PlayerId&&p.Team==Me.Team);int hp=ally.GetComponent<PlayerHP>().CurrentHP;int armor=ally.GetComponent<PlayerHP>().CurrentBarrier;
            Aim(ally.transform.position+Vector3.up*1.4f);yield return Click();yield return new WaitForSecondsRealtime(.3f);Check(ally.GetComponent<PlayerHP>().CurrentHP==hp&&ally.GetComponent<PlayerHP>().CurrentBarrier==armor,"friendly fire blocked");
            float deadline=Time.realtimeSinceStartup+65;
            while(Me&&Round.currentState==RoundManager.RoundState.MainRound)
            {
                Check(Time.realtimeSinceStartup<deadline,"real gunfire failed to finish round "+round);var item=Me.GetComponent<PlayerItem>();var weapon=item.GetCurrentWeapon();if(item.IsReloading){yield return null;continue;}if(weapon.CurrentAmmo==0){yield return Press(Key.R);continue;}
                Physics.SyncTransforms();var cam=Me.GetComponent<PlayerCameraController>().PlayerCamera;Collider exposed=null;
                foreach(var target in FindObjectsByType<PlayerIdentity>(FindObjectsSortMode.None).Where(p=>p.PlayerId!=0&&p.Team!=team&&!p.GetComponent<PlayerHP>().IsDead))
                {foreach(var hit in target.GetComponentsInChildren<HitCollider>().OrderBy(h=>h.Part==HitPart.Head?0:1)){var c=hit.GetComponent<Collider>();if(c&&c.enabled&&!c.isTrigger&&WeaponShotTrace.FirstHit(new Ray(cam.transform.position,c.bounds.center-cam.transform.position),100,~0,Me,Me.transform,out var result)&&result.collider.GetComponentInParent<PlayerIdentity>()==target){exposed=c;break;}}if(exposed)break;}
                if(exposed){Aim(exposed.bounds.center);yield return Click();}else yield return new WaitForSecondsRealtime(.1f);
            }
            Fire(false);
        }
        else
        {
            while(Round&&Round.currentState==RoundManager.RoundState.MainRound){if(Me.GetComponent<PlayerHP>().IsDead){Check(!ClientMatchContext.CanOpenStore(false),"no normal-mode death shop");Check(!Me.GetComponent<CharacterController>().enabled,"dead movement disabled");}yield return null;}
        }
    }
    IEnumerator Objective()
    {
        var ps=Me.GetComponent<PlayerSpike>();bool planter=team==0&&Me.SlotIndex==0;bool defuser=team==1&&Me.SlotIndex==0;
        var site=FindObjectsByType<SpikePlantZone>(FindObjectsSortMode.None).OrderBy(z=>z.name).First();var box=site.GetComponent<BoxCollider>();var center=Ground(box.transform.TransformPoint(box.center));
        if(planter)
        {
            yield return Position(FindFirstObjectByType<MapInfo>().spikeSpawnPoint.position);Net.SendSpikePickupRequest();yield return Wait(()=>ps.hasSpike,"spike acquired",5);yield return Position(center);
            Keys(Key.F);yield return null;ps.TryStartPlant();yield return new WaitForSecondsRealtime(.7f);yield return Press(Key.Escape);Check(!ps.IsInteracting,"Esc cancels plant");yield return Press(Key.Escape);Keys(Key.F);yield return null;ps.TryStartPlant();
        }
        yield return Wait(()=>Spike.PlantedSpike&&Round.currentState==RoundManager.RoundState.SpikePlanted,"all six receive plant",75);Keys();Shot("planted");
        if(planter)yield return Position(center+Vector3.forward*4);
        if(defuser){yield return Position(Spike.PlantedSpike.transform.position+Vector3.right*.6f);Keys(Key.F);yield return null;Spike.PlantedSpike.TryStartDefuse();}
        yield return Wait(()=>Round.currentState==RoundManager.RoundState.RoundEnd,"server defuse result",35);Keys();Stage("OBJECTIVE_PASS real plant, Esc cancellation, defuse");Shot("defused");
    }
}
#endif
