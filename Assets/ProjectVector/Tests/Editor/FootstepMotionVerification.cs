#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FootstepMotionVerification
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly StringBuilder Report = new();
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Flags).Invoke(target, args);
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Flags).SetValue(target, value);
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); Report.AppendLine("PASS " + message); }
    public static void AuthorAndRun()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only; never open over an interactive editor.");
        const string folder = "Assets/ProjectVector/Shared/Audio/Footsteps/";
        foreach (var path in Directory.GetFiles(folder, "*.wav"))
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var settings = importer.defaultSampleSettings;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings; importer.SaveAndReimport();
        }
        var bank = Resources.Load<FootstepSoundBank>("VectorFootsteps");
        bank.grass = Enumerable.Range(1, 4).Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>(folder + "Grass" + i + ".wav")).ToArray();
        EditorUtility.SetDirty(bank); AssetDatabase.SaveAssets(); Run();
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        Report.Clear();
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var bank = Resources.Load<FootstepSoundBank>("VectorFootsteps");
            foreach (FootstepSurfaceKind surface in Enum.GetValues(typeof(FootstepSurfaceKind)))
            {
                Check(bank.Clips(surface).Length == 4, surface + " retains four variants");
                foreach (var clip in bank.Clips(surface))
                {
                    Check(clip && clip.channels == 1 && clip.length >= .27f && clip.length <= .35f, clip.name + " mono contact and short natural decay");
                    clip.LoadAudioData(); var data = new float[clip.samples]; Check(clip.GetData(data, 0), clip.name + " PCM readable");
                    float jump = 0;
                    for (int i = 1; i < data.Length; i++) jump = Mathf.Max(jump, Mathf.Abs(data[i] - data[i - 1]));
                    Check(Mathf.Abs(data[0]) < .0001f && Mathf.Abs(data[data.Length - 1]) < .0001f && jump < .081f && data.Max(v => Mathf.Abs(v)) < .181f && Math.Sqrt(data.Average(v => (double)v * v)) < .024, clip.name + " quiet mastering with no edge clicks or clipping");
                }
            }
            foreach (string role in new[] { "Initiator", "Controller", "Sentinel", "Entry" })
            {
                var actor = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Characters/Prefabs/{role}/{role}.prefab"));
                actor.GetComponent<PlayerHP>().SetHp(100);
                var foot = actor.GetComponent<FootstepManager>(); Call(foot, "Awake");
                Check(typeof(FootstepManager).GetField("leftFoot", Flags).GetValue(foot) != null && typeof(FootstepManager).GetField("rightFoot", Flags).GetValue(foot) != null, role + " feet resolved on saved rig");
                var animator = actor.transform.Find("Model").GetComponentInChildren<Animator>(true);
                Check(animator.cullingMode == AnimatorCullingMode.AlwaysAnimate, role + " hidden local/spectator body still evaluates foot motion");
                foreach (var clip in animator.runtimeAnimatorController.animationClips.Distinct().Where(c => c.name.EndsWith("_Walk") || c.name.EndsWith("_Forward")))
                {
                    foreach (int fps in new[] { 30, 60, 144 })
                    {
                        Call(foot, "OnEnable"); Set(foot, "speed", 3f);
                        int contacts = 0; float last = -1, shortest = 10;
                        for (int frame = 0; frame < Mathf.CeilToInt(clip.length * 5 * fps); frame++)
                        {
                            float time = frame / (float)fps;
                            clip.SampleAnimation(animator.gameObject, Mathf.Repeat(time, clip.length));
                            Set(foot, "distance", .3f);
                            if ((bool)Call(foot, "SampleContacts", time)) { contacts++; if (last >= 0) shortest = Mathf.Min(shortest, time - last); last = time; }
                        }
                        Report.AppendLine($"CONTACTS {role} {clip.name} @{fps}: {contacts}/5 cycles, shortest={shortest:F3}s");
                        Check(contacts >= 6 && contacts <= 12 && shortest >= .18f, role + " " + clip.name + " stable contact cadence @" + fps);
                    }
                }
                Set(foot, "distance", 1f); Set(foot, "_nextStepTime", 100f);
                Check(!(bool)Call(foot, "EmitStep", 99.9f), role + " shared cooldown prevents double sounds");
                actor.transform.position = Vector3.zero; foot.UpdateMotion(true, false, false, 0);
                actor.transform.position = Vector3.right * 10; foot.UpdateMotion(true, true, false, 5);
                Check((float)typeof(FootstepManager).GetField("distance", Flags).GetValue(foot) == 0, role + " teleport resets accumulated steps");
                foot.UpdateMotion(false, true, false, 3); Call(foot, "LateUpdate");
                Check((float)typeof(FootstepManager).GetField("distance", Flags).GetValue(foot) == 0, role + " airborne movement stays silent");
                Set(foot, "_nextStepTime", 0f);
                foot.UpdateMotion(true, false, false, 0); Set(foot, "_nextStepTime", 0f);
                Call(foot, "LateUpdate");
                Check((float)typeof(FootstepManager).GetField("_nextStepTime", Flags).GetValue(foot) == 0, role + " stationary pose cannot emit footsteps");
                actor.GetComponent<PlayerHP>().SetHp(0);
                Set(foot, "wasGrounded", false); Set(foot, "airborneSince", -1f);
                foot.UpdateMotion(true, true, false, 5); Call(foot, "LateUpdate"); foot.PlayFootstep();
                Check((float)typeof(FootstepManager).GetField("_nextStepTime", Flags).GetValue(foot) == 0, role + " death suppresses landing, motion and legacy callbacks");
                var audio = (AudioSource)typeof(FootstepManager).GetField("_audioSource", Flags).GetValue(foot);
                Check(audio.spatialBlend == 1 && audio.maxDistance == 35 && audio.dopplerLevel == 0 && audio.outputAudioMixerGroup != null, role + " spatial range and footstep mixer retained");
                UnityEngine.Object.DestroyImmediate(actor);
            }
            Report.AppendLine("ALL FOOTSTEP CHECKS PASSED");
        }
        finally { File.WriteAllText(Path.Combine(Path.GetTempPath(), "VectorFootstepMotionVerification.txt"), Report.ToString()); Debug.Log(Report.ToString()); }
    }
}
#endif
