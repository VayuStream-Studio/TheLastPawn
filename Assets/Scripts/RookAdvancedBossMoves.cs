using System.Collections;
using UnityEngine;

/// <summary>
/// Adds five telegraphed Rook moves while reserving the existing boss controller
/// and pausing the existing sword routine for the duration of each new move.
/// No NavMesh is assumed; teleport destinations are validated with physics.
/// </summary>
[DisallowMultipleComponent]
public class RookAdvancedBossMoves : MonoBehaviour
{
    [Header("References")]
    public RookBossController bossBrain;
    public RookSwordCombat swordCombat;
    public Transform playerTarget;

    [Header("Attack Timing")]
    [Min(3f)] public float firstMoveDelay = 10f;
    [Min(3f)] public float intervalAtFullHealth = 17f;
    [Min(2f)] public float intervalAtLowHealth = 11f;

    [Header("Teleport")]
    public float teleportMinDistance = 5.5f;
    public float teleportMaxDistance = 8f;
    [Min(0.25f)] public float maximumTeleportFloorHeightDifference = 1.25f;
    [Min(0.5f)] public float teleportWarningTime = 1.15f;
    [Min(15f)] public float teleportIntervalMin = 38f;
    [Min(16f)] public float teleportIntervalMax = 48f;

    [Header("Arena Bounds")]
    [Tooltip("Optional collider enclosing the playable boss arena. If empty, a circular spawn-centred radius is used.")]
    public Collider arenaBounds;
    public Transform arenaCenterOverride;
    [Min(4f)] public float maximumArenaRadius = 18f;
    [Min(0.5f)] public float minimumPlayerSeparation = 3.5f;
    [Min(1f)] public float groundProbeHeight = 10f;
    [Min(3f)] public float groundProbeDistance = 24f;
    [Min(0.1f)] public float bodyClearanceRadius = 0.34f;
    [Min(0.5f)] public float bodyClearanceHeight = 2.4f;

    [Header("Damage")]
    [Min(1)] public int lanceDamage = 1;
    [Min(1)] public int guillotineDamage = 2;
    [Min(1)] public int crossRiftDamage = 1;
    [Min(1)] public int voidPulseDamage = 1;
    [Min(1)] public int maelstromDamage = 1;

    private Coroutine directorRoutine;
    private Material warningMaterial;
    private Material pulseMaterial;
    private Material lanceWarningMaterial;
    private Material guillotineWarningMaterial;
    private Material crossWarningMaterial;
    private Material tendrilWarningMaterial;
    private int nextMoveIndex;
    private bool ownsExternalMove;
    private Quaternion attackBaseRotation;
    private Vector3 swordRestLocalPosition;
    private Quaternion swordRestLocalRotation;
    private bool swordRestCaptured;
    private Vector3 scaleBeforeBlink;
    private bool scaleReducedForBlink;
    private float nextTeleportTime;
    private Vector3 arenaOrigin;
    private float arenaFloorY;
    private Collider[] ownColliders;

    private enum MoveType
    {
        BlackLance,
        GuillotineDrop,
        CrossRift,
        VoidPulse,
        TendrilMaelstrom
    }

    private void Awake()
    {
        if (bossBrain == null)
            bossBrain = GetComponent<RookBossController>();
        if (swordCombat == null)
            swordCombat = GetComponent<RookSwordCombat>();
        if (playerTarget == null && bossBrain != null)
            playerTarget = bossBrain.player;

        arenaOrigin = arenaCenterOverride != null ? arenaCenterOverride.position : transform.position;
        arenaFloorY = transform.position.y;
        ownColliders = GetComponentsInChildren<Collider>(true);

        warningMaterial = CreateMaterial(new Color(0.95f, 0.035f, 0.055f, 1f), 2.6f);
        pulseMaterial = CreateMaterial(new Color(0.65f, 0.04f, 0.16f, 1f), 2.1f);
        // Keep Black Lance in the game's restrained crimson hazard palette. The previous
        // emissive cyan volume dominated the first-person view and looked like a huge
        // angular overlay when the player stood at the beam endpoint.
        lanceWarningMaterial = CreateMaterial(new Color(0.82f, 0.035f, 0.075f, 1f), 1.8f);
        guillotineWarningMaterial = CreateMaterial(new Color(1f, 0.48f, 0.08f, 1f), 2.8f);
        crossWarningMaterial = CreateMaterial(new Color(0.68f, 0.24f, 1f, 1f), 3.0f);
        tendrilWarningMaterial = CreateMaterial(new Color(1f, 0.08f, 0.34f, 1f), 2.9f);
    }

    private void OnEnable()
    {
        // The installer adds this component in Edit Mode. Never start a runtime
        // coroutine during scene editing.
        if (Application.isPlaying && directorRoutine == null)
            directorRoutine = StartCoroutine(DirectorLoop());
    }

