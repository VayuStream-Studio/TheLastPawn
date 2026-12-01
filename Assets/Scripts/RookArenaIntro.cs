using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Cinemachine;
using UnityEngine.InputSystem;
using StarterAssets;

/// <summary>
/// One-shot Rook entrance sequence. The Rook's movement scripts and Rigidbody are
/// held in a deterministic state while the camera is temporarily driven directly,
/// then restored before combat is enabled.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-150)]
public sealed class RookArenaIntro : MonoBehaviour
{
    [Header("References")]
    public RookBossController boss;
    public Transform player;

    [Header("Arena Trigger & Timing")]
    [Min(1f)] public float triggerRadius = 8f;
    [Min(0.1f)] public float cameraMoveDuration = 0.72f;
    [Min(0.1f)] public float riseDuration = 0.52f;
    [Min(0.1f)] public float returnDuration = 0.72f;

    [Header("Framing")]
    [Min(1f)] public float cameraDistance = 3.8f;
    [Min(0f)] public float lowAngleHeight = 0.92f;
    [Range(30f, 70f)] public float cinematicFov = 47f;
    [Min(0f)] public float riseAmount = 0.24f;

    [Header("Cutscene Controls")]
    public Key skipKey = Key.Space;
    public Key pauseKey = Key.P;
    public bool allowSkip = true;

    private Camera renderCamera;
    private CinemachineBrain brain;
    private bool brainWasEnabled;
    private Vector3 originalCameraPosition;
    private Quaternion originalCameraRotation;
    private float originalFov;
    private readonly List<Behaviour> playerBehaviours = new List<Behaviour>();
    private readonly List<bool> playerBehaviourStates = new List<bool>();
    private readonly List<Behaviour> bossBehaviours = new List<Behaviour>();
    private readonly List<bool> bossBehaviourStates = new List<bool>();
    private GameObject letterboxCanvas;
    private CanvasGroup letterboxGroup;
    private CanvasGroup fullScreenCinematicGroup;
    private RectTransform titleCardRect;
    private Text titleCardTitle;
    private Text titleCardSubtitle;
    private Text controlHintText;
    private Light rimLight;
    private RookTendrils tendrils;
    private bool sequenceStarted;
    private bool sequenceFinished;
    private bool cameraCaptured;
    private bool introInProgress;
    private bool isPaused;
    private bool audioListenerPauseBeforeIntro;
    private bool audioPauseCaptured;
    private bool bossPoseCaptured;
    private Vector3 capturedBossPosition;
    private Quaternion capturedBossRotation;

    private void Awake()
    {
        if (boss == null)
            boss = GetComponent<RookBossController>();
    }

    private void Start()
    {
        if (sequenceStarted)
            return;

        sequenceStarted = true;
        if (boss == null)
            boss = GetComponent<RookBossController>();

        // Defer the fight lock until Start rather than Awake. If this optional
        // intro component is disabled before Start, it must not leave the boss
        // controller in a disabled-fight state.
        if (boss != null)
        {
            boss.SetFightActive(false);
            HideHealthBarBeforeFight();
        }

        StartCoroutine(WaitForArenaEntry());
    }

    private void Update()
    {
        if (!introInProgress || sequenceFinished)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (allowSkip && skipKey != Key.None && keyboard[skipKey].wasPressedThisFrame)
        {
            RestoreInterruptedSequence();
            return;
        }

        if (pauseKey != Key.None && keyboard[pauseKey].wasPressedThisFrame)
        {
            SetCutscenePaused(!isPaused);
        }
    }

    private void SetCutscenePaused(bool paused)
    {
        if (isPaused == paused)
            return;

        isPaused = paused;
        if (controlHintText != null)
            controlHintText.text = paused
                ? "P  RESUME     SPACE  SKIP"
                : "SPACE  SKIP     P  PAUSE";

        // Keep game time running so the pause key remains responsive. Instead,
        // pause each cinematic interpolation and pause audio globally.
        AudioListener.pause = paused || (audioPauseCaptured && audioListenerPauseBeforeIntro);
    }

    private void RestoreCutscenePauseState()
    {
        isPaused = false;
        if (audioPauseCaptured)
        {
            AudioListener.pause = audioListenerPauseBeforeIntro;
            audioPauseCaptured = false;
        }
    }

