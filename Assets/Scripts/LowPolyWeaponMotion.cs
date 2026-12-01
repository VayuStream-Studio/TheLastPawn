using UnityEngine;

/// <summary>
/// Adds lightweight inertial follow-through and a short blade trail to an existing
/// animated weapon pivot. It never moves the gameplay pivot or changes hit detection.
/// </summary>
[DisallowMultipleComponent]
public sealed class LowPolyWeaponMotion : MonoBehaviour
{
    [Header("Generated visual references")]
    public Transform visualRoot;
    public TrailRenderer slashTrail;

    [Header("Secondary motion")]
    [Range(0f, 0.5f)] public float inertia = 0.16f;
    [Range(1f, 30f)] public float springSmoothTime = 0.075f;
    [Range(0f, 35f)] public float maximumLagDegrees = 14f;
    [Range(0f, 4f)] public float idleSwayDegrees = 0.65f;
    [Range(0f, 5f)] public float idleSwaySpeed = 1.65f;

    [Header("Trail response")]
    [Range(90f, 1200f)] public float trailAngularThreshold = 300f;
    [Range(0.02f, 0.5f)] public float trailHoldSeconds = 0.16f;

    private Quaternion previousRootLocalRotation;
    private Quaternion baseVisualLocalRotation;
    private Vector3 baseVisualLocalPosition;
    private Vector3 lagEuler;
    private Vector3 lagVelocity;
    private float previousAngularSpeed;
    private float trailTimer;
    private float impactPulse;
    private bool cached;
    private bool skipFirstMotionFrame = true;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        previousRootLocalRotation = transform.localRotation;
        skipFirstMotionFrame = true;
    }

    private void OnDisable()
    {
        if (slashTrail != null)
            slashTrail.emitting = false;
    }

    private void CacheReferences()
    {
        if (visualRoot != null)
        {
            baseVisualLocalRotation = visualRoot.localRotation;
            baseVisualLocalPosition = visualRoot.localPosition;
            cached = true;
        }
        previousRootLocalRotation = transform.localRotation;
    }

    private void LateUpdate()
    {
        if (visualRoot == null)
            return;

        if (!cached)
            CacheReferences();

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Quaternion currentRootRotation = transform.localRotation;
        if (skipFirstMotionFrame)
        {
            // Other gameplay components may set their resting pose in Start().
            // Ignore that initialization delta so the trail does not flash at spawn.
            previousRootLocalRotation = currentRootRotation;
            skipFirstMotionFrame = false;
            return;
        }
        Quaternion delta = currentRootRotation * Quaternion.Inverse(previousRootLocalRotation);

        delta.ToAngleAxis(out float deltaAngle, out Vector3 deltaAxis);
        if (deltaAngle > 180f)
            deltaAngle -= 360f;

        float angularSpeed = Mathf.Abs(deltaAngle) / dt;
        Vector3 targetLag = Vector3.zero;
        if (deltaAxis.sqrMagnitude > 0.0001f && angularSpeed > 2f)
        {
            targetLag = -deltaAxis.normalized * (deltaAngle * inertia * 3f);
            targetLag = Vector3.ClampMagnitude(targetLag, maximumLagDegrees);
        }

        lagEuler = Vector3.SmoothDamp(
            lagEuler,
            targetLag,
            ref lagVelocity,
            Mathf.Max(0.01f, springSmoothTime),
            maximumLagDegrees * 8f,
            dt);

        // A small, slow rest sway keeps the weapon from looking rigid when idle.
        float idleWeight = Mathf.Clamp01(1f - angularSpeed / Mathf.Max(1f, trailAngularThreshold));
        float phase = Time.time * idleSwaySpeed;
        Vector3 idleEuler = new Vector3(
            Mathf.Sin(phase) * idleSwayDegrees,
            Mathf.Sin(phase * 0.73f) * idleSwayDegrees * 0.35f,
            Mathf.Sin(phase * 1.17f) * idleSwayDegrees * 0.7f) * idleWeight;

        // A very short compression pulse when a fast swing abruptly decelerates.
        if (previousAngularSpeed > trailAngularThreshold && angularSpeed < previousAngularSpeed * 0.42f)
            impactPulse = 1f;
        impactPulse = Mathf.MoveTowards(impactPulse, 0f, dt * 8f);

        visualRoot.localRotation = baseVisualLocalRotation * Quaternion.Euler(lagEuler + idleEuler);
        visualRoot.localPosition = baseVisualLocalPosition + Vector3.down * (impactPulse * 0.012f);

        if (angularSpeed >= trailAngularThreshold)
            trailTimer = trailHoldSeconds;
        else
            trailTimer = Mathf.Max(0f, trailTimer - dt);

        if (slashTrail != null)
            slashTrail.emitting = trailTimer > 0f;

        previousRootLocalRotation = currentRootRotation;
        previousAngularSpeed = angularSpeed;
    }

    /// <summary>Optional hook for future animation events; safe to call from a swing event.</summary>
    public void PlaySwing()
    {
        trailTimer = trailHoldSeconds;
        impactPulse = Mathf.Max(impactPulse, 0.35f);
        if (slashTrail != null)
            slashTrail.emitting = true;
    }

    /// <summary>Optional hook for a confirmed hit or impact animation event.</summary>
    public void PlayImpact()
    {
        impactPulse = 1f;
        trailTimer = Mathf.Max(trailTimer, trailHoldSeconds * 0.65f);
    }
}