    private void Start()
    {
        if (Application.isPlaying && directorRoutine == null)
            directorRoutine = StartCoroutine(DirectorLoop());
    }

    private void OnDisable()
    {
        if (directorRoutine != null)
        {
            StopCoroutine(directorRoutine);
            directorRoutine = null;
        }

        if (ownsExternalMove && bossBrain != null)
            bossBrain.EndExternalMove();

        if (scaleReducedForBlink)
        {
            transform.localScale = scaleBeforeBlink;
            scaleReducedForBlink = false;
        }

        ownsExternalMove = false;
    }

    public void CancelForBossDeath()
    {
        if (directorRoutine != null)
            StopCoroutine(directorRoutine);
        directorRoutine = null;
        StopAllCoroutines();

        if (scaleReducedForBlink)
        {
            transform.localScale = scaleBeforeBlink;
            scaleReducedForBlink = false;
        }
        ownsExternalMove = false;
        DestroyMoveMaterials();
    }

    private void DestroyMoveMaterials()
    {
        if (warningMaterial != null) Destroy(warningMaterial);
        if (pulseMaterial != null) Destroy(pulseMaterial);
        if (lanceWarningMaterial != null) Destroy(lanceWarningMaterial);
        if (guillotineWarningMaterial != null) Destroy(guillotineWarningMaterial);
        if (crossWarningMaterial != null) Destroy(crossWarningMaterial);
        if (tendrilWarningMaterial != null) Destroy(tendrilWarningMaterial);
        warningMaterial = null;
        pulseMaterial = null;
        lanceWarningMaterial = null;
        guillotineWarningMaterial = null;
        crossWarningMaterial = null;
        tendrilWarningMaterial = null;
    }

    private IEnumerator DirectorLoop()
    {
        // Five attack moves are selected independently of the Rook's separate
        // random teleport schedule.
        yield return new WaitForSeconds(Mathf.Max(3f, firstMoveDelay));
        nextTeleportTime = Time.time + Random.Range(
            Mathf.Max(8f, teleportIntervalMin),
            Mathf.Max(teleportIntervalMin + 1f, teleportIntervalMax));

        CaptureSwordRestPose();
        while (enabled && gameObject.activeInHierarchy)
        {
            // Poll cheaply through the explicit hand-off window exposed by the
            // base controller. A 2-second wait used to miss its ~1-second gap.
            if (!CanStartMove() || bossBrain == null || !bossBrain.TryBeginExternalMove())
            {
                yield return new WaitForSeconds(0.10f);
                continue;
            }

            ownsExternalMove = true;
            RookFirstAttackDodgeHint.ShowOnce();

            if (Time.time >= nextTeleportTime)
            {
                yield return StartCoroutine(ShadowBlink());
                nextTeleportTime = Time.time + Random.Range(
                    Mathf.Max(8f, teleportIntervalMin),
                    Mathf.Max(teleportIntervalMin + 1f, teleportIntervalMax));
            }
            else
            {
                MoveType move = ChooseMove();

                switch (move)
                {
                    case MoveType.BlackLance:
                        yield return StartCoroutine(BlackLance());
                        break;
                    case MoveType.GuillotineDrop:
                        yield return StartCoroutine(GuillotineDrop());
                        break;
                    case MoveType.CrossRift:
                        yield return StartCoroutine(CrossRift());
                        break;
                    case MoveType.VoidPulse:
                        yield return StartCoroutine(VoidPulse());
                        break;
                    case MoveType.TendrilMaelstrom:
                        yield return StartCoroutine(TendrilMaelstrom());
                        break;
                }
            }

            yield return StartCoroutine(ResetSwordPose(0.24f));
            if (bossBrain != null)
                bossBrain.EndExternalMove();

            ownsExternalMove = false;
            yield return new WaitForSeconds(GetAttackInterval());
        }
    }

    private bool CanStartMove()
    {
        if (bossBrain == null || bossBrain.IsDead || bossBrain.IsStaggered || bossBrain.IsBusy)
            return false;

        if (playerTarget == null)
        {
            GameObject player = null;
            try { player = GameObject.FindGameObjectWithTag("Player"); }
            catch (UnityException) { }
            if (player != null) playerTarget = player.transform;
        }

        if (playerTarget == null)
            return false;

        if (swordCombat != null && swordCombat.IsAttacking)
            return false;

        return Vector3.Distance(transform.position, playerTarget.position) < 32f;
    }

    private float GetAttackInterval()
    {
        if (bossBrain == null || bossBrain.MaxHealth <= 0)
            return intervalAtFullHealth;

        float healthRatio = Mathf.Clamp01((float)bossBrain.CurrentHealth / bossBrain.MaxHealth);
        return Mathf.Lerp(intervalAtLowHealth, intervalAtFullHealth, healthRatio);
    }