    private IEnumerator WaitForArenaEntry()
    {
        yield return null;
        HideHealthBarBeforeFight();

        while (player == null && boss != null && !boss.IsDead)
        {
            if (boss.player != null)
                player = boss.player;
            else
            {
                GameObject found = null;
                try { found = GameObject.FindGameObjectWithTag("Player"); }
                catch (UnityException) { }
                if (found != null)
                    player = found.transform;
            }

            if (player == null)
                yield return null;
        }

        if (boss == null || boss.IsDead || player == null)
        {
            if (boss != null && !boss.IsDead)
                BeginFightAndRevealHealthBar();
            sequenceFinished = true;
            yield break;
        }

        float radiusSqr = triggerRadius * triggerRadius;
        while (boss != null && !boss.IsDead && player != null &&
               (player.position - boss.transform.position).sqrMagnitude > radiusSqr)
            yield return null;

        while (Time.timeScale <= 0f && boss != null && !boss.IsDead)
            yield return null;

        if (boss != null && !boss.IsDead && player != null)
            yield return PlayIntro();
    }

    private IEnumerator PlayIntro()
    {
        // Let scene Start methods settle before taking ownership of the camera.
        yield return null;
        if (boss == null)
            boss = GetComponent<RookBossController>();
        if (player == null && boss != null)
            player = boss.player;

        if (boss == null || boss.IsDead || player == null)
        {
            if (boss != null && !boss.IsDead)
                BeginFightAndRevealHealthBar();
            sequenceFinished = true;
            yield break;
        }

        boss.SetFightActive(false);
        introInProgress = true;
        audioListenerPauseBeforeIntro = AudioListener.pause;
        audioPauseCaptured = true;
        isPaused = false;

        // The eye assembly is a CHILD component. Cancel its unscaled FOV overlay
        // before capturing the camera, then freeze all Rook pose/attack writers.
        RookSeenOverlay.CancelActive();
        LockBossBehaviours();
        LockPlayerBehaviours();
        PrepareHealthBar();
        BuildLetterbox();
        CreateRimLight();
        CaptureCamera();

        // Keep the Rook's authored root position and sword transform untouched.
        // The previous choreography rotated ModelSword005 around its own local
        // pivot; that pivot is not a hand hinge and caused the sword to fly/clip.
        Vector3 rookStartPosition = boss.transform.position;
        Quaternion rookStartRotation = boss.transform.rotation;
        capturedBossPosition = rookStartPosition;
        capturedBossRotation = rookStartRotation;
        bossPoseCaptured = true;

        Vector3 awayFromRook = renderCamera != null
            ? renderCamera.transform.position - rookStartPosition
            : -boss.transform.forward;
        awayFromRook.y = 0f;
        if (awayFromRook.sqrMagnitude < 0.001f)
            awayFromRook = -boss.transform.forward;
        awayFromRook.Normalize();

        Vector3 bodyFocus = GetRookFocusPoint(0.62f);
        Vector3 eyeFocus = GetRookFocusPoint(0.84f);
        Vector3 side = Vector3.Cross(Vector3.up, awayFromRook).normalized;

        // All shots are placed outside the Rook's approximate renderer bounds.
        // Sphere-cast constraining then pulls each shot toward the focus if a wall
        // or prop blocks the path; it never forces the camera forward through it.
        Vector3 lowSweepPosition = rookStartPosition + awayFromRook * (cameraDistance * 1.55f) + Vector3.up * 0.38f;
        Vector3 revealPosition = rookStartPosition + awayFromRook * Mathf.Max(4.2f, cameraDistance) + Vector3.up * lowAngleHeight;
        Vector3 closePosition = rookStartPosition + awayFromRook * Mathf.Max(3.2f, cameraDistance * 0.9f)
                              + side * 0.35f + Vector3.up * 2.15f;

        LastPawnAudioDirector.PlaySfx("BossCharge", rookStartPosition, 0.72f);
        yield return FadeLetterbox(1f, 0.22f);
        yield return PlayFullScreenTitleCard();

        if (renderCamera != null)
        {
            lowSweepPosition = GetSafeCameraDestination(bodyFocus, lowSweepPosition);
            yield return MoveCamera(lowSweepPosition, LookAt(bodyFocus, lowSweepPosition), cinematicFov + 5f,
                Mathf.Max(0.55f, cameraMoveDuration));

            revealPosition = GetSafeCameraDestination(bodyFocus, revealPosition);
            yield return MoveCamera(revealPosition, LookAt(bodyFocus, revealPosition), cinematicFov,
                Mathf.Max(0.55f, riseDuration));
        }

        Quaternion facingRotation = GetFacingPlayerRotation(rookStartRotation);
        yield return TurnRook(rookStartRotation, facingRotation, Mathf.Max(0.45f, riseDuration));
        LastPawnAudioDirector.PlaySfx("RookStep", rookStartPosition, 0.88f);

        if (renderCamera != null)
        {
            closePosition = GetSafeCameraDestination(eyeFocus, closePosition);
            yield return MoveCamera(closePosition, LookAt(eyeFocus, closePosition),
                Mathf.Clamp(cinematicFov - 7f, 35f, 65f), 0.58f);
        }

        // Sell the sword impact with sound, particles and a shake on the render
        // camera itself. Never move the sword child or shake the Cinemachine target.
        Vector3 impactPoint = GetGroundImpactPoint();
        SpawnAuraBurst(rookStartPosition + Vector3.up * 1.2f);
        SpawnIntroSparks(impactPoint);
        LastPawnAudioDirector.PlaySfx("BossCharge", rookStartPosition, 1f);
        LastPawnAudioDirector.PlaySfx("BossImpact", impactPoint, 0.92f);
        LastPawnAudioDirector.PlaySfx("RookArmorClatter", impactPoint, 0.8f);
        if (renderCamera != null)
            yield return CinematicCameraImpactShake(0.48f, 0.075f);

        // The root has only rotated in place. Restore its precise starting
        // position, retain the player-facing yaw, and hand the camera back cleanly.
        boss.transform.position = rookStartPosition;
        boss.transform.rotation = facingRotation;
        if (renderCamera != null)
        {
            yield return MoveCamera(originalCameraPosition, originalCameraRotation, originalFov,
                Mathf.Max(0.6f, returnDuration));
            renderCamera.transform.SetPositionAndRotation(originalCameraPosition, originalCameraRotation);
            renderCamera.fieldOfView = originalFov;
        }

        RestoreCameraBrain();
        yield return FadeLetterbox(0f, 0.22f);
        RestoreBossBehaviours();
        RestorePlayerBehaviours();
        yield return RevealHealthBar(0.42f);

        if (boss != null && !boss.IsDead)
            boss.BeginFight();

        CleanupCinematicVisuals();
        RestoreCutscenePauseState();
        introInProgress = false;
        bossPoseCaptured = false;
        sequenceFinished = true;
    }

