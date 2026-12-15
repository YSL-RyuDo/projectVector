using System.Collections.Generic;
using UnityEngine;

// All 3D channels on a game object share the physical path and filter,
// but keep their own authored volume and mixer controls.
public sealed class VectorAcousticEmitter : MonoBehaviour
{
    public enum PathKind { Clear, Edge, Wall, Floor }
    public PathKind Path { get; private set; }
    public bool Occluded => Path != PathKind.Clear;

    sealed class Channel { public AudioSource source; public float baseline, applied; }
    readonly List<Channel> channels = new();
    readonly RaycastHit[] hits = new RaycastHit[32];
    AudioLowPassFilter lowPass;
    bool authoredFilterEnabled;
    float authoredCutoff = 22000, cutoff = 22000, targetGain = 1, gain = 1, nextProbe;
    float probeHeight;
    bool active;

    public static VectorAcousticEmitter Ensure(AudioSource source)
    {
        if (DreamForestAudio.Instance) DreamForestAudio.Instance.TransferSource(source);
        if (!source.TryGetComponent<VectorAcousticEmitter>(out var emitter))
            emitter = source.gameObject.AddComponent<VectorAcousticEmitter>();
        foreach (var channel in emitter.channels)
            if (channel.source == source) return emitter;
        emitter.channels.Add(new Channel { source = source, baseline = source.volume, applied = source.volume });
        return emitter;
    }

    void Awake()
    {
        lowPass = GetComponent<AudioLowPassFilter>();
        authoredFilterEnabled = lowPass && lowPass.enabled;
        if (authoredFilterEnabled) authoredCutoff = lowPass.cutoffFrequency;
        if (!lowPass) lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.enabled = authoredFilterEnabled;
    }

    public void ResetGain(AudioSource source, float value)
    {
        foreach (var channel in channels)
            if (channel.source == source) channel.baseline = channel.applied = value;
        source.volume = value;
        Prime(false);
    }

    // A footstep's attack is shorter than one periodic obstruction probe.
    // Set the filter before PlayOneShot, including after a teleport or a pool reuse.
    public void Prime(bool footstep)
    {
        if (!isActiveAndEnabled) return;
        probeHeight = footstep ? .18f : 0;
        Probe();
        Apply(true);
    }

    void OnDisable() => Restore();

    void Restore()
    {
        foreach (var channel in channels)
        {
            if (!channel.source) continue;
            if (Mathf.Abs(channel.source.volume - channel.applied) < .0001f)
                channel.source.volume = channel.baseline;
            channel.baseline = channel.applied = channel.source.volume;
        }
        if (lowPass) { lowPass.enabled = authoredFilterEnabled; lowPass.cutoffFrequency = authoredCutoff; }
        Path = PathKind.Clear;
        gain = targetGain = 1;
        active = false;
        nextProbe = 0;
    }

    bool Blocked(Vector3 start, Vector3 direction, float length, out bool slab)
    {
        slab = false;
        int count = Physics.RaycastNonAlloc(start, direction, hits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool blocked = count == hits.Length;
        for (int i = 0; i < count; i++)
        {
            var collider = hits[i].collider;
            if (!collider || collider.transform.IsChildOf(transform) || collider.GetComponentInParent<PlayerIdentity>() ||
                collider.GetComponentInParent<Bullet>()) continue;
            blocked = true;
            if (Mathf.Abs(hits[i].normal.y) > .75f) slab = true;
        }
        return blocked;
    }

    PathKind Trace(Vector3 ear, Vector3 point)
    {
        var delta = point - ear;
        float distance = delta.magnitude;
        if (distance <= .3f) return PathKind.Clear;
        var direction = delta / distance;
        float length = distance - .08f;
        if (!Blocked(ear, direction, length, out bool slab)) return PathKind.Clear;
        // Height difference alone is not a ceiling. An open staircase stays clear.
        if (slab && Mathf.Abs(delta.y) > 1.9f) return PathKind.Floor;
        var side = Vector3.Cross(Vector3.up, direction);
        if (side.sqrMagnitude > .01f)
        {
            side = side.normalized * Mathf.Min(.36f, distance * .1f);
            if (!Blocked(ear + side, direction, length, out _) || !Blocked(ear - side, direction, length, out _))
                return PathKind.Edge;
        }
        return PathKind.Wall;
    }

    void Probe()
    {
        var camera = Camera.main;
        Path = camera ? Trace(camera.transform.position, transform.position + Vector3.up * probeHeight) : PathKind.Clear;
        switch (Path)
        {
            case PathKind.Floor: targetGain = .31f; cutoff = 1450; break;
            case PathKind.Wall: targetGain = .45f; cutoff = 2800; break;
            case PathKind.Edge: targetGain = .74f; cutoff = 6900; break;
            default: targetGain = 1; cutoff = 22000; break;
        }
        nextProbe = Time.unscaledTime + .09f;
    }

    void Apply(bool immediate)
    {
        float limit = Mathf.Min(authoredCutoff, cutoff);
        if (DreamForestAudio.Instance && DreamForestAudio.Instance.IsMuffled) limit = Mathf.Min(limit, 1900);
        float blend = immediate ? 1 : 1 - Mathf.Exp(-19 * Time.unscaledDeltaTime);
        gain = Mathf.Lerp(gain, targetGain, blend);
        foreach (var channel in channels)
        {
            var source = channel.source;
            if (!source || source.spatialBlend < .5f) continue;
            if (Mathf.Abs(source.volume - channel.applied) > .0001f) channel.baseline = source.volume;
            channel.applied = channel.baseline * gain;
            source.volume = channel.applied;
        }
        if (!lowPass) lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.enabled = true;
        lowPass.cutoffFrequency = Mathf.Lerp(lowPass.cutoffFrequency, limit, blend);
        active = true;
    }

    void Update()
    {
        foreach (var channel in channels)
        {
            if (!channel.source || !channel.source.isPlaying || channel.source.spatialBlend < .5f) continue;
            if (!active || Time.unscaledTime >= nextProbe) Probe();
            Apply(!active);
            return;
        }
        if (active) Restore();
    }
}
