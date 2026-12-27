using UnityEngine;

// Authored on the existing arm renderer. Keep the original mesh for other animation sets.
public sealed class RifleHandRig : MonoBehaviour
{
    [SerializeField] Mesh weighted;
    [SerializeField] Transform[] digits;
    [SerializeField] bool sentinel;
    SkinnedMeshRenderer skin;
    Mesh original;
    Transform[] legacy, extended;
    bool engaged;
    Quaternion basis;

    public void Initialize()
    {
        if (!skin)
        {
            skin = GetComponent<SkinnedMeshRenderer>();
            original = skin.sharedMesh;
            legacy = skin.bones;
            extended = new Transform[legacy.Length + digits.Length];
            legacy.CopyTo(extended, 0);
            digits.CopyTo(extended, legacy.Length);
            basis = Quaternion.AngleAxis(sentinel ? -40.54f : 0, Vector3.right);
        }
    }

    public void Engage()
    {
        if (skin.sharedMesh == original)
        {
            skin.bones = extended;
            skin.sharedMesh = weighted;
        }
        engaged = true;
    }

    public void Release()
    {
        if (!engaged || !skin || skin.sharedMesh != weighted)
            return;
        skin.sharedMesh = original;
        skin.bones = legacy;
        ResetDigits();
        engaged = false;
    }

    public void ResetDigits()
    {
        foreach (var digit in digits)
            digit.localRotation = Quaternion.identity;
    }

    // Centre of the closed middle and ring fingers, not the wrist pivot.
    public Vector3 GripCenter => (digits[21].position + digits[23].position
        + digits[24].position + digits[26].position)*.25f;

    public Quaternion Palm(Vector3 fingers, Vector3 normal) =>
        Quaternion.LookRotation(Vector3.ProjectOnPlane(normal, fingers), fingers) * Quaternion.Inverse(basis);

    public Quaternion LimitWrist(Quaternion goal, Vector3 forearm)
    {
        Vector3 fingers = goal * (basis * Vector3.up);
        var limit = Vector3.RotateTowards(forearm.normalized, fingers, 58 * Mathf.Deg2Rad, 0);
        return Quaternion.FromToRotation(fingers, limit) * goal;
    }

    // Each chain starts at its own knuckle. Thumb opposition precedes the finger curl.
    public void Curl(bool left, float close, float trigger, bool closedFist = false)
    {
        int first = left ? 0 : 15;
        if (sentinel && digits.Length == 34)
        {
            // The two sleeve cords were weighted to the old index chain.
            // Let them hang away from the rifle as the wrist turns.
            for (int i = left ? 30 : 32; i < (left ? 32 : 34); i++)
            {
                Transform cord = digits[i];
                var down = Vector3.down + (left ? -.22f : .22f) * transform.root.right;
                cord.localRotation = Quaternion.FromToRotation(Vector3.up, cord.parent.InverseTransformDirection(down));
            }
        }
        float mirror = left ? 1 : -1;
        for (int i = 0; i < 5; i++)
        {
            int k = first + i * 3;
            if (i == 0)
            {
                digits[k].localRotation = Quaternion.AngleAxis(-mirror * close * 36, basis * Vector3.up)
                    * Quaternion.AngleAxis(mirror * close * 19, basis * Vector3.forward);
                digits[k + 1].localRotation = Quaternion.AngleAxis(26 * close, basis * Vector3.right);
                digits[k + 2].localRotation = Quaternion.AngleAxis(22 * close, basis * Vector3.right);
                continue;
            }
            bool index = !left && i == 1 && !closedFist;
            float amount = index ? .24f + .26f * trigger : close;
            var axis = basis * Vector3.right;
            digits[k].localRotation = Quaternion.AngleAxis(mirror * (i - 2) * 3 * close, basis * Vector3.forward)
                * Quaternion.AngleAxis((left ? 38 + i * 3 : 24 + i * 3) * amount, axis);
            digits[k + 1].localRotation = Quaternion.AngleAxis((left ? 57 + i * 3 : 68 + i * 3) * amount, axis);
            digits[k + 2].localRotation = Quaternion.AngleAxis((30 + i * 2) * amount, axis);
        }
    }
}
