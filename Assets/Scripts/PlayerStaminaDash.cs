using System.Collections;
using StarterAssets;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Stamina-backed sprint and a short, collision-safe dash for the existing PlayerCapsule.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerStaminaDash : MonoBehaviour
{
    [Header("Stamina")]
    [Min(10f)] public float maximumStamina = 100f;
    [Min(0f)] public float sprintDrainPerSecond = 18f;
    [Min(0f)] public float regenerationPerSecond = 17f;
    [Min(0f)] public float dashStaminaCost = 28f;
    [Min(0f)] public float regenerationDelay = 0.65f;

    [Header("Dash")]
    public KeyCode fallbackDashKey = KeyCode.LeftAlt;
    [Min(0.1f)] public float dashDistance = 3.6f;
    [Min(0.05f)] public float dashDuration = 0.23f;
    [Min(0f)] public float dashCooldown = 0.72f;

    [Header("References")]
    public Transform viewTransform;

    public float CurrentStamina => stamina;
    public bool IsDashing { get; private set; }
    public bool IsSprinting { get; private set; }

    private CharacterController characterController;
    private FirstPersonController movement;
    private StarterAssetsInputs inputs;
    private float stamina;
    private float lastStaminaUseTime;
    private float nextDashTime;
    private Coroutine dashRoutine;
    private Canvas hudCanvas;
    private CanvasGroup hudGroup;
    private Image staminaFill;
    private Text sprintLabel;
    private bool disabledMovementForDash;
    private bool sprintRecoveryPending;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        movement = GetComponent<FirstPersonController>();
        inputs = GetComponent<StarterAssetsInputs>();
        if (viewTransform == null && Camera.main != null) viewTransform = Camera.main.transform;
        stamina = maximumStamina;
        CreateHud();
    }

    private void Update()
    {
        if (inputs == null || characterController == null) return;
        bool wantsSprint = inputs.sprint && inputs.move.sqrMagnitude > 0.01f && !IsDashing;
        if (wantsSprint && stamina > 0.01f)
        {
            IsSprinting = true;
            sprintRecoveryPending = true;
            stamina = Mathf.Max(0f, stamina - sprintDrainPerSecond * Time.deltaTime);
            lastStaminaUseTime = Time.time;
        }
        else
        {
            IsSprinting = false;
            if (Time.time >= lastStaminaUseTime + regenerationDelay)
                stamina = Mathf.Min(maximumStamina, stamina + regenerationPerSecond * Time.deltaTime);
        }

        // Stop the Starter Assets sprint flag on the same frame stamina is exhausted.
        if (stamina <= 0.01f && inputs.sprint) inputs.sprint = false;

        if (DashPressed() && Time.time >= nextDashTime && !IsDashing && stamina >= dashStaminaCost)
        {
            stamina -= dashStaminaCost;
            sprintRecoveryPending = true;
            lastStaminaUseTime = Time.time;
            nextDashTime = Time.time + dashCooldown;
            Vector3 direction = GetMoveDirection();
            if (direction.sqrMagnitude > 0.001f)
                dashRoutine = StartCoroutine(DashRoutine(direction));
        }

        if (stamina >= maximumStamina - 0.01f)
            sprintRecoveryPending = false;

        UpdateHud();
    }

    /// <summary>Restores stamina from an inventory consumable. Returns false when already full.</summary>
    public bool RestoreStamina(float amount)
    {
        if (amount <= 0f || stamina >= maximumStamina - 0.01f)
            return false;
        float before = stamina;
        stamina = Mathf.Min(maximumStamina, stamina + amount);
        lastStaminaUseTime = Time.time;
        sprintRecoveryPending = stamina < maximumStamina - 0.01f;
        UpdateHud();
        return stamina > before;
    }

    private bool DashPressed()
    {
        return LastPawnInputBindings.DashPressedThisFrame;
    }

    private Vector3 GetMoveDirection()
    {
        Transform reference = viewTransform != null ? viewTransform : transform;
        Vector3 forward = reference.forward; forward.y = 0f; forward.Normalize();
        Vector3 right = reference.right; right.y = 0f; right.Normalize();
        Vector2 move = inputs != null ? Vector2.ClampMagnitude(inputs.move, 1f) : Vector2.zero;
        Vector3 direction = right * move.x + forward * move.y;
        if (direction.sqrMagnitude < 0.001f) direction = forward;
        return direction.normalized;
    }

    private IEnumerator DashRoutine(Vector3 direction)
    {
        IsDashing = true;
        bool restoreMovement = movement != null && movement.enabled;
        if (restoreMovement)
        {
            movement.enabled = false;
            disabledMovementForDash = true;
        }
        LastPawnAudioDirector.PlaySfx("Dodge", transform.position, 0.7f);
        float elapsed = 0f;
        while (elapsed < dashDuration)
        {
            float dt = Mathf.Min(Time.deltaTime, dashDuration - elapsed);
            float a = Mathf.Clamp01(elapsed / dashDuration);
            elapsed += dt;
            float b = Mathf.Clamp01(elapsed / dashDuration);
            float curveA = 1f - Mathf.Pow(1f - a, 2.1f);
            float curveB = 1f - Mathf.Pow(1f - b, 2.1f);
            characterController.Move(direction * ((curveB - curveA) * dashDistance));
            yield return null;
        }
        if (restoreMovement && movement != null) movement.enabled = true;
        disabledMovementForDash = false;
        IsDashing = false;
        dashRoutine = null;
    }

    public void CancelDashAndRestoreMovement()
    {
        if (dashRoutine != null) StopCoroutine(dashRoutine);
        dashRoutine = null;
        IsDashing = false;
        if (disabledMovementForDash && movement != null)
            movement.enabled = true;
        disabledMovementForDash = false;
    }

    private void CreateHud()
    {
        GameObject canvasObject = new GameObject("PlayerStaminaHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        hudCanvas = canvasObject.GetComponent<Canvas>();
        hudGroup = canvasObject.GetComponent<CanvasGroup>();
        hudGroup.alpha = 0f; hudGroup.interactable = false; hudGroup.blocksRaycasts = false;
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.sortingOrder = 130;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        GameObject panel = new GameObject("StaminaPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f); panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f); panelRect.anchoredPosition = new Vector2(0f, 110f);
        panelRect.sizeDelta = new Vector2(300f, 13f);
        panel.GetComponent<Image>().color = new Color(0.025f, 0.03f, 0.04f, 0.78f);

        GameObject fillObject = new GameObject("StaminaFill", typeof(RectTransform), typeof(Image));
        fillObject.transform.SetParent(panel.transform, false);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = new Vector2(0f, 0f); fillRect.anchorMax = new Vector2(1f, 1f);
        fillRect.offsetMin = new Vector2(2f, 2f); fillRect.offsetMax = new Vector2(-2f, -2f);
        staminaFill = fillObject.GetComponent<Image>();
        staminaFill.type = Image.Type.Filled; staminaFill.fillMethod = Image.FillMethod.Horizontal;
        staminaFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        staminaFill.color = new Color(0.15f, 0.78f, 0.68f, 0.95f);

        sprintLabel = CreateText(canvasObject.transform, "SPRINT", Vector2.zero, new Vector2(220f, 28f), 15, TextAnchor.MiddleCenter);
        sprintLabel.rectTransform.anchorMin = sprintLabel.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        sprintLabel.rectTransform.pivot = new Vector2(0.5f, 0f);
        sprintLabel.rectTransform.anchoredPosition = new Vector2(0f, 126f);
    }

    private Text CreateText(Transform parent, string value, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
    {
        GameObject go = new GameObject(value + "Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f); rect.anchoredPosition = position; rect.sizeDelta = size;
        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value; text.fontSize = fontSize; text.alignment = alignment;
        text.color = Color.white; text.raycastTarget = false;
        return text;
    }

    private void UpdateHud()
    {
        bool hasSpentStamina = stamina < maximumStamina - 0.01f;
        bool sprintRecovering = sprintRecoveryPending && hasSpentStamina;
        bool uiOpen = LastPawnInventoryUI.IsOpen || LastPawnSettingsMenu.IsPaused;
        bool shouldShow = !uiOpen && (IsSprinting || sprintRecovering);
        float targetAlpha = shouldShow ? 1f : 0f;
        if (hudGroup != null)
            hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 5.5f);
        if (staminaFill != null) staminaFill.fillAmount = maximumStamina > 0f ? stamina / maximumStamina : 0f;
        if (sprintLabel != null)
        {
            sprintLabel.text = IsSprinting ? "SPRINT" : (sprintRecovering ? "RECOVERING" : string.Empty);
            sprintLabel.enabled = !uiOpen && (IsSprinting || sprintRecovering);
        }
        if (staminaFill != null)
            staminaFill.color = stamina < 25f ? new Color(0.9f, 0.35f, 0.18f, 0.96f) : new Color(0.15f, 0.78f, 0.68f, 0.96f);
    }

    private void OnDisable()
    {
        if (dashRoutine != null)
        {
            StopCoroutine(dashRoutine);
            if (disabledMovementForDash && movement != null) movement.enabled = true;
        }
        dashRoutine = null; IsDashing = false; IsSprinting = false;
        disabledMovementForDash = false;
        if (hudGroup != null) hudGroup.alpha = 0f;
        if (sprintLabel != null) sprintLabel.enabled = false;
    }

    private void OnDestroy()
    {
        if (hudCanvas != null) Destroy(hudCanvas.gameObject);
    }
}