    private void CaptureCamera()
    {
        renderCamera = Camera.main;
        if (renderCamera == null)
            return;

        originalCameraPosition = renderCamera.transform.position;
        originalCameraRotation = renderCamera.transform.rotation;
        originalFov = renderCamera.fieldOfView;
        brain = renderCamera.GetComponent<CinemachineBrain>();
        if (brain != null)
        {
            brainWasEnabled = brain.enabled;
            brain.enabled = false;
        }
        cameraCaptured = true;
    }

    private void LockBossBehaviours()
    {
        bossBehaviours.Clear();
        bossBehaviourStates.Clear();
        if (boss == null)
            return;

        tendrils = boss.GetComponent<RookTendrils>();
        SaveAndDisableBossBehaviour(boss);
        SaveAndDisableBossBehaviour(boss.GetComponent<RookAdvancedBossMoves>());
        SaveAndDisableBossBehaviour(boss.GetComponent<RookSwordCombat>());

        // The eye tracker lives on the child "Rook Eye Assembly", not on the
        // Rook root. Disable every hierarchy instance, not just GetComponent().
        RookEyeGazeAndStare[] eyeTrackers = boss.GetComponentsInChildren<RookEyeGazeAndStare>(true);
        for (int i = 0; i < eyeTrackers.Length; i++)
            SaveAndDisableBossBehaviour(eyeTrackers[i]);

        SaveAndDisableBossBehaviour(boss.GetComponent<RookProceduralAppearance>());

        Animator[] animators = boss.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
            SaveAndDisableBossBehaviour(animators[i]);
        Animation[] legacyAnimations = boss.GetComponentsInChildren<Animation>(true);
        for (int i = 0; i < legacyAnimations.Length; i++)
            SaveAndDisableBossBehaviour(legacyAnimations[i]);

        if (tendrils != null)
            tendrils.SetPaused(true);
    }

    private void SaveAndDisableBossBehaviour(Behaviour behaviour)
    {
        if (behaviour == null)
            return;
        bossBehaviours.Add(behaviour);
        bossBehaviourStates.Add(behaviour.enabled);
        behaviour.enabled = false;
    }

    private void RestoreBossBehaviours()
    {
        for (int i = 0; i < bossBehaviours.Count; i++)
            if (bossBehaviours[i] != null)
                bossBehaviours[i].enabled = bossBehaviourStates[i];
        bossBehaviours.Clear();
        bossBehaviourStates.Clear();
        if (tendrils != null)
            tendrils.SetPaused(false);
        tendrils = null;
    }

