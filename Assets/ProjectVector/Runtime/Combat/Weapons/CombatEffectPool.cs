using System.Collections.Generic;
using UnityEngine;

// Only temporary world effects are instantiated here; no UI is created at runtime.
public sealed class CombatEffectPool : MonoBehaviour
{
    static readonly Dictionary<GameObject, Queue<CombatEffectPool>> pools = new();
    GameObject prefab;
    TrailRenderer[] trails;
    ParticleSystem[] particles;
    bool returnRequested, pooled;
    float expires;
    public static int Created { get; private set; }
    public static int Reused { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPools() { pools.Clear(); Created = Reused = 0; }
    void Awake() { trails = GetComponentsInChildren<TrailRenderer>(true); particles = GetComponentsInChildren<ParticleSystem>(true); }
    public static void Prewarm(GameObject source, int count)
    {
        if (!source) return;
        if (!pools.TryGetValue(source, out var pool)) pools[source] = pool = new Queue<CombatEffectPool>();
        // Scene unloading destroys inactive instances but leaves managed queue entries.
        for (int i = pool.Count; i > 0; --i) { var live = pool.Dequeue(); if (live) pool.Enqueue(live); }
        while (pool.Count < count)
        {
            var instance = Instantiate(source);
            var item = instance.GetComponent<CombatEffectPool>() ?? instance.AddComponent<CombatEffectPool>();
            if (item.trails == null) item.Awake();
            item.prefab = source; item.pooled = true; instance.SetActive(false);
            pool.Enqueue(item); Created++;
        }
    }
    public static GameObject Rent(GameObject source, Vector3 position, Quaternion rotation, float lifetime = 0)
    {
        if (!source) return null;
        if (!pools.TryGetValue(source, out var pool)) pools[source] = pool = new Queue<CombatEffectPool>();
        CombatEffectPool item = null;
        while (pool.Count > 0 && !item) item = pool.Dequeue();
        if (!item)
        {
            var instance = Instantiate(source, position, rotation);
            item = instance.GetComponent<CombatEffectPool>() ?? instance.AddComponent<CombatEffectPool>();
            item.prefab = source; Created++;
        }
        else Reused++;
        if (item.trails == null) item.Awake();
        item.pooled = false; item.returnRequested = false;
        item.expires = lifetime > 0 ? Time.time + lifetime : float.PositiveInfinity;
        item.transform.SetParent(null);
        item.transform.SetPositionAndRotation(position, rotation);
        foreach (var trail in item.trails) if (trail) trail.Clear();
        foreach (var particle in item.particles) if (particle) particle.Clear(true);
        item.gameObject.SetActive(true);
        return item.gameObject;
    }
    public static void Release(GameObject instance)
    {
        if (!instance) return;
        var item = instance.GetComponent<CombatEffectPool>();
        if (item && item.prefab) item.returnRequested = true;
        else if (Application.isPlaying) Destroy(instance);
    }
    void LateUpdate()
    {
        if (pooled || (!returnRequested && Time.time < expires)) return;
        pooled = true;
        foreach (var particle in particles) if (particle) particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        gameObject.SetActive(false);
        if (prefab && pools.TryGetValue(prefab, out var pool) && pool.Count < 128) pool.Enqueue(this);
        else Destroy(gameObject);
    }
}
