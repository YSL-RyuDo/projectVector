#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Batch-only, edits existing clips in place so controller and prefab references survive.
public static class GameplayFeedbackAuthoring
{
    public static void Apply()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in an isolated Unity batch process.");
        const string settingsPath = "Assets/ProjectVector/Shared/UI/Settings/VectorSettings.prefab";
        var settingsRoot = PrefabUtility.LoadPrefabContents(settingsPath);
        try
        {
            foreach (var row in settingsRoot.GetComponentsInChildren<VectorSettingRow>(true))
            {
                if (!row.binding) continue;
                if (row.key == "Drop") row.gameObject.SetActive(false);
                if (row.key == "Interact") row.title.text = VectorInput.Labels[Array.IndexOf(VectorInput.Actions, "Interact")];
            }
            PrefabUtility.SaveAsPrefabAsset(settingsRoot, settingsPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(settingsRoot); }
        var processed = new HashSet<AnimationClip>();
        foreach (string role in new[] { "Initiator", "Controller", "Sentinel", "Entry" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Characters/Prefabs/{role}/{role}.prefab");
            var animator = prefab.transform.Find("Model").GetComponentInChildren<Animator>(true);
            foreach (var clip in animator.runtimeAnimatorController.animationClips.Distinct())
            {
                if (!(clip.name.EndsWith("_Walk") || clip.name.EndsWith("_Forward")) || clip.name.Contains("Crouch") || clip.name.Contains("Coruch") || !processed.Add(clip)) continue;
                string path = AssetDatabase.GetAssetPath(clip);
                var importer = AssetImporter.GetAtPath(path);
                if (importer.userData.Contains("VectorGroundedWalkV1")) continue;
                var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(path.Replace("_Walk.anim", "_Idle.anim").Replace("_Forward.anim", "_Idle.anim"));
                if (idle == null) throw new Exception("Missing matching idle: " + path);
                var bindings = AnimationUtility.GetCurveBindings(clip);
                float length = clip.length;
                float targetLength = Mathf.Max(.72f, length);
                float timeScale = targetLength / length;
                // Retain recorded arm/weapon poses, stretch the existing time domain evenly.
                foreach (var binding in bindings)
                {
                    var curve = AnimationUtility.GetEditorCurve(clip, binding);
                    var rest = AnimationUtility.GetEditorCurve(idle, binding);
                    bool muscle = binding.type == typeof(Animator) &&
                        (binding.propertyName.Contains("Upper Leg") || binding.propertyName.Contains("Lower Leg") || binding.propertyName.Contains("Foot"));
                    float baseline = rest != null ? rest.Evaluate(0) : curve.Evaluate(0);
                    float amplitude = muscle ? .7f : 1f;
                    var keys = curve.keys;
                    float seam = muscle ? curve.Evaluate(length) - curve.Evaluate(0) : 0;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        float originalTime = keys[i].time;
                        keys[i].time *= timeScale;
                        keys[i].value = baseline + (keys[i].value - baseline - seam * originalTime / length) * amplitude;
                        keys[i].inTangent = (keys[i].inTangent - seam / length) * amplitude / timeScale;
                        keys[i].outTangent = (keys[i].outTangent - seam / length) * amplitude / timeScale;
                    }
                    curve.keys = keys;
                    AnimationUtility.SetEditorCurve(clip, binding, curve);
                }
                // Generic rigs store quaternion curves instead of humanoid muscles.
                foreach (string bone in bindings.Where(b => b.type == typeof(Transform) && b.propertyName.StartsWith("m_LocalRotation.") && IsLeg(b.path)).Select(b => b.path).Distinct())
                {
                    var curves = "xyzw".Select(axis => AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalRotation." + axis))).ToArray();
                    var resting = "xyzw".Select(axis => AnimationUtility.GetEditorCurve(idle, EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalRotation." + axis))).ToArray();
                    if (curves.Any(c => c == null) || resting.Any(c => c == null)) continue;
                    Quaternion rest = Sample(resting, 0);
                    Quaternion seam = Sample(curves, 0) * Quaternion.Inverse(Sample(curves, targetLength));
                    var output = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                    const int samples = 48;
                    for (int i = 0; i <= samples; i++)
                    {
                        float t = targetLength * i / samples;
                        Quaternion looped = Quaternion.Slerp(Quaternion.identity, seam, t / targetLength) * Sample(curves, t);
                        Quaternion pose = Quaternion.Slerp(rest, looped, .7f);
                        output[0].AddKey(t, pose.x); output[1].AddKey(t, pose.y); output[2].AddKey(t, pose.z); output[3].AddKey(t, pose.w);
                    }
                    for (int axis = 0; axis < 4; axis++)
                    {
                        for (int i = 0; i < output[axis].length; i++) output[axis].SmoothTangents(i, 0);
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bone, typeof(Transform), "m_LocalRotation." + "xyzw"[axis]), output[axis]);
                    }
                }
                clip.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.stopTime = targetLength; settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                importer.userData += "\nVectorGroundedWalkV1";
                EditorUtility.SetDirty(importer); AssetDatabase.WriteImportSettingsIfDirty(path);
                Debug.Log($"WALK_REFINED {path}: {length:F3}s -> {targetLength:F3}s");
            }
        }
        AssetDatabase.SaveAssets();
        GameplayFeedbackVerification.Run();
    }
    static Quaternion Sample(AnimationCurve[] c, float time) => new Quaternion(c[0].Evaluate(time), c[1].Evaluate(time), c[2].Evaluate(time), c[3].Evaluate(time)).normalized;
    static bool IsLeg(string path)
    {
        string bone = path.Split('/').Last();
        return bone.Contains("UpLeg") || bone.Contains("Thigh") || bone.Contains("Shin") ||
            bone.EndsWith("LeftLeg") || bone.EndsWith("RightLeg") || bone.EndsWith("LeftFoot") || bone.EndsWith("RightFoot") ||
            bone == "FootL" || bone == "FootR" || bone.StartsWith("CH_Foot");
    }
}
#endif
