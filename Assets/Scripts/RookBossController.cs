using System;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.UI;

[DefaultExecutionOrder(-50)]
public class RookBossController : MonoBehaviour
{
    [Header("Boss Stats")]
    public int maxHealth = 3;
    private int currentHealth;
    public Transform player;
    public Slider healthBarUI;

    [Header("Combat & Horror Settings")]
    public float chargeSpeed = 24f;
    public float tileInterval = 2f;
    public float wallCheckRadius = 0.25f;
    public float pivotOffsetY = 0f;
    public Material dangerTileMaterial;
    public Light eyeGlowLight;

    [Header("Ground Safety")]
    [Min(0.1f)] public float maximumStepUp = 1.0f;
    [Min(0.1f)] public float maximumStepDown = 2.0f;
    [Range(0.1f, 1f)] public float minimumFloorNormalY = 0.58f;

    [Header("Damage Rules")]
    [Tooltip("Enable only if you want the original stagger-only vulnerability rule. Disabled by default so real player weapon hits register.")]
    public bool damageOnlyWhenStaggered = false;

    private bool isActing = false;
    private bool isStaggered = false;
    private Vector3 lastStepDir = Vector3.zero;
    private float stuckTimer = 0f;
    private List<GameObject> activeWarningTiles = new List<GameObject>();
    private Collider[] ownColliders;
    private Rigidbody rootBody;
    private Renderer[] defeatRenderers;
    private Transform defeatSwordTransform;
    private bool isDead;
    private bool isExternalMoveRunning;
    private bool defeatSequenceStarted;
    private bool fightActive = true;
    private bool fightStartedEventRaised;

    public event Action FightStarted;
    public event Action Defeated;
    [SerializeField, Min(0.1f)] private float externalMoveOpportunityDuration = 1.25f;
    private float externalMoveOpportunityUntil;

    public int CurrentHealth => currentHealth;
    public int MaxHealth => Mathf.Max(1, maxHealth);
    public bool IsStaggered => isStaggered;
    public bool IsActing => isActing;
    public bool IsDead => isDead || currentHealth <= 0;
    public bool IsFightActive => fightActive && !IsDead;
    public bool IsExternalMoveRunning => isExternalMoveRunning;
    public bool IsBusy => !fightActive || isActing || isStaggered || isExternalMoveRunning;
    public bool IsExternalMoveOpportunityOpen => fightActive && !IsDead && !isActing && !isStaggered && !isExternalMoveRunning && Time.time <= externalMoveOpportunityUntil;
    public bool IsVulnerable => !damageOnlyWhenStaggered || isStaggered;

    public void SetFightActive(bool active)
    {
        if (IsDead && active) return;
        if (!active)
        {
            fightActive = false;
            isActing = true;
            isExternalMoveRunning = false;
            externalMoveOpportunityUntil = 0f;
            return;
        }

        fightActive = true;
        isActing = false;
        isExternalMoveRunning = false;
        externalMoveOpportunityUntil = Time.time + 0.2f;
        if (!fightStartedEventRaised)
        {
            fightStartedEventRaised = true;
            FightStarted?.Invoke();
            RookFirstAttackDodgeHint.BeginCombat();
        }
    }

    public void BeginFight()
    {
        SetFightActive(true);
    }

    /// <summary>
    /// Reserves the boss controller for an additional attack coroutine without
    /// replacing the existing corridor movement, charge, or stagger logic.
    /// </summary>
    public bool TryBeginExternalMove()
    {
        // External attacks may only claim the short hand-off window after a
        // base-AI action. This prevents the sword routine and the five-move
        // director from fighting over the same frame/weapon transform.
        if (!isActiveAndEnabled || !fightActive || IsDead || isActing || isStaggered || isExternalMoveRunning)
            return false;
        if (Time.time > externalMoveOpportunityUntil)
            return false;

        isActing = true;
        isExternalMoveRunning = true;
        externalMoveOpportunityUntil = 0f;
        return true;
    }