    private MoveType ChooseMove()
    {
        // Deterministic five-move rotation: every move is guaranteed to appear
        // once per cycle, instead of relying on random selection that can skip
        // a move for an entire fight.
        MoveType selected = (MoveType)(nextMoveIndex % 5);
        nextMoveIndex = (nextMoveIndex + 1) % 5;
        return selected;
    }

    // Separate teleport ability. Both origin and destination are announced,
    // and the candidate is revalidated immediately before the Rook moves.
    private IEnumerator ShadowBlink()
    {
        if (playerTarget == null || !TryFindSafeTeleportPoint(out Vector3 destination, out Collider floorCollider))
            yield break;

        GameObject originMarker = SpawnWarningRing(transform.position, 1.25f, 0.035f);
        GameObject destinationMarker = SpawnWarningRing(destination, 1.8f, 0.045f);
        if (originMarker != null) Destroy(originMarker, teleportWarningTime + 0.55f);
        if (destinationMarker != null) Destroy(destinationMarker, teleportWarningTime + 0.75f);

        LastPawnAudioDirector.PlaySfx("Teleport", transform.position, 0.65f);
        LastPawnAudioDirector.PlaySfx("BossCharge", destination, 0.45f);
        yield return new WaitForSeconds(Mathf.Max(0.7f, teleportWarningTime));

        if (!IsSafeTeleportPoint(destination, out Vector3 revalidated, out Collider revalidatedFloor) ||
            revalidatedFloor != floorCollider)
            yield break;

        scaleBeforeBlink = transform.localScale;
        scaleReducedForBlink = true;
        transform.localScale = scaleBeforeBlink * 0.14f;
        yield return new WaitForSeconds(0.12f);

        transform.position = revalidated;
        Physics.SyncTransforms();
        FacePlayer();
        transform.localScale = scaleBeforeBlink;
        scaleReducedForBlink = false;

        SpawnImpact(transform.position + Vector3.up * 0.04f, 1.15f);
        CameraShake.TriggerShake(0.2f, 0.1f);
        LastPawnAudioDirector.PlaySfx("Teleport", transform.position, 0.9f);
        yield return new WaitForSeconds(0.3f);
    }

    private bool TryFindSafeTeleportPoint(out Vector3 destination, out Collider floorCollider)
    {
        destination = transform.position;
        floorCollider = null;
        if (playerTarget == null) return false;

        float minDistance = Mathf.Max(3f, teleportMinDistance);
        float maxDistance = Mathf.Max(minDistance + 0.5f, teleportMaxDistance);

        for (int attempt = 0; attempt < 36; attempt++)
        {
            Vector2 random = Random.insideUnitCircle;
            if (random.sqrMagnitude < 0.001f) random = Vector2.right;
            random.Normalize();
            float distance = Random.Range(minDistance, maxDistance);
            Vector3 candidate = playerTarget.position + new Vector3(random.x * distance, 0f, random.y * distance);

            if (!InsideArena(candidate)) continue;
            if (IsSafeTeleportPoint(candidate, out Vector3 floorPoint, out Collider floor))
            {
                destination = floorPoint;
                floorCollider = floor;
                return true;
            }
        }
        return false;
    }

