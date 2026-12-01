using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dark-framed, red health bar with a delayed warm damage-drain strip.
/// Uses the existing Slider and does not fabricate stamina/magic resources.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Slider))]
public class SmoothHealthBarStyle : MonoBehaviour
{
    [Header("Theme")]
    public Color playerFillColor = new Color(0.82f, 0.055f, 0.045f, 1f);
    public Color bossFillColor = new Color(0.92f, 0.075f, 0.055f, 1f);
    public Color damageTrailColor = new Color(0.96f, 0.48f, 0.16f, 1f);
    public Color backgroundColor = new Color(0.025f, 0.022f, 0.024f, 0.97f);
    public Color frameColor = new Color(0.16f, 0.12f, 0.095f, 1f);
    [Min(0f)] public float damageDelay = 0.2f;
    [Min(0.1f)] public float drainSpeed = 0.8f;
    public bool useBossTheme;

    private Slider slider;
    private Image fillImage;
    private Image trailImage;
    private RectTransform fillArea;
    private float trailNormalized;
    private float damageDelayTimer;
    private float previousValue;

    private void Awake()
    {
        ConfigureVisuals();
        previousValue = slider.value;
        trailNormalized = NormalizedValue(slider.value);
        UpdateTrailSize();
    }

    private void OnEnable()
    {
        if (slider == null)
            ConfigureVisuals();
    }

    private void ConfigureVisuals()
    {
        slider = GetComponent<Slider>();
        if (slider == null) return;

        slider.interactable = false;
        slider.direction = Slider.Direction.LeftToRight;
        slider.transition = Selectable.Transition.None;

        Image rootImage = GetComponent<Image>();
        if (rootImage == null) rootImage = gameObject.AddComponent<Image>();
        rootImage.color = backgroundColor;
        rootImage.raycastTarget = false;

        Outline outline = GetComponent<Outline>();
        if (outline == null) outline = gameObject.AddComponent<Outline>();
        outline.effectColor = frameColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;

        Image background = slider.targetGraphic as Image;
        if (background != null)
        {
            background.color = backgroundColor;
            background.raycastTarget = false;
        }

        fillImage = slider.fillRect != null ? slider.fillRect.GetComponent<Image>() : null;
        fillArea = slider.fillRect != null ? slider.fillRect.parent as RectTransform : null;
        if (fillArea != null)
        {
            // Normalize the horizontal fill track. The authored Fill Area on the
            // player Slider had -20 px width and -5 px X offset, leaving a white
            // strip even at max health.
            fillArea.anchorMin = new Vector2(0f, fillArea.anchorMin.y);
            fillArea.anchorMax = new Vector2(1f, fillArea.anchorMax.y);
            Vector2 areaPosition = fillArea.anchoredPosition;
            areaPosition.x = 0f;
            fillArea.anchoredPosition = areaPosition;
            Vector2 areaSize = fillArea.sizeDelta;
            areaSize.x = 0f;
            fillArea.sizeDelta = areaSize;
        }
        if (slider.fillRect != null)
        {
            slider.fillRect.offsetMin = Vector2.zero;
            slider.fillRect.offsetMax = Vector2.zero;
        }
        if (fillImage != null)
        {
            fillImage.color = useBossTheme ? bossFillColor : playerFillColor;
            fillImage.raycastTarget = false;
        }

        if (slider.handleRect != null)
            slider.handleRect.gameObject.SetActive(false);

        CreateTrailImage();
    }

    private void LateUpdate()
    {
        if (slider == null) return;

        float currentValue = slider.value;
        float normalized = NormalizedValue(currentValue);

        if (currentValue < previousValue - 0.001f)
            damageDelayTimer = damageDelay;
        else if (currentValue > previousValue + 0.001f)
        {
            trailNormalized = normalized;
            damageDelayTimer = 0f;
        }

        previousValue = currentValue;
        if (damageDelayTimer > 0f)
            damageDelayTimer -= Time.unscaledDeltaTime;
        else
            trailNormalized = Mathf.MoveTowards(trailNormalized, normalized,
                drainSpeed * Time.unscaledDeltaTime);

        UpdateTrailSize();
    }

    private float NormalizedValue(float value)
    {
        float range = Mathf.Max(0.0001f, slider.maxValue - slider.minValue);
        return Mathf.Clamp01((value - slider.minValue) / range);
    }

    private void CreateTrailImage()
    {
        if (fillArea == null || trailImage != null) return;

        GameObject trail = new GameObject("Delayed Damage Drain");
        trail.transform.SetParent(fillArea, false);
        trailImage = trail.AddComponent<Image>();
        trailImage.raycastTarget = false;
        trailImage.color = damageTrailColor;
        if (fillImage != null)
        {
            trailImage.sprite = fillImage.sprite;
            trailImage.type = fillImage.type;
            trailImage.preserveAspect = fillImage.preserveAspect;
        }

        RectTransform rect = trail.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
        trail.transform.SetAsFirstSibling();
    }

    private void UpdateTrailSize()
    {
        if (trailImage == null || fillArea == null) return;
        trailImage.rectTransform.sizeDelta =
            new Vector2(fillArea.rect.width * trailNormalized, 0f);
    }
}
