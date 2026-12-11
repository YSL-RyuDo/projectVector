using System.Collections.Generic;
using UnityEngine;

// One obstruction probe per object, with separate gain state for every routed source.
public sealed class VectorAcousticEmitter : MonoBehaviour
{
    sealed class Channel { public AudioSource source; public float baseline, applied; }
    readonly List<Channel> channels = new();
    readonly RaycastHit[] hits = new RaycastHit[32];
    AudioLowPassFilter lowPass;
    float nextProbe, targetGain = 1, gain = 1, cutoff = 22000, authoredCutoff = 22000;
    bool authoredFilterEnabled;
    public bool Occluded { get; private set; }
    public static void Ensure(AudioSource source)
    {
        if (DreamForestAudio.Instance) DreamForestAudio.Instance.TransferSource(source);
        var emitter = source.GetComponent<VectorAcousticEmitter>() ?? source.gameObject.AddComponent<VectorAcousticEmitter>();
        foreach (var channel in emitter.channels) if (channel.source == source) return;
        emitter.channels.Add(new Channel { source = source, baseline = source.volume, applied = source.volume });
    }
    void Awake()
    {
        lowPass = GetComponent<AudioLowPassFilter>();
        authoredFilterEnabled = lowPass && lowPass.enabled;
        if (authoredFilterEnabled) authoredCutoff = lowPass.cutoffFrequency;
        if (!lowPass) lowPass = gameObject.AddComponent<AudioLowPassFilter>();
    }
    public void ResetGain(AudioSource source, float value)
    {
        foreach (var channel in channels) if (channel.source == source) channel.baseline = channel.applied = value;
        gain = targetGain = 1; nextProbe = 0;
    }
    void OnDisable()
    {
        foreach (var channel in channels) if (channel.source) channel.source.volume = channel.baseline;
        if (lowPass) { lowPass.enabled = authoredFilterEnabled; lowPass.cutoffFrequency = authoredCutoff; }
    }
    void Update()
    {
        bool playing = false;
        foreach (var channel in channels) if (channel.source && channel.source.isPlaying && channel.source.spatialBlend >= .5f) { playing = true; break; }
        if (!playing) return;
        if (Time.unscaledTime >= nextProbe)
        {
            nextProbe = Time.unscaledTime + .1f;
            var camera = Camera.main;
            Occluded = false;
            if (camera)
            {
                var delta = transform.position - camera.transform.position;
                float distance = delta.magnitude;
                if (distance > .3f)
                {
                    int count = Physics.RaycastNonAlloc(camera.transform.position, delta / distance, hits, distance - .1f, ~0, QueryTriggerInteraction.Ignore);
                    Occluded = count == hits.Length;
                    for (int i = 0; i < count && !Occluded; i++)
                    {
                        var collider = hits[i].collider;
                        if (!collider || collider.transform.IsChildOf(transform) || collider.GetComponentInParent<PlayerIdentity>() ||
                            collider.GetComponentInParent<Bullet>() || collider.gameObject.layer == 2) continue;
                        Occluded = true;
                    }
                }
            }
            targetGain = Occluded ? .45f : 1;
            cutoff = Mathf.Min(authoredCutoff, Occluded ? 2800 : 22000);
        }
        float targetCutoff = DreamForestAudio.Instance && DreamForestAudio.Instance.IsMuffled ? Mathf.Min(cutoff, 1900) : cutoff;
        gain = Mathf.MoveTowards(gain, targetGain, Time.unscaledDeltaTime * 4);
        foreach (var channel in channels)
        {
            var source = channel.source; if (!source || source.spatialBlend < .5f) continue;
            if (Mathf.Abs(source.volume - channel.applied) > .0001f) channel.baseline = source.volume;
            channel.applied = channel.baseline * gain; source.volume = channel.applied;
        }
        // A skill may have released a temporary filter on this object.
        if (!lowPass) lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.enabled = true;
        lowPass.cutoffFrequency = Mathf.Lerp(lowPass.cutoffFrequency, targetCutoff, 1 - Mathf.Exp(-12 * Time.unscaledDeltaTime));
    }
}
