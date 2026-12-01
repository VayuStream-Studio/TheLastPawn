using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class RookSwordCombat : MonoBehaviour
{
    [Header("References")]
    public Transform playerTarget;
    public Transform swordTransform; 

    [Header("Combat Settings & Ranges")]
    public float meleeRange = 3.5f;
    public float midRange = 7.0f;
    public float attackCooldown = 3.5f;
    public float rotationSpeed = 6.0f; // How fast it turns to face you
    private float attackTimer = 0f;
    private int lastAttackIndex = -1;

    // Sword local transforms for resting vs combat ready
    private Vector3 restPos = new Vector3(0.15f, 1.1f, -0.3f);
    private Vector3 restRot = new Vector3(45f, 0f, -45f);
    
    private Vector3 readyPos = new Vector3(0f, 0.2f, 0.4f);
    private Vector3 readyRot = new Vector3(0f, 0f, 0f);

    private bool isAttacking = false;
    private bool isDashing = false;
    private bool hitPlayerThisAttack;
    private RookBossController bossBrain;
    private readonly List<Material> transientEffectMaterials = new List<Material>();

    public bool IsAttacking => isAttacking;

    public void CancelForBossDeath()
    {
        StopAllCoroutines();
        isAttacking = false;
        isDashing = false;
        hitPlayerThisAttack = false;
        for (int i = 0; i < transientEffectMaterials.Count; i++)
            if (transientEffectMaterials[i] != null) Destroy(transientEffectMaterials[i]);
        transientEffectMaterials.Clear();
    }

    void Start()
    {
        bossBrain = GetComponent<RookBossController>();

        if (playerTarget == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerTarget = p.transform;
        }

        if (swordTransform == null)
        {
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "ModelSword005")
                {
                    swordTransform = children[i];
                    break;
                }
            }
        }

        if (swordTransform == null)
        {
            Debug.LogWarning("RookSwordCombat: swordTransform is missing. Boss movement remains enabled, but sword attacks are disabled.", this);
            enabled = false;
            return;
        }

        swordTransform.localPosition = restPos;
        swordTransform.localEulerAngles = restRot;
    }

    void Update()
    {
        if (playerTarget == null || swordTransform == null) return;
        if (bossBrain != null && (bossBrain.IsDead || bossBrain.IsExternalMoveRunning || bossBrain.IsExternalMoveOpportunityOpen || bossBrain.IsActing || bossBrain.IsStaggered))
            return;

        // Always face the player smoothly, unless actively executing a fast dash lunge
        if (!isDashing)
        {
            Vector3 dirToPlayer = playerTarget.position - transform.position;
            dirToPlayer.y = 0f; // Keep it level on the ground plane
            if (dirToPlayer != Vector3.zero)
            {
                Quaternion targetRot = Quaternion.LookRotation(dirToPlayer);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * rotationSpeed);
            }
        }

        if (isAttacking) return;

        attackTimer -= Time.deltaTime;
        if (attackTimer <= 0f)
        {
            DecideAttackBehavior();
            attackTimer = attackCooldown;
        }
    }

    void DecideAttackBehavior()
    {
        float distanceToPlayer = Vector3.Distance(transform.position, playerTarget.position);
        int chosenAttack = -1;

        if (distanceToPlayer <= meleeRange)
        {
            chosenAttack = 0; 
        }
        else if (distanceToPlayer <= midRange)
        {
            chosenAttack = (Random.value > 0.5f) ? 1 : 2; 
        }
        else
        {
            chosenAttack = 3; 
        }

        if (chosenAttack == lastAttackIndex && distanceToPlayer <= midRange)
        {
            chosenAttack = (lastAttackIndex == 1) ? 2 : 1;
        }

        lastAttackIndex = chosenAttack;

        switch (chosenAttack)
        {
            case 0:
                StartCoroutine(MeleeSlashAndSheathe());
                break;
            case 1:
                StartCoroutine(AirSlashAttack());
                break;
            case 2:
                StartCoroutine(OverheadAreaSlamWithIndicator());
                break;
            case 3:
                StartCoroutine(SamuraiDashAttack());
                break;
        }
    }

    // --- ATTACK: Overhead Slam ---
    IEnumerator OverheadAreaSlamWithIndicator()
    {
        if (swordTransform == null || playerTarget == null) { isAttacking = false; yield break; }
        isAttacking = true;
        RookFirstAttackDodgeHint.ShowOnce();
        hitPlayerThisAttack = false;
        LastPawnAudioDirector.PlaySfx("BossSwing", transform.position, 0.7f);
        yield return StartCoroutine(TransitionSword(readyPos, readyRot, 0.3f));

        GameObject redCircle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        redCircle.name = "SlamWarningCircle";
        RookMoveVfxRegistry.Register(bossBrain, redCircle);
        redCircle.transform.position = transform.position + new Vector3(0, 0.05f, 0);
        redCircle.transform.localScale = new Vector3(5f, 0.02f, 5f);
        
        Collider circCol = redCircle.GetComponent<Collider>();
        if (circCol != null) Destroy(circCol);

        MeshRenderer circRend = redCircle.GetComponent<MeshRenderer>();
        if (circRend != null)
        {
            Material redMat = CreateEffectMaterial(new Color(1f, 0.025f, 0.015f, 0.88f));
            if (redMat != null) circRend.sharedMaterial = redMat;
        }

        float elapsed = 0f;
        Quaternion startRot = swordTransform.localRotation;
        Quaternion peakRot = Quaternion.Euler(110f, 0f, 0f);

        while (elapsed < 0.6f)
        {
            elapsed += Time.deltaTime;
            swordTransform.localRotation = Quaternion.Slerp(startRot, peakRot, elapsed / 0.6f);
            yield return null;
        }

        Destroy(redCircle);

        elapsed = 0f;
        while (elapsed < 0.15f)
        {
            elapsed += Time.deltaTime;
            swordTransform.localRotation = Quaternion.Slerp(peakRot, Quaternion.Euler(-30f, 0f, 0f), elapsed / 0.15f);
            yield return null;
        }

        CameraShake.TriggerShake(0.35f, 0.25f);
        LastPawnAudioDirector.PlaySfx("BossImpact", transform.position, 0.95f);
        CheckCircularAoEHit(5.0f);

        yield return new WaitForSeconds(0.8f);
        yield return StartCoroutine(TransitionSword(restPos, restRot, 0.4f));
        isAttacking = false;
    }

    // --- ATTACK: Samurai Dash ---
    IEnumerator SamuraiDashAttack()
    {
        if (swordTransform == null || playerTarget == null) { isAttacking = false; yield break; }
        isAttacking = true;
        RookFirstAttackDodgeHint.ShowOnce();
        hitPlayerThisAttack = false;
        LastPawnAudioDirector.PlaySfx("BossSwing", transform.position, 0.8f);
        yield return StartCoroutine(TransitionSword(readyPos, readyRot, 0.2f));

        // Lock rotation toward player right before locking in the dash trajectory
        Vector3 dir = (playerTarget.position - transform.position);
        dir.y = 0;
        transform.rotation = Quaternion.LookRotation(dir);

        isDashing = true; // Pauses regular Update rotation so it dashes straight

        Vector3 startPos = transform.position;
        Vector3 targetPos = playerTarget.position + (playerTarget.forward * 1.5f);

        yield return new WaitForSeconds(0.4f); // Telegraph pause

        float elapsed = 0f;
        while (elapsed < 0.2f)
        {
            elapsed += Time.deltaTime;
            float dashT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.2f));
            transform.position = Vector3.Lerp(startPos, targetPos, dashT);

            TryHitPlayer(1, 2.0f);
            yield return null;
        }

        isDashing = false;
        CameraShake.TriggerShake(0.25f, 0.15f);
        LastPawnAudioDirector.PlaySfx("BossImpact", transform.position, 0.8f);
        yield return new WaitForSeconds(0.6f);
        yield return StartCoroutine(TransitionSword(restPos, restRot, 0.4f));
        isAttacking = false;
    }

    // --- ATTACK: Melee Slash + Sheathe ---
    IEnumerator MeleeSlashAndSheathe()
    {
        if (swordTransform == null || playerTarget == null) { isAttacking = false; yield break; }
        isAttacking = true;
        RookFirstAttackDodgeHint.ShowOnce();
        hitPlayerThisAttack = false;
        LastPawnAudioDirector.PlaySfx("BossCharge", transform.position, 0.5f);
        yield return StartCoroutine(TransitionSword(readyPos, new Vector3(-24f, -18f, 22f), 0.24f));
        yield return new WaitForSeconds(0.12f); // readable anticipation / held threat

        LastPawnAudioDirector.PlaySfx("BossSwing", swordTransform.position, 0.95f);
        float elapsed = 0f;
        const float slashDuration = 0.22f;
        while (elapsed < slashDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / slashDuration);
            float sharpArc = Mathf.SmoothStep(0f, 1f, t);
            float angle = Mathf.Lerp(-62f, 118f, sharpArc);
            swordTransform.localRotation = Quaternion.Euler(8f * Mathf.Sin(t * Mathf.PI), angle, -18f * Mathf.Sin(t * Mathf.PI));

            TryHitPlayer(1, 2.35f);
            yield return null;
        }

        // Deliberate follow-through rather than an immediate snap back.
        swordTransform.localRotation = Quaternion.Euler(24f, 138f, -32f);
        LastPawnAudioDirector.PlaySfx(hitPlayerThisAttack ? "PlayerHit" : "BossImpact",
            hitPlayerThisAttack ? playerTarget.position : swordTransform.position, 0.72f);
        yield return new WaitForSeconds(0.16f);
        yield return StartCoroutine(TransitionSword(restPos, restRot, 0.34f));
        isAttacking = false;
    }

    // --- ATTACK: Air Slash Projectile ---
    IEnumerator AirSlashAttack()
    {
        if (swordTransform == null || playerTarget == null) { isAttacking = false; yield break; }
        isAttacking = true;
        RookFirstAttackDodgeHint.ShowOnce();
        hitPlayerThisAttack = false;
        LastPawnAudioDirector.PlaySfx("BossSwing", transform.position, 0.7f);
        yield return StartCoroutine(TransitionSword(readyPos, readyRot, 0.2f));
        yield return new WaitForSeconds(0.2f);
        
        GameObject airWave = GameObject.CreatePrimitive(PrimitiveType.Cube);
        airWave.name = "AirSlashWave";
        RookMoveVfxRegistry.Register(bossBrain, airWave);
        airWave.transform.position = swordTransform.position;
        Vector3 waveDirection = playerTarget.position - airWave.transform.position;
        if (waveDirection.sqrMagnitude < 0.001f)
            waveDirection = transform.forward;
        airWave.transform.rotation = Quaternion.LookRotation(waveDirection.normalized);
        airWave.transform.localScale = new Vector3(1.5f, 0.4f, 0.2f);

        MeshRenderer mr = airWave.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            Material waveMat = CreateEffectMaterial(new Color(0.1f, 0.025f, 0.04f, 1f));
            if (waveMat != null) mr.sharedMaterial = waveMat;
        }

        Collider projectileCollider = airWave.GetComponent<Collider>();
        if (projectileCollider != null) projectileCollider.isTrigger = true;

        RookAirSlashProjectile projectile = airWave.AddComponent<RookAirSlashProjectile>();
        projectile.Initialize(playerTarget, 14f, 1, 2.5f, transform);

        yield return new WaitForSeconds(0.5f);
        yield return StartCoroutine(TransitionSword(restPos, restRot, 0.4f));
        isAttacking = false;
    }

    IEnumerator TransitionSword(Vector3 targetPos, Vector3 targetRotEuler, float duration)
    {
        if (swordTransform == null) yield break;
        duration = Mathf.Max(0.01f, duration);

        Vector3 startPos = swordTransform.localPosition;
        Quaternion startRot = swordTransform.localRotation;
        Quaternion targetRot = Quaternion.Euler(targetRotEuler);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            swordTransform.localPosition = Vector3.Lerp(startPos, targetPos, eased);
            swordTransform.localRotation = Quaternion.Slerp(startRot, targetRot, eased);
            yield return null;
        }

        swordTransform.localPosition = targetPos;
        swordTransform.localRotation = targetRot;
    }

    private void TryHitPlayer(int damage, float range)
    {
        if (hitPlayerThisAttack || playerTarget == null)
            return;

        if (Vector3.Distance(transform.position, playerTarget.position) > range)
            return;

        PlayerHealth health = playerTarget.GetComponentInParent<PlayerHealth>();
        if (health == null)
            health = playerTarget.GetComponent<PlayerHealth>();

        if (health == null || health.IsDead)
            return;

        hitPlayerThisAttack = true;
        health.TakeDamage(damage);
        LastPawnAudioDirector.PlaySfx("PlayerHit", playerTarget.position, 0.7f);
        CameraShake.TriggerShake(0.2f, 0.12f);
    }

    private void CheckCircularAoEHit(float radius)
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, radius);
        HashSet<int> damagedPlayers = new HashSet<int>();

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null)
                continue;

            PlayerHealth health = hits[i].GetComponentInParent<PlayerHealth>();
            if (health == null || health.IsDead ||
                !damagedPlayers.Add(health.GetInstanceID()))
                continue;

            health.TakeDamage(2);
            LastPawnAudioDirector.PlaySfx("PlayerHit", health.transform.position, 0.85f);
            CameraShake.TriggerShake(0.3f, 0.2f);
        }
    }

    private Material CreateEffectMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
            return null;

        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
        transientEffectMaterials.Add(material);
        return material;
    }

    private void OnDestroy()
    {
        for (int i = 0; i < transientEffectMaterials.Count; i++)
            if (transientEffectMaterials[i] != null) Destroy(transientEffectMaterials[i]);
        transientEffectMaterials.Clear();
    }
}
