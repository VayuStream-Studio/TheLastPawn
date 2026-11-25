using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using StarterAssets;

/// <summary>
/// Responsive third-person-independent dodge for the Starter Assets first-person controller.
/// Attach to the same GameObject as CharacterController and FirstPersonController.
/// Press F to dodge. Direction follows current WASD/stick input; while stationary it dodges
/// in the camera's forward direction. CharacterController collision remains active throughout.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerDodge : MonoBehaviour
{
    [Header("Dodge Input")]
    [Tooltip("Keyboard key used to dodge. Default: F")]
    public Key dodgeKey = Key.F;

    [Header("Movement")]
    [Min(0.1f)] public float dodgeDistance = 3.0f;
    [Min(0.05f)] public float dodgeDuration = 0.28f;
    [Min(0f)] public float dodgeCooldown = 1.05f;
    [Range(0.1f, 1f)] public float invulnerabilityFraction = 0.72f;

    [Header("Feedback")]
    [Tooltip("Small shake on dodge. Uses the existing CameraShake component if present in the scene.")]
    public bool useCameraShake = true;
    public float shakeDuration = 0.12f;
    public float shakeMagnitude = 0.045f;

    [Header("Optional Camera Reference")]
    [Tooltip("Optional. If empty, MainCamera is used for the stationary forward dodge direction.")]
    public Transform viewTransform;

    [HideInInspector] public bool isInvulnerable;
    public bool IsDodging { get; private set; }

    private CharacterController characterController;
    private FirstPersonController firstPersonController;
    private StarterAssetsInputs starterInputs;
    private Coroutine dodgeRoutine;
    private float nextDodgeTime;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        firstPersonController = GetComponent<FirstPersonController>();
        starterInputs = GetComponent<StarterAssetsInputs>();

        if (viewTransform == null && Camera.main != null)
            viewTransform = Camera.main.transform;
    }

    private void Update()
    {
        if (IsDodging || Time.time < nextDodgeTime)
            return;

        if (DodgePressed())
        {
            Vector3 direction = GetDodgeDirection();
            if (direction.sqrMagnitude > 0.001f)
                dodgeRoutine = StartCoroutine(PerformDodge(direction));
        }
    }

    private bool DodgePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[dodgeKey].wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.F);
#endif
    }

    private Vector3 GetDodgeDirection()
    {
        // Starter Assets already converts WASD / gamepad input into this Vector2.
        if (starterInputs != null && starterInputs.move.sqrMagnitude > 0.04f)
        {
            Vector2 input = Vector2.ClampMagnitude(starterInputs.move, 1f);
            Vector3 direction = transform.right * input.x + transform.forward * input.y;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                return direction.normalized;
        }

        // No movement input: dodge forward relative to where the player is looking.
        Transform reference = viewTransform != null ? viewTransform : transform;
        Vector3 forward = reference.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = transform.forward;
        return forward.normalized;
    }

    private IEnumerator PerformDodge(Vector3 direction)
    {
        IsDodging = true;
        isInvulnerable = true;
        nextDodgeTime = Time.time + dodgeCooldown;

        // Pause Starter Assets movement so its normal movement does not fight the dash.
        // CharacterController stays enabled, so walls and obstacles still stop the player.
        bool restoreController = firstPersonController != null && firstPersonController.enabled;
        if (restoreController)
            firstPersonController.enabled = false;

        if (useCameraShake)
            CameraShake.TriggerShake(shakeDuration, shakeMagnitude);

        float elapsed = 0f;
        float invulnerabilityTime = dodgeDuration * invulnerabilityFraction;
        Vector3 startPosition = transform.position;

        while (elapsed < dodgeDuration)
        {
            float delta = Mathf.Min(Time.deltaTime, dodgeDuration - elapsed);
            float previousT = Mathf.Clamp01(elapsed / dodgeDuration);
            elapsed += delta;
            float currentT = Mathf.Clamp01(elapsed / dodgeDuration);

            // Ease-out displacement: immediate response, then a controlled finish.
            float previousCurve = 1f - Mathf.Pow(1f - previousT, 2.4f);
            float currentCurve = 1f - Mathf.Pow(1f - currentT, 2.4f);
            float stepDistance = (currentCurve - previousCurve) * dodgeDistance;

            // Keep the dash horizontal; CharacterController resolves collisions and slopes.
            characterController.Move(direction * stepDistance);

            if (elapsed >= invulnerabilityTime)
                isInvulnerable = false;

            yield return null;
        }

        isInvulnerable = false;
        IsDodging = false;
        if (restoreController && firstPersonController != null)
            firstPersonController.enabled = true;
        dodgeRoutine = null;
    }

    private void OnDisable()
    {
        if (dodgeRoutine != null)
        {
            StopCoroutine(dodgeRoutine);
            dodgeRoutine = null;
        }

        isInvulnerable = false;
        IsDodging = false;
        if (firstPersonController != null && !firstPersonController.enabled)
            firstPersonController.enabled = true;
    }
}
