using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// First-person melee controller with a swept blade test and a short forward
/// attack volume. It filters the Player's own colliders, checks line of sight,
/// and damages each Rook at most once per swing.
/// </summary>
[DisallowMultipleComponent]
public class PlayerSword : MonoBehaviour
{
    [Header("Weapon References")]
    public Transform swordPivot;
    public Transform attackOrigin;

    [Header("Attack Settings")]
    [Min(0.5f)] public float attackRange = 3.6f;
    [Min(1)] public int attackDamage = 1;
    [Min(0.05f)] public float attackCooldown = 0.55f;
    public LayerMask hitLayers = ~0;

    [Header("Swing Animation")]
    public Vector3 restRotation = new Vector3(10f, -15f, 0f);
    public Vector3 windupRotation = new Vector3(-22f, -34f, -16f);
    public Vector3 swingRotation = new Vector3(65f, -45f, 25f);
    public Vector3 followThroughRotation = new Vector3(26f, -58f, 34f);
    [Min(0.18f)] public float swingDuration = 0.34f;
    [Min(0.03f)] public float recoveryDuration = 0.12f;

    [Header("Swept Hitbox")]
    [Min(0.1f)] public float sweepHitRadius = 0.46f;
    [Min(0.1f)] public float forwardHitRadius = 0.78f;
    [Range(0.1f, 0.95f)] public float forwardHitCenterFraction = 0.72f;
    public Vector3 bladeBaseLocal = new Vector3(0f, -0.08f, 0f);
    public Vector3 bladeTipLocal = new Vector3(0f, 0.62f, 0f);
    public bool showHitboxDebug;

    private bool isSwinging;
    private float nextAttackTime;
    private readonly HashSet<int> hitBossIds = new HashSet<int>();
    private Vector3 previousForwardCenter;
    private Vector3 previousBladeBase;
    private Vector3 previousBladeTip;
    private bool hasPreviousSample;
    private Transform playerRoot;
    private LastPawnInventoryModel inventoryModel;
    private Transform mainHandUtilityVisual;
    private Transform offHandVisual;
    private string mainHandVisualItemId;
    private string offHandVisualItemId;

    public string ActiveEquippedItemId => inventoryModel != null ? inventoryModel.MainHandItemId : "light_sword";

    private void Awake()
    {
        playerRoot = transform.root;
        ResolveReferences();
    }

    private void OnEnable()
    {
        AttachInventoryModel();
        RefreshEquippedVisual();
    }

    private void OnDestroy()
    {
        if (inventoryModel != null) inventoryModel.Changed -= OnInventoryChanged;
        if (mainHandUtilityVisual != null) Destroy(mainHandUtilityVisual.gameObject);
        if (offHandVisual != null) Destroy(offHandVisual.gameObject);
    }

    private void Start()
    {
        ResolveReferences();
        AttachInventoryModel();
        RefreshEquippedVisual();
        if (swordPivot != null && swordPivot.gameObject.activeSelf)
            swordPivot.localRotation = Quaternion.Euler(restRotation);
    }

    private void AttachInventoryModel()
    {
        LastPawnInventoryModel next = LastPawnInventoryModel.GetOrCreateForPlayer();
        if (next != inventoryModel)
        {
            if (inventoryModel != null) inventoryModel.Changed -= OnInventoryChanged;
            inventoryModel = next;
        }
        if (inventoryModel != null)
        {
            inventoryModel.Changed -= OnInventoryChanged;
            inventoryModel.Changed += OnInventoryChanged;
        }
    }

    private void OnInventoryChanged()
    {
        RefreshEquippedVisual();
    }

    private void RefreshEquippedVisual()
    {
        string mainId = inventoryModel != null ? inventoryModel.MainHandItemId : "light_sword";
        string offId = inventoryModel != null ? inventoryModel.ActiveOffHandItemId : null;
        bool swordInMainHand = mainId == "light_sword";

        if (swordPivot != null && swordPivot.gameObject.activeSelf != swordInMainHand)
            swordPivot.gameObject.SetActive(swordInMainHand);

        Transform cameraRoot = attackOrigin != null ? attackOrigin : (Camera.main != null ? Camera.main.transform : null);
        if (cameraRoot == null) cameraRoot = transform;

        if (!string.IsNullOrEmpty(mainId) && !swordInMainHand)
        {
            if (mainHandUtilityVisual == null || mainHandVisualItemId != mainId)
            {
                if (mainHandUtilityVisual != null) Destroy(mainHandUtilityVisual.gameObject);
                mainHandUtilityVisual = CreateHandItemVisual(cameraRoot, mainId, false);
                mainHandVisualItemId = mainId;
            }
            if (mainHandUtilityVisual != null) mainHandUtilityVisual.gameObject.SetActive(true);
        }
        else if (mainHandUtilityVisual != null)
        {
            mainHandUtilityVisual.gameObject.SetActive(false);
        }

        if (!string.IsNullOrEmpty(offId))
        {
            if (offHandVisual == null || offHandVisualItemId != offId)
            {
                if (offHandVisual != null) Destroy(offHandVisual.gameObject);
                offHandVisual = CreateHandItemVisual(cameraRoot, offId, true);
                offHandVisualItemId = offId;
            }
            if (offHandVisual != null) offHandVisual.gameObject.SetActive(true);
        }
        else if (offHandVisual != null)
        {
            offHandVisual.gameObject.SetActive(false);
        }
    }

