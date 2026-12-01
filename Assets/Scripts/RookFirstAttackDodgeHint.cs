using System.Collections;
using TMPro;
using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows one reliable F-key dodge tutorial when the Rook first begins an attack.
/// Uses TMP from the project's existing UI assets and a built-in font fallback.
/// </summary>
[DisallowMultipleComponent]
public sealed class RookFirstAttackDodgeHint : MonoBehaviour
{
    private static RookFirstAttackDodgeHint instance;
    private static bool hasShownThisRun;

    private GameObject canvasObject;
    private GameObject panel;
    private CanvasGroup canvasGroup;
    private Coroutine hintRoutine;
    private TMP_FontAsset preferredFont;
    private TextMeshProUGUI hintLabel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        instance = null;
        hasShownThisRun = false;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }

        instance = this;
        BuildHint();
    }

    public static void ShowOnce()
    {
        RookBossController boss = FindFirstObjectByType<RookBossController>();
        if (!hasShownThisRun && boss != null && boss.IsFightActive)
            BeginCombat();
    }

    public static void BeginCombat()
    {
        if (instance == null)
            instance = FindFirstObjectByType<RookFirstAttackDodgeHint>();
        if (instance == null)
        {
            GameObject host = new GameObject("Rook Combat Dodge Hint Runtime");
            instance = host.AddComponent<RookFirstAttackDodgeHint>();
        }
        if (instance == null || !instance.isActiveAndEnabled || instance.panel == null)
            return;
        hasShownThisRun = true;
        if (instance.hintRoutine != null) instance.StopCoroutine(instance.hintRoutine);
        instance.hintRoutine = instance.StartCoroutine(instance.ShowUntilDefeatRoutine());
    }

    public static void HideNow()
    {
        if (instance == null) instance = FindFirstObjectByType<RookFirstAttackDodgeHint>();
        if (instance == null) return;
        if (instance.hintRoutine != null) instance.StopCoroutine(instance.hintRoutine);
        instance.hintRoutine = instance.StartCoroutine(instance.HideRoutine());
    }

    private void Update()
    {
        if (hintLabel != null)
            hintLabel.text = "<b><color=#E3C49B>" + LastPawnInputBindings.GetDisplayName("Dodge") + "</color></b>   DODGE THE ROOK";
    }

    private void BuildHint()
    {
        // Reuse the TMP font already serialized on the old scene prompt, then
        // disable that stale object so two F prompts never stack on screen.
        TMP_Text[] existingTexts = Resources.FindObjectsOfTypeAll<TMP_Text>();
        for (int i = 0; i < existingTexts.Length; i++)
        {
            TMP_Text oldText = existingTexts[i];
            if (oldText == null || oldText.gameObject == null || !oldText.gameObject.scene.IsValid()) continue;
            bool legacyName = oldText.gameObject.name.IndexOf("DodgePromptText", StringComparison.OrdinalIgnoreCase) >= 0;
            bool duplicateCopy = oldText.text != null && oldText.text.IndexOf("DODGE THE ROOK", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!legacyName && !duplicateCopy) continue;
            if (preferredFont == null && oldText.font != null) preferredFont = oldText.font;
            oldText.gameObject.SetActive(false);
        }

        canvasObject = new GameObject("Rook First Attack Dodge Tutorial Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 875;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasObject.AddComponent<GraphicRaycaster>();

        panel = new GameObject("Dodge Tutorial Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        panel.transform.SetParent(canvasObject.transform, false);
        Image background = panel.GetComponent<Image>();
        background.color = new Color(0.018f, 0.022f, 0.03f, 0.92f);
        background.raycastTarget = false;
        canvasGroup = panel.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 48f);
        panelRect.sizeDelta = new Vector2(450f, 62f);

        GameObject labelObject = new GameObject("Dodge Tutorial Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(panel.transform, false);
        hintLabel = labelObject.GetComponent<TextMeshProUGUI>();
        hintLabel.font = preferredFont != null ? preferredFont : TMP_Settings.defaultFontAsset;
        if (hintLabel.font == null)
            hintLabel.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        hintLabel.text = "<b><color=#E3C49B>" + LastPawnInputBindings.GetDisplayName("Dodge") + "</color></b>   DODGE THE ROOK";
        hintLabel.fontSize = 24f;
        hintLabel.color = new Color(1f, 0.91f, 0.78f, 1f);
        hintLabel.alignment = TextAlignmentOptions.Center;
        hintLabel.enableAutoSizing = true;
        hintLabel.fontSizeMin = 17f;
        hintLabel.fontSizeMax = 24f;
        hintLabel.raycastTarget = false;

        RectTransform textRect = hintLabel.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12f, 6f);
        textRect.offsetMax = new Vector2(-12f, -6f);

        panel.SetActive(false);
    }

    private IEnumerator ShowUntilDefeatRoutine()
    {
        if (panel == null || canvasGroup == null) yield break;
        panel.SetActive(true);
        yield return FadeTo(1f, 0.28f);
        hintRoutine = null;
    }

    private IEnumerator HideRoutine()
    {
        if (panel == null || canvasGroup == null) yield break;
        yield return FadeTo(0f, 0.22f);
        if (panel != null) panel.SetActive(false);
        hintRoutine = null;
    }

    private IEnumerator FadeTo(float target, float duration)
    {
        float start = canvasGroup.alpha;
        float elapsed = 0f;
        duration = Mathf.Max(0.01f, duration);
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            canvasGroup.alpha = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        canvasGroup.alpha = target;
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
        if (canvasObject != null)
            Destroy(canvasObject);
    }
}
