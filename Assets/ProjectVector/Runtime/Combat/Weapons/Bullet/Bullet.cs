using System;
using UnityEngine;

public class Bullet : MonoBehaviour
{
    [SerializeField] private GameObject bulletHolePrefab;
    [SerializeField] private GameObject tracePrefab;
    private ShotFeedback trace;
    private PlayerIdentity ownerIdentity;
    private float remainingDistance, bulletSpeed;
    private Vector3 direction;
    private bool canSendHit, finished, visualOnly, visualSurface;
    private Vector3 visualTarget, visualNormal;
    private Transform movingSurface;
    private Vector3 localPoint,localNormal;
    static Transform TrainSurface(Collider hit) =>
        hit && hit.GetComponentInParent<PayloadTrainController>() ? hit.transform : null;
    private int hitMask = ~0;
    private uint shotId;
    private byte pelletIndex;
    private Func<RaycastHit, bool> deviceImpact;
    private int practiceDamage, practiceShot, practiceGeneration;
    private int practiceWeaponId = -1;
    private Vector3 damageOrigin;
    Collider[] physicalColliders;
    Rigidbody body;
    void Awake() { physicalColliders = GetComponentsInChildren<Collider>(true); body = GetComponent<Rigidbody>(); }
    void ResetShot()
    {
        enabled = true; finished = false;
        movingSurface = null;
        LastImpactCollider = null; LastImpactPoint = default;
        ownerIdentity = null; deviceImpact = null;
        practiceDamage = 0; practiceShot = practiceGeneration = 0; practiceWeaponId = -1;
    }

    public Collider LastImpactCollider { get; private set; }
    public Vector3 LastImpactPoint { get; private set; }
    public bool HasFinished => finished;

    public void Init(PlayerIdentity owner, float range, float speed, Vector3 dir, bool sendHitFromThisBullet,
        int mask = ~0, uint shot = 0, byte pellet = 0, Func<RaycastHit, bool> onDeviceImpact = null, Vector3? firedOrigin = null)
    {
        ResetShot();
        ownerIdentity = owner;
        damageOrigin = firedOrigin ?? transform.position;
        trace = ShotFeedback.BeginTrace(tracePrefab, damageOrigin);
        remainingDistance = Mathf.Max(0f, range);
        bulletSpeed = Mathf.Max(0f, speed);
        direction = dir.normalized;
        canSendHit = sendHitFromThisBullet;
        hitMask = mask; shotId = shot; pelletIndex = pellet; deviceImpact = onDeviceImpact;
        finished = false; visualOnly = false;
        var practice = PracticePlayerContext.For(owner);
        if (practice != null)
        {
            var weapon = practice.GetComponent<PlayerItem>()?.GetCurrentWeapon()?.Data;
            practiceDamage = practice.range.loadout?.DamageFor(weapon) ?? weapon?.damage ?? 0;
            practiceWeaponId = weapon != null ? weapon.weaponId : -1;
            practiceShot = practice.GetComponent<PracticeWeaponInput>()?.Fired ?? -1;
            practiceGeneration = practice.range.spawner.Generation;
        }
        DisablePhysicalContact();
    }

    public void InitVisual(Vector3 target, Vector3 normal, bool surface, float speed, Collider hit = null)
    {
        ResetShot();
        visualOnly = true; finished = false; canSendHit = false;
        trace = ShotFeedback.BeginTrace(tracePrefab, transform.position);
        movingSurface = surface ? TrainSurface(hit) : null;
        if (movingSurface)
        {
            localPoint = movingSurface.InverseTransformPoint(target);
            localNormal = movingSurface.InverseTransformDirection(normal);
        }
        visualTarget = target; visualNormal = normal; visualSurface = surface;
        bulletSpeed = Mathf.Max(1f, speed);
        DisablePhysicalContact();
    }

    private void DisablePhysicalContact()
    {
        // A sphere/CCD collision can hit a corner the aim ray missed. The swept
        // ray owns impact; this object is only its presentation, never a second hit.
        if (physicalColliders == null) Awake();
        foreach (var collider in physicalColliders) if (collider) collider.enabled = false;
        if (body != null)
        {
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.useGravity = false;
        }
    }

