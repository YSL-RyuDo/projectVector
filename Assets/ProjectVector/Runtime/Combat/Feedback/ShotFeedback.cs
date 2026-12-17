using UnityEngine;

// Pooled world-space feedback. Neither effect owns a collider or performs hit detection.
public sealed class ShotFeedback : MonoBehaviour
{
    const float TraceLife = .125f, SparkLife = .16f;
    [SerializeField] LineRenderer line;
    [SerializeField] AudioClip headImpact;
    static float nextImpact;
    static GameObject sparkPrefab;
    Transform anchor;
    bool critical;
    Vector3 localPoint;
    float lastUpdate;
    Vector3 start;

    public static ShotFeedback BeginTrace(GameObject prefab, Vector3 origin)
    {
        if (!prefab) return null;
        var fx = CombatEffectPool.Rent(prefab, origin, Quaternion.identity).GetComponent<ShotFeedback>();
        fx.start = origin;
        fx.Extend(origin);
        return fx;
    }

    public void Extend(Vector3 end)
    {
        lastUpdate = Time.time;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        // The shader uses the full ribbon for the soft edge around a thin core.
        line.startWidth = .010f;
        line.endWidth = Mathf.Clamp(Vector3.Distance(start, end) * .008f, .018f, .22f);
        SetTraceAge(0f);
    }

    void SetTraceAge(float age)
    {
        // Same alpha at both vertices keeps the shader clock independent of distance.
        line.startColor = line.endColor = new Color(1f, 1f, 1f, 1f - age);
    }

    public static void Spark(Vector3 point, Transform part, bool head = false)
    {
        if (!sparkPrefab) sparkPrefab = Resources.Load<GameObject>("VectorHitSpark");
        if (!sparkPrefab) return;
        var fx = CombatEffectPool.Rent(sparkPrefab, point, Quaternion.identity).GetComponent<ShotFeedback>();
        fx.lastUpdate = Time.time;
        fx.anchor = part;
        fx.critical = head;
        // One short plate accent per volley, including multi-pellet hits.
        if (head && fx.headImpact && Time.unscaledTime >= nextImpact)
        {
            nextImpact = Time.unscaledTime + .085f;
            VectorSpatialSound.Play(fx.headImpact, point, .32f, "EffectsVolume", 10, 80);
        }
        fx.localPoint = part ? part.InverseTransformPoint(point) : point;
        fx.PresentSpark(0);
    }

    void PresentSpark(float age)
    {
        if (anchor && anchor.gameObject.activeInHierarchy)
            transform.position = anchor.TransformPoint(localPoint);
        var camera = Camera.main;
        if (!camera) return;
        transform.rotation = camera.transform.rotation;
        float distance = Vector3.Distance(camera.transform.position, transform.position);
        float size = Mathf.Clamp(distance * .045f, .18f, .75f);
        if (critical)
        {
            transform.rotation *= Quaternion.AngleAxis(45f, Vector3.forward);
            size *= 1.10f + .38f * (1f - Mathf.SmoothStep(0, 1, age * 3f));
        }
        transform.localScale = Vector3.one * (size * (1f - age * age));
    }

    void LateUpdate()
    {
        float age = (Time.time - lastUpdate) / (line ? TraceLife : SparkLife);
        if (age >= 1) { CombatEffectPool.Release(gameObject); return; }
        if (line) SetTraceAge(age);
        else PresentSpark(age);
    }
}
