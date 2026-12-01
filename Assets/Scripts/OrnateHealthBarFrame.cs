using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Adds a restrained beveled-metal and diamond-crest frame to an existing Slider.
/// SmoothHealthBarStyle remains responsible for the live fill and damage-drain animation.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Slider))]
public sealed class OrnateHealthBarFrame : MonoBehaviour
{
    public bool isBoss;
    public string tierLabel = "BASE BOSS";
    public Color metalColor = new Color(0.48f, 0.43f, 0.42f, 1f);
    public Color darkMetalColor = new Color(0.12f, 0.105f, 0.12f, 1f);
    public Color emblemColor = new Color(0.58f, 0.09f, 0.11f, 1f);

    private static Sprite whiteSprite;
    private bool built;

    private void Awake()
    {
        BuildFrame();
    }

    private void OnEnable()
    {
        if (Application.isPlaying && !built)
            BuildFrame();
    }

    private void BuildFrame()
    {
        if (built || GetComponent<Slider>() == null)
            return;

        Transform existing = transform.Find("LP_Ornate_Health_Frame");
        if (existing != null)
        {
            built = true;
            return;
        }

        GameObject root = new GameObject("LP_Ornate_Health_Frame", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        Color edge = isBoss ? new Color(0.62f, 0.48f, 0.45f, 1f) : metalColor;
        CreateRect(root.transform, "Top Bevel", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, 2.6f), new Vector2(0f, -1.3f), edge, 0f);
        CreateRect(root.transform, "Bottom Bevel", new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(0f, 2.6f), new Vector2(0f, 1.3f), darkMetalColor, 0f);
        CreateRect(root.transform, "Left Bevel", new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(2.6f, 0f), new Vector2(1.3f, 0f), edge, 0f);
        CreateRect(root.transform, "Right Bevel", new Vector2(1f, 0f), new Vector2(1f, 1f),
            new Vector2(2.6f, 0f), new Vector2(-1.3f, 0f), darkMetalColor, 0f);

        // Diamond crest echoes the reference UI without obscuring most of the bar.
        CreateRect(root.transform, "Crest Outer", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(46f, 46f), new Vector2(0f, 0f), darkMetalColor, 45f);
        CreateRect(root.transform, "Crest Bevel", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(38f, 38f), new Vector2(0f, 0f), edge, 45f);
        CreateRect(root.transform, "Crest Gem", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(27f, 27f), new Vector2(0f, 0f), emblemColor, 45f);

        CreateLabel(root.transform, isBoss ? tierLabel : "WARRIOR");
        root.transform.SetAsLastSibling();
        built = true;
    }

    private static Image CreateRect(Transform parent, string name, Vector2 anchorMin,
        Vector2 anchorMax, Vector2 size, Vector2 position, Color color, float rotation)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        rect.localRotation = Quaternion.Euler(0f, 0f, rotation);
        Image image = go.GetComponent<Image>();
        image.sprite = GetWhiteSprite();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private void CreateLabel(Transform parent, string value)
    {
        GameObject go = new GameObject("Tier Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Text text = go.GetComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (text.font == null) text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (text.font == null) text.font = Font.CreateDynamicFontFromOSFont("Arial", 12);
        text.fontSize = 12;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = isBoss ? new Color(0.82f, 0.69f, 0.65f, 1f) : new Color(0.74f, 0.79f, 0.84f, 1f);
        text.raycastTarget = false;
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(200f, 18f);
    }

    private static Sprite GetWhiteSprite()
    {
        if (whiteSprite != null)
            return whiteSprite;

        Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.name = "LP_HealthBar_WhitePixel";
        texture.SetPixel(0, 0, Color.white);
        texture.Apply(false, true);
        whiteSprite = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        whiteSprite.name = "LP_HealthBar_WhiteSprite";
        return whiteSprite;
    }
}