    private void LockPlayerBehaviours()
    {
        playerBehaviours.Clear();
        playerBehaviourStates.Clear();
        if (player == null)
            return;

        // boss.player may point at a camera/visual child in older scene setups.
        // Lock from the hierarchy root so parent-level PlayerInput and movement
        // components cannot remain live during the cinematic.
        Transform playerHierarchy = player.root != null ? player.root : player;
        PlayerDodge dodge = playerHierarchy.GetComponentInChildren<PlayerDodge>(true);
        if (dodge != null)
            dodge.CancelDodgeAndRestoreMovement();
        PlayerStaminaDash dash = playerHierarchy.GetComponentInChildren<PlayerStaminaDash>(true);
        if (dash != null)
            dash.CancelDashAndRestoreMovement();

        // PlayerInput, StarterAssetsInputs, camera look and movement can be split
        // across child objects in this prefab. Lock the whole player hierarchy,
        // preserving each component's original enabled state for exact restoration.
        Behaviour[] components = playerHierarchy.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < components.Length; i++)
        {
            Behaviour behaviour = components[i];
            if (behaviour == null)
                continue;

            bool shouldLock = behaviour is FirstPersonController || behaviour is PlayerInput ||
                              behaviour is StarterAssetsInputs || behaviour is PlayerDodge ||
                              behaviour is PlayerSword || behaviour is PlayerStaminaDash ||
                              behaviour is PlayerInteractionPrompt || behaviour is InteractiveDungeonMap;
            if (shouldLock)
                SaveAndDisablePlayerBehaviour(behaviour);
        }

        CameraHeadBob[] headBobs = playerHierarchy.GetComponentsInChildren<CameraHeadBob>(true);
        for (int i = 0; i < headBobs.Length; i++)
            SaveAndDisablePlayerBehaviour(headBobs[i]);

        // CameraShake writes to the Cinemachine follow target's local position.
        // Cancel any running coroutine and suppress new shakes for this sequence.
        CameraShake.SetSuppressed(true);
        CameraShake[] cameraShakes = playerHierarchy.GetComponentsInChildren<CameraShake>(true);
        for (int i = 0; i < cameraShakes.Length; i++)
        {
            if (cameraShakes[i] != null)
            {
                CameraShake.CancelAndReset();
                SaveAndDisablePlayerBehaviour(cameraShakes[i]);
            }
        }

