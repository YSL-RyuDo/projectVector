using UnityEngine;

// Sample the authored body after the Animator has evaluated, including hidden spectator bodies.
[DefaultExecutionOrder(150)]
public class FootstepManager : MonoBehaviour
{
    [SerializeField] private AudioSource _audioSource;
    [SerializeField] private AudioClip[] _footstepClips;
    [SerializeField] private float _stepInterval = .3f;
    public FootstepSoundBank soundBank;
    float _nextStepTime, distance, airborneSince;
    bool initialized, wasGrounded, moving, crouching;
    float speed;
    int motionFrame = -1;
    Vector3 previous;
    int lastClip = -1, previousClip = -1, lastFoot = -1, contactFoot = -1;
    Collider lastGround;
    FootstepSurfaceKind surface;
    Transform leftFoot, rightFoot;
    Animator bodyAnimator;
    PlayerHP health;
    PlayerMovement movement;
    PlayerCameraController view;
    FootContact leftContact, rightContact;
    readonly RaycastHit[] groundHits = new RaycastHit[32];

    // Hysteresis is measured in metres, so low frame rates and small bone jitter
    // cannot generate a burst of contacts. A foot must descend then begin to lift.
    struct FootContact
    {
        bool ready;
        float previous, low, descent;
        public bool Sample(float height)
        {
            if (!ready) { ready = true; previous = low = height; return false; }
            float delta = height - previous; previous = height;
            if (delta < 0) { descent -= delta; low = Mathf.Min(low, height); return false; }
            if (height - low < .0015f) return false;
            bool contact = descent >= .004f;
            descent = 0; low = height;
            return contact;
        }
    }

