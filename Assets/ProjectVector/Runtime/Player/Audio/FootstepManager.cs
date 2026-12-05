using UnityEngine;

public class FootstepManager : MonoBehaviour
{
    [SerializeField] private AudioSource _audioSource;
    [SerializeField] private AudioClip[] _footstepClips;
    [SerializeField] private float _stepInterval = .3f;
    public FootstepSoundBank soundBank;
    float _nextStepTime, distance, airborneSince;
    bool initialized, wasGrounded;
    Vector3 previous;
    int lastClip = -1;
    Collider lastGround;
    FootstepSurfaceKind surface;
    readonly RaycastHit[] groundHits = new RaycastHit[32];
    void Awake()
    {
        if (!_audioSource) _audioSource = GetComponent<AudioSource>();
        if (!soundBank) soundBank = Resources.Load<FootstepSoundBank>("VectorFootsteps");
        if (_audioSource) { _audioSource.spatialBlend = 1; _audioSource.dopplerLevel = 0; _audioSource.minDistance = 1; _audioSource.maxDistance = 35; }
    }
    void OnEnable() { initialized = false; distance = 0; _nextStepTime = 0; }
    public void UpdateMotion(bool grounded, bool moving, bool crouching, float speed)
    {
        Vector3 position = transform.position;
        if (!initialized) { initialized = true; previous = position; wasGrounded = grounded; airborneSince = Time.time; }
        float travel = Vector2.Distance(new Vector2(position.x,position.z),new Vector2(previous.x,previous.z));
        previous = position;
        if (travel > 2) { distance = 0; wasGrounded = grounded; return; }
        if (!grounded && wasGrounded) airborneSince = Time.time;
        if (grounded && !wasGrounded && Time.time-airborneSince > .12f) Emit(1.15f, .86f);
        wasGrounded = grounded;
        if (!grounded || !moving || speed < .15f) { distance = 0; return; }
        distance += travel;
        float stride = crouching ? .95f : speed > 4 ? 1.65f : 1.25f;
        if (distance >= stride)
        {
            distance %= stride;
            Emit(crouching ? .28f : speed > 4 ? .9f : .55f, crouching ? .92f : speed > 4 ? 1.04f : 1f);
        }
    }
    // Legacy animation/skill callers retain their existing cadence.
    public void PlayFootstep()
    {
        if (Time.time < _nextStepTime) return;
        Emit(.7f,1); _nextStepTime = Time.time + _stepInterval;
    }
    void Emit(float gain, float pitch)
    {
        if (!_audioSource) return;
        int count = Physics.RaycastNonAlloc(transform.position + Vector3.up * .5f, Vector3.down, groundHits, 2f, ~0, QueryTriggerInteraction.Ignore);
        Collider ground = null; float nearest = float.PositiveInfinity;
        for (int i=0;i<count;i++)
        {
            var hit=groundHits[i];
            if (!hit.collider || hit.collider.GetComponentInParent<PlayerIdentity>() || hit.distance>=nearest) continue;
            ground=hit.collider;nearest=hit.distance;
        }
        if (ground && ground != lastGround)
        {
            lastGround = ground;
            var authored = ground.GetComponentInParent<FootstepSurface>();
            var renderer = ground.GetComponent<Renderer>();
            surface = authored ? authored.kind : FootstepSoundBank.Classify(ground.sharedMaterial ? ground.sharedMaterial.name : renderer && renderer.sharedMaterial ? renderer.sharedMaterial.name : ground.name);
        }
        var clips = soundBank ? soundBank.Clips(surface) : null;
        if (clips == null || clips.Length == 0) clips = _footstepClips;
        if (clips == null || clips.Length == 0) return;
        int index = Random.Range(0, clips.Length);
        if (clips.Length > 1 && index == lastClip) index = (index + 1) % clips.Length;
        lastClip = index; _audioSource.pitch = pitch;
        VectorAudio.Route(_audioSource,"FootstepVolume");
        _audioSource.PlayOneShot(clips[index], gain);
    }
}