    private bool IsSafeTeleportPoint(Vector3 candidate, out Vector3 floorPoint, out Collider floorCollider)
    {
        floorPoint = candidate;
        floorCollider = null;
        if (!InsideArena(candidate)) return false;

        Vector3 rayOrigin = candidate + Vector3.up * Mathf.Max(1f, groundProbeHeight);
        RaycastHit[] hits = Physics.RaycastAll(
            rayOrigin, Vector3.down, Mathf.Max(3f, groundProbeDistance),
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i].collider;
            if (hit == null || hit.isTrigger || hit == arenaBounds || IsOwnCollider(hit)) continue;
            Transform hitTransform = hit.transform;
            if (playerTarget != null && (hitTransform == playerTarget || hitTransform.IsChildOf(playerTarget))) continue;
            if (hits[i].normal.y < 0.68f) continue;
            if (Mathf.Abs(hits[i].point.y - arenaFloorY) > maximumTeleportFloorHeightDifference) continue;

            Vector3 point = hits[i].point + Vector3.up * 0.055f;
            if (!InsideArena(point)) continue;
            if (playerTarget != null && Vector3.Distance(Flat(point), Flat(playerTarget.position)) < minimumPlayerSeparation) continue;

            Vector3 bottom = point + Vector3.up * (bodyClearanceRadius + 0.04f);
            Vector3 top = point + Vector3.up * Mathf.Max(bodyClearanceHeight, bodyClearanceRadius * 2f);
            Collider[] overlaps = Physics.OverlapCapsule(bottom, top, bodyClearanceRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int j = 0; j < overlaps.Length; j++)
            {
                Collider overlap = overlaps[j];
                if (overlap == null || overlap == hit || overlap == arenaBounds || overlap.isTrigger || IsOwnCollider(overlap)) continue;
                Transform overlapTransform = overlap.transform;
                if (playerTarget != null && (overlapTransform == playerTarget || overlapTransform.IsChildOf(playerTarget))) continue;
                blocked = true;
                break;
            }
            if (blocked) continue;

            floorPoint = point;
            floorCollider = hit;
            return true;
        }
        return false;
    }

    private bool InsideArena(Vector3 point)
    {
        if (arenaBounds != null && arenaBounds.enabled)
            return arenaBounds.bounds.Contains(point);

        Vector3 flatPoint = Flat(point);
        Vector3 flatOrigin = Flat(arenaOrigin);
        return Vector3.Distance(flatPoint, flatOrigin) <= Mathf.Max(4f, maximumArenaRadius);
    }

    private static Vector3 Flat(Vector3 value)
    {
        value.y = 0f;
        return value;
    }

    private bool IsOwnCollider(Collider collider)
    {
        if (collider == null || ownColliders == null) return false;
        for (int i = 0; i < ownColliders.Length; i++)
            if (ownColliders[i] == collider) return true;
        return false;
    }

    private Transform GetSwordTransform()
    {
        if (swordCombat != null && swordCombat.swordTransform != null)
            return swordCombat.swordTransform;

        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != null && string.Equals(children[i].name, "ModelSword005", System.StringComparison.OrdinalIgnoreCase))
            {
                if (swordCombat != null)
                    swordCombat.swordTransform = children[i];
                return children[i];
            }
        }
        return null;
    }

    private void CaptureSwordRestPose()
    {
        if (swordRestCaptured) return;
        Transform sword = GetSwordTransform();
        if (sword == null) return;
        swordRestLocalPosition = sword.localPosition;
        swordRestLocalRotation = sword.localRotation;
        swordRestCaptured = true;
    }

    private IEnumerator AnimateSwordPose(Vector3 localPositionOffset, Vector3 localEulerOffset, float duration)
    {
        Transform sword = GetSwordTransform();
        if (sword == null) yield break;
        CaptureSwordRestPose();

        Vector3 fromPosition = sword.localPosition;
        Quaternion fromRotation = sword.localRotation;
        Vector3 toPosition = swordRestLocalPosition + localPositionOffset;
        Quaternion toRotation = swordRestLocalRotation * Quaternion.Euler(localEulerOffset);
        duration = Mathf.Max(0.06f, duration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = t * t * (3f - 2f * t);
            sword.localPosition = Vector3.Lerp(fromPosition, toPosition, eased);
            sword.localRotation = Quaternion.Slerp(fromRotation, toRotation, eased);
            yield return null;
        }

        sword.localPosition = toPosition;
        sword.localRotation = toRotation;
    }

    private IEnumerator ResetSwordPose(float duration)
    {
        Transform sword = GetSwordTransform();
        if (sword == null || !swordRestCaptured) yield break;
        yield return StartCoroutine(AnimateSwordPose(
            swordRestLocalPosition - swordRestLocalPosition,
            Vector3.zero, duration));
    }

    private void SetSwordSweep(float yaw, float pitch, float roll)
    {
        Transform sword = GetSwordTransform();
        if (sword == null) return;
        CaptureSwordRestPose();
        sword.localRotation = swordRestLocalRotation * Quaternion.Euler(pitch, yaw, roll);
    }

    // 2. Black Lance: a long, clearly telegraphed line attack.
    private IEnumerator BlackLance()
    {
        if (playerTarget == null) yield break;

        FacePlayer();
        // Project the telegraph onto the nearest walkable surface at shin height.
        // This keeps the warning out of the first-person camera while preserving
        // a clear, dodgeable path from the Rook to the player's original position.
        Vector3 start = GetGroundWarningPoint(transform);
        Vector3 end = GetGroundWarningPoint(playerTarget);
        GameObject warning = CreateBeam("Black Lance Warning", start, end, 0.12f, lanceWarningMaterial);

        LastPawnAudioDirector.PlaySfx("BossTelegraph", transform.position, 0.9f);
        yield return StartCoroutine(LeanRoutine(Quaternion.Euler(-3f, 0f, 0f), 0.16f));
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.02f, -0.30f),
            new Vector3(-18f, -32f, -42f), 0.36f));
        yield return new WaitForSeconds(0.34f);

        LastPawnAudioDirector.PlaySfx("BossBladeRelease", transform.position, 0.92f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.02f, 0.30f),
            new Vector3(12f, 28f, 66f), 0.11f));

        if (warning != null) Destroy(warning);
        Vector3 currentPlayer = GetGroundWarningPoint(playerTarget);
        if (DistanceToSegment(currentPlayer, start, end) <= 0.72f)
            DamagePlayer(lanceDamage);

        Color lanceImpact = new Color(0.92f, 0.045f, 0.09f, 1f);
        SpawnImpact(start, 0.42f, lanceWarningMaterial, lanceImpact);
        SpawnImpact(end, 0.62f, lanceWarningMaterial, lanceImpact);
        LastPawnAudioDirector.PlaySfx("BossImpact", end, 0.95f);
        CameraShake.TriggerShake(0.28f, 0.18f);
        yield return new WaitForSeconds(0.16f);
        yield return StartCoroutine(LeanRoutine(Quaternion.identity, 0.22f));
        yield return StartCoroutine(ResetSwordPose(0.28f));
        yield return new WaitForSeconds(0.12f);
    }

    // 3. Guillotine Drop: a delayed impact on the player's predicted position.
    private IEnumerator GuillotineDrop()
    {
        if (playerTarget == null) yield break;

        FacePlayer();
        Vector3 target = PredictedPlayerPosition(0.42f);
        target.y = transform.position.y + 0.06f;
        GameObject warning = SpawnWarningRing(target, 2.35f, 0.12f, guillotineWarningMaterial);

        LastPawnAudioDirector.PlaySfx("BossTelegraph", transform.position, 0.86f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.12f, -0.16f),
            new Vector3(-88f, -14f, 24f), 0.46f));
        yield return StartCoroutine(LeanRoutine(Quaternion.Euler(-9f, 0f, 0f), 0.24f));
        yield return new WaitForSeconds(0.40f);

        LastPawnAudioDirector.PlaySfx("BossBladeRelease", swordCombat != null && swordCombat.swordTransform != null
            ? swordCombat.swordTransform.position : transform.position, 1f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, -0.04f, 0.24f),
            new Vector3(122f, 6f, -12f), 0.105f));
        if (warning != null) Destroy(warning);

        Vector3 impact = target;
        SpawnImpact(impact, 2.5f, guillotineWarningMaterial, new Color(1f, 0.48f, 0.12f, 1f));
        if (Vector3.Distance(Flat(playerTarget.position), Flat(target)) <= 2.35f)
            DamagePlayer(guillotineDamage);

        LastPawnAudioDirector.PlaySfx("BossHeavyImpact", impact, 1f);
        CameraShake.TriggerShake(0.42f, 0.27f);
        yield return new WaitForSeconds(0.20f);
        yield return StartCoroutine(LeanRoutine(Quaternion.identity, 0.28f));
        yield return StartCoroutine(ResetSwordPose(0.30f));
        yield return new WaitForSeconds(0.12f);
    }

    // 4. Cross Rift: two crossing lanes with a clear warning window.
    private IEnumerator CrossRift()
    {
        if (playerTarget == null) yield break;

        FacePlayer();
        Vector3 center = PredictedPlayerPosition(0.32f);
        center.y = transform.position.y + 0.06f;
        GameObject first = CreateBeam("Cross Rift Warning A",
            center + Vector3.left * 5.5f, center + Vector3.right * 5.5f,
            0.24f, crossWarningMaterial);
        GameObject second = CreateBeam("Cross Rift Warning B",
            center + Vector3.forward * 5.5f, center + Vector3.back * 5.5f,
            0.24f, crossWarningMaterial);

        LastPawnAudioDirector.PlaySfx("BossTelegraph", transform.position, 0.82f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.04f, -0.22f),
            new Vector3(-24f, -68f, -48f), 0.34f));
        yield return new WaitForSeconds(0.62f);

        LastPawnAudioDirector.PlaySfx("BossBladeRelease", transform.position, 0.9f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0.02f, 0f, 0.18f),
            new Vector3(52f, 76f, 82f), 0.10f));
        yield return new WaitForSeconds(0.08f);
        LastPawnAudioDirector.PlaySfx("BossSwing", transform.position, 0.8f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(-0.02f, 0.02f, 0.25f),
            new Vector3(46f, -82f, -86f), 0.105f));

        Vector3 playerPoint = playerTarget.position + Vector3.up * 0.1f;
        float distanceA = DistanceToSegment(playerPoint, center + Vector3.left * 5.5f, center + Vector3.right * 5.5f);
        float distanceB = DistanceToSegment(playerPoint, center + Vector3.forward * 5.5f, center + Vector3.back * 5.5f);
        if (first != null) Destroy(first);
        if (second != null) Destroy(second);
        if (distanceA <= 0.95f || distanceB <= 0.95f)
            DamagePlayer(crossRiftDamage);

        SpawnImpact(center, 1.9f, crossWarningMaterial, new Color(0.72f, 0.28f, 1f, 1f));
        LastPawnAudioDirector.PlaySfx("BossHeavyImpact", center, 0.8f);
        CameraShake.TriggerShake(0.34f, 0.2f);
        yield return new WaitForSeconds(0.18f);
        yield return StartCoroutine(ResetSwordPose(0.28f));
        yield return new WaitForSeconds(0.12f);
    }

    // 4. Void Pulse: an expanding ring; dodge through or away from its edge.
    private IEnumerator VoidPulse()
    {
        if (playerTarget == null) yield break;

        FacePlayer();
        Vector3 origin = transform.position + Vector3.up * 0.08f;
        LastPawnAudioDirector.PlaySfx("BossTelegraph", transform.position, 0.9f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.14f, -0.22f),
            new Vector3(-62f, 0f, 14f), 0.48f));
        yield return new WaitForSeconds(0.32f);
        LineRenderer ring = CreatePulseRing(origin);
        LastPawnAudioDirector.PlaySfx("BossShockwave", transform.position, 0.9f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, -0.03f, 0.24f),
            new Vector3(76f, 0f, -4f), 0.12f));
        SpawnImpact(origin, 1.2f, pulseMaterial, new Color(0.9f, 0.12f, 0.3f, 1f));

        float elapsed = 0f;
        const float duration = 1.45f;
        float previousRadius = 0.45f;
        bool hit = false;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float radius = Mathf.Lerp(0.45f, 8.5f, t);
            UpdatePulseRing(ring, origin, radius);

            if (!hit && playerTarget != null)
            {
                Vector3 playerFlat = Flat(playerTarget.position);
                Vector3 originFlat = Flat(origin);
                float playerDistance = Vector3.Distance(playerFlat, originFlat);
                if (playerDistance >= previousRadius - 0.28f && playerDistance <= radius + 0.28f)
                {
                    hit = true;
                    DamagePlayer(voidPulseDamage);
                    LastPawnAudioDirector.PlaySfx("PlayerHit", playerTarget.position, 0.8f);
                }
            }
            previousRadius = radius;
            yield return null;
        }

        if (ring != null) Destroy(ring.gameObject);
        LastPawnAudioDirector.PlaySfx("BossHeavyImpact", origin, 0.8f);
        CameraShake.TriggerShake(0.36f, 0.22f);
        yield return StartCoroutine(ResetSwordPose(0.28f));
        yield return new WaitForSeconds(0.12f);
    }

    // 5. Tendril Maelstrom: four warned radial tendrils rotate around the Rook.
    private IEnumerator TendrilMaelstrom()
    {
        if (playerTarget == null) yield break;

        FacePlayer();
        const int beamCount = 4;
        GameObject[] beams = new GameObject[beamCount];
        float baseAngle = transform.eulerAngles.y;
        Vector3 origin = transform.position + Vector3.up * 0.28f;

        LastPawnAudioDirector.PlaySfx("BossTendrilTelegraph", transform.position, 0.92f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.12f, -0.20f),
            new Vector3(-42f, -28f, 56f), 0.42f));

        for (int i = 0; i < beamCount; i++)
        {
            float angle = baseAngle + i * (360f / beamCount);
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            beams[i] = CreateBeam("Tendril Maelstrom Warning", origin + direction * 0.25f,
                origin + direction * 7.2f, 0.22f, tendrilWarningMaterial);
        }

        yield return new WaitForSeconds(0.58f);
        LastPawnAudioDirector.PlaySfx("BossTendrilRelease", transform.position, 0.95f);
        yield return StartCoroutine(AnimateSwordPose(new Vector3(0f, 0.04f, 0.18f),
            new Vector3(42f, 32f, -52f), 0.11f));

        float elapsed = 0f;
        const float sweepDuration = 1.35f;
        bool hit = false;
        while (elapsed < sweepDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / sweepDuration);
            float sweepAngle = 300f * t;
            SetSwordSweep(-52f + sweepAngle * 0.75f,
                30f + Mathf.Sin(t * Mathf.PI * 2f) * 12f,
                -52f + sweepAngle * 0.55f);

            for (int i = 0; i < beamCount; i++)
            {
                float angle = baseAngle + i * (360f / beamCount) + sweepAngle;
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                Vector3 start = origin + direction * 0.25f;
                Vector3 end = origin + direction * 7.2f;
                if (beams[i] != null) PositionBeam(beams[i], start, end, 0.22f);

                if (!hit && playerTarget != null)
                {
                    Vector3 playerPoint = GetGroundWarningPoint(playerTarget) + Vector3.up * 0.12f;
                    if (DistanceToSegment(playerPoint, start, end) <= 0.95f)
                    {
                        hit = true;
                        DamagePlayer(maelstromDamage);
                    }
                }
            }
            yield return null;
        }

        for (int i = 0; i < beams.Length; i++)
            if (beams[i] != null) Destroy(beams[i]);

        SpawnImpact(transform.position + Vector3.up * 0.08f, 2.2f, tendrilWarningMaterial, new Color(1f, 0.12f, 0.38f, 1f));
        LastPawnAudioDirector.PlaySfx("BossTendrilImpact", transform.position, 1f);
        CameraShake.TriggerShake(0.38f, 0.24f);
        yield return StartCoroutine(ResetSwordPose(0.32f));
        yield return new WaitForSeconds(0.12f);
    }

    private Vector3 PredictedPlayerPosition(float leadTime)
    {
        Vector3 result = playerTarget.position;
        CharacterController controller = playerTarget.GetComponent<CharacterController>();
        if (controller == null)
            controller = playerTarget.GetComponentInParent<CharacterController>();

        if (controller != null)
        {
            Vector3 velocity = controller.velocity;
            velocity.y = 0f;
            result += velocity * Mathf.Max(0f, leadTime);
        }

        return result;
    }

    private void FacePlayer()
    {
        if (playerTarget != null)
        {
            Vector3 direction = playerTarget.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction.normalized);
        }
        attackBaseRotation = transform.rotation;
    }

    private IEnumerator LeanRoutine(Quaternion localOffset, float duration)
    {
        duration = Mathf.Max(0.01f, duration);
        Quaternion start = transform.rotation;
        Quaternion target = attackBaseRotation * localOffset;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transform.rotation = Quaternion.Slerp(start, target, t);
            yield return null;
        }

        transform.rotation = target;
    }

    private void DamagePlayer(int amount)
    {
        if (playerTarget == null)
            return;

        PlayerHealth health = playerTarget.GetComponentInParent<PlayerHealth>();
        if (health == null)
            health = playerTarget.GetComponent<PlayerHealth>();

        if (health == null || health.IsDead)
            return;

        health.TakeDamage(Mathf.Max(1, amount));
        LastPawnAudioDirector.PlaySfx("PlayerHit", playerTarget.position, 0.8f);
    }

    private GameObject SpawnWarningRing(Vector3 position, float radius, float height, Material overrideMaterial = null)
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Rook Attack Warning";
        RookMoveVfxRegistry.Register(bossBrain, ring);
        ring.transform.position = position;
        ring.transform.localScale = new Vector3(radius * 2f, height, radius * 2f);

        Collider collider = ring.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        Renderer renderer = ring.GetComponent<Renderer>();
        Material selectedMaterial = overrideMaterial != null ? overrideMaterial : warningMaterial;
        if (renderer != null && selectedMaterial != null)
            renderer.sharedMaterial = selectedMaterial;
        Destroy(ring, 2.4f);

        return ring;
    }

    private void SpawnImpact(Vector3 position, float radius)
    {
        SpawnImpact(position, radius, pulseMaterial, new Color(0.96f, 0.08f, 0.12f, 1f));
    }

    private void SpawnImpact(Vector3 position, float radius, Material visualMaterial, Color particleColor)
    {
        GameObject impact = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        impact.name = "Rook Attack Impact";
        RookMoveVfxRegistry.Register(bossBrain, impact);
        impact.transform.position = position;
        impact.transform.localScale = new Vector3(0.12f, 0.018f, 0.12f);

        Collider collider = impact.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        Renderer renderer = impact.GetComponent<Renderer>();
        if (renderer != null && visualMaterial != null) renderer.sharedMaterial = visualMaterial;
        StartCoroutine(ExpandImpact(impact.transform, radius, 0.28f));
        SpawnImpactParticles(position, radius, particleColor);
    }

    private IEnumerator ExpandImpact(Transform ring, float radius, float duration)
    {
        if (ring == null) yield break;
        float elapsed = 0f;
        duration = Mathf.Max(0.08f, duration);
        while (elapsed < duration && ring != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            float diameter = Mathf.Lerp(0.12f, Mathf.Max(0.5f, radius * 2f), eased);
            ring.localScale = new Vector3(diameter, 0.018f, diameter);
            yield return null;
        }
        if (ring != null) Destroy(ring.gameObject);
    }

    private void SpawnImpactParticles(Vector3 position, float radius, Color particleColor)
    {
        GameObject particleRoot = new GameObject("Rook Low Poly Impact Particles");
        RookMoveVfxRegistry.Register(bossBrain, particleRoot);
        particleRoot.transform.position = position + Vector3.up * 0.08f;
        ParticleSystem particles = particleRoot.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.duration = 0.42f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Max(1.2f, radius * 0.65f), Mathf.Max(2.2f, radius * 1.2f));
        main.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.13f);
        Color bright = Color.Lerp(particleColor, Color.white, 0.22f);
        Color dark = Color.Lerp(particleColor, new Color(0.12f, 0.015f, 0.035f, 1f), 0.48f);
        main.startColor = new ParticleSystem.MinMaxGradient(bright, dark);
        main.maxParticles = 36;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 22) });

        ParticleSystem.ShapeModule shape = particles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 24f;
        shape.radius = Mathf.Max(0.16f, radius * 0.22f);
        shape.rotation = new Vector3(-90f, 0f, 0f);

        ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new GradientColorKey[] { new GradientColorKey(bright, 0f), new GradientColorKey(dark, 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(gradient);

        ParticleSystemRenderer particleRenderer = particleRoot.GetComponent<ParticleSystemRenderer>();
        if (particleRenderer != null && pulseMaterial != null)
            particleRenderer.sharedMaterial = pulseMaterial;

        particles.Play();
        Destroy(particleRoot, 1.0f);
    }

    private GameObject CreateBeam(string objectName, Vector3 start, Vector3 end,
        float width, Material material)
    {
        Vector3 difference = end - start;
        if (difference.sqrMagnitude < 0.0001f)
            return null;

        // A LineRenderer has no solid volume or collider. The previous stretched
        // Cube made a bright, camera-facing angular slab when its endpoint reached
        // the player. Keep the attack telegraph as a narrow world-space ribbon.
        GameObject beam = new GameObject(objectName);
        RookMoveVfxRegistry.Register(bossBrain, beam);
        LineRenderer line = beam.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 3;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        float ribbonWidth = Mathf.Clamp(width * 0.42f, 0.035f, 0.095f);
        line.startWidth = ribbonWidth;
        line.endWidth = ribbonWidth * 0.72f;
        if (material != null)
            line.sharedMaterial = material;
        return beam;
    }

    private static void PositionBeam(GameObject beam, Vector3 start, Vector3 end, float width)
    {
        if (beam == null)
            return;

        LineRenderer line = beam.GetComponent<LineRenderer>();
        if (line == null)
            return;

        line.SetPosition(0, start);
        line.SetPosition(1, end);
        float ribbonWidth = Mathf.Clamp(width * 0.42f, 0.035f, 0.095f);
        line.startWidth = ribbonWidth;
        line.endWidth = ribbonWidth * 0.72f;
    }

    private Vector3 GetGroundWarningPoint(Transform subject)
    {
        if (subject == null)
            return transform.position + Vector3.up * 0.12f;

        Vector3 fallback = subject.position + Vector3.up * 0.12f;
        Vector3 rayOrigin = subject.position + Vector3.up * 2.5f;
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 7f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i].collider;
            if (hit == null || !hit.enabled || hit.isTrigger || hit == arenaBounds || IsOwnCollider(hit))
                continue;

            Transform hitTransform = hit.transform;
            if (playerTarget != null && (hitTransform == playerTarget || hitTransform.IsChildOf(playerTarget)))
                continue;
            if (hits[i].normal.y < 0.68f)
                continue;
            if (hits[i].point.y > subject.position.y + 0.45f || hits[i].point.y < subject.position.y - 2.5f)
                continue;

            return new Vector3(subject.position.x, hits[i].point.y + 0.12f, subject.position.z);
        }

        return fallback;
    }

    private LineRenderer CreatePulseRing(Vector3 origin)
    {
        GameObject ringObject = new GameObject("Rook Void Pulse");
        RookMoveVfxRegistry.Register(bossBrain, ringObject);
        LineRenderer line = ringObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = 48;
        line.widthMultiplier = 0.14f;
        line.numCornerVertices = 3;
        line.numCapVertices = 3;
        if (pulseMaterial != null)
            line.sharedMaterial = pulseMaterial;

        UpdatePulseRing(line, origin, 0.45f);
        return line;
    }

    private static void UpdatePulseRing(LineRenderer ring, Vector3 origin, float radius)
    {
        if (ring == null)
            return;

        int count = ring.positionCount;
        for (int i = 0; i < count; i++)
        {
            float angle = (Mathf.PI * 2f * i) / count;
            Vector3 point = origin + new Vector3(
                Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            ring.SetPosition(i, point);
        }
    }

    private static float DistanceToSegment(Vector3 point, Vector3 start, Vector3 end)
    {
        Vector3 segment = end - start;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared < 0.0001f)
            return Vector3.Distance(point, start);

        float t = Mathf.Clamp01(Vector3.Dot(point - start, segment) / lengthSquared);
        Vector3 closest = start + segment * t;
        return Vector3.Distance(point, closest);
    }

    private static Material CreateMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;

        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }
        return material;
    }

    private void OnDestroy()
    {
        DestroyMoveMaterials();
    }
}
