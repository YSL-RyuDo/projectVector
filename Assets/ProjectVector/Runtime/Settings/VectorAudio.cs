using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

// Mixer gains leave authored source volume, spatial attenuation and skill ducking intact.
public sealed class VectorAudio : MonoBehaviour
{
    public static readonly string[] Keys = { "WeaponVolume", "SkillVolume", "FootstepVolume", "InterfaceVolume", "EffectsVolume" };
    public AudioMixer mixer;
    static AudioMixer shared;
    static readonly Dictionary<string, AudioMixerGroup> groups = new();
    bool started;
    public static AudioMixer Mixer => shared ? shared : shared = Resources.Load<AudioMixer>("VectorAudio");
    void Start() { shared=mixer;started=true;VectorSettingsData.Changed+=Apply;Apply(); }
    void OnDestroy() { VectorSettingsData.Changed-=Apply; }
    public void Apply()
    {
        if(!started || !Mixer)return;
        foreach(var key in Keys)
        {
            float gain=VectorSettingsData.Get(key)/100f;
            Mixer.SetFloat(key,gain<=0?-80:20*Mathf.Log10(gain));
        }
    }
    public static void Route(AudioSource source,string key)
    {
        if (!source || !Mixer) return;
        if (!groups.TryGetValue(key, out var group) || !group)
        {
            var matches = Mixer.FindMatchingGroups(key);
            group = matches.Length > 0 ? matches[0] : null; groups[key] = group;
        }
        source.outputAudioMixerGroup = group;
        if (source.spatialBlend > .5f && key != "InterfaceVolume")
        {
            var emitter = VectorAcousticEmitter.Ensure(source);
            if (key == "FootstepVolume") emitter.Prime(true);
        }
    }
    public static void PlayAtPoint(AudioClip clip,Vector3 position,float volume,string key)
    {
        VectorSpatialSound.Play(clip, position, volume, key);
    }
}