        StarterAssetsInputs[] inputsComponents = playerHierarchy.GetComponentsInChildren<StarterAssetsInputs>(true);
        for (int i = 0; i < inputsComponents.Length; i++)
        {
            StarterAssetsInputs inputs = inputsComponents[i];
            if (inputs == null) continue;
            inputs.move = Vector2.zero;
            inputs.look = Vector2.zero;
            inputs.jump = false;
            inputs.sprint = false;
        }
    }

    private void SaveAndDisablePlayerBehaviour(Behaviour behaviour)
    {
        if (behaviour == null || playerBehaviours.Contains(behaviour))
            return;
        playerBehaviours.Add(behaviour);
        playerBehaviourStates.Add(behaviour.enabled);
        behaviour.enabled = false;
    }

    private void RestorePlayerBehaviours()
    {
        for (int i = 0; i < playerBehaviours.Count; i++)
            if (playerBehaviours[i] != null)
                playerBehaviours[i].enabled = playerBehaviourStates[i];
        playerBehaviours.Clear();
        playerBehaviourStates.Clear();
        CameraShake.SetSuppressed(false);
        CameraShake.CancelAndReset();

        if (player != null)
        {
            Transform playerHierarchy = player.root != null ? player.root : player;
            StarterAssetsInputs[] inputsComponents = playerHierarchy.GetComponentsInChildren<StarterAssetsInputs>(true);
            for (int i = 0; i < inputsComponents.Length; i++)
            {
                StarterAssetsInputs inputs = inputsComponents[i];
                if (inputs == null) continue;
                inputs.move = Vector2.zero;
                inputs.look = Vector2.zero;
                inputs.jump = false;
                inputs.sprint = false;
            }
        }
    }

    private IEnumerator TurnRook(Quaternion from, Quaternion to, float duration)
    {
        if (boss == null)
            yield break;

        float elapsed = 0f;
        while (elapsed < duration && boss != null)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            boss.transform.rotation = Quaternion.Slerp(from, to, t);
            yield return null;
        }
        if (boss != null)
            boss.transform.rotation = to;
    }

    private Quaternion GetFacingPlayerRotation(Quaternion fallback)
    {
        if (boss == null || player == null)
            return fallback;
        Vector3 direction = player.position - boss.transform.position;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(direction.normalized, Vector3.up)
            : fallback;
    }

    private static Quaternion LookAt(Vector3 focus, Vector3 position)
    {
        Vector3 direction = focus - position;
        return direction.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(direction.normalized, Vector3.up)
            : Quaternion.identity;
    }

    private IEnumerator MoveCamera(Vector3 targetPosition, Quaternion targetRotation, float targetFov, float duration)
    {
        if (renderCamera == null)
            yield break;

        Transform cameraTransform = renderCamera.transform;
        Vector3 startPosition = cameraTransform.position;
        Quaternion startRotation = cameraTransform.rotation;
        float startFov = renderCamera.fieldOfView;
        duration = Mathf.Max(0.05f, duration);
        float elapsed = 0f;

        while (elapsed < duration && renderCamera != null)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            Vector3 desired = Vector3.Lerp(startPosition, targetPosition, t);
            Vector3 safePosition = ConstrainCameraStep(cameraTransform.position, desired);
            cameraTransform.SetPositionAndRotation(safePosition, Quaternion.Slerp(startRotation, targetRotation, t));
            renderCamera.fieldOfView = Mathf.Lerp(startFov, targetFov, t);
            yield return null;
        }

        if (renderCamera != null)
        {
            Vector3 safePosition = ConstrainCameraStep(cameraTransform.position, targetPosition);
            cameraTransform.SetPositionAndRotation(safePosition, targetRotation);
            renderCamera.fieldOfView = targetFov;
        }
    }

    private Vector3 GetSafeCameraDestination(Vector3 focus, Vector3 destination)
    {
        Vector3 offset = destination - focus;
        float distance = offset.magnitude;
        if (distance < 0.01f)
            return destination;

        Vector3 direction = offset / distance;
        RaycastHit[] hits = Physics.SphereCastAll(focus, 0.16f, direction, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            if (IsCameraIgnored(hits[i].transform))
                continue;
            return focus + direction * Mathf.Max(0.05f, hits[i].distance - 0.22f);
        }
        return destination;
    }

    private Vector3 ConstrainCameraStep(Vector3 from, Vector3 to)
    {
        Vector3 offset = to - from;
        float distance = offset.magnitude;
        if (distance < 0.01f)
            return to;

        Vector3 direction = offset / distance;
        RaycastHit[] hits = Physics.SphereCastAll(from, 0.14f, direction, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            if (IsCameraIgnored(hits[i].transform))
                continue;
            return from + direction * Mathf.Max(0f, hits[i].distance - 0.18f);
        }
        return to;
    }

    private bool IsCameraIgnored(Transform hitTransform)
    {
        if (hitTransform == null)
            return true;
        if (boss != null && (hitTransform == boss.transform || hitTransform.IsChildOf(boss.transform)))
            return true;
        return player != null && (hitTransform == player || hitTransform.IsChildOf(player));
    }

    private IEnumerator CinematicCameraImpactShake(float duration, float magnitude)
    {
        if (renderCamera == null)
            yield break;

        Transform cameraTransform = renderCamera.transform;
        Vector3 basePosition = cameraTransform.position;
        Quaternion baseRotation = cameraTransform.rotation;
        float elapsed = 0f;
        duration = Mathf.Max(0.05f, duration);
        magnitude = Mathf.Max(0f, magnitude);

        while (elapsed < duration && renderCamera != null)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.deltaTime;
            float fade = 1f - Mathf.Clamp01(elapsed / duration);
            Vector2 jitter = Random.insideUnitCircle * magnitude * fade;
            Vector3 worldOffset = baseRotation * new Vector3(jitter.x, jitter.y, 0f);
            cameraTransform.SetPositionAndRotation(
                basePosition + worldOffset,
                baseRotation * Quaternion.Euler(-jitter.y * 7f, jitter.x * 7f, jitter.x * 4f));
            yield return null;
        }

        if (renderCamera != null)
            cameraTransform.SetPositionAndRotation(basePosition, baseRotation);
    }

    private Vector3 GetRookFocusPoint(float normalizedHeight)
    {
        if (boss == null)
            return transform.position + Vector3.up * 2f;

        Renderer[] renderers = boss.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(boss.transform.position + Vector3.up, Vector3.one * 2f);
        bool found = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled || renderer is LineRenderer)
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
                bounds.Encapsulate(renderer.bounds);
        }

        return found
            ? new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * Mathf.Clamp01(normalizedHeight), bounds.center.z)
            : boss.transform.position + Vector3.up * 2f;
    }

    private Vector3 GetGroundImpactPoint()
    {
        Vector3 fallback = boss != null ? boss.transform.position : transform.position;
        if (boss == null)
            return fallback;

        RaycastHit[] hits = Physics.RaycastAll(boss.transform.position + Vector3.up * 2f,
            Vector3.down, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            if (IsCameraIgnored(hits[i].transform) || hits[i].normal.y < 0.6f)
                continue;
            return hits[i].point + Vector3.up * 0.025f;
        }
        return fallback;
    }

    private void HideHealthBarBeforeFight()
    {
        if (boss == null || boss.healthBarUI == null)
            return;
        boss.healthBarUI.gameObject.SetActive(true);
        CanvasGroup group = boss.healthBarUI.GetComponent<CanvasGroup>();
        if (group == null)
            group = boss.healthBarUI.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
    }

    private void PrepareHealthBar()
    {
        if (boss == null || boss.healthBarUI == null)
            return;
        boss.healthBarUI.gameObject.SetActive(true);
        CanvasGroup group = boss.healthBarUI.GetComponent<CanvasGroup>();
        if (group == null)
            group = boss.healthBarUI.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        boss.healthBarUI.maxValue = boss.maxHealth;
        boss.healthBarUI.value = 0f;
    }

    private IEnumerator RevealHealthBar(float duration)
    {
        if (boss == null || boss.healthBarUI == null)
            yield break;

        Slider slider = boss.healthBarUI;
        CanvasGroup group = slider.GetComponent<CanvasGroup>();
        if (group == null)
            group = slider.gameObject.AddComponent<CanvasGroup>();
        slider.gameObject.SetActive(true);
        float elapsed = 0f;
        while (elapsed < duration && boss != null && !boss.IsDead)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            slider.value = Mathf.Lerp(0f, boss.maxHealth, t);
            group.alpha = t;
            yield return null;
        }
        if (slider != null && boss != null && !boss.IsDead)
        {
            slider.value = boss.maxHealth;
            group.alpha = 1f;
        }
    }

    /// <summary>
    /// Used when the intro is skipped, interrupted, or cannot run. PrepareHealthBar()
    /// intentionally hides the bar at intro start, so this path must restore it
    /// before combat resumes instead of leaving a permanently invisible boss bar.
    /// </summary>
    private void BeginFightAndRevealHealthBar()
    {
        if (boss == null || boss.IsDead)
            return;

        if (boss.healthBarUI != null)
        {
            Slider slider = boss.healthBarUI;
            slider.gameObject.SetActive(true);
            slider.maxValue = Mathf.Max(1, boss.maxHealth);
            slider.value = Mathf.Clamp(boss.CurrentHealth, 0, Mathf.Max(1, boss.maxHealth));

            CanvasGroup group = slider.GetComponent<CanvasGroup>();
            if (group == null)
                group = slider.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        boss.BeginFight();
    }

    private void BuildLetterbox()
    {
        if (letterboxCanvas != null)
            return;

        // A true full-screen overlay: dark cinematic wash, edge framing,
        // animated title card and subtle horizontal accent lines. The camera
        // footage remains visible through the overlay throughout the sequence.
        letterboxCanvas = new GameObject("Rook Intro Full Screen Cinematic UI",
            typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        Canvas canvas = letterboxCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1200;

        CanvasScaler scaler = letterboxCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        letterboxGroup = letterboxCanvas.GetComponent<CanvasGroup>();
        letterboxGroup.alpha = 0f;
        letterboxGroup.interactable = false;
        letterboxGroup.blocksRaycasts = false;

        // Full-frame colour wash and soft edge framing (not a small centre panel).
        CreateScreenRect(letterboxCanvas.transform, "Full Screen Shadow Wash",
            new Color(0.008f, 0.006f, 0.018f, 0.46f),
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        CreateScreenRect(letterboxCanvas.transform, "Top Cinematic Frame",
            new Color(0.005f, 0.004f, 0.01f, 0.82f),
            new Vector2(0f, 0.91f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        CreateScreenRect(letterboxCanvas.transform, "Bottom Cinematic Frame",
            new Color(0.005f, 0.004f, 0.01f, 0.82f),
            new Vector2(0f, 0f), new Vector2(1f, 0.09f), Vector2.zero, Vector2.zero);
        CreateScreenRect(letterboxCanvas.transform, "Left Edge Vignette",
            new Color(0.01f, 0.002f, 0.018f, 0.34f),
            new Vector2(0f, 0.09f), new Vector2(0.08f, 0.91f), Vector2.zero, Vector2.zero);
        CreateScreenRect(letterboxCanvas.transform, "Right Edge Vignette",
            new Color(0.01f, 0.002f, 0.018f, 0.34f),
            new Vector2(0.92f, 0.09f), new Vector2(1f, 0.91f), Vector2.zero, Vector2.zero);

        // Fine red cinematic accent lines stretch across the frame.
        CreateScreenRect(letterboxCanvas.transform, "Upper Red Accent",
            new Color(0.68f, 0.035f, 0.055f, 0.9f),
            new Vector2(0.08f, 0.905f), new Vector2(0.92f, 0.909f), Vector2.zero, Vector2.zero);
        CreateScreenRect(letterboxCanvas.transform, "Lower Red Accent",
            new Color(0.68f, 0.035f, 0.055f, 0.9f),
            new Vector2(0.08f, 0.091f), new Vector2(0.92f, 0.095f), Vector2.zero, Vector2.zero);

        // Full-screen title card, centred over the complete camera image.
        GameObject titleRoot = new GameObject("Rook Intro Title Card",
            typeof(RectTransform), typeof(CanvasGroup));
        titleRoot.transform.SetParent(letterboxCanvas.transform, false);
        titleCardRect = titleRoot.GetComponent<RectTransform>();
        titleCardRect.anchorMin = new Vector2(0.08f, 0.25f);
        titleCardRect.anchorMax = new Vector2(0.92f, 0.75f);
        titleCardRect.offsetMin = Vector2.zero;
        titleCardRect.offsetMax = Vector2.zero;
        fullScreenCinematicGroup = titleRoot.GetComponent<CanvasGroup>();
        fullScreenCinematicGroup.alpha = 0f;
        fullScreenCinematicGroup.interactable = false;
        fullScreenCinematicGroup.blocksRaycasts = false;

        titleCardTitle = CreateCinematicText(titleRoot.transform, "THE ROOK",
            64, FontStyle.Bold, new Color(0.94f, 0.91f, 0.88f, 1f),
            new Vector2(0f, 0.43f), new Vector2(1f, 0.72f));
        titleCardSubtitle = CreateCinematicText(titleRoot.transform, "THE KINGDOM'S LAST SENTINEL AWAKENS",
            19, FontStyle.Normal, new Color(0.86f, 0.16f, 0.2f, 1f),
            new Vector2(0f, 0.25f), new Vector2(1f, 0.43f));
        titleCardTitle.alignment = TextAnchor.MiddleCenter;
        titleCardSubtitle.alignment = TextAnchor.MiddleCenter;
        titleCardTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        titleCardSubtitle.horizontalOverflow = HorizontalWrapMode.Overflow;

        controlHintText = CreateCinematicText(letterboxCanvas.transform,
            "SPACE  SKIP     P  PAUSE", 14, FontStyle.Normal,
            new Color(0.86f, 0.82f, 0.82f, 0.82f),
            new Vector2(0.25f, 0.035f), new Vector2(0.75f, 0.075f));
        controlHintText.alignment = TextAnchor.MiddleCenter;
    }

    private static GameObject CreateScreenRect(Transform parent, string name, Color color,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return go;
    }

    private static Text CreateCinematicText(Transform parent, string value, int size,
        FontStyle style, Color color, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(value.Replace(" ", "_"), typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        return text;
    }

    private IEnumerator PlayFullScreenTitleCard()
    {
        if (fullScreenCinematicGroup == null)
            yield break;

        RectTransform rect = titleCardRect;
        Vector2 baseMin = rect != null ? rect.anchorMin : Vector2.zero;
        Vector2 baseMax = rect != null ? rect.anchorMax : Vector2.one;
        if (rect != null)
        {
            rect.anchorMin = baseMin + new Vector2(0f, -0.025f);
            rect.anchorMax = baseMax + new Vector2(0f, -0.025f);
        }

        float elapsed = 0f;
        const float inDuration = 0.75f;
        while (elapsed < inDuration && fullScreenCinematicGroup != null)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / inDuration));
            fullScreenCinematicGroup.alpha = t;
            if (rect != null)
            {
                rect.anchorMin = Vector2.Lerp(baseMin + new Vector2(0f, -0.025f), baseMin, t);
                rect.anchorMax = Vector2.Lerp(baseMax + new Vector2(0f, -0.025f), baseMax, t);
            }
            yield return null;
        }

        if (fullScreenCinematicGroup != null)
            fullScreenCinematicGroup.alpha = 1f;

        yield return WaitForCutsceneSeconds(1.05f);

        elapsed = 0f;
        const float outDuration = 0.55f;
        while (elapsed < outDuration && fullScreenCinematicGroup != null)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.unscaledDeltaTime;
            fullScreenCinematicGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / outDuration));
            yield return null;
        }
        if (fullScreenCinematicGroup != null)
            fullScreenCinematicGroup.alpha = 0f;
    }

    private IEnumerator WaitForCutsceneSeconds(float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (!isPaused)
                elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private IEnumerator FadeLetterbox(float targetAlpha, float duration)
    {
        if (letterboxGroup == null)
            yield break;
        float start = letterboxGroup.alpha;
        float elapsed = 0f;
        duration = Mathf.Max(0.05f, duration);
        while (elapsed < duration)
        {
            if (isPaused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            letterboxGroup.alpha = Mathf.Lerp(start, targetAlpha, t);
            yield return null;
        }
        if (letterboxGroup != null)
            letterboxGroup.alpha = targetAlpha;
    }

    private void CreateRimLight()
    {
        if (boss == null || rimLight != null)
            return;
        GameObject lightObject = new GameObject("Rook Intro Rim Light", typeof(Light));
        lightObject.transform.SetParent(boss.transform, false);
        lightObject.transform.localPosition = new Vector3(-1.7f, 2.7f, -1.25f);
        rimLight = lightObject.GetComponent<Light>();
        rimLight.type = LightType.Point;
        rimLight.color = new Color(0.28f, 0.48f, 1f);
        rimLight.intensity = 2.2f;
        rimLight.range = 7.5f;
        rimLight.shadows = LightShadows.None;
    }

    private static void SpawnAuraBurst(Vector3 position)
    {
        GameObject effect = new GameObject("Rook Intro Dark Aura Burst");
        effect.transform.position = position;
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.duration = 0.7f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.42f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.025f, 0.008f, 0.055f, 0.9f), new Color(0.55f, 0.015f, 0.09f, 0.8f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.55f;
        particles.Play();
        Destroy(effect, 1.8f);
    }

    private static void SpawnIntroSparks(Vector3 position)
    {
        GameObject effect = new GameObject("Rook Intro Sword Impact Sparks");
        effect.transform.position = position;
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.duration = 0.48f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.8f, 6.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.46f, 0.12f), new Color(1f, 0.82f, 0.38f));
        main.gravityModifier = 1.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.12f;
        particles.Play();
        Destroy(effect, 1.8f);
    }

    private void RestoreCameraBrain()
    {
        if (!cameraCaptured)
            return;
        if (renderCamera != null)
        {
            renderCamera.transform.SetPositionAndRotation(originalCameraPosition, originalCameraRotation);
            renderCamera.fieldOfView = originalFov;
        }
        if (brain != null)
            brain.enabled = brainWasEnabled;
        cameraCaptured = false;
    }

    private void CleanupCinematicVisuals()
    {
        if (rimLight != null)
            Destroy(rimLight.gameObject);
        if (letterboxCanvas != null)
            Destroy(letterboxCanvas);
        rimLight = null;
        letterboxCanvas = null;
        letterboxGroup = null;
        fullScreenCinematicGroup = null;
        titleCardRect = null;
        titleCardTitle = null;
        titleCardSubtitle = null;
        controlHintText = null;
    }

    private void RestoreInterruptedSequence()
    {
        if (!sequenceStarted || sequenceFinished)
            return;

        StopAllCoroutines();
        RookSeenOverlay.CancelActive();
        RestoreCameraBrain();

        // A skip/disable during the turn shot must not leave the Rook halfway
        // through its yaw interpolation. Keep its authored position and face
        // the player before handing control back.
        if (bossPoseCaptured && boss != null)
        {
            Quaternion finalFacing = GetFacingPlayerRotation(capturedBossRotation);
            boss.transform.SetPositionAndRotation(capturedBossPosition, finalFacing);
        }
        bossPoseCaptured = false;

        RestoreBossBehaviours();
        RestorePlayerBehaviours();
        RestoreCutscenePauseState();
        introInProgress = false;
        CleanupCinematicVisuals();

        // Never leave the boss permanently disabled if this component is
        // disabled/destroyed partway through the entrance.
        if (boss != null && !boss.IsDead)
            BeginFightAndRevealHealthBar();

        sequenceFinished = true;
    }

    private void OnDisable()
    {
        RestoreInterruptedSequence();
    }

    private void OnDestroy()
    {
        RestoreInterruptedSequence();
        CleanupCinematicVisuals();
    }
}