    private void FixedUpdate() => Advance(Time.fixedDeltaTime);

    public void Advance(float deltaTime)
    {
        if (finished || deltaTime <= 0f) return;
        if (visualOnly)
        {
            transform.position = Vector3.MoveTowards(transform.position, visualTarget, bulletSpeed * deltaTime);
            if (trace) trace.Extend(transform.position);
            if ((transform.position - visualTarget).sqrMagnitude < 0.000001f)
            {
                if (movingSurface)
                    SpawnBulletHole(movingSurface.TransformPoint(localPoint), movingSurface.TransformDirection(localNormal), movingSurface);
                else if (visualSurface) SpawnBulletHole(visualTarget, visualNormal, null);
                Finish();
            }
            return;
        }
        Vector3 origin = transform.position;
        Transform root = ownerIdentity != null ? ownerIdentity.transform : null;
        var enclosing = WeaponShotTrace.EnclosingCollider(origin, hitMask, ownerIdentity, root);
        if (enclosing != null) { ResolveImpact(enclosing, origin, -direction, null); return; }
        float distance = Mathf.Min(remainingDistance, bulletSpeed * deltaTime);
        if (WeaponShotTrace.FirstHit(new Ray(origin, direction), distance, hitMask, ownerIdentity, root, out var hit))
        {
            transform.position = hit.point;
            ResolveImpact(hit.collider, hit.point, hit.normal, hit);
            return;
        }
        transform.position = origin + direction * distance;
        remainingDistance -= distance;
        if (trace) trace.Extend(transform.position);
        if (remainingDistance <= 0f || bulletSpeed <= 0f) Finish();
    }

    private void ResolveImpact(Collider collider, Vector3 point, Vector3 normal, RaycastHit? rayHit)
    {
        if (finished) return;
        LastImpactCollider = collider; LastImpactPoint = point;
        if (trace) trace.Extend(point);
        // Set terminal state BEFORE callbacks, preventing repeated contact damage.
        Finish();
        if (PracticePlayerContext.For(ownerIdentity) != null && collider.TryGetComponent<PracticeTargetZone>(out var target))
        {
            if (canSendHit) target.Hit(WeaponDamage.Calculate(practiceWeaponId, practiceDamage,
                WeaponDamage.Distance(damageOrigin, point), target.isHead ? 1 : target.isLegs ? 2 : 0), practiceShot, practiceGeneration, point);
            return;
        }
        if (canSendHit && rayHit.HasValue && deviceImpact != null && deviceImpact(rayHit.Value)) return;
        var player = collider.GetComponentInParent<PlayerIdentity>();
        if (player != null)
        {
            var hp = player.GetComponentInChildren<PlayerHP>(true);
            if (hp != null && hp.IsDead) return;
            if (canSendHit && ownerIdentity != null && player.PlayerId != ownerIdentity.PlayerId &&
                !ClientMatchContext.AreTeammates(player,ownerIdentity) && NetworkManager.Instance != null)
            {
                NetworkManager.Instance.SendTrackedHit(player.PlayerId, WeaponShotTrace.GetHitZone(collider), shotId, pelletIndex, point, player.GetComponent<PlayerMovement>()?.RenderedSampleTime ?? 0, collider.transform);
            }
            return;
        }
        SpawnBulletHole(point, normal, TrainSurface(collider));
    }

    private void Finish()
    {
        finished = true;
        enabled = false;
        if (Application.isPlaying) CombatEffectPool.Release(gameObject);
    }

    private void SpawnBulletHole(Vector3 point, Vector3 normal, Transform surface)
    {
        if (bulletHolePrefab == null || normal.sqrMagnitude < 0.01f) return;
        var hole = CombatEffectPool.Rent(bulletHolePrefab, point + normal * 0.006f,
            Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 180f, 0f), 3f);
        hole.transform.SetParent(surface, true);
    }
}
