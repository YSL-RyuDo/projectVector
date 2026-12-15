#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

[InitializeOnLoad]
public static class ShowcasePlayVerification
{
    const string Key="Vector.Showcase.Play";
    static PracticeRangeController range;
    static Mouse mouse;
    static Keyboard keyboard;
    static bool walk;
    static int Gap()
    {
        var cross = Array.Find(UnityEngine.Object.FindObjectsByType<VectorCrosshairGraphic>(FindObjectsSortMode.None), c => !c.preview);
        Check(cross != null, "active practice reticle");
        return (int)typeof(VectorCrosshairGraphic).GetField("drawnGap",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(cross);
    }
    static float reloadStart;
    static int step, errors;
    static double next, deadline;
    static ShowcasePlayVerification()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if(!SessionState.GetBool(Key,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode) next=EditorApplication.timeSinceStartup+2;
            if(state==PlayModeStateChange.EnteredEditMode) { SessionState.EraseBool(Key); EditorApplication.Exit(errors>0?1:0); }
        };
        if(SessionState.GetBool(Key,false)) Start();
    }
    public static void Run()
    {
        if(!Application.isBatchMode) throw new Exception("Batch only");
        EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Practice/Scenes/WeaponTest.unity");
        SessionState.SetBool(Key,true);
        Start();
        EditorApplication.EnterPlaymode();
    }
    static void Start()
    {
        deadline=EditorApplication.timeSinceStartup+120;
        EditorApplication.update-=Tick;
        EditorApplication.update+=Tick;
        Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception)errors++;};
    }
    static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        Debug.Log("SHOWCASE PLAY PASS "+message);
    }
    static bool aim;
    static int heldFrames;
    static Vector3 restingPosition;
    static void Aim(bool held) => aim=held;
    static void DriveInput()
    {
        if(InputState.currentUpdateType!=InputUpdateType.Dynamic || mouse==null)return;
        mouse.MakeCurrent();
        keyboard.MakeCurrent();
        InputState.Change(keyboard, walk ? new KeyboardState(UnityEngine.InputSystem.Key.W) : new KeyboardState());
        InputState.Change(mouse,aim?new MouseState().WithButton(MouseButton.Right):new MouseState());
        if (VectorInput.Held("Aim")) heldFrames++;
    }
    static void Tick()
    {
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Verification timeout");
            if(!EditorApplication.isPlaying || EditorApplication.timeSinceStartup<next || step==99)return;
            next=EditorApplication.timeSinceStartup+.22;
            if(step==0)
            {
                range=UnityEngine.Object.FindFirstObjectByType<PracticeRangeController>();
                range.persistRecords=false;
                range.loadout.SelectCharacter(0);
                keyboard=InputSystem.AddDevice<Keyboard>();
                mouse=InputSystem.AddDevice<Mouse>();mouse.MakeCurrent();
                InputSystem.onAfterUpdate+=DriveInput;
                step++;return;
            }
            if(range.loadout.Switching)return;
            var weapon=range.inventory.GetCurrentWeapon();
            var arms=range.player.GetComponentInChildren<ArmADS>();
            switch(step)
            {
                case 1:
                    range.loadout.EquipWeapon(Array.FindIndex(range.loadout.weapons,w=>w && w.weaponType==WeaponData.WeaponType.SR));
                    range.loadout.Confirm();range.infiniteAmmo=false;
                    next+=.55;break;
                case 2:
                    Check(weapon.Data.weaponType==WeaponData.WeaponType.SR,"equipped sniper");
                    Aim(true);break;
                case 3:
                    Check(weapon.IsAiming,"aim");
                    Capture("aim");
                    heldFrames=0;
                    Check(range.player.GetComponent<PracticeWeaponInput>().TryFire()&&!weapon.IsAiming,"shot exits aim");
                    break;
                case 4:
                    // Rendering the previous capture may span an entire editor tick.
                    // Observe actual held-input frames before checking the latch.
                    if(heldFrames<2 && !weapon.IsAiming)return;
                    Check(!weapon.IsAiming && heldFrames>0,$"no automatic rescope, aiming={weapon.IsAiming}, held frames={heldFrames}");
                    Capture("after-shot");
                    Aim(false);break;
                case 5: Aim(true);break;
                case 6:
                    Check(weapon.IsAiming,"release and press to rescope");
                    Capture("re-aim");
                    Aim(false);next+=.65;break;
                case 7:
                    restingPosition=arms.transform.localPosition;
                    Capture("idle");
                    range.inventory.SendMessage("TryStartReload");
                    Check(range.inventory.IsReloading && Mathf.Abs(range.inventory.ReloadRemaining - weapon.Data.reloadTime) < .05f,
                        "reload clock uses equipped item duration");
                    reloadStart=Time.time;break;
                case 8:
                    if(Time.time-reloadStart<.55f)return;
                    Capture("reload");
                    var ammo = range.player.GetComponent<PracticeWeaponInput>().ammo;
                    Check(ammo.text.Contains("재장전 중") && ammo.text.Contains("초"), "practice countdown " + ammo.text);
                    Check(Mathf.Abs(range.inventory.ReloadRemaining - (weapon.Data.reloadTime - (Time.time - reloadStart))) < .05f,
                        "reload clock tracks scaled game time");
                    var shift = arms.transform.localPosition - restingPosition;
                    Check(range.inventory.IsReloading && shift.x > .02f && shift.z > .04f && Mathf.Abs(shift.y)<.05f,
                        $"reload keeps the rig in view, offset={shift}");
                    break;
                case 9:
                    if(Time.time-reloadStart<weapon.Data.reloadTime+1f)return;
                    Check(!range.inventory.IsReloading && Vector3.Distance(arms.transform.localPosition,restingPosition)<.02f,"arms restored");
                    Check(range.inventory.ReloadRemaining == 0f, "reload clock cleared");
                    Capture("reload-restored");
                    range.SetMode(1);
                    var sp=range.spawner;
                    sp.realisticHealth=true;
                    sp.targetArmor=50;
                    sp.headOnly=false;
                    range.FreePractice();
                    sp.Advance(1);
                    var zone=Array.Find(sp.enemyObject.GetComponentsInChildren<PracticeTargetZone>(),z=>!z.isHead&&!z.isLegs);
                    var input=range.player.GetComponent<PracticeWeaponInput>();
                    var view=input.aimCamera.transform;
                    Physics.SyncTransforms();
                    var center=zone.GetComponent<Collider>().bounds.center;
                    view.position=center+Vector3.back*5f;
                    view.LookAt(center);
                    Physics.SyncTransforms();
                    Check(input.TryFire() && sp.TotalDamage>0,"physical hit at practice target");
                    var spark=Array.Find(UnityEngine.Object.FindObjectsByType<ShotFeedback>(FindObjectsSortMode.None),
                        f=>f.GetComponent<MeshRenderer>()!=null);
                    Check(spark && !input.hitMarker.gameObject.activeSelf &&
                        zone.GetComponent<Collider>().bounds.SqrDistance(spark.transform.position)<.0001f,
                        "impact on the struck body part with center marker hidden");
                    Capture("hit");
                    walk = true;
                    next += .40;
                    break;
                case 10:
                    Check(range.player.GetComponent<PlayerMovement>().PlanarSpeed > .1f && Gap() > 0, "motion expands reticle");
                    walk = false;
                    next += .75;
                    break;
                case 11:
                    Check(Gap() == 0, "stopping restores the resting reticle");
                    Check(errors==0,"no runtime errors");
                    Debug.Log("SHOWCASE PLAY COMPLETE");
                    InputSystem.onAfterUpdate-=DriveInput;InputSystem.RemoveDevice(mouse);InputSystem.RemoveDevice(keyboard);
                    step=99;EditorApplication.ExitPlaymode();return;
            }
            ++step;
        }
        catch(Exception ex)
        {
            ++errors;step=99;Debug.LogException(ex);InputSystem.onAfterUpdate-=DriveInput;
            if(EditorApplication.isPlaying)EditorApplication.ExitPlaymode();else EditorApplication.Exit(1);
        }
    }
    static void Capture(string name)
    {
        var cam=range.player.GetComponent<PracticeWeaponInput>().aimCamera;
        var rt=new RenderTexture(1280,720,24);var old=RenderTexture.active;var target=cam.targetTexture;
        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
        var dir=Directory.CreateDirectory(Environment.GetEnvironmentVariable("VECTOR_FEEDBACK_PROOF")??Path.Combine(Path.GetTempPath(),"VectorShowcaseChecks"));
        File.WriteAllBytes(Path.Combine(dir.FullName,name+".png"),image.EncodeToPNG());
        cam.targetTexture=target;RenderTexture.active=old;
        UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(rt);
        next=Math.Max(next,EditorApplication.timeSinceStartup+.22);
    }
}
#endif
