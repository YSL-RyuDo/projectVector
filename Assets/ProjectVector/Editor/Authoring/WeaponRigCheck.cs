using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;
public static class WeaponRigCheck
{
    const string P = "Assets/ProjectVector/Shared/";
    static GameObject Load(string p) => AssetDatabase.LoadAssetAtPath<GameObject>(P + p);
    static string[] roles = { "Controller", "Sentinel", "Initiator", "Entry" };
    static GameObject Hero(string s) => Load("Characters/Prefabs/" + s + "/" + s + ".prefab");
    static string[] guns = "AK47 M416 Dragunov M249 UMP UZI AWM Kar98 AA-12 S1897 P92 P1911 R1895 Knife".Split(' ');
    static GameObject Gun(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(System.IO.Directory.GetFiles(P + "Weapons/Assets", n + ".prefab", System.IO.SearchOption.AllDirectories).First().Replace('\\', '/'));

    static Transform Hand(Transform root, string side) => root.GetComponentsInChildren<Transform>(true)
        .Single(x => x.name.EndsWith(side + "Hand") && x.parent.name.EndsWith(side + "ForeArm"));
    const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    public static void Verify()
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Batch mode only");
        var db = AssetDatabase.LoadAssetAtPath<WeaponSkinDatabase>(P + "Weapons/Assets/Weapon Skin Database.asset");
        int variants = 0;
        int checks = 0;
        foreach (string role in roles)
        {
            var g = Object.Instantiate(Hero(role));
            var rig = g.GetComponent<WeaponPerformance>();
            if (!rig || !g.GetComponent<WeaponPoseReset>())
                throw new Exception(role);
            var so = new SerializedObject(rig);
            var first = g.GetComponent<PlayerMovement>().FirstPersonOutfitRoot.transform;
            var third = g.transform.Find("Model");
            foreach (var side in new[] { "Left", "Right" })
                if (so.FindProperty("view" + side).objectReferenceValue != Hand(first, side)
                    || so.FindProperty("world" + side).objectReferenceValue != Hand(third, side))
                    throw new Exception(role + " arm " + side);
            if (so.FindProperty("sentinel").boolValue != (role == "Sentinel") ||
                so.FindProperty("mirror").objectReferenceValue != third.GetComponentInChildren<WeaponHolderModel>(true))
                throw new Exception(role + " rig");
            typeof(WeaponPerformance).GetMethod("Awake", Flags).Invoke(rig, null);
            foreach (bool fp in new[] { true, false })
            {
                var arm = typeof(WeaponPerformance).GetField(fp ? "view" : "world", Flags).GetValue(rig);
                var sample = arm.GetType().GetMethod("Sample");
                var parent = fp ? (Transform)new SerializedObject(g.GetComponent<PlayerItem>()).FindProperty("itemHolder").objectReferenceValue : g.GetComponentInChildren<WeaponHolderModel>(true).transform;
                for (var node = parent; node; node = node.parent)
                    node.gameObject.SetActive(true);
                foreach (string weapon in guns)
                {
                    var w = Object.Instantiate(Gun(weapon), parent, false);
                    var id = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GetAssetPath(Gun(weapon)).Replace(".prefab", ".asset")).weaponId;
                    if (fp && id == 13)
                        CheckKnife(w, role, first);
                    var joints = g.GetComponentsInChildren<Transform>(true);
                    var q = joints.Select(x => x.localRotation).ToArray();
                    var pos = joints.Select(x => x.localPosition).ToArray();
                    foreach (float phase in new[] { .05f, .24f, .44f, .64f, .81f, .99f, -1f })
                    {
                        sample.Invoke(arm, new object[] { w.transform, id, phase, phase < .8f, 4, id == 13 ? phase * .3f : .15f, phase < .5f, fp, role == "Sentinel" });
                        if (phase == .44f && id != 13)
                            CheckParts(arm, id, weapon);
                        foreach (var joint in joints)
                            if (!float.IsFinite(joint.position.sqrMagnitude))
                                throw new Exception(role + " invalid " + joint.name);
                        typeof(WeaponPerformance).GetMethod("OnDisable", Flags).Invoke(rig, null);
                        for (int i = 0; i < joints.Length; i++)
                            if ((pos[i] - joints[i].localPosition).sqrMagnitude > 1e-9f || Mathf.Abs(Quaternion.Dot(q[i], joints[i].localRotation)) < .99999f)
                                throw new Exception(role + " restore " + joints[i].name);
                        checks++;
                    }
                    if (role == "Controller" && fp && id != 13)
                    {
                        foreach (var skin in db.skins.Where(x => x && x.skinId > 0 && x.visualModelPrefab && x.baseWeapon.weaponId == id))
                        {
                            var model = Object.Instantiate(skin.visualModelPrefab, parent, false);
                            sample.Invoke(arm, new object[] { model.transform, id, .44f, true, 4, 2f, false, fp, false });
                            CheckParts(arm, id, skin.name);
                            typeof(WeaponPerformance).GetMethod("Restore", Flags).Invoke(rig, null);
                            Object.DestroyImmediate(model);
                            variants++;
                        }
                    }
                    Object.DestroyImmediate(w);
                }
            }
            Object.DestroyImmediate(g);
        }
        if (variants == 0)
            throw new Exception("No skins tested");
        Debug.Log("RIG PASS " + checks + " poses, " + variants + " skins");
    }
    static void CheckKnife(GameObject w, string role, Transform first)
    {
        var grip = w.GetComponent<FirstPersonKnifeGrip>();
        var type = typeof(FirstPersonKnifeGrip);
        type.GetMethod("OnEnable", Flags).Invoke(grip, null);
        if (role == "Sentinel")
        {
            var a = first.GetComponent<Animator>();
            a.Rebind();
            if (grip.Ready || !a.HasState(0, Animator.StringToHash("Base Layer.Knife_Attack")))
                throw new Exception(role + " attack");
            return;
        }
        if (!grip.Ready)
            throw new Exception(role + " grip");
        var hand = Hand(first, "Right");
        var perf = first.GetComponentInParent<WeaponPerformance>();
        perf.enabled = false;
        var before = hand.rotation;
        for (int i = 0; i < 2; i++)
        {
            grip.BeginSwing();
            type.GetField("swingStarted", Flags).SetValue(grip, Time.time - .15f);
            type.GetMethod("LateUpdate", Flags).Invoke(grip, null);
            if (!(grip.GripError < .0001f) || (bool)type.GetField("backhand", Flags).GetValue(grip) != (i == 1))
                throw new Exception(role + " swing");
            type.GetMethod("OnDisable", Flags).Invoke(grip, null);
            if (!(Mathf.Abs(Quaternion.Dot(hand.rotation, before)) > .99999f))
                throw new Exception(role + " holster");
        }
        perf.enabled = true;
    }
    static void CheckParts(object arm, int id, string label)
    {
        void Require(string name)
        {
            var part = arm.GetType().GetField(name, Flags).GetValue(arm);
            var mesh = part.GetType().GetField("mesh", Flags).GetValue(part) as MeshRenderer;
            if (!mesh)
                throw new Exception(label + " missing " + name);
        }
        if (id != 2 && id != 5 && id != 11)
            Require("feed");
        if (id <= 2 || id == 5 || id == 11 || id == 12)
            Require("action");
        if (id == 10)
            Require("belt");
    }

    static void CheckSounds(int id, float duration, int frames)
    {
        var cues = new WeaponHandling.Cue[16];
        var lines = new System.Collections.Generic.List<string> { FormattableString.Invariant($"{duration} {frames}") };
        foreach (bool dry in new[] {false,true})
        foreach (int count in new[]{1,4,5})
        {
            int n = WeaponHandling.Sequence(id,count,dry,false,cues);
            float prev = -1;
            for(int i=0;i<n;i++)
            {
                var cue = cues[i];
                if(cue.time < prev || cue.time >= 1 || !Resources.Load<AudioClip>("Sounds/Handling/" + cue.sound))
                    throw new Exception("Invalid sound "+id+" "+cue.sound);
                prev = cue.time;
                if (dry && count==4 && id != 13)
                {
                    float t=0;
                    while ((id==13?t:WeaponHandling.Get(id).Phase(t)) < cue.time) t+=.0001f;
                    lines.Add(FormattableString.Invariant($"{t*duration} {cue.sound} {cue.gain}"));
                }
            }
        }
        if (id == 13)
        {
            foreach (bool alternate in new[]{false,true})
            {
                int n = WeaponHandling.Sequence(id,0,false,alternate,cues);
                foreach(var cue in cues.Take(n))
                    lines.Add(FormattableString.Invariant($"{(cue.time+(alternate ? 1 : 0))*.3f} {cue.sound} {cue.gain}"));
            }
        }
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),"VectorControllerIntegration");
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllLines(System.IO.Path.Combine(dir,"audio"+id+".txt"), lines);
    }

    // Batch render the actual equip frame and 2.4 seconds of reload at 30 fps.
    public static void CaptureM416() => Capture(new[] {"M416"}, 72);
    public static void CheckGrips() => Capture(new[] { "Kar98", "S1897", "P92", "P1911" }, 0);
    public static void Compare() => Capture(new[] {"M416","P92","Knife"}, 12);
    public static void CaptureWorldHands() => Capture(guns,-1);
    public static void CaptureBlade() => Capture(new[] {"Knife"},0);
    public static void CaptureAll() => Capture(guns, 0);
    public static void CaptureClearance() => Capture(new[] { "S1897", "Dragunov", "M249", "AWM", "Knife" }, 0);
    static void Capture(string[] weapons, int samples)
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Batch mode only");
        Verify();
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
        var camera = Camera.main;
        foreach (var weapon in weapons)
        {
            var gun = Gun(weapon);
            var data = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GetAssetPath(gun).Replace(".prefab", ".asset"));
            int id = data.weaponId;
            float duration = id == 13 ? .6f : data.reloadTime;
            int frames = samples > 0 ? samples : id == 13 ? 36 : Mathf.CeilToInt(duration * 24);
            CheckSounds(id, duration, frames);
            var reference = new (Vector3 pos, Quaternion rot, Vector3 scale)[2,frames+1];
            foreach (var role in roles)
                foreach (bool fp in new[] { true, false })
                    for (int i = 0; i <= frames; i++)
                    {
                        float phase = i / (float)frames;
                        bool reverse = id == 13 && phase >= .5f;
                        if (id == 13) phase = phase * 2 - (reverse ? 1 : 0);
                        var g = Object.Instantiate(Hero(role));
                        var rig = g.GetComponent<WeaponPerformance>();
                        typeof(WeaponPerformance).GetMethod("Awake", Flags).Invoke(rig, null);
                        var arm = g.GetComponent<PlayerMovement>().FirstPersonOutfitRoot;
                        var tp = g.transform.Find("Model");
                        tp.gameObject.SetActive(!fp);
                        arm.SetActive(fp);
                        var mirror = tp.GetComponentInChildren<WeaponHolderModel>(true);
                        var holder = fp ? (Transform)new SerializedObject(g.GetComponent<PlayerItem>()).FindProperty("itemHolder").objectReferenceValue : mirror.transform;
                        var cam = fp ? g.GetComponentsInChildren<Camera>(true).First(x => x.name == "PlayerCamera") : camera;
                        var w = Object.Instantiate(gun, holder, false);
                        var a = fp ? arm.GetComponent<Animator>() : tp.GetComponentInChildren<Animator>(true);
                        a.enabled = true;
                        a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                        a.Rebind();
                        a.SetInteger("WeaponType", id < 3 ? 0 : id == 13 ? 2 : 1);
                        if (fp)
                        {
                            var ads = arm.GetComponent<ArmADS>();
                            var item = g.GetComponent<PlayerItem>();
                            typeof(PlayerHP).GetProperty("CurrentHP").SetValue(g.GetComponent<PlayerHP>(), 100);
                            item.Items[0] = w.GetComponent<Weapon>();
                            typeof(PlayerItem).GetField("currentIndex", Flags).SetValue(item, 0);
                            typeof(Weapon).GetField("weaponData", Flags).SetValue(item.Items[0], data);
                            typeof(ArmADS).GetMethod("Awake", Flags).Invoke(ads, null);
                            typeof(ArmADS).GetMethod("LateUpdate", Flags).Invoke(ads, null);
                            if (id == 13)
                            {
                                string state = "Knife";
                                if (a.HasState(0,Animator.StringToHash("Base Layer."+state))) a.Play("Base Layer." + state, 0, 0);
                                a.Update(0);
                                arm.transform.SetLocalPositionAndRotation((Vector3)typeof(ArmADS).GetField("targetPos",Flags).GetValue(ads),
                                    (Quaternion)typeof(ArmADS).GetField("targetRot",Flags).GetValue(ads));
                                w.GetComponent<WeaponADS>()?.SnapToHip();
                            }
                        }
                        else
                        {
                            var clip = a.runtimeAnimatorController.animationClips.FirstOrDefault(x => x.name.ToLower().Contains(id < 3 ? "pistol" : id == 13 ? "knife" : "longgun") && x.name.ToLower().Contains("idle"));
                            if (!clip && id == 13) clip = a.runtimeAnimatorController.animationClips.First(x=>x.name.ToLower().Contains("pistol_idle"));
                            if (!clip)
                                throw new Exception(role + " missing idle "+id+" "+string.Join(",",a.runtimeAnimatorController.animationClips.Select(x=>x.name)));
                            clip.SampleAnimation(tp.gameObject, .2f);
                            var cfg = new SerializedObject(mirror).FindProperty(id < 3 ? "_pistolPreset" : id == 13 ? "_knifePreset" : "_riflePreset");
                            w.transform.SetLocalPositionAndRotation(cfg.FindPropertyRelative("localPosition").vector3Value, Quaternion.Euler(cfg.FindPropertyRelative("localRotation").vector3Value));
                            cam.transform.position = new Vector3(2.4f, 1.5f, 1.6f);
                            cam.transform.LookAt(Vector3.up * (role == "Sentinel" ? 1.33f : 1.04f));
                            cam.orthographic = true;
                            cam.orthographicSize = .53f;
                        }
                        var left = Hand(fp ? arm.transform : tp, "Left");
                        var right = Hand(fp ? arm.transform : tp, "Right");
                        var anchorL = left.parent.parent.position;
                        var anchorR = right.parent.parent.position;
                        var sight = w.GetComponent<WeaponADS>()?.SightReference;
                        var originalScale = w.transform.localScale;
                        var pose = typeof(WeaponPerformance).GetField(fp ? "view" : "world", Flags).GetValue(rig);
                        pose.GetType().GetMethod("Sample").Invoke(pose, new object[] { w.transform, id, phase, true, 4, id == 13 ? phase * .3f : 2f, reverse, fp, role == "Sentinel" });
                        if (fp && id == 13 && (!rig.TryGetBladeGrip(w.transform,out var palm)
                            || Vector3.Distance(palm,w.transform.TransformPoint(0,-.035f,0)) > .001f))
                            throw new Exception(role+" detached knife "+phase);
                        var model = fp ? arm.transform : tp;
                        var feed = pose.GetType().GetField("feed", Flags).GetValue(pose);
                        var magazine = (MeshRenderer)feed.GetType().GetField("mesh", Flags).GetValue(feed);
                        var spent = w.GetComponentsInChildren<MeshRenderer>().SingleOrDefault(x => x.name == "SpentMagazine");
                        float progress = WeaponHandling.Get(id).Phase(phase);
                        if (id is not (2 or 5 or 10 or 11 or 13) && (!magazine || magazine.forceRenderingOff != (progress >= .135f && progress < .28f) ||
                            (spent && spent.enabled) != (progress >= .135f && progress < .41f)))
                            throw new Exception(role + " magazine visibility at " + phase);
                        if (id < 13 && ((left.parent.parent.position - anchorL).sqrMagnitude > 1e-9f || (right.parent.parent.position - anchorR).sqrMagnitude > 1e-9f))
                            throw new Exception(role + " shoulder moved");
                        var axis = fp ? cam.transform : g.transform;
                        var pivot = fp ? axis.position : (right.parent.parent.position+left.parent.parent.position)*.5f;
                        var rel = Quaternion.Inverse(axis.rotation)*(w.transform.position-pivot);
                        var rot = Quaternion.Inverse(axis.rotation)*w.transform.rotation;
                        var size = w.transform.lossyScale;
                        if (i==0) Debug.Log($"CHECK {role} {fp} {id} {rel.ToString("F4")} {rot.eulerAngles.ToString("F2")} {size.ToString("F3")} error {(right.position-w.transform.position).magnitude:F3}");
                        ref var baseline = ref reference[fp ? 0 : 1,i];
                        if(role=="Controller") baseline=(rel,rot,size);
                        else if (((baseline.pos-rel).magnitude>.001f || Quaternion.Angle(baseline.rot,rot)>.1f || (baseline.scale-size).magnitude>.003f))
                            throw new Exception($"Mismatch {role} {fp} {id} {i} {rel} {rot.eulerAngles} {size}");
                        var hands = model.GetComponentInChildren<RifleHandRig>(true);
                        var skin = hands ? hands.GetComponent<SkinnedMeshRenderer>() : null;
                        if (hands && id < 13 && (skin.sharedMesh.bindposes.Length != skin.bones.Length || !skin.sharedMesh.name.EndsWith("Grip")))
                            throw new Exception("Binds " + role);
                        var digits = !hands ? null : (Transform[])typeof(RifleHandRig).GetField("digits", Flags).GetValue(hands);
                        if (hands && id < 13 && (digits.Length < 30 || digits.Take(30).Any(x => !x || Quaternion.Angle(x.localRotation, Quaternion.identity) < .1f)))
                            throw new Exception(role + " inactive joint");
                        cam.clearFlags = CameraClearFlags.SolidColor;
                        cam.backgroundColor = new Color(.27f, .35f, .42f);
                        if (i == frames)
                            Debug.Log(weapon + " PASS " + role + " first person=" + fp);
                        if (samples != -1 || (!fp && !hands))
                            ControllerModelIntegrationEditor.Capture(cam, (samples == 72 ? "sample" : "all" + id + "_") + role + fp + i.ToString("D3"));
                        if (!fp && id < 13 && i == frames)
                        {
                            var pitch = g.GetComponentInChildren<FPSCameraLook>(true).transform;
                            foreach (float angle in new[] {-35f,35f})
                            {
                                pitch.localRotation = Quaternion.Euler(angle,0,0);
                                pose.GetType().GetMethod("Sample").Invoke(pose,new object[] {w.transform,id,-1f,false,4,2f,false,false,role=="Sentinel"});
                                if (Quaternion.Angle(g.transform.rotation*Quaternion.Euler(angle,0,0),w.transform.rotation)>.1f)
                                    throw new Exception(role+" pitch "+id+" "+angle);
                            }
                            Debug.Log($"PITCH PASS {role} {id}");
                        }
                        if (fp && sight && i == frames)
                        {
                            pose.GetType().GetField("aim").SetValue(pose,1f);
                            pose.GetType().GetMethod("Sample").Invoke(pose,new object[] {w.transform,id,-1f,false,4,2f,false,true,role=="Sentinel"});
                            Vector3 aligned = Quaternion.Inverse(cam.transform.rotation)*(sight.position-cam.transform.position);
                            if (aligned.z<=0 || new Vector2(aligned.x,aligned.y).magnitude>.0001f || Quaternion.Angle(sight.rotation,cam.transform.rotation)>.1f)
                                throw new Exception(role+" sight "+id+" "+aligned);
                            Debug.Log($"OPTIC PASS {role} {id} {aligned.z:F4}");
                        }
                        typeof(WeaponPerformance).GetMethod("OnDisable", Flags).Invoke(rig, null);
                        if ((w.transform.localScale-originalScale).sqrMagnitude>1e-9f) throw new Exception("scale restore");
                        if ((magazine && magazine.forceRenderingOff) || (spent && spent.enabled))
                            throw new Exception(role + " magazine restore at " + phase);
                        if (skin && skin.sharedMesh.name.EndsWith("Grip"))
                            throw new Exception("release");
                        Object.DestroyImmediate(g);
                    }
        }
    }
}
