using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

// Mixer gains leave authored source volume, spatial attenuation and skill ducking intact.
public sealed class VectorAudio : MonoBehaviour
{
    public static readonly string[] Keys = { "WeaponVolume", "SkillVolume", "FootstepVolume", "InterfaceVolume", "EffectsVolume" };
    public AudioMixer mixer;
    static AudioMixer shared;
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
        if(source && Mixer)source.outputAudioMixerGroup=Mixer.FindMatchingGroups(key).FirstOrDefault();
    }
    public static void PlayAtPoint(AudioClip clip,Vector3 position,float volume,string key)
    {
        if(!clip)return;
        var instance=new GameObject("Vector positional sound");instance.transform.position=position;
        var source=instance.AddComponent<AudioSource>();source.clip=clip;source.spatialBlend=1;source.volume=volume;
        Route(source,key);source.Play();Destroy(instance,clip.length);
    }
}