    private Transform CreateHandItemVisual(Transform cameraRoot, string itemId, bool offHand)
    {
        GameObject root = new GameObject(offHand ? "Off Hand Item Visual" : "Main Hand Item Visual");
        root.transform.SetParent(cameraRoot, false);
        root.transform.localPosition = offHand ? new Vector3(-0.30f, -0.28f, 0.53f) : new Vector3(0.31f, -0.28f, 0.53f);
        root.transform.localRotation = offHand ? Quaternion.Euler(12f, -8f, -16f) : Quaternion.Euler(8f, 12f, 10f);

        Color itemColor = GetHandItemColor(itemId);
        if (itemId == "health_tonic" || itemId == "stamina_flask")
        {
            CreateHandPrimitive(root.transform, PrimitiveType.Cylinder, "Vial Body", new Vector3(0f, 0f, 0f),
                new Vector3(0.062f, 0.105f, 0.062f), Quaternion.identity, itemColor);
            CreateHandPrimitive(root.transform, PrimitiveType.Cube, "Vial Neck", new Vector3(0f, 0.108f, 0f),
                new Vector3(0.045f, 0.035f, 0.045f), Quaternion.identity, new Color(0.72f, 0.68f, 0.51f, 1f));
            CreateHandPrimitive(root.transform, PrimitiveType.Cube, "Vial Stopper", new Vector3(0f, 0.137f, 0f),
                new Vector3(0.052f, 0.025f, 0.052f), Quaternion.identity, new Color(0.22f, 0.16f, 0.10f, 1f));
        }
        else if (itemId == "iron_shield")
        {
            CreateHandPrimitive(root.transform, PrimitiveType.Cube, "Shield Face", Vector3.zero,
                new Vector3(0.16f, 0.21f, 0.045f), Quaternion.Euler(0f, 0f, 12f), itemColor);
            CreateHandPrimitive(root.transform, PrimitiveType.Sphere, "Shield Boss", new Vector3(0f, 0f, -0.027f),
                new Vector3(0.055f, 0.055f, 0.025f), Quaternion.identity, new Color(0.75f, 0.62f, 0.35f, 1f));
        }
        else if (itemId == "light_sword")
        {
            CreateHandPrimitive(root.transform, PrimitiveType.Cylinder, "Relic Grip", new Vector3(0f, -0.02f, 0f),
                new Vector3(0.025f, 0.07f, 0.025f), Quaternion.identity, new Color(0.26f, 0.20f, 0.15f, 1f));
            CreateHandPrimitive(root.transform, PrimitiveType.Cube, "Relic Blade", new Vector3(0f, 0.15f, 0f),
                new Vector3(0.035f, 0.18f, 0.018f), Quaternion.identity, new Color(0.48f, 0.84f, 1f, 1f));
        }
        else
        {
            CreateHandPrimitive(root.transform, PrimitiveType.Sphere, "Utility Relic", Vector3.zero,
                new Vector3(0.105f, 0.105f, 0.105f), Quaternion.identity, itemColor);
        }
        return root.transform;
    }

