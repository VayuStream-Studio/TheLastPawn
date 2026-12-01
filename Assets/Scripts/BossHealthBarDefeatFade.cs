using System.Collections;
using UnityEngine;

/// <summary>
/// Independent UI-side defeat fade. The component lives on the BossHealthBar
/// Slider, so it continues running after the Rook GameObject is destroyed.
/// </summary>
[DisallowMultipleComponent]
public sealed class BossHealthBarDefeatFade : MonoBehaviour
{
    [Min(0.1f)] public float fadeDuration = 0.82f;
    [Min(0.1f)] public float scaleEnd = 0.965f;

    private CanvasGroup canvasGroup;
    private RectTransform rectTransform;
    private Coroutine fadeRoutine;

    private void Awake()
    {
        ResolveReferences();
        ResetVisualState();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ResetVisualState();
    }

    private void ResolveReferences()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        if (rectTransform == null)
            rectTransform = transform as RectTransform;
    }

    private void ResetVisualState()
    {
        // The Rook bar must stay hidden during exploration and the intro.
        // RookArenaIntro reveals it only after the camera hand-off is complete.
        RookBossController boss = FindFirstObjectByType<RookBossController>();
        bool fightAlreadyActive = boss == null || boss.IsFightActive;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = fightAlreadyActive ? 1f : 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
        if (rectTransform != null)
            rectTransform.localScale = Vector3.one;
    }

    public void FadeOutAndHide()
    {
        if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
        {
            gameObject.SetActive(false);
            return;
        }

        ResolveReferences();
        if (fadeRoutine != null)
            StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(FadeRoutine());
    }

    private IEnumerator FadeRoutine()
    {
        float startAlpha = canvasGroup != null ? canvasGroup.alpha : 1f;
        Vector3 startScale = rectTransform != null ? rectTransform.localScale : Vector3.one;
        float duration = Mathf.Max(0.1f, fadeDuration);
        float elapsed = 0f;

        if (canvasGroup != null)
        {
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = t * t * (3f - 2f * t);
            if (canvasGroup != null)
                canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, eased);
            if (rectTransform != null)
                rectTransform.localScale = Vector3.Lerp(startScale, Vector3.one * scaleEnd, eased);
            yield return null;
        }

        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
        if (rectTransform != null)
            rectTransform.localScale = Vector3.one * scaleEnd;

        fadeRoutine = null;
        gameObject.SetActive(false);
    }
}
