using System.Collections.Generic;
using UnityEngine;

// Only the skin follows the contact plane. Keep the network root, animated bones,
// hit colliders, camera and weapon sockets at their authoritative positions.
[DefaultExecutionOrder(1700)]
public sealed class SentinelFootContact : MonoBehaviour
{
    readonly List<(Transform joint, float influence)> offsets = new();
    readonly RaycastHit[] hits = new RaycastHit[12];
    SkinnedMeshRenderer body;
    Transform[] original;
    float maxDrop;

    void Awake()
    {
        var model = transform.Find("Model");
        if (!model || !TryGetComponent(out CharacterController capsule)) return;
        maxDrop = Mathf.Max(0, capsule.skinWidth + capsule.height*.5f - capsule.center.y);
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (skin.name == "SM_Centinel") { body = skin; break; }
        if (!body || maxDrop <= 0) return;
        original = body.bones;
        var visual = (Transform[])original.Clone();
        for (int i=0; i<original.Length; i++)
        {
            var bone = original[i];
            if (!bone) continue;
            var name = bone.name;
            bool ankle = name.EndsWith("Foot") || name.Contains("Toe");
            if (!ankle && !name.EndsWith("LeftLeg") && !name.EndsWith("RightLeg")) continue;
            var joint = new GameObject("SoleAnchor").transform;
            joint.SetParent(bone,false);
            visual[i] = joint;
            offsets.Add((joint,ankle ? 1f : .45f));
        }
        body.bones = visual;
    }

    void LateUpdate()
    {
        if (!body || !body.enabled || !body.gameObject.activeInHierarchy || offsets.Count == 0) return;
        // Use the same plane for both feet so a walk cycle retains its lifted foot.
        // Fade out past the controller skin margin during jumps and at ledges.
        const float start = .16f;
        int count = Physics.RaycastNonAlloc(transform.position + Vector3.up*start,Vector3.down,
            hits,start + maxDrop + .055f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        float gap = float.PositiveInfinity;
        for (int i=0; i<count; i++)
            if (hits[i].normal.y > .65f && !hits[i].collider.transform.IsChildOf(transform))
                gap = Mathf.Min(gap,hits[i].distance-start);
        float drop = Mathf.Clamp(gap-.003f,0,maxDrop) * (1-Mathf.InverseLerp(maxDrop,maxDrop+.055f,gap));
        SetDrop(drop);
    }

    void SetDrop(float drop)
    {
        foreach (var (joint,influence) in offsets)
            if (joint) joint.localPosition = joint.parent.InverseTransformVector(Vector3.down*(drop*influence));
    }

    void OnDisable() => SetDrop(0);

    void OnDestroy()
    {
        if (body && original != null) body.bones = original;
        foreach (var (joint,_) in offsets)
            if (joint && Application.isPlaying) Destroy(joint.gameObject);
    }
}