    private static void CreateHandPrimitive(Transform parent, PrimitiveType type, string objectName,
        Vector3 localPosition, Vector3 localScale, Quaternion localRotation, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = objectName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        part.transform.localRotation = localRotation;
        Collider collider = part.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }
    }

    private static Color GetHandItemColor(string itemId)
    {
        switch (itemId)
        {
            case "health_tonic": return new Color(0.78f, 0.12f, 0.13f, 1f);
            case "stamina_flask": return new Color(0.10f, 0.72f, 0.68f, 1f);
            case "iron_shield": return new Color(0.34f, 0.43f, 0.49f, 1f);
            case "crystal_shard": return new Color(0.27f, 0.72f, 0.95f, 1f);
            case "focus_orb": return new Color(0.62f, 0.35f, 0.92f, 1f);
            default: return new Color(0.72f, 0.62f, 0.37f, 1f);
        }
    }

    private void ResolveReferences()
    {
        if (swordPivot == null)
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == "SwordPivot")
                {
                    swordPivot = all[i];
                    break;
                }
            }
        }

        if (attackOrigin == null && Camera.main != null)
            attackOrigin = Camera.main.transform;

        if (playerRoot == null)
            playerRoot = transform.root;
    }

    private void Update()
    {
        if (!LastPawnInputBindings.AttackPressedThisFrame)
            return;

        // Never let a gameplay action leak through an inventory/options UI focus state.
        if (LastPawnInventoryUI.IsOpen || LastPawnSettingsMenu.IsPaused)
            return;

        if (inventoryModel == null) AttachInventoryModel();
        // Main-hand weapon stays equipped independently of the selected hotbar
        // consumable. Primary action uses the active off-hand first, then swings
        // the main-hand sword when one is equipped.
        if (inventoryModel != null && inventoryModel.TryUseActiveOffHandItem())
            return;
        string mainHandItem = inventoryModel != null ? inventoryModel.MainHandItemId : "light_sword";
        if (mainHandItem != "light_sword")
            return;

        if (isSwinging || Time.time < nextAttackTime)
            return;

        nextAttackTime = Time.time + attackCooldown;
        StartCoroutine(SwingRoutine());
    }

    private IEnumerator SwingRoutine()
    {
        isSwinging = true;
        hitBossIds.Clear();
        hasPreviousSample = false;
        ResolveReferences();

        LastPawnAudioDirector.PlaySfx("PlayerSwing", GetAttackOriginPosition(), 0.62f);

        Quaternion rest = Quaternion.Euler(restRotation);
        Quaternion windup = Quaternion.Euler(windupRotation);
        Quaternion strike = Quaternion.Euler(swingRotation);
        Quaternion follow = Quaternion.Euler(followThroughRotation);

        float total = Mathf.Max(0.18f, swingDuration);
        float windupTime = total * 0.28f;
        float strikeTime = total * 0.46f;
        float followTime = total - windupTime - strikeTime;

        yield return AnimatePivot(rest, windup, windupTime, false);
        yield return AnimatePivot(windup, strike, strikeTime, true);
        yield return AnimatePivot(strike, follow, followTime, true);
        yield return AnimatePivot(follow, rest, recoveryDuration, false);

        if (swordPivot != null)
            swordPivot.localRotation = rest;

        isSwinging = false;
        hasPreviousSample = false;
    }

    private IEnumerator AnimatePivot(Quaternion from, Quaternion to, float duration, bool detectHits)
    {
        duration = Mathf.Max(0.03f, duration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Fast, deliberate acceleration into the strike and a softer finish.
            float eased = t < 0.62f
                ? EaseInCubic(t / 0.62f) * 0.62f
                : 0.62f + Mathf.SmoothStep(0f, 0.38f, (t - 0.62f) / 0.38f);

            if (swordPivot != null)
                swordPivot.localRotation = Quaternion.Slerp(from, to, eased);

            if (detectHits)
                SampleSweptHitbox();

            yield return null;
        }

        if (swordPivot != null)
            swordPivot.localRotation = to;
    }

    private static float EaseInCubic(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * value;
    }

    private Vector3 GetAttackOriginPosition()
    {
        Transform origin = attackOrigin != null ? attackOrigin : transform;
        return origin.position + Vector3.up * (attackOrigin == null ? 1.1f : 0f);
    }

    private void SampleSweptHitbox()
    {
        // The Rook and weapon pivots are moved by Transform-driven coroutines;
        // synchronise before physics queries so hit detection uses this frame's pose.
        Physics.SyncTransforms();
        Transform origin = attackOrigin != null ? attackOrigin : transform;
        Vector3 forward = origin.forward;
        if (forward.sqrMagnitude < 0.001f)
            forward = transform.forward;
        forward.Normalize();

        Vector3 originPoint = GetAttackOriginPosition();
        Vector3 forwardCenter = originPoint + forward * (Mathf.Max(0.5f, attackRange) * forwardHitCenterFraction);

        Vector3 bladeBase = swordPivot != null
            ? swordPivot.TransformPoint(bladeBaseLocal)
            : originPoint + forward * 0.35f;
        Vector3 bladeTip = swordPivot != null
            ? swordPivot.TransformPoint(bladeTipLocal)
            : originPoint + forward * Mathf.Max(0.75f, attackRange);

        if (!hasPreviousSample)
        {
            previousForwardCenter = forwardCenter;
            previousBladeBase = bladeBase;
            previousBladeTip = bladeTip;
            hasPreviousSample = true;
        }

        float reach = Mathf.Clamp(attackRange, 1.5f, 4.2f);
        Collider[] reachHits = Physics.OverlapCapsule(
            originPoint + forward * 0.55f,
            originPoint + forward * reach,
            Mathf.Max(0.42f, forwardHitRadius * 0.72f),
            hitLayers,
            QueryTriggerInteraction.Ignore);
        ProcessCandidates(reachHits, originPoint);

        Collider[] forwardHits = Physics.OverlapCapsule(
            previousForwardCenter,
            forwardCenter,
            forwardHitRadius,
            hitLayers,
            QueryTriggerInteraction.Ignore);
        ProcessCandidates(forwardHits, originPoint);

        Collider[] baseSweepHits = Physics.OverlapCapsule(
            previousBladeBase,
            bladeBase,
            sweepHitRadius,
            hitLayers,
            QueryTriggerInteraction.Ignore);
        ProcessCandidates(baseSweepHits, originPoint);

        Collider[] tipSweepHits = Physics.OverlapCapsule(
            previousBladeTip,
            bladeTip,
            sweepHitRadius,
            hitLayers,
            QueryTriggerInteraction.Ignore);
        ProcessCandidates(tipSweepHits, originPoint);

        Collider[] bladeHits = Physics.OverlapCapsule(
            bladeBase,
            bladeTip,
            sweepHitRadius * 0.62f,
            hitLayers,
            QueryTriggerInteraction.Ignore);
        ProcessCandidates(bladeHits, originPoint);

        previousForwardCenter = forwardCenter;
        previousBladeBase = bladeBase;
        previousBladeTip = bladeTip;
    }

    private void ProcessCandidates(Collider[] candidates, Vector3 originPoint)
    {
        if (candidates == null)
            return;

        for (int i = 0; i < candidates.Length; i++)
        {
            Collider candidate = candidates[i];
            if (candidate == null || candidate.isTrigger)
                continue;

            Transform candidateTransform = candidate.transform;
            if (candidateTransform == playerRoot || candidateTransform.IsChildOf(playerRoot))
                continue;

            RookBossController rook = candidate.GetComponentInParent<RookBossController>();
            if (rook == null || rook.IsDead)
                continue;

            int id = rook.GetInstanceID();
            if (hitBossIds.Contains(id) || !HasLineOfSight(originPoint, rook))
                continue;

            // Add before applying so multiple child colliders cannot multiply damage.
            hitBossIds.Add(id);
            bool applied = rook.TryTakeDamageFromPlayer(Mathf.Max(1, attackDamage));

            if (applied)
            {
                Vector3 impactPoint = candidate.ClosestPoint(originPoint);
                LastPawnAudioDirector.PlaySfx("PlayerImpact", impactPoint, 0.82f);
                CameraShake.TriggerShake(0.16f, 0.12f);
                if (showHitboxDebug)
                    Debug.Log("Player dagger hit the Rook. Damage applied.", rook);
            }
            else if (showHitboxDebug)
            {
                Debug.Log("Player dagger reached the Rook, but the Rook rejected damage (check Damage Only When Staggered).", rook);
            }
        }
    }

    private bool HasLineOfSight(Vector3 originPoint, RookBossController rook)
    {
        Collider[] rookColliders = rook.GetComponentsInChildren<Collider>(true);
        float closestDistance = float.MaxValue;
        Vector3 targetPoint = rook.transform.position + Vector3.up;

        for (int i = 0; i < rookColliders.Length; i++)
        {
            Collider col = rookColliders[i];
            if (col == null || !col.enabled || col.isTrigger)
                continue;

            Vector3 point = col.ClosestPoint(originPoint);
            float distance = (point - originPoint).sqrMagnitude;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                targetPoint = point;
            }
        }

        Vector3 delta = targetPoint - originPoint;
        float distanceToTarget = delta.magnitude;
        if (distanceToTarget < 0.01f)
            return true;

        RaycastHit[] hits = Physics.RaycastAll(
            originPoint,
            delta / distanceToTarget,
            distanceToTarget + 0.05f,
            hitLayers,
            QueryTriggerInteraction.Ignore);

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null)
                continue;

            Transform hitTransform = col.transform;
            if (hitTransform == playerRoot || hitTransform.IsChildOf(playerRoot))
                continue;

            RookBossController hitBoss = col.GetComponentInParent<RookBossController>();
            return hitBoss == rook;
        }

        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Transform origin = attackOrigin != null ? attackOrigin : transform;
        Vector3 start = origin.position;
        Vector3 end = start + origin.forward * Mathf.Clamp(attackRange, 0.5f, 5f);
        Gizmos.color = new Color(1f, 0.2f, 0.12f, 0.9f);
        Gizmos.DrawWireSphere(Vector3.Lerp(start, end, forwardHitCenterFraction), forwardHitRadius);
        Gizmos.DrawLine(start, end);
    }
}
