using UnityEngine;

/// <summary>Small, anatomically limited eye motion for the low-poly humanoid rig.</summary>
[DisallowMultipleComponent]
public sealed class PlayerRigEyeLook : MonoBehaviour
{
    public Transform leftEye;
    public Transform rightEye;
    public Transform viewTarget;
    [Range(1f, 25f)] public float maximumYaw = 12f;
    [Range(1f, 18f)] public float maximumPitch = 8f;
    [Min(1f)] public float smoothSpeed = 12f;
    [Min(1f)] public float lookAheadDistance = 6f;

    private Quaternion leftBase;
    private Quaternion rightBase;
    private bool cached;

    private void Awake()
    {
        CacheEyes();
        if (viewTarget == null && Camera.main != null)
            viewTarget = Camera.main.transform;
    }

    private void LateUpdate()
    {
        if (!cached)
            CacheEyes();
        if (viewTarget == null)
            return;

        Vector3 targetPoint = viewTarget.position + viewTarget.forward * lookAheadDistance;
        ApplyEye(leftEye, leftBase, targetPoint);
        ApplyEye(rightEye, rightBase, targetPoint);
    }

    private void CacheEyes()
    {
        if (leftEye == null) leftEye = FindChild(transform, "Left_Eye");
        if (rightEye == null) rightEye = FindChild(transform, "Right_Eye");
        if (leftEye != null) leftBase = leftEye.localRotation;
        if (rightEye != null) rightBase = rightEye.localRotation;
        cached = leftEye != null || rightEye != null;
    }

    private void ApplyEye(Transform eye, Quaternion baseRotation, Vector3 targetPoint)
    {
        if (eye == null || eye.parent == null)
            return;

        Vector3 localDirection = eye.parent.InverseTransformDirection(targetPoint - eye.position).normalized;
        Vector3 directionInBase = Quaternion.Inverse(baseRotation) * localDirection;
        float yaw = Mathf.Atan2(directionInBase.x, directionInBase.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(directionInBase.y,
            Mathf.Sqrt(directionInBase.x * directionInBase.x + directionInBase.z * directionInBase.z)) * Mathf.Rad2Deg;

        Quaternion offset = Quaternion.Euler(
            Mathf.Clamp(pitch, -maximumPitch, maximumPitch),
            Mathf.Clamp(yaw, -maximumYaw, maximumYaw), 0f);
        Quaternion desired = baseRotation * offset;
        eye.localRotation = Quaternion.Slerp(eye.localRotation, desired,
            1f - Mathf.Exp(-smoothSpeed * Time.deltaTime));
    }

    private static Transform FindChild(Transform root, string childName)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (string.Equals(children[i].name, childName, System.StringComparison.OrdinalIgnoreCase))
                return children[i];
        return null;
    }
}
