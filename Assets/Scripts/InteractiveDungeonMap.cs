using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using System;
using System.Collections.Generic;

/// <summary>
/// Runtime top-down minimap with player/boss markers, zoom controls, and an
/// expandable map panel. Does not require NavMesh or scene-specific tiles.
/// </summary>
[DisallowMultipleComponent]
public class InteractiveDungeonMap : MonoBehaviour
{
    public Transform playerTarget;
    public Transform bossTarget;
    public int textureSize = 512;
    public float initialOrthographicSize = 22f;
    public float minimumOrthographicSize = 8f;
    public float maximumOrthographicSize = 65f;
    public bool hideCeilingsFromMap = true;

    private Camera mapCamera;
    private RenderTexture mapTexture;
    private Canvas canvas;
    private RectTransform frameRect;
    private RawImage mapImage;
    private RectTransform playerMarker;
    private RectTransform bossMarker;
    private Text titleText;
    private bool expanded;
    private float zoom;
    private Renderer[] ceilingRenderers = Array.Empty<Renderer>();
    private bool[] previousCeilingRenderingStates;

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void Start()
    {
        if (playerTarget == null)
        {
            try
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) playerTarget = player.transform;
            }
            catch (UnityException) { }
        }

        if (bossTarget == null)
        {
            GameObject rook = GameObject.Find("Black Rook");
            if (rook != null) bossTarget = rook.transform;
        }

        zoom = Mathf.Clamp(initialOrthographicSize, minimumOrthographicSize, maximumOrthographicSize);
        BuildMap();
        CacheCeilingRenderers();
        // BuildMap creates the UI tree active by default. Explicitly collapse it
        // so the minimap cannot cover the HUD at startup; M opens it on demand.
        SetExpanded(false);
    }

    private void CacheCeilingRenderers()
    {
        if (!hideCeilingsFromMap)
        {
            ceilingRenderers = Array.Empty<Renderer>();
            return;
        }

        Renderer[] all = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        List<Renderer> matches = new List<Renderer>();

        for (int i = 0; i < all.Length; i++)
        {
            Transform current = all[i] != null ? all[i].transform : null;
            while (current != null)
            {
                string lowerName = current.name.ToLowerInvariant();
                if (lowerName.Contains("ceiling") || lowerName.Contains("roof"))
                {
                    matches.Add(all[i]);
                    break;
                }
                current = current.parent;
            }
        }

        ceilingRenderers = matches.ToArray();
        previousCeilingRenderingStates = new bool[ceilingRenderers.Length];
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (!hideCeilingsFromMap || camera != mapCamera ||
            ceilingRenderers == null || previousCeilingRenderingStates == null)
            return;

        for (int i = 0; i < ceilingRenderers.Length; i++)
        {
            Renderer renderer = ceilingRenderers[i];
            if (renderer == null)
                continue;

            previousCeilingRenderingStates[i] = renderer.forceRenderingOff;
            renderer.forceRenderingOff = true;
        }
    }

    private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == mapCamera)
            RestoreCeilingRenderers();
    }

    private void RestoreCeilingRenderers()
    {
        if (ceilingRenderers == null || previousCeilingRenderingStates == null)
            return;

        for (int i = 0; i < ceilingRenderers.Length; i++)
        {
            if (ceilingRenderers[i] != null)
                ceilingRenderers[i].forceRenderingOff = previousCeilingRenderingStates[i];
        }
    }

    private void Update()
    {
        if (playerTarget == null || mapCamera == null)
            return;

        if (LastPawnInputBindings.MapPressedThisFrame)
            SetExpanded(!expanded);

        if (titleText != null)
        {
            string mapKey = LastPawnInputBindings.GetDisplayName("Map");
            titleText.text = expanded ? "DUNGEON MAP  •  " + mapKey + " TO CLOSE" : "MAP  •  " + mapKey;
        }

        mapCamera.transform.position = playerTarget.position + Vector3.up * 70f;
        mapCamera.orthographicSize = zoom;

        UpdateMarker(playerMarker, playerTarget);
        UpdateMarker(bossMarker, bossTarget);
    }

    private void BuildMap()
    {
        GameObject cameraObject = new GameObject("Last Pawn Top-Down Map Camera");
        mapCamera = cameraObject.AddComponent<Camera>();
        mapCamera.orthographic = true;
        mapCamera.orthographicSize = zoom;
        mapCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.backgroundColor = new Color(0.035f, 0.045f, 0.065f, 1f);
        mapCamera.nearClipPlane = 0.1f;
        mapCamera.farClipPlane = 150f;
        mapCamera.depth = -50f;
        mapCamera.allowHDR = false;
        mapCamera.allowMSAA = false;

        int uiLayer = LayerMask.NameToLayer("UI");
        mapCamera.cullingMask = uiLayer >= 0 ? ~(1 << uiLayer) : -1;

        mapTexture = new RenderTexture(
            Mathf.Clamp(textureSize, 128, 2048),
            Mathf.Clamp(textureSize, 128, 2048), 16,
            RenderTextureFormat.ARGB32);
        mapTexture.name = "LastPawn_Minimap_RT";
        mapTexture.Create();
        mapCamera.targetTexture = mapTexture;

        GameObject canvasObject = new GameObject("Last Pawn Interactive Map UI");
        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 700;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasObject.AddComponent<GraphicRaycaster>();

        GameObject frame = new GameObject("Map Frame");
        frame.transform.SetParent(canvasObject.transform, false);
        Image frameImage = frame.AddComponent<Image>();
        frameImage.color = new Color(0.012f, 0.018f, 0.03f, 0.92f);
        frameImage.raycastTarget = true;
        frameRect = frame.GetComponent<RectTransform>();
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(1f, 1f);
        frameRect.pivot = new Vector2(1f, 1f);
        frameRect.anchoredPosition = new Vector2(-24f, -24f);
        frameRect.sizeDelta = new Vector2(260f, 260f);

        GameObject imageObject = new GameObject("Map Render");
        imageObject.transform.SetParent(frame.transform, false);
        mapImage = imageObject.AddComponent<RawImage>();
        mapImage.texture = mapTexture;
        mapImage.raycastTarget = false;
        RectTransform imageRect = mapImage.rectTransform;
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = new Vector2(7f, 7f);
        imageRect.offsetMax = new Vector2(-7f, -34f);

        titleText = CreateText(frame.transform, "MAP  •  M", 15,
            TextAnchor.MiddleLeft, new Vector2(14f, -5f), new Vector2(145f, 23f));
        titleText.color = new Color(0.8f, 0.88f, 0.98f, 1f);

        playerMarker = CreateMarker(imageObject.transform, new Color(0.25f, 0.95f, 0.78f, 1f), 12f);
        bossMarker = CreateMarker(imageObject.transform, new Color(1f, 0.16f, 0.13f, 1f), 14f);

        CreateButton(frame.transform, "+", new Vector2(-30f, 14f), new Vector2(26f, 24f),
            () => ChangeZoom(-3f));
        CreateButton(frame.transform, "−", new Vector2(-62f, 14f), new Vector2(26f, 24f),
            () => ChangeZoom(3f));
        CreateButton(frame.transform, "EXPAND", new Vector2(-112f, 14f), new Vector2(78f, 24f),
            () => SetExpanded(!expanded));

        // The map is available on M, but the compact panel is hidden at startup
        // so it cannot appear as an unexplained top-right square.
        SetExpanded(false);
    }

    private RectTransform CreateMarker(Transform parent, Color color, float size)
    {
        GameObject marker = new GameObject("Map Marker");
        marker.transform.SetParent(parent, false);
        Image image = marker.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;

        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        return rect;
    }

    private void UpdateMarker(RectTransform marker, Transform target)
    {
        if (marker == null)
            return;

        if (target == null)
        {
            marker.gameObject.SetActive(false);
            return;
        }

        Vector3 viewport = mapCamera.WorldToViewportPoint(target.position + Vector3.up * 0.7f);
        bool visible = viewport.z > 0f &&
            viewport.x >= 0f && viewport.x <= 1f &&
            viewport.y >= 0f && viewport.y <= 1f;
        marker.gameObject.SetActive(visible);

        if (visible)
        {
            RectTransform parent = marker.parent as RectTransform;
            marker.anchoredPosition = new Vector2(
                (viewport.x - 0.5f) * parent.rect.width,
                (viewport.y - 0.5f) * parent.rect.height);
        }
    }

    private void SetExpanded(bool value)
    {
        expanded = value;
        if (frameRect == null)
            return;

        if (expanded)
        {
            frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0.5f);
            frameRect.pivot = new Vector2(0.5f, 0.5f);
            frameRect.anchoredPosition = Vector2.zero;
            frameRect.sizeDelta = new Vector2(620f, 620f);
        }
        else
        {
            frameRect.anchorMin = frameRect.anchorMax = new Vector2(1f, 1f);
            frameRect.pivot = new Vector2(1f, 1f);
            frameRect.anchoredPosition = new Vector2(-24f, -24f);
            frameRect.sizeDelta = new Vector2(260f, 260f);
        }

        if (titleText != null)
        {
            string mapKey = LastPawnInputBindings.GetDisplayName("Map");
            titleText.text = expanded ? "DUNGEON MAP  •  " + mapKey + " TO CLOSE" : "MAP  •  " + mapKey;
        }

        if (frameRect != null)
            frameRect.gameObject.SetActive(expanded);
        if (mapCamera != null)
            mapCamera.enabled = expanded;
    }

    private void ChangeZoom(float delta)
    {
        zoom = Mathf.Clamp(zoom + delta, minimumOrthographicSize, maximumOrthographicSize);
    }

    private static Text CreateText(Transform parent, string value, int fontSize,
        TextAnchor alignment, Vector2 position, Vector2 size)
    {
        GameObject textObject = new GameObject("Map Label");
        textObject.transform.SetParent(parent, false);
        Text text = textObject.AddComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (text.font == null)
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (text.font == null)
            text.font = Font.CreateDynamicFontFromOSFont("Arial", fontSize);
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return text;
    }

    private static void CreateButton(Transform parent, string label,
        Vector2 anchoredPosition, Vector2 size, UnityEngine.Events.UnityAction onClick)
    {
        GameObject buttonObject = new GameObject("Map Button " + label);
        buttonObject.transform.SetParent(parent, false);
        Image background = buttonObject.AddComponent<Image>();
        background.color = new Color(0.09f, 0.15f, 0.23f, 0.97f);
        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.onClick.AddListener(onClick);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        Text text = CreateText(buttonObject.transform, label, 13,
            TextAnchor.MiddleCenter, Vector2.zero, size);
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.sizeDelta = Vector2.zero;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        RestoreCeilingRenderers();
    }

    private void OnDestroy()
    {
        if (mapCamera != null)
        {
            mapCamera.targetTexture = null;
            Destroy(mapCamera.gameObject);
        }

        if (mapTexture != null)
        {
            mapTexture.Release();
            Destroy(mapTexture);
        }

        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}
