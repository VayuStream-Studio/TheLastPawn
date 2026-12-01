using UnityEngine;

/// <summary>
/// Adds a short luminous trail only while the attached weapon is moving quickly.
/// Attach to the existing dagger pivot or Rook sword transform; meshes stay untouched.
/// </summary>
[DisallowMultipleComponent]
public class AdaptiveWeaponTrail : MonoBehaviour
{
    public Color trailColor = new Color(0.68f, 0.82f, 1f, 0.85f);
    [Min(0.05f)] public float trailLifetime = 0.18f;
    [Min(0.01f)] public float trailWidth = 0.12f;
    [Min(10f)] public float rotationThreshold = 115f;

    private TrailRenderer trail;
    private Quaternion previousRotation;
    private Vector3 previousPosition;
    private float emittingUntil;
    private Material trailMaterial;

    private void Awake()
    {
        previousRotation = transform.rotation;
        previousPosition = transform.position;
        CreateTrail();
    }

    private void LateUpdate()
    {
        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        float angularSpeed = Quaternion.Angle(previousRotation, transform.rotation) / deltaTime;
        float linearSpeed = Vector3.Distance(previousPosition, transform.position) / deltaTime;

        if (angularSpeed >= rotationThreshold || linearSpeed >= 4f)
            emittingUntil = Time.time + 0.09f;

        if (trail != null)
            trail.emitting = Time.time <= emittingUntil;

        previousRotation = transform.rotation;
        previousPosition = transform.position;
    }

    private void CreateTrail()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return;

        trailMaterial = new Material(shader);
        if (trailMaterial.HasProperty("_BaseColor"))
            trailMaterial.SetColor("_BaseColor", trailColor);
        if (trailMaterial.HasProperty("_Color"))
            trailMaterial.SetColor("_Color", trailColor);

        GameObject trailObject = new GameObject("Weapon Motion Trail");
        trailObject.transform.SetParent(transform, false);
        trail = trailObject.AddComponent<TrailRenderer>();
        trail.time = trailLifetime;
        trail.startWidth = trailWidth;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.06f;
        trail.numCornerVertices = 4;
        trail.numCapVertices = 4;
        trail.material = trailMaterial;
        trail.startColor = trailColor;
        trail.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, 0f);
        trail.emitting = false;
    }

    private void OnDestroy()
    {
        if (trailMaterial != null)
            Destroy(trailMaterial);
    }
}