    // Unity's custom rolloff uses distance / maxDistance. Reach silence at
    // the range boundary instead of retaining the logarithmic gain forever.
    const float Range = 35f;
    static AnimationCurve falloff;
    static AnimationCurve FootfallCurve()
    {
        if (falloff != null) return falloff;
        falloff = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1 / Range, 1),
            new Keyframe(4 / Range, .56f), new Keyframe(9 / Range, .285f),
            new Keyframe(17 / Range, .12f), new Keyframe(26 / Range, .038f), new Keyframe(1, 0));
        for (int i = 2; i < falloff.length - 1; ++i) falloff.SmoothTangents(i, 0);
        return falloff;
    }

    void Awake()
    {
        if (!_audioSource) _audioSource = GetComponent<AudioSource>();
        if (!soundBank) soundBank = Resources.Load<FootstepSoundBank>("VectorFootsteps");
        if (_audioSource)
        {
            _audioSource.spatialBlend = 1;
            _audioSource.dopplerLevel = 0;
            _audioSource.minDistance = 1;
            _audioSource.maxDistance = Range;
            _audioSource.rolloffMode = AudioRolloffMode.Custom;
            _audioSource.SetCustomCurve(AudioSourceCurveType.CustomRolloff, FootfallCurve());
        }
        health = GetComponent<PlayerHP>();
        movement = GetComponent<PlayerMovement>();
        view = GetComponent<PlayerCameraController>();
        var model = transform.Find("Model");
        bodyAnimator = model ? model.GetComponentInChildren<Animator>(true) : null;
        if (!bodyAnimator) return;
        // Local and spectated bodies hide their renderers. Their foot pose still
        // needs to advance, otherwise a first-person player would become silent.
        bodyAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (bodyAnimator.isHuman && bodyAnimator.avatar && bodyAnimator.avatar.isValid)
        {
            leftFoot = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = bodyAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        if (leftFoot && rightFoot) return;
        foreach (var bone in bodyAnimator.GetComponentsInChildren<Transform>(true))
        {
            if (bone.name.EndsWith("LeftFoot") || bone.name == "FootL" || bone.name == "CH_Foot_L") leftFoot = bone;
            if (bone.name.EndsWith("RightFoot") || bone.name == "FootR" || bone.name == "CH_Foot_R") rightFoot = bone;
        }
    }
    void OnEnable() { initialized = false; distance = 0; _nextStepTime = 0; motionFrame = -1; ResetContacts(); }
    void ResetContacts() { leftContact = default; rightContact = default; lastFoot = -1; }
    bool TracksFeet => bodyAnimator && bodyAnimator.enabled && leftFoot && rightFoot;

    public void UpdateMotion(bool grounded, bool isMoving, bool isCrouching, float planarSpeed)
    {
        motionFrame = Time.frameCount; moving = isMoving; crouching = isCrouching; speed = planarSpeed;
        if (health && health.IsDead) { initialized = false; distance = 0; moving = false; ResetContacts(); return; }
        Vector3 position = transform.position;
        if (!initialized) { initialized = true; previous = position; wasGrounded = grounded; airborneSince = Time.time; }
        float travel = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(previous.x, previous.z));
        previous = position;
        if (travel > 2) { distance = 0; wasGrounded = grounded; moving = false; ResetContacts(); return; }
        if (!grounded && wasGrounded) airborneSince = Time.time;
        if (grounded && !wasGrounded && Time.time - airborneSince > .12f)
        {
            Emit(1.15f, .86f, Time.time); distance = 0; ResetContacts();
        }
        wasGrounded = grounded;
        if (!grounded || !moving || speed < .15f || (health && health.IsDead)) { distance = 0; ResetContacts(); return; }
        distance += travel;
        // Old/tutorial actors with no animated feet retain a distance-based fallback.
        if (!TracksFeet && distance >= (crouching ? .95f : speed > 4 ? 1.65f : 1.25f))
        {
            if (EmitStep(Time.time)) distance = 0;
        }
    }
    void LateUpdate()
    {
        if (motionFrame != Time.frameCount || !wasGrounded || !moving || speed < .15f || (health && health.IsDead)) { ResetContacts(); return; }
        if (!TracksFeet) return;
        SampleContacts(Time.time);
    }
    bool SampleContacts(float now)
    {
        // Subtract the actor position to ignore stairs, network movement and crouch capsule motion.
        float leftHeight = leftFoot.position.y - transform.position.y;
        float rightHeight = rightFoot.position.y - transform.position.y;
        bool left = leftContact.Sample(leftHeight), right = rightContact.Sample(rightHeight);
        // Heel/toe settling in one foot is one step, not two separate impacts.
        int foot = left && lastFoot != 0 ? 0 : right && lastFoot != 1 ? 1 : -1;
        if (foot < 0 || distance < .08f) return false;
        contactFoot = foot;
        bool played = EmitStep(now);
        contactFoot = -1;
        if (!played) return false;
        distance = 0; lastFoot = foot;
        return true;
    }
    bool EmitStep(float now) => Emit(crouching ? .28f : Mathf.Lerp(.55f, .9f, Mathf.InverseLerp(2, 5, speed)),
        crouching ? .92f : Mathf.Lerp(1, 1.04f, Mathf.InverseLerp(2, 5, speed)), now);

    public void PlayFootstep()
    {
        // A legacy animation callback and locomotion must never double-trigger a footfall.
        if ((motionFrame >= 0 && motionFrame >= Time.frameCount - 1) || (health && health.IsDead)) return;
        if (Emit(.7f, 1, Time.time)) _nextStepTime = Time.time + _stepInterval;
    }
    bool Emit(float gain, float pitch, float now)
    {
        if (!_audioSource || now < _nextStepTime) return false;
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
        if (clips == null || clips.Length == 0) return false;
        // In the recorded six-take banks even/odd slots are left/right pairs.
        int stride = contactFoot >= 0 && clips.Length == 6 && soundBank &&
            (clips == soundBank.stone || clips == soundBank.sand) ? 2 : 1;
        int first = stride == 2 ? contactFoot : 0;
        int index = first, options = 0;
        for (int i = first; i < clips.Length; i += stride)
        {
            if (clips.Length > 1 && i == lastClip || clips.Length > 2 && i == previousClip) continue;
            if (Random.Range(0, ++options) == 0) index = i;
        }
        previousClip = lastClip;
        lastClip = index; _audioSource.pitch = pitch * Random.Range(.98f, 1.02f);
        VectorAudio.Route(_audioSource,"FootstepVolume");
        // The listener sits next to their own (or spectated) feet. Keep that
        // feedback below nearby world footsteps without changing spatial range.
        bool firstPerson = (movement && movement.IsMine) || (view && view.IsFirstPersonView);
        _audioSource.PlayOneShot(clips[index], gain * (firstPerson ? .6f : 1f) * Random.Range(.94f, 1.06f));
        _nextStepTime = now + Mathf.Max(.18f, _stepInterval * .65f);
        return true;
    }
}
