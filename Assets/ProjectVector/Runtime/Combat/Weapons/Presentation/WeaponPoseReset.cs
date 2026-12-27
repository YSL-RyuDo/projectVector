using UnityEngine;

// Restore prior to input, hit tests, Animator evaluation and skill poses.
[DefaultExecutionOrder(-31000)]
public sealed class WeaponPoseReset : MonoBehaviour
{
    WeaponPerformance performance;
    void Awake() => performance = GetComponent<WeaponPerformance>();
    void Update() { if (performance) performance.Restore(); }
}