    public void EndExternalMove()
    {
        if (!isExternalMoveRunning)
            return;

        isExternalMoveRunning = false;
        if (fightActive && !IsDead && !isStaggered)
        {
            isActing = false;
            // A small recovery buffer keeps the base brain from instantly
            // starting a new step while the external move is settling.
            externalMoveOpportunityUntil = Time.time + 0.35f;
        }
    }

    void Awake()
    {
        // This boss is animated by scripted Transform motion rather than forces.
        // A dynamic Rigidbody was fighting those updates and causing visible jitter.
        rootBody = GetComponent<Rigidbody>();
        if (rootBody != null)
        {
            rootBody.linearVelocity = Vector3.zero;
            rootBody.angularVelocity = Vector3.zero;
            rootBody.useGravity = false;
            rootBody.isKinematic = true;
            rootBody.interpolation = RigidbodyInterpolation.None;
        }

        // Cache all colliders on the Rook so raycasts/spherecasts never hit itself.
        ownColliders = GetComponentsInChildren<Collider>(true);
    }

    void Start()
    {
        maxHealth = Mathf.Max(1, maxHealth);
        currentHealth = maxHealth;
        isDead = false;
        if (healthBarUI != null)
        {
            healthBarUI.maxValue = maxHealth;
            healthBarUI.value = currentHealth;
        }

        if (player == null)
        {
            GameObject pObj = GameObject.FindGameObjectWithTag("Player");
            if (pObj != null) player = pObj.transform;
        }

        // Snap cleanly onto the floor on spawn
        Vector3 startPos = transform.position;
        if (TryGetFloorHeight(startPos, out float floorY))
        {
            startPos.y = floorY;
            transform.position = startPos;
        }

        if (eyeGlowLight != null) eyeGlowLight.intensity = 0.5f;
    }

    void Update()
    {
        if (IsDead || player == null || !fightActive) return;

        // Smoothly track player with glowing eyes
        if (!isActing && !isStaggered)
        {
            Vector3 lookDirection = (player.position - transform.position);
            lookDirection.y = 0;
            if (lookDirection != Vector3.zero)
            {
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * 6f);
            }
        }

        if (isActing || isStaggered || isExternalMoveRunning) return;

