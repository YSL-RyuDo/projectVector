using System.Collections.Generic;
using UnityEngine;

public sealed class VectorSpatialSound : MonoBehaviour
{
    static readonly Queue<VectorSpatialSound> available = new();
    AudioSource source;
    bool pooled;
    float minimumLife;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPool() => available.Clear();
    public static void Play(AudioClip clip, Vector3 position, float volume, string key, float minDistance = 1, float maxDistance = 80)
    {
        if (!clip) return;
        VectorSpatialSound item = null;
        while (available.Count > 0 && !item) item = available.Dequeue();
        if (!item)
        {
            item = new GameObject("Vector spatial sound").AddComponent<VectorSpatialSound>();
            item.source = item.gameObject.AddComponent<AudioSource>();
        }
        item.pooled = false; item.minimumLife = Time.unscaledTime + .1f;
        item.transform.position = position; item.gameObject.SetActive(true);
        var source = item.source;
        source.playOnAwake = false; source.loop = false; source.clip = clip;
        source.volume = volume; source.pitch = 1; source.dopplerLevel = 0;
        source.spatialBlend = 1; source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = Mathf.Max(.01f, minDistance); source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
        VectorAudio.Route(source, key);
        source.GetComponent<VectorAcousticEmitter>()?.ResetGain(source, volume);
        source.Play();
    }
    void Update()
    {
        if (pooled || Time.unscaledTime < minimumLife || source.isPlaying) return;
        pooled = true; source.clip = null; gameObject.SetActive(false);
        if (available.Count < 128) available.Enqueue(this); else Destroy(gameObject);
    }
}
