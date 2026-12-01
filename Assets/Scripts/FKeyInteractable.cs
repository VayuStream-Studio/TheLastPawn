using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Nearby interaction contract for doors, chests, switches, and pickups.
/// The distance check lives here as well as in the prompt scanner so an
/// interaction cannot be triggered remotely by another script.
/// </summary>
[DisallowMultipleComponent]
public class FKeyInteractable : MonoBehaviour
{
    [Header("Prompt")]
    public string promptText = "Interact";
    [Min(0.5f)] public float interactionRadius = 2.4f;
    [Range(-1f, 1f)] public float minimumFacingDot = -0.1f;
    public bool oneUseOnly;

    [Header("Action")]
    public UnityEvent onInteract;

    private Collider[] cachedColliders;

    public bool HasBeenUsed { get; private set; }
    public bool CanInteract => isActiveAndEnabled && (!oneUseOnly || !HasBeenUsed);

    private void Awake()
    {
        RefreshColliderCache();
    }

    public void RefreshColliderCache()
    {
        cachedColliders = GetComponentsInChildren<Collider>(true);
    }

    /// <summary>Called by the player prompt with the player's root transform.</summary>
    public bool Interact(Transform interactor)
    {
        if (!CanInteract || !IsWithinRange(interactor))
            return false;

        if (oneUseOnly)
            HasBeenUsed = true;

        onInteract?.Invoke();
        return true;
    }

    /// <summary>Compatibility entry point for existing UnityEvents or scripts.</summary>
    public void Interact()
    {
        Interact(FindPlayerTransform());
    }

    public bool IsWithinRange(Transform interactor)
    {
        if (interactor == null)
            return false;

        float allowedDistance = Mathf.Max(0.5f, interactionRadius);
        float closestSqrDistance = float.MaxValue;
        bool foundUsableCollider = false;

        if (cachedColliders == null || cachedColliders.Length == 0)
            cachedColliders = GetComponentsInChildren<Collider>(true);

        for (int i = 0; i < cachedColliders.Length; i++)
        {
            Collider targetCollider = cachedColliders[i];
            if (targetCollider == null || !targetCollider.enabled || !targetCollider.gameObject.activeInHierarchy)
                continue;

            foundUsableCollider = true;
            Vector3 closestPoint = targetCollider.ClosestPoint(interactor.position);
            float sqrDistance = (closestPoint - interactor.position).sqrMagnitude;
            if (sqrDistance < closestSqrDistance)
                closestSqrDistance = sqrDistance;
        }

        // Some purely scripted objects do not have a collider. Use their
        // transform as a safe fallback rather than making them unreachable.
        if (!foundUsableCollider)
            closestSqrDistance = (transform.position - interactor.position).sqrMagnitude;

        return closestSqrDistance <= allowedDistance * allowedDistance;
    }

    private static Transform FindPlayerTransform()
    {
        GameObject player = null;
        try { player = GameObject.FindGameObjectWithTag("Player"); }
        catch (UnityException) { }

        if (player != null)
            return player.transform;

        PlayerHealth health = FindFirstObjectByType<PlayerHealth>();
        return health != null ? health.transform : null;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.72f, 0.12f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}