        // Hold a short, explicit hand-off window after every base action. The
        // advanced-move director polls this window at 0.1s intervals, so it
        // cannot miss the gap between regular Rook actions.
        if (Time.time <= externalMoveOpportunityUntil) return;
        StartCoroutine(BossDecisionRoutine());
    }

    private void FinishBaseAction()
    {
        if (IsDead || !fightActive) return;
        isActing = false;
        externalMoveOpportunityUntil = Time.time + Mathf.Max(0.1f, externalMoveOpportunityDuration);
    }

    bool IsOwnCollider(Collider col)
    {
        if (col == null || ownColliders == null) return false;
        for (int i = 0; i < ownColliders.Length; i++)
        {
            if (ownColliders[i] == col) return true;
        }
        return false;
    }

    bool TryGetFloorHeight(Vector3 checkPos, out float resultY)
    {
        // Only accept walkable surfaces close to the current elevation. This
        // rejects ceilings, bridge decks on other levels, and distant floors.
        float stepUp = Mathf.Max(0.1f, maximumStepUp);
        float stepDown = Mathf.Max(0.1f, maximumStepDown);
        Vector3 rayOrigin = checkPos + Vector3.up * stepUp;
        RaycastHit[] hits = Physics.RaycastAll(
            rayOrigin, Vector3.down, stepUp + stepDown,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        float bestHeightDelta = float.MaxValue;
        bool found = false;
        resultY = checkPos.y;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null || IsOwnCollider(hitCollider) || hitCollider.isTrigger)
                continue;
            if (hits[i].normal.y < minimumFloorNormalY)
                continue;

            float floorHeight = hits[i].point.y;
            if (floorHeight > checkPos.y + stepUp || floorHeight < checkPos.y - stepDown)
                continue;

            float heightDelta = Mathf.Abs(floorHeight - checkPos.y);
            if (heightDelta < bestHeightDelta)
            {
                bestHeightDelta = heightDelta;
                resultY = floorHeight + pivotOffsetY;
                found = true;
            }
        }

        return found;
    }

    bool CheckObstacle(Vector3 origin, Vector3 dir, float distance)
    {
        Physics.SyncTransforms();
        RaycastHit[] hits = Physics.SphereCastAll(origin, wallCheckRadius, dir, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            if (IsOwnCollider(hits[i].collider)) continue;
            if (player != null && (hits[i].transform == player || hits[i].transform.IsChildOf(player))) continue;
            return true;
        }
        return false;
    }

    IEnumerator BossDecisionRoutine()
    {
        isActing = true;

        // 1. Check if aligned for a lethal guillotine charge
        Vector3 diff = player.position - transform.position;
        if (Mathf.Abs(diff.x) < 1.0f || Mathf.Abs(diff.z) < 1.0f)
        {
            Vector3 chargeDir = Mathf.Abs(diff.x) < 1.0f 
                ? new Vector3(0, 0, Mathf.Sign(diff.z)) 
                : new Vector3(Mathf.Sign(diff.x), 0, 0);

            float distToPlayer = Vector3.Distance(transform.position, player.position);
            bool wallInWay = CheckObstacle(transform.position + Vector3.up * 1.2f, chargeDir, Mathf.Max(0.1f, distToPlayer - 0.5f));

            if (!wallInWay)
            {
                stuckTimer = 0f;
                yield return StartCoroutine(ExecuteLoomingCharge(chargeDir));
                yield return new WaitForSeconds(UnityEngine.Random.Range(0.45f, 0.95f));
                FinishBaseAction();
                yield break;
            }
        }

        // 2. Smart Corridor Navigation
        Vector3 chosenDir = GetBestOpenDirection();
        
        if (chosenDir == Vector3.zero)
        {
            stuckTimer += 1f;
            if (stuckTimer >= 3f)
            {
                stuckTimer = 0f;
                yield return StartCoroutine(ExecuteShadowAmbush());
                FinishBaseAction();
                yield break;
            }
        }
        else
        {
            stuckTimer = 0f;
            lastStepDir = chosenDir;
            yield return StartCoroutine(HeavyStepForward(chosenDir));
        }

        yield return new WaitForSeconds(UnityEngine.Random.Range(0.45f, 0.95f));
        FinishBaseAction();
    }

    Vector3 GetBestOpenDirection()
    {
        Vector3 dirToPlayer = player.position - transform.position;
        Vector3 primary = Mathf.Abs(dirToPlayer.x) > Mathf.Abs(dirToPlayer.z)
            ? new Vector3(Mathf.Sign(dirToPlayer.x), 0, 0)
            : new Vector3(0, 0, Mathf.Sign(dirToPlayer.z));

        Vector3 secondary = primary.x != 0
            ? new Vector3(0, 0, Mathf.Sign(dirToPlayer.z == 0 ? 1 : dirToPlayer.z))
            : new Vector3(Mathf.Sign(dirToPlayer.x == 0 ? 1 : dirToPlayer.x), 0, 0);

        Vector3[] candidates = new Vector3[] { primary, secondary, -secondary, -primary };

        foreach (Vector3 dir in candidates)
        {
            if (dir != -lastStepDir && !IsTileBlocked(dir))
                return dir;
        }

        foreach (Vector3 dir in candidates)
        {
            if (!IsTileBlocked(dir))
                return dir;
        }

        return Vector3.zero;
    }

    bool IsTileBlocked(Vector3 dir)
    {
        Vector3 nextTileCenter = transform.position + (dir * tileInterval);
        // Must have a valid floor at the next tile AND no wall blocking the path
        if (!TryGetFloorHeight(nextTileCenter, out _)) return true;
        return CheckObstacle(transform.position + Vector3.up * 1.2f, dir, tileInterval);
    }

    IEnumerator HeavyStepForward(Vector3 dir)
    {
        LastPawnAudioDirector.PlaySfx("BossFootstep", transform.position, 0.7f);
        Vector3 startPos = transform.position;
        Vector3 targetPos = startPos + (dir * tileInterval);
        float startY = startPos.y;
        float targetY = TryGetFloorHeight(targetPos, out float floorY) ? floorY : startY;

        float duration = 0.22f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float smoothT = t * t * (3f - 2f * t);
            float hop = Mathf.Sin(t * Mathf.PI) * 0.25f;

            Vector3 pos = Vector3.Lerp(startPos, targetPos, smoothT);
            pos.y = Mathf.Lerp(startY, targetY, smoothT) + hop;
            transform.position = pos;

            elapsed += Time.deltaTime;
            yield return null;
        }

        targetPos.y = targetY;
        transform.position = targetPos;

        float dist = Vector3.Distance(transform.position, player.position);
        if (dist < 16f)
        {
            float proximity = 1f - (dist / 16f);
            CameraShake.TriggerShake(0.12f, 0.08f * proximity);
        }
    }

    IEnumerator ExecuteShadowAmbush()
    {
        // This recovery is deliberately NOT a teleport. Shadow Blink is the
        // only teleport system; a stuck Rook instead pauses, faces the player,
        // and performs the existing readable charge from its current position.
        if (player == null) yield break;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            direction = transform.forward;

        direction = Mathf.Abs(direction.x) > Mathf.Abs(direction.z)
            ? new Vector3(Mathf.Sign(direction.x), 0f, 0f)
            : new Vector3(0f, 0f, Mathf.Sign(direction.z));

        if (eyeGlowLight != null) eyeGlowLight.intensity = 1.2f;
        LastPawnAudioDirector.PlaySfx("BossCharge", transform.position, 0.55f);
        yield return new WaitForSeconds(0.55f);
        yield return StartCoroutine(ExecuteLoomingCharge(direction));
    }

    IEnumerator ExecuteLoomingCharge(Vector3 dir)
    {
        RookFirstAttackDodgeHint.ShowOnce();
        transform.rotation = Quaternion.LookRotation(dir);
        SpawnDangerTiles(dir);

        if (eyeGlowLight != null) eyeGlowLight.intensity = 6f;
        LastPawnAudioDirector.PlaySfx("BossCharge", transform.position, 0.82f);

        Vector3 groundPos = transform.position;
        float riseDuration = 0.65f;
        float elapsed = 0f;

        while (elapsed < riseDuration)
        {
            float progress = elapsed / riseDuration;
            float lift = Mathf.Lerp(0f, 1.3f, progress);
            Vector3 tremor = UnityEngine.Random.insideUnitSphere * (0.08f * progress);
            tremor.y = 0f;

            transform.position = groundPos + Vector3.up * lift + tremor;
            elapsed += Time.deltaTime;
            yield return null;
        }

        float slamDuration = 0.12f;
        elapsed = 0f;
        Vector3 peakPos = transform.position;

        while (elapsed < slamDuration)
        {
            transform.position = Vector3.Lerp(peakPos, groundPos, elapsed / slamDuration);
            elapsed += Time.deltaTime;
            yield return null;
        }
        transform.position = groundPos;
        CameraShake.TriggerShake(0.22f, 0.18f);
        LastPawnAudioDirector.PlaySfx("BossImpact", transform.position, 0.8f);
        ClearDangerTiles();

        float travelTime = 0f;
        float travelledDistance = 0f;
        float maxTravelDistance = Mathf.Min(10f,
            Mathf.Max(2f, Vector3.Distance(transform.position, player.position) + 1.0f));
        bool hitWall = false;
        bool caughtPlayer = false;

        while (travelTime < 0.85f && travelledDistance < maxTravelDistance)
        {
            if (CheckObstacle(transform.position + Vector3.up * 1.2f, dir, 1.2f))
            {
                hitWall = true;
                break;
            }

            if (Vector3.Distance(transform.position, player.position) < 1.5f)
            {
                caughtPlayer = true;
                break;
            }

            Vector3 nextPos = transform.position + (dir * chargeSpeed * Time.deltaTime);
            if (!TryGetFloorHeight(nextPos, out float floorY))
            {
                hitWall = true;
                break;
            }

            nextPos.y = floorY;
            travelledDistance += Vector3.Distance(transform.position, nextPos);
            transform.position = nextPos;

            travelTime += Time.deltaTime;
            yield return null;
        }

        if (eyeGlowLight != null) eyeGlowLight.intensity = 0.5f;

        if (caughtPlayer)
        {
            PlayerHealth hp = player.GetComponentInParent<PlayerHealth>();
            if (hp != null) hp.TakeDamage(1);
            LastPawnAudioDirector.PlaySfx("PlayerHit", player.position, 0.8f);
        }

        if (hitWall)
        {
            isStaggered = true;
            CameraShake.TriggerShake(0.4f, 0.28f);
            GetComponent<RookTendrils>()?.TriggerStaggerThrash(2.5f); // <-- Whip tendrils out!

            Quaternion normalRot = transform.rotation;
            transform.rotation = normalRot * Quaternion.Euler(12f, 0f, 0f);

            float staggerTimer = 0f;
            Vector3 wallPos = transform.position;
            while (staggerTimer < 2.5f)
            {
                transform.position = wallPos + UnityEngine.Random.insideUnitSphere * 0.04f;
                staggerTimer += Time.deltaTime;
                yield return null;
            }

            transform.position = wallPos;
            transform.rotation = normalRot;
            isStaggered = false;
        }
    }

    public bool TryTakeDamageFromPlayer(int damage)
    {
        if (!fightActive || IsDead || damage <= 0 || (damageOnlyWhenStaggered && !isStaggered))
            return false;

        currentHealth = Mathf.Max(0, currentHealth - damage);
        if (healthBarUI != null)
        {
            healthBarUI.maxValue = MaxHealth;
            healthBarUI.value = currentHealth;
        }

        if (currentHealth <= 0)
        {
            isDead = true;
            fightActive = false;
            isActing = true;
            isExternalMoveRunning = false;
            externalMoveOpportunityUntil = 0f;
            RookFirstAttackDodgeHint.HideNow();
            StopAllCoroutines();
            ClearDangerTiles();

            // Clear detached warning meshes, active projectiles, particle systems,
            // renderers and their colliders synchronously on the death frame.
            RookMoveVfxRegistry.ClearForOwner(this);

            RookAdvancedBossMoves advancedMoves = GetComponent<RookAdvancedBossMoves>();
            if (advancedMoves != null)
            {
                advancedMoves.CancelForBossDeath();
                advancedMoves.enabled = false;
            }

            RookSwordCombat swordCombat = GetComponent<RookSwordCombat>();
            if (swordCombat != null)
            {
                swordCombat.CancelForBossDeath();
                swordCombat.enabled = false;
            }

            RookTendrils tendrils = GetComponent<RookTendrils>();
            if (tendrils != null)
            {
                tendrils.StopImmediately();
                tendrils.enabled = false;
            }

            Collider[] deathColliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < deathColliders.Length; i++)
            {
                if (deathColliders[i] != null)
                    deathColliders[i].enabled = false;
            }
            if (rootBody != null)
            {
                rootBody.linearVelocity = Vector3.zero;
                rootBody.angularVelocity = Vector3.zero;
                rootBody.useGravity = false;
                rootBody.isKinematic = true;
            }
            Rigidbody[] deathBodies = GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < deathBodies.Length; i++)
            {
                if (deathBodies[i] == null) continue;
                deathBodies[i].linearVelocity = Vector3.zero;
                deathBodies[i].angularVelocity = Vector3.zero;
                deathBodies[i].isKinematic = true;
            }
            // Stop animation systems that could continue writing bone/root poses
            // while the scripted collapse owns the boss transform.
            Animator[] deathAnimators = GetComponentsInChildren<Animator>(true);
            for (int i = 0; i < deathAnimators.Length; i++)
                if (deathAnimators[i] != null) deathAnimators[i].enabled = false;
            Animation[] legacyAnimations = GetComponentsInChildren<Animation>(true);
            for (int i = 0; i < legacyAnimations.Length; i++)
                if (legacyAnimations[i] != null) legacyAnimations[i].enabled = false;

            RookEyeGazeAndStare eyeGaze = GetComponentInChildren<RookEyeGazeAndStare>(true);
            if (eyeGaze != null) eyeGaze.enabled = false;
            RookProceduralAppearance proceduralAppearance = GetComponentInChildren<RookProceduralAppearance>(true);
            if (proceduralAppearance != null) proceduralAppearance.enabled = false;
            Defeated?.Invoke();

            if (!defeatSequenceStarted)
            {
                defeatSequenceStarted = true;
                StartCoroutine(CinematicDefeatSequence());
            }
        }

        return true;
    }


    private IEnumerator CinematicDefeatSequence()
    {
        RookSwordCombat swordCombat = GetComponent<RookSwordCombat>();
        Transform swordToDetach = swordCombat != null ? swordCombat.swordTransform : null;
        if (swordToDetach == null)
        {
            Transform[] allChildren = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allChildren.Length; i++)
            {
                if (allChildren[i] != null && string.Equals(allChildren[i].name, "ModelSword005", StringComparison.OrdinalIgnoreCase))
                {
                    swordToDetach = allChildren[i];
                    break;
                }
            }
        }

        defeatSwordTransform = swordToDetach;
        defeatRenderers = GetComponentsInChildren<Renderer>(true);
        Renderer[] renderers = defeatRenderers;
        Bounds bodyBounds = new Bounds(transform.position, Vector3.one * 0.5f);
        bool foundBodyBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || renderer is LineRenderer)
                continue;
            if (swordToDetach != null && (renderer.transform == swordToDetach || renderer.transform.IsChildOf(swordToDetach)))
                continue;
            if (!foundBodyBounds)
            {
                bodyBounds = renderer.bounds;
                foundBodyBounds = true;
            }
            else
            {
                bodyBounds.Encapsulate(renderer.bounds);
            }
        }

        Vector3 pivot = foundBodyBounds
            ? new Vector3(bodyBounds.center.x, bodyBounds.min.y, bodyBounds.center.z)
            : transform.position;
        float floorY = foundBodyBounds ? bodyBounds.min.y : transform.position.y;
        if (TryGetFloorHeight(pivot, out float measuredFloorY))
            floorY = measuredFloorY;
        pivot.y = floorY + 0.015f;

        Vector3 rootStartPosition = transform.position;
        Quaternion rootStartRotation = transform.rotation;
        Quaternion uprightDelta = Quaternion.identity;
        Quaternion kneelDelta = Quaternion.Euler(20f, 0f, 11f);
        Quaternion collapseDelta = Quaternion.Euler(79f, 0f, -8f);

        // Stage 1: an anchored knee-like stagger. The Rook rotates around a floor
        // pivot without changing Rigidbody parenting or sinking the support point.
        yield return AnimateDefeatKneel(rootStartPosition, rootStartRotation, pivot,
            floorY, uprightDelta, kneelDelta, 0.72f, 0.085f);
        yield return new WaitForSeconds(0.13f);
        Rigidbody looseSword = ReleaseDefeatSword();
        defeatSwordTransform = null;
        defeatRenderers = GetComponentsInChildren<Renderer>(true);

        // Stage 2: accelerate into a heavy side-forward fall, keeping the visible
        // renderer bounds above the measured floor on every animation frame.
        float elapsed = 0f;
        const float fallDuration = 0.86f;
        while (elapsed < fallDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fallDuration);
            float weighted = Mathf.Pow(t, 1.72f);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            Quaternion delta = Quaternion.Slerp(kneelDelta, collapseDelta, eased);
            ApplyDefeatPose(rootStartPosition, rootStartRotation, pivot, floorY, delta);
            yield return null;
        }
        ApplyDefeatPose(rootStartPosition, rootStartRotation, pivot, floorY, collapseDelta);

        // Stage 3: impact beat and health-bar fade. The Rook remains grounded;
        // only the detached sword is allowed to become dynamic.
        if (healthBarUI != null)
        {
            BossHealthBarDefeatFade fade = healthBarUI.GetComponent<BossHealthBarDefeatFade>();
            if (fade != null) fade.FadeOutAndHide();
            else StartCoroutine(FadeHealthBarFallback(healthBarUI));
        }
        Vector3 impactPoint = new Vector3(pivot.x, floorY + 0.035f, pivot.z);
        LastPawnAudioDirector.PlaySfx("BossImpact", impactPoint, 1f);
        LastPawnAudioDirector.PlaySfx("RookArmorClatter", impactPoint, 0.95f);
        CameraShake.TriggerShake(0.72f, 0.38f);
        SpawnDefeatDust(impactPoint);
        if (looseSword != null)
        {
            looseSword.AddForce(transform.right * 0.75f + Vector3.up * 0.25f, ForceMode.Impulse);
            looseSword.AddTorque(new Vector3(1.4f, 2.2f, 0.8f), ForceMode.Impulse);
            // Keep the impact drop readable, but remove the detached prop and its
            // collider promptly so no floating/stray weapon survives the defeat beat.
            Destroy(looseSword.gameObject, 1.25f);
        }

        yield return new WaitForSecondsRealtime(2.7f);
        defeatRenderers = null;
        defeatSwordTransform = null;
        Destroy(gameObject);
    }

    private IEnumerator AnimateDefeatKneel(Vector3 rootStartPosition, Quaternion rootStartRotation,
        Vector3 pivot, float floorY, Quaternion uprightDelta, Quaternion kneelDelta,
        float duration, float tremble)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            float shake = Mathf.Sin(t * Mathf.PI * 13f) * tremble * (1f - t);
            Quaternion trembleDelta = Quaternion.Euler(0f, 0f, shake * 45f);
            Quaternion delta = Quaternion.Slerp(uprightDelta, kneelDelta, eased) * trembleDelta;
            ApplyDefeatPose(rootStartPosition, rootStartRotation, pivot, floorY, delta);
            yield return null;
        }
        ApplyDefeatPose(rootStartPosition, rootStartRotation, pivot, floorY, kneelDelta);
    }

    private void ApplyDefeatPose(Vector3 rootStartPosition, Quaternion rootStartRotation,
        Vector3 pivot, float floorY, Quaternion delta)
    {
        Quaternion worldDelta = rootStartRotation * delta * Quaternion.Inverse(rootStartRotation);
        Quaternion rotation = worldDelta * rootStartRotation;
        Vector3 position = pivot + worldDelta * (rootStartPosition - pivot);
        transform.SetPositionAndRotation(position, rotation);

        // Synchronize transforms before reading renderer bounds. If an armour
        // corner would cross the floor during rotation, lift the whole pose just
        // enough to preserve a small contact clearance.
        Physics.SyncTransforms();
        Renderer[] visibleRenderers = defeatRenderers;
        bool hasBounds = false;
        Bounds bounds = new Bounds(transform.position, Vector3.one * 0.1f);
        if (visibleRenderers == null)
            visibleRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < visibleRenderers.Length; i++)
        {
            Renderer renderer = visibleRenderers[i];
            if (renderer == null || !renderer.enabled || renderer is LineRenderer)
                continue;
            if (defeatSwordTransform != null && (renderer.transform == defeatSwordTransform || renderer.transform.IsChildOf(defeatSwordTransform)))
                continue;
            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        if (hasBounds && bounds.min.y < floorY + 0.012f)
        {
            position.y += floorY + 0.012f - bounds.min.y;
            transform.position = position;
        }
    }

    private Rigidbody ReleaseDefeatSword()
    {
        Transform sword = null;
        RookSwordCombat swordCombat = GetComponent<RookSwordCombat>();
        if (swordCombat != null) sword = swordCombat.swordTransform;
        if (sword == null)
        {
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] != null && string.Equals(children[i].name, "ModelSword005", StringComparison.OrdinalIgnoreCase))
                { sword = children[i]; break; }
            }
        }
        if (sword == null) return null;

        sword.SetParent(null, true);
        Collider[] swordColliders = sword.GetComponentsInChildren<Collider>(true);
        bool hasUsableCollider = false;
        for (int i = 0; i < swordColliders.Length; i++)
        {
            if (swordColliders[i] == null) continue;
            if (swordColliders[i] is MeshCollider meshCollider)
            {
                meshCollider.enabled = false;
                continue;
            }
            swordColliders[i].enabled = true;
            hasUsableCollider |= !swordColliders[i].isTrigger;
        }

        if (!hasUsableCollider)
        {
            Renderer swordRenderer = sword.GetComponentInChildren<Renderer>(true);
            BoxCollider box = sword.GetComponent<BoxCollider>();
            if (box == null) box = sword.gameObject.AddComponent<BoxCollider>();
            if (swordRenderer != null)
            {
                Bounds swordBounds = swordRenderer.bounds;
                Vector3 scale = sword.lossyScale;
                box.center = sword.InverseTransformPoint(swordBounds.center);
                box.size = new Vector3(
                    swordBounds.size.x / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
                    swordBounds.size.y / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
                    swordBounds.size.z / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
            }
            else box.size = new Vector3(0.22f, 0.22f, 1.1f);
            box.isTrigger = false;
            box.enabled = true;
        }

        Rigidbody body = sword.GetComponent<Rigidbody>();
        if (body == null) body = sword.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = false;
        body.useGravity = true;
        body.mass = 5f;
        body.linearDamping = 0.25f;
        body.angularDamping = 0.45f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        return body;
    }

    private IEnumerator FadeHealthBarFallback(Slider slider)
    {
        if (slider == null) yield break;
        CanvasGroup group = slider.GetComponent<CanvasGroup>();
        if (group == null) group = slider.gameObject.AddComponent<CanvasGroup>();
        float elapsed = 0f;
        const float duration = 0.8f;
        while (elapsed < duration && group != null)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = 1f - Mathf.Clamp01(elapsed / duration);
            yield return null;
        }
        if (slider != null) slider.gameObject.SetActive(false);
    }

    private void SpawnDefeatDust(Vector3 position)
    {
        GameObject dustObject = new GameObject("Rook Defeat Dust Burst");
        dustObject.transform.position = position;
        dustObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ParticleSystem particles = dustObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.duration = 0.75f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.55f);
        main.startColor = new Color(0.48f, 0.46f, 0.42f, 0.72f);
        main.gravityModifier = 0.42f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 34) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.75f;
        shape.arc = 360f;
        ParticleSystemRenderer particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        particles.Play();
        Destroy(dustObject, 2.0f);
    }

    // Backwards-compatible entry point used by existing attacks and scripts.
    public void TakeDamage(int damage)
    {
        TryTakeDamageFromPlayer(damage);
    }

    void SpawnDangerTiles(Vector3 dir)
    {
        ClearDangerTiles();
        for (int i = 1; i <= 8; i++)
        {
            Vector3 checkPos = transform.position + (dir * (i * tileInterval));
            float tileY = (TryGetFloorHeight(checkPos, out float floorY) ? floorY : transform.position.y) - pivotOffsetY + 0.05f;
            GameObject warning = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(warning.GetComponent<Collider>());
            warning.transform.position = new Vector3(checkPos.x, tileY, checkPos.z);
            warning.transform.localScale = new Vector3(tileInterval * 0.95f, 0.02f, tileInterval * 0.95f);
            if (dangerTileMaterial != null) warning.GetComponent<Renderer>().material = dangerTileMaterial;
            activeWarningTiles.Add(warning);
        }
    }

    void ClearDangerTiles()
    {
        foreach (GameObject tile in activeWarningTiles)
        {
            if (tile == null) continue;
            // Deactivate immediately so no last-frame warning mesh or collider can
            // survive the boss's death/attack cancellation until end-of-frame.
            tile.SetActive(false);
            Destroy(tile);
        }
        activeWarningTiles.Clear();
    }
}

