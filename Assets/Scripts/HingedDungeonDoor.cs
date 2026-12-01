using System.Collections;
using UnityEngine;

/// <summary>
/// A lightweight, two-sided hinged door. The installer supplies a hinge pivot
/// and a separate leaf mesh so the static doorway and surrounding level stay put.
/// </summary>
[DisallowMultipleComponent]
public sealed class HingedDungeonDoor : MonoBehaviour
{
    [Header("References")]
    public Transform hingePivot;
    public FKeyInteractable interaction;
    public Vector3 localSideAxis = Vector3.forward;
    [Tooltip("Use +1 when the panel width axis is local X, -1 when it is local Z.")]
    public float sideSwingSign = 1f;
    [Min(0.5f)] public float interactionRadius = 1.9f;
    [Range(-1f, 1f)] public float minimumFacingDot = -0.15f;

    [Header("Door Motion")]
    [Range(65f, 125f)] public float openAngle = 105f;
    [Min(0.1f)] public float openDuration = 0.58f;
    [Min(0.1f)] public float closeDuration = 0.46f;

    private Quaternion closedRotation;
    private Quaternion openRotation;
    private bool isOpen;
    private bool isMoving;
    private Coroutine motionRoutine;

    public bool IsOpen => isOpen;
    public bool IsMoving => isMoving;

    private void Awake()
    {
        if (hingePivot == null)
        {
            Transform[] descendants = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < descendants.Length; i++)
                if (descendants[i] != null && descendants[i].name == "Door_Hinge_Pivot") { hingePivot = descendants[i]; break; }
        }
        if (interaction == null) interaction = GetComponent<FKeyInteractable>();
        if (interaction == null) interaction = gameObject.AddComponent<FKeyInteractable>();
        interactionRadius = Mathf.Clamp(interactionRadius, 0.5f, 2.0f);
        EnsureDoorPhysics();
        if (hingePivot != null) closedRotation = hingePivot.localRotation;
        RegisterInteraction();
        RefreshPrompt();
    }

    private void OnEnable()
    {
        if (interaction == null) interaction = GetComponent<FKeyInteractable>();
        RegisterInteraction();
        RefreshPrompt();
    }

    private void OnDisable()
    {
        if (interaction != null && interaction.onInteract != null)
            interaction.onInteract.RemoveListener(HandleInteraction);
        if (motionRoutine != null)
        {
            StopCoroutine(motionRoutine);
            motionRoutine = null;
        }
        isMoving = false;
    }

    private void RegisterInteraction()
    {
        if (interaction == null) return;
        if (interaction.onInteract == null)
            interaction.onInteract = new UnityEngine.Events.UnityEvent();
        interaction.onInteract.RemoveListener(HandleInteraction);
        interaction.onInteract.AddListener(HandleInteraction);
        interaction.oneUseOnly = false;
        interaction.interactionRadius = interactionRadius;
        interaction.minimumFacingDot = minimumFacingDot;
        interaction.promptText = isOpen ? "CLOSE DOOR" : "OPEN DOOR";
        interaction.RefreshColliderCache();
    }

    private void EnsureDoorPhysics()
    {
        if (hingePivot == null) return;
        Rigidbody body = hingePivot.GetComponent<Rigidbody>();
        if (body == null) body = hingePivot.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        bool foundInteractionZone = false;
        bool foundSolidLeaf = false;
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null) continue;
            string n = col.gameObject.name.ToLowerInvariant();
            if (n.Contains("interaction") || n.Contains("trigger") || n.Contains("zone"))
            {
                col.enabled = true;
                col.isTrigger = true;
                foundInteractionZone = true;
            }
            if (n.Contains("door_leaf") || n.Contains("door leaf") || col.transform.IsChildOf(hingePivot))
            {
                // Only the moving panel is forced solid; the separate query
                // volume remains a trigger and the static frame is untouched.
                if (!n.Contains("trigger") && !n.Contains("zone") && !n.Contains("interaction"))
                {
                    col.enabled = true;
                    col.isTrigger = false;
                    foundSolidLeaf = true;
                }
            }
        }

        if (!foundInteractionZone)
        {
            BoxCollider zone = GetComponent<BoxCollider>();
            if (zone == null) zone = gameObject.AddComponent<BoxCollider>();
            zone.center = new Vector3(0f, 1.55f, 0f);
            zone.size = new Vector3(2.8f, 3.4f, 3.1f);
            zone.isTrigger = true;
            zone.enabled = true;
        }
        if (!foundSolidLeaf)
            Debug.LogWarning("Hinged door has no enabled solid leaf collider: " + name, this);
    }

    private void RefreshPrompt()
    {
        if (interaction != null)
        {
            interaction.promptText = isOpen ? "CLOSE DOOR" : "OPEN DOOR";
            interaction.oneUseOnly = false;
            interaction.interactionRadius = interactionRadius;
            interaction.minimumFacingDot = minimumFacingDot;
        }
    }

    private void HandleInteraction()
    {
        if (!isActiveAndEnabled || hingePivot == null || isMoving) return;

        if (isOpen)
        {
            if (motionRoutine != null) StopCoroutine(motionRoutine);
            motionRoutine = StartCoroutine(AnimateDoor(closedRotation, closeDuration, false));
            LastPawnAudioDirector.PlaySfx("DoorClose", transform.position, 0.72f);
            return;
        }

        float side = GetPlayerSide();
        float sideSign = side >= 0f ? 1f : -1f;
        float swingSign = sideSign * Mathf.Sign(sideSwingSign == 0f ? 1f : sideSwingSign);
        openRotation = closedRotation * Quaternion.AngleAxis(openAngle * swingSign, Vector3.up);

        if (motionRoutine != null) StopCoroutine(motionRoutine);
        motionRoutine = StartCoroutine(AnimateDoor(openRotation, openDuration, true));
        LastPawnAudioDirector.PlaySfx("DoorHinge", transform.position, 0.82f);
    }

    private float GetPlayerSide()
    {
        GameObject player = null;
        try { player = GameObject.FindGameObjectWithTag("Player"); }
        catch (UnityException) { }
        if (player == null) return 1f;

        Vector3 localPlayer = transform.InverseTransformPoint(player.transform.position);
        Vector3 axis = localSideAxis.sqrMagnitude > 0.001f ? localSideAxis.normalized : Vector3.forward;
        return Vector3.Dot(localPlayer, axis);
    }

    private IEnumerator AnimateDoor(Quaternion target, float duration, bool opening)
    {
        isMoving = true;
        Quaternion start = hingePivot.localRotation;
        float elapsed = 0f;
        duration = Mathf.Max(0.1f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Smooth ease with a tiny damped settle; no overshoot into the frame.
            float eased = Mathf.SmoothStep(0f, 1f, t);
            hingePivot.localRotation = Quaternion.Slerp(start, target, eased);
            Physics.SyncTransforms();
            yield return null;
        }

        hingePivot.localRotation = target;
        Physics.SyncTransforms();
        isOpen = opening;
        isMoving = false;
        motionRoutine = null;
        RefreshPrompt();
        LastPawnAudioDirector.PlaySfx("DoorLatch", transform.position, 0.35f);
    }
}
