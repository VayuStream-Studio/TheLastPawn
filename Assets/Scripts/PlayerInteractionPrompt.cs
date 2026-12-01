using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// Single proximity prompt for doors and world pickups, plus pickup confirmation toast.
/// World pickups remain interactable in combat; doors and chests stay exploration-only.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public class PlayerInteractionPrompt : MonoBehaviour
{
    public static bool HasTarget { get; private set; }
    public static bool InputConsumedThisFrame { get; private set; }
    private static PlayerInteractionPrompt instance;

    [Header("Detection")]
    [Min(0.5f)] public float scanRadius = 2.15f;
    [Min(0f)] public float scanInterval = 0.08f;
    public LayerMask interactionLayers = ~0;
    public Transform viewTransform;

    [Header("Prompt Visual")]
    public Vector2 referenceResolution = new Vector2(1920f, 1080f);
    public Vector2 screenOffset = new Vector2(0f, 168f);

    private FKeyInteractable currentTarget;
    private float nextScanTime;
    private Canvas canvas;
    private GameObject panel;
    private Text promptLabel;
    private GameObject toastPanel;
    private Text toastLabel;
    private CanvasGroup toastGroup;
    private float toastExpiresAt;
    private RookBossController rookBoss;

    private void Awake()
    {
        instance = this;
        if (viewTransform == null && Camera.main != null)
            viewTransform = Camera.main.transform;

        rookBoss = FindFirstObjectByType<RookBossController>();
        BuildPrompt();
    }

    public static void ShowPickupToast(string itemTitle, int count)
    {
        if (instance == null || instance.toastPanel == null) return;
        string label = string.IsNullOrEmpty(itemTitle) ? "Item" : itemTitle;
        instance.toastLabel.text = count > 1
            ? "PICKED UP  " + label.ToUpperInvariant() + "  ×" + count
            : "PICKED UP  " + label.ToUpperInvariant();
        instance.toastPanel.SetActive(true);
        instance.toastGroup.alpha = 1f;
        instance.toastExpiresAt = Time.unscaledTime + 1.9f;
    }

    private void Update()
    {
        InputConsumedThisFrame = false;

        if (rookBoss == null) rookBoss = FindFirstObjectByType<RookBossController>();
        UpdateToast();

        if (Time.time >= nextScanTime)
        {
            nextScanTime = Time.time + Mathf.Max(0.02f, scanInterval);
            FindTarget();
        }

        if (currentTarget != null && LastPawnInputBindings.InteractPressedThisFrame)
        {
            FKeyInteractable target = currentTarget;
            InputConsumedThisFrame = target.Interact(transform);
            FindTarget();
        }
    }

    private void FindTarget()
    {
        currentTarget = null;
        if (rookBoss == null) rookBoss = FindFirstObjectByType<RookBossController>();
        bool combatActive = rookBoss != null && rookBoss.IsFightActive;
        float bestScore = float.MaxValue;
        Vector3 origin = viewTransform != null ? viewTransform.position : transform.position;
        Vector3 forward = viewTransform != null ? viewTransform.forward : transform.forward;

        Collider[] overlaps = Physics.OverlapSphere(
            transform.position, scanRadius, interactionLayers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < overlaps.Length; i++)
        {
            if (overlaps[i] == null)
                continue;

            FKeyInteractable interactable =
                overlaps[i].GetComponentInParent<FKeyInteractable>();

            if (interactable == null || !interactable.CanInteract)
                continue;

            LowPolyWorldInteractable worldAction = interactable.GetComponent<LowPolyWorldInteractable>();
            if (worldAction != null && !worldAction.CanInteractNow)
                continue;
            if (combatActive && (worldAction == null || worldAction.actionKind != LowPolyWorldInteractable.ActionKind.HealthPickup))
                continue;

            Vector3 targetPoint = overlaps[i].ClosestPoint(origin);
            Vector3 toTarget = targetPoint - origin;
            float distance = toTarget.magnitude;

            // If the camera is already inside a door's interaction volume,
            // ClosestPoint returns the camera position itself. Fall back to a
            // stable interactable anchor so inside-facing doors still prompt.
            if (distance < 0.01f)
            {
                targetPoint = interactable.transform.position + Vector3.up * 1.0f;
                toTarget = targetPoint - origin;
                distance = toTarget.magnitude;
            }

            float allowedRange = Mathf.Min(scanRadius, interactable.interactionRadius);
            if (distance > allowedRange || distance < 0.01f)
                continue;

            float facing = Vector3.Dot(forward.normalized, toTarget / distance);
            if (facing < interactable.minimumFacingDot)
                continue;

            // A small facing preference makes the closest object in front win.
            float score = distance + (1f - facing) * 0.65f;
            if (score < bestScore)
            {
                bestScore = score;
                currentTarget = interactable;
            }
        }

        HasTarget = currentTarget != null;
        if (panel != null)
            panel.SetActive(HasTarget);

        if (promptLabel != null && currentTarget != null)
            promptLabel.text = "[" + LastPawnInputBindings.GetDisplayName("Interact") + "]  " + currentTarget.promptText;
    }

    private void UpdateToast()
    {
        if (toastGroup == null || toastPanel == null || !toastPanel.activeSelf) return;
        if (Time.unscaledTime >= toastExpiresAt)
            toastGroup.alpha = Mathf.MoveTowards(toastGroup.alpha, 0f, Time.unscaledDeltaTime * 2.8f);
        if (toastGroup.alpha <= 0.001f)
            toastPanel.SetActive(false);
    }

    private void BuildPrompt()
    {
        GameObject canvasObject = new GameObject("World Interaction HUD");
        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 850;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = referenceResolution;
        canvasObject.AddComponent<GraphicRaycaster>();

        panel = new GameObject("Prompt Panel");
        panel.transform.SetParent(canvasObject.transform, false);
        Image background = panel.AddComponent<Image>();
        background.color = new Color(0.025f, 0.035f, 0.05f, 0.88f);
        background.raycastTarget = false;

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = screenOffset;
        panelRect.sizeDelta = new Vector2(360f, 58f);

        GameObject labelObject = new GameObject("Prompt Text");
        labelObject.transform.SetParent(panel.transform, false);
        promptLabel = labelObject.AddComponent<Text>();
        promptLabel.font = GetSafeFont(23);
        promptLabel.fontSize = 23;
        promptLabel.fontStyle = FontStyle.Bold;
        promptLabel.alignment = TextAnchor.MiddleCenter;
        promptLabel.color = new Color(0.95f, 0.9f, 0.72f, 1f);
        promptLabel.raycastTarget = false;

        RectTransform textRect = promptLabel.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(10f, 4f);
        textRect.offsetMax = new Vector2(-10f, -4f);

        panel.SetActive(false);

        toastPanel = new GameObject("Pickup Toast", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        toastPanel.transform.SetParent(canvasObject.transform, false);
        RectTransform toastRect = toastPanel.GetComponent<RectTransform>();
        toastRect.anchorMin = toastRect.anchorMax = new Vector2(0.5f, 0f);
        toastRect.pivot = new Vector2(0.5f, 0f);
        toastRect.anchoredPosition = new Vector2(0f, 225f);
        toastRect.sizeDelta = new Vector2(430f, 44f);
        Image toastBackground = toastPanel.GetComponent<Image>();
        toastBackground.color = new Color(0.025f, 0.045f, 0.05f, 0.94f);
        toastBackground.raycastTarget = false;
        Outline toastOutline = toastPanel.AddComponent<Outline>();
        toastOutline.effectColor = new Color(0.62f, 0.48f, 0.25f, 0.95f);
        toastOutline.effectDistance = new Vector2(1f, 1f);
        toastGroup = toastPanel.GetComponent<CanvasGroup>();
        toastGroup.alpha = 0f; toastGroup.interactable = false; toastGroup.blocksRaycasts = false;
        GameObject toastTextObject = new GameObject("Pickup Toast Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        toastTextObject.transform.SetParent(toastPanel.transform, false);
        toastLabel = toastTextObject.GetComponent<Text>();
        toastLabel.font = GetSafeFont(18); toastLabel.fontSize = 18;
        toastLabel.fontStyle = FontStyle.Bold; toastLabel.alignment = TextAnchor.MiddleCenter;
        toastLabel.color = new Color(0.93f, 0.83f, 0.60f, 1f); toastLabel.raycastTarget = false;
        RectTransform toastTextRect = toastLabel.rectTransform;
        toastTextRect.anchorMin = Vector2.zero; toastTextRect.anchorMax = Vector2.one;
        toastTextRect.offsetMin = new Vector2(12f, 3f); toastTextRect.offsetMax = new Vector2(-12f, -3f);
        toastPanel.SetActive(false);
    }

    private static Font GetSafeFont(int size)
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (font == null)
            font = Font.CreateDynamicFontFromOSFont("Arial", size);
        return font;
    }

    private void OnDisable()
    {
        HasTarget = false;
        InputConsumedThisFrame = false;
        if (panel != null) panel.SetActive(false);
        if (toastPanel != null) toastPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        HasTarget = false;
        InputConsumedThisFrame = false;
        if (instance == this) instance = null;
        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}
