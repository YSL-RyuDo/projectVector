using System;
using UnityEngine;

// One collision policy for camera rays and swept projectiles. Friendly players
// are transparent, matching the existing projectile/friendly-fire rules.
public static class WeaponShotTrace
{
    static RaycastHit[] rayBuffer = new RaycastHit[128];
    static Collider[] overlapBuffer = new Collider[64];
    static bool Ignore(Collider collider, PlayerIdentity owner, Transform ownerRoot)
    {
        if (collider == null || collider.GetComponentInParent<Bullet>() != null) return true;
        if (ownerRoot != null && collider.transform.IsChildOf(ownerRoot)) return true;
        var player = collider.GetComponentInParent<PlayerIdentity>();
        if (owner != null && player != null && (player.PlayerId == owner.PlayerId || ClientMatchContext.AreTeammates(player,owner))) return true;
        // Authored per-bone hitboxes replace the movement capsule for shooting.
        // Legacy actors/practice targets without HitCollider retain their old behavior.
        return player != null && collider.GetComponent<HitCollider>() == null &&
            player.GetComponentInChildren<HitCollider>() != null;
    }

    public static bool FirstHit(Ray ray, float range, int mask, PlayerIdentity owner, Transform ownerRoot, out RaycastHit hit)
    {
        hit = default;
        if (range <= 0f || ray.direction.sqrMagnitude < 0.000001f) return false;
        Physics.SyncTransforms();
        int count;
        while ((count = Physics.RaycastNonAlloc(ray, rayBuffer, range, mask, QueryTriggerInteraction.Ignore)) == rayBuffer.Length && rayBuffer.Length < 4096)
            Array.Resize(ref rayBuffer, rayBuffer.Length * 2);
        // A full NonAlloc buffer is unordered and may omit the nearest wall.
        var hits = count == rayBuffer.Length ? Physics.RaycastAll(ray, range, mask, QueryTriggerInteraction.Ignore) : rayBuffer;
        if (hits != rayBuffer) count = hits.Length;
        float nearest = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var candidate = hits[i];
            if (Ignore(candidate.collider, owner, ownerRoot)) continue;
            if (candidate.distance >= nearest) continue;
            hit = candidate; nearest = candidate.distance; found = true;
        }
        return found;
    }

    // Raycasts do not report a collider enclosing their origin. Check that case
    // separately so close contacts cannot become shots through the enclosing wall.
    public static Collider EnclosingCollider(Vector3 origin, int mask, PlayerIdentity owner, Transform ownerRoot)
    {
        Collider player = null;
        Physics.SyncTransforms();
        int count;
        while ((count = Physics.OverlapSphereNonAlloc(origin, 0.001f, overlapBuffer, mask, QueryTriggerInteraction.Ignore)) == overlapBuffer.Length && overlapBuffer.Length < 4096)
            Array.Resize(ref overlapBuffer, overlapBuffer.Length * 2);
        var overlaps = count == overlapBuffer.Length ? Physics.OverlapSphere(origin, 0.001f, mask, QueryTriggerInteraction.Ignore) : overlapBuffer;
        if (overlaps != overlapBuffer) count = overlaps.Length;
        for (int i = 0; i < count; i++)
        {
            var collider = overlaps[i];
            if (Ignore(collider, owner, ownerRoot) || (collider.ClosestPoint(origin) - origin).sqrMagnitude > 0.000001f) continue;
            if (collider.GetComponentInParent<PlayerIdentity>() == null) return collider;
            player = collider;
        }
        return player;
    }

    public static byte GetHitZone(Collider collider)
    {
        if (collider == null) return 0;
        var hitbox = collider.GetComponent<HitCollider>();
        if (hitbox != null)
        {
            switch (hitbox.Part)
            {
                case HitPart.Head: return 1;
                case HitPart.Legs: return 2;
                default: return 0;
            }
        }
        string name = collider.name;
        return name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 || name.Contains("머리") ? (byte)1 : (byte)0;
    }

    public static bool IsHead(Collider collider) => GetHitZone(collider) == 1;
}
