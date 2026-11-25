using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Subtle eye tracking and a one-time ominous target-acquired screen beat.</summary>
public class RookEyeGazeAndStare : MonoBehaviour
{
    [Header("Eye gaze")]
    public Transform player;
    public Transform leftPupil;
    public Transform rightPupil;
    [Range(0.01f, 0.25f)] public float pupilTravel = 0.075f;
    public float gazeSmooth = 7f;

    [Header("First sight")]
    public float detectionRange = 32f;
    [Range(-1f, 1f)] public float viewDot = 0.2f;
    public float effectDuration = 2.8f;
    public float fovDip = 9f;
    private bool hasSeenPlayer;
    private Vector3 leftHome;
    private Vector3 rightHome;

    void Start()
    {
        FindPlayer();
        if (leftPupil != null) leftHome = leftPupil.localPosition;
        if (rightPupil != null) rightHome = rightPupil.localPosition;
    }

    void Update()
    {
        if (player == null) FindPlayer();
        if (player == null) return;
        MovePupil(leftPupil, leftHome);
        MovePupil(rightPupil, rightHome);
        if (!hasSeenPlayer && CanSeePlayer())
        {
            hasSeenPlayer = true;
            RookSeenOverlay.Play(effectDuration, fovDip);
        }
    }

    void FindPlayer()
    {
        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found != null) player = found.transform;
    }

    void MovePupil(Transform pupil, Vector3 home)
    {
        if (pupil == null) return;
        Transform assembly = pupil.parent.parent;
        Vector3 localTarget = assembly.InverseTransformPoint(player.position + Vector3.up * 1.1f);
        Vector3 direction = localTarget - pupil.parent.localPosition;
        // Pupil movement is deliberately small, like a human eye making a quiet saccade.
        Vector3 offset = new Vector3(Mathf.Clamp(direction.x * 0.025f, -pupilTravel, pupilTravel),
                                     Mathf.Clamp(direction.y * 0.025f, -pupilTravel * 0.65f, pupilTravel * 0.65f), 0f);
        pupil.localPosition = Vector3.Lerp(pupil.localPosition, home + offset, Time.deltaTime * gazeSmooth);
    }

    bool CanSeePlayer()
    {
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 delta = target - origin;
        if (delta.sqrMagnitude > detectionRange * detectionRange) return false;
        if (Vector3.Dot(transform.forward, delta.normalized) < viewDot) return false;
        RaycastHit[] hits = Physics.RaycastAll(origin, delta.normalized, detectionRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            return hit.transform == player || hit.transform.IsChildOf(player);
        }
        return false;
    }
}

internal static class RookSeenOverlay
{
    static bool playing;
    public static void Play(float duration, float fovDip)
    {
        if (playing) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        playing = true;
        GameObject root = new GameObject("Rook - Player Acquired Effect");
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        root.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        root.AddComponent<GraphicRaycaster>();
        RookSeenOverlayRunner runner = root.AddComponent<RookSeenOverlayRunner>();
        BuildOverlay(root.transform);
        runner.Begin(cam, duration, fovDip);
    }

    static void BuildOverlay(Transform parent)
    {
        Color red = new Color(1f, 0.035f, 0.025f, 0.0f);
        // Four broken corner brackets, plus faint horizontal scan lines.
        for (int corner = 0; corner < 4; corner++)
        {
            bool left = corner == 0 || corner == 2;
            bool top = corner < 2;
            float x = left ? 0.12f : 0.88f;
            float y = top ? 0.82f : 0.18f;
            MakeBar(parent, new Vector2(x, y), new Vector2(0.105f, 0.0035f), red, left ? 0f : 1f, top ? 0f : 1f);
            MakeBar(parent, new Vector2(x, y), new Vector2(0.0035f, 0.075f), red, left ? 0f : 1f, top ? 1f : 0f);
        }
        for (int i = 0; i < 5; i++)
            MakeBar(parent, new Vector2(0.5f, 0.37f + i * 0.065f), new Vector2(0.72f, 0.0012f), new Color(0.9f, 0.04f, 0.025f, 0f), 0.5f, 0.5f);
        GameObject label = new GameObject("Target Acquired Text");
        label.transform.SetParent(parent, false);
        Text text = label.AddComponent<Text>();
        text.text = "  IT SEES YOU  ";
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 22;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(1f, 0.08f, 0.04f, 0f);
        RectTransform rt = text.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.29f);
        rt.sizeDelta = new Vector2(420, 42);
        runnerText = text;
    }

    static Text runnerText;
    static void MakeBar(Transform parent, Vector2 anchor, Vector2 size, Color color, float pivotX, float pivotY)
    {
        GameObject bar = new GameObject("Red Detection Mark");
        bar.transform.SetParent(parent, false);
        Image image = bar.AddComponent<Image>();
        image.color = color;
        RectTransform rt = image.rectTransform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(pivotX, pivotY);
        rt.sizeDelta = size;
    }

    internal static Text GetText() { return runnerText; }
    internal static void Finished() { playing = false; runnerText = null; }
}

public class RookSeenOverlayRunner : MonoBehaviour
{
    Camera targetCamera;
    float originalFov;
    float duration;
    float dip;
    float elapsed;
    readonly System.Collections.Generic.List<Image> marks = new System.Collections.Generic.List<Image>();
    Text label;

    public void Begin(Camera cam, float effectDuration, float fovDip)
    {
        targetCamera = cam; originalFov = cam.fieldOfView; duration = effectDuration; dip = fovDip;
        marks.AddRange(GetComponentsInChildren<Image>(true));
        label = GetComponentInChildren<Text>(true);
    }

    void Update()
    {
        elapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, duration));
        float envelope = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.35f)) * (1f - Mathf.SmoothStep(0.55f, 1f, t));
        float pulse = 0.82f + 0.18f * Mathf.Sin(elapsed * 18f);
        float alpha = envelope * pulse;
        foreach (Image mark in marks) if (mark != null) { Color c = mark.color; c.a = alpha * 0.72f; mark.color = c; }
        if (label != null) { Color c = label.color; c.a = alpha; label.color = c; }
        if (targetCamera != null)
        {
            float fovPulse = Mathf.Sin(Mathf.Clamp01(elapsed / 0.55f) * Mathf.PI);
            targetCamera.fieldOfView = Mathf.Lerp(originalFov, originalFov - dip, fovPulse * envelope);
        }
        if (elapsed >= duration)
        {
            if (targetCamera != null) targetCamera.fieldOfView = originalFov;
            RookSeenOverlay.Finished();
            Destroy(gameObject);
        }
    }
}
