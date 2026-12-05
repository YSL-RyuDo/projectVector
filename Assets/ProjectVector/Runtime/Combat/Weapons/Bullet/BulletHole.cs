using UnityEngine;
public class BulletHole : MonoBehaviour
{
    float expires;
    void OnEnable() => expires = Time.time + 3f;
    void Update() { if (Time.time >= expires) CombatEffectPool.Release(gameObject); }
}
