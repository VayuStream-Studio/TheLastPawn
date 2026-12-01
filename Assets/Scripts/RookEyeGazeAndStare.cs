using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Scale-safe, hierarchy-safe Rook eye tracking.
/// Pupil positions are calculated in each eye's own local space, so the eyes can
/// follow the player while the Rook rotates or moves.
/// </summary>
public class RookEyeGazeAndStare : MonoBehaviour
{
    [Header("References")]
    public Transform bossRoot;
    public Transform player;
    public Transform leftPupil;
    public Transform rightPupil;

    [Header("Pupil Movement")]
    [Range(0.01f, 0.25f)] public float pupilTravel = 0.075f;
    [Min(0.1f)] public float gazeSmooth = 10f;
    [Range(0.01f, 0.5f)] public float horizontalSensitivity = 0.12f;
    [Range(0.01f, 0.5f)] public float verticalSensitivity = 0.10f;
    [Range(0.1f, 1f)] public float verticalTravelFraction = 0.68f;
    [Min(0.05f)] public float aimHeight = 1.05f;

    [Header("First Sight")]
    public float detectionRange = 32f;
    [Range(-1f, 1f)] public float viewDot = 0.2f;
    public float effectDuration = 2.8f;
    public float fovDip = 9f;
    public bool playFirstSightEffect = true;

    private Vector3 leftHome;
    private Vector3 rightHome;
    private Vector3 leftVelocity;
    private Vector3 rightVelocity;
    private Transform leftEye;
    private Transform rightEye;
    private bool leftHomeCached;
    private bool rightHomeCached;
    private bool hasSeenPlayer;

    private void Awake()
    {
        if (bossRoot == null)
            bossRoot = transform.parent;

        ResolvePupils();
        CachePupilHomes();
    }

    private void OnEnable()
    {
        ResolvePupils();
        CachePupilHomes();
    }

    private void LateUpdate()
    {
        if (player == null)
            FindPlayer();

        if (leftPupil == null || rightPupil == null)
        {
            ResolvePupils();
            CachePupilHomes();
        }

        if (player == null)
            return;

        Vector3 target = player.position + Vector3.up * aimHeight;
        UpdatePupil(leftPupil, leftEye, leftHome, ref leftVelocity, target);
        UpdatePupil(rightPupil, rightEye, rightHome, ref rightVelocity, target);

        if (playFirstSightEffect && !hasSeenPlayer && CanSeePlayer())
        {
            hasSeenPlayer = true;
            RookSeenOverlay.Play(effectDuration, fovDip);
        }
    }

    private void ResolvePupils()
    {
        if (leftPupil == null)
            leftPupil = FindDescendant(transform, "Left Moving Pupil");
        if (rightPupil == null)
            rightPupil = FindDescendant(transform, "Right Moving Pupil");

        leftEye = leftPupil != null ? leftPupil.parent : null;
        rightEye = rightPupil != null ? rightPupil.parent : null;
    }

    private void CachePupilHomes()
    {
        if (leftPupil != null && !leftHomeCached)
        {
            leftHome = leftPupil.localPosition;
            leftHomeCached = true;
        }

        if (rightPupil != null && !rightHomeCached)
        {
            rightHome = rightPupil.localPosition;
            rightHomeCached = true;
        }
    }

    private static Transform FindDescendant(Transform root, string objectName)
    {
        if (root == null)
            return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (string.Equals(all[i].name, objectName, System.StringComparison.OrdinalIgnoreCase))
                return all[i];
        }
        return null;
    }

    private void FindPlayer()
    {
        try
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null)
                player = found.transform;
        }
        catch (UnityException)
        {
            // The project may not have a Player tag configured in a test scene.
        }
    }

    private void UpdatePupil(Transform pupil, Transform eye, Vector3 home,
        ref Vector3 velocity, Vector3 targetWorld)
    {
        if (pupil == null || eye == null)
            return;

        // Convert the target direction into this eye's own local space.
        // This avoids assumptions such as pupil.parent.parent and keeps the
        // pupils stable when the boss turns or the eye assembly is scaled.
        Vector3 localDirection = eye.InverseTransformDirection(targetWorld - eye.position);
        float forwardDepth = Mathf.Max(0.2f, localDirection.z);

        float horizontal = Mathf.Clamp(
            (localDirection.x / forwardDepth) * horizontalSensitivity,
            -pupilTravel, pupilTravel);

        float verticalLimit = pupilTravel * verticalTravelFraction;
        float vertical = Mathf.Clamp(
            (localDirection.y / forwardDepth) * verticalSensitivity,
            -verticalLimit, verticalLimit);

        Vector3 desired = home + new Vector3(horizontal, vertical, 0f);
        float smoothTime = 1f / Mathf.Max(0.1f, gazeSmooth);
        pupil.localPosition = Vector3.SmoothDamp(
            pupil.localPosition, desired, ref velocity, smoothTime,
            Mathf.Infinity, Time.deltaTime);
    }

    private bool CanSeePlayer()
    {
        if (player == null)
            return false;

        Transform root = bossRoot != null ? bossRoot : transform.parent;
        Vector3 origin = (root != null ? root.position : transform.position) + Vector3.up * 1.1f;
        Vector3 target = player.position + Vector3.up * 1.0f;
        Vector3 delta = target - origin;
        float distance = delta.magnitude;

        if (distance < 0.01f || distance > detectionRange)
            return false;

        Vector3 direction = delta / distance;
        Vector3 facing = root != null ? root.forward : transform.forward;
        if (Vector3.Dot(facing, direction) < viewDot)
            return false;

        RaycastHit[] hits = Physics.RaycastAll(
            origin, direction, distance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].transform;

            // Ignore the Rook and its own eye/weapon colliders; the first
            // external object must be the Player for the acquisition effect.
            if (root != null && (hitTransform == root || hitTransform.IsChildOf(root)))
                continue;
            if (hitTransform == player || hitTransform.IsChildOf(player))
                return true;
            return false;
        }

        return false;
    }
}

internal static class RookSeenOverlay
{
    private static bool playing;
    private static Text runnerText;

    public static void Play(float duration, float fovDip)
    {
        if (playing)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        playing = true;

        GameObject root = new GameObject("Rook - Player Acquired Effect");
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        root.AddComponent<GraphicRaycaster>();

        RookSeenOverlayRunner runner = root.AddComponent<RookSeenOverlayRunner>();
        BuildOverlay(root.transform);
        runner.Begin(cam, duration, fovDip);
    }

    private static void BuildOverlay(Transform parent)
    {
        Color red = new Color(1f, 0.035f, 0.025f, 0f);

        for (int corner = 0; corner < 4; corner++)
        {
            bool left = corner == 0 || corner == 2;
            bool top = corner < 2;
            float x = left ? 0.12f : 0.88f;
            float y = top ? 0.82f : 0.18f;

            MakeBar(parent, new Vector2(x, y), new Vector2(0.105f, 0.0035f),
                red, left ? 0f : 1f, top ? 0f : 1f);
            MakeBar(parent, new Vector2(x, y), new Vector2(0.0035f, 0.075f),
                red, left ? 0f : 1f, top ? 1f : 0f);
        }

        for (int i = 0; i < 5; i++)
        {
            MakeBar(parent, new Vector2(0.5f, 0.37f + i * 0.065f),
                new Vector2(0.72f, 0.0012f),
                new Color(0.9f, 0.04f, 0.025f, 0f), 0.5f, 0.5f);
        }

        GameObject label = new GameObject("Target Acquired Text");
        label.transform.SetParent(parent, false);
        Text text = label.AddComponent<Text>();
        text.text = "IT SEES YOU";
        text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = 22;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(1f, 0.08f, 0.04f, 0f);

        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.29f);
        rect.sizeDelta = new Vector2(420f, 42f);
        runnerText = text;
    }

    private static void MakeBar(Transform parent, Vector2 anchor, Vector2 size,
        Color color, float pivotX, float pivotY)
    {
        GameObject bar = new GameObject("Red Detection Mark");
        bar.transform.SetParent(parent, false);
        Image image = bar.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;

        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(pivotX, pivotY);
        rect.sizeDelta = size;
    }

    internal static Text GetText() => runnerText;

    /// <summary>
    /// Cancels any first-sight overlay before a scripted camera sequence captures
    /// its starting FOV. The overlay uses unscaled time, so it otherwise keeps
    /// writing to Camera.main while the Rook intro is animating that same camera.
    /// </summary>
    internal static void CancelActive()
    {
        RookSeenOverlayRunner[] runners = Object.FindObjectsByType<RookSeenOverlayRunner>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < runners.Length; i++)
        {
            if (runners[i] != null)
                runners[i].CancelForCinematic();
        }
        playing = false;
        runnerText = null;
    }

    internal static void Finished()
    {
        playing = false;
        runnerText = null;
    }
}

public class RookSeenOverlayRunner : MonoBehaviour
{
    private Camera targetCamera;
    private float originalFov;
    private float duration;
    private float dip;
    private float elapsed;
    private readonly List<Image> marks = new List<Image>();
    private Text label;

    public void Begin(Camera cam, float effectDuration, float fovDip)
    {
        targetCamera = cam;
        originalFov = cam.fieldOfView;
        duration = Mathf.Max(0.1f, effectDuration);
        dip = Mathf.Max(0f, fovDip);

        marks.AddRange(GetComponentsInChildren<Image>(true));
        label = GetComponentInChildren<Text>(true);
    }

    /// <summary>Restores the camera FOV and removes this overlay immediately.</summary>
    internal void CancelForCinematic()
    {
        if (targetCamera != null)
            targetCamera.fieldOfView = originalFov;
        RookSeenOverlay.Finished();
        Destroy(gameObject);
    }

    private void Update()
    {
        elapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        float envelope =
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.35f)) *
            (1f - Mathf.SmoothStep(0.55f, 1f, t));
        float pulse = 0.82f + 0.18f * Mathf.Sin(elapsed * 18f);
        float alpha = envelope * pulse;

        for (int i = 0; i < marks.Count; i++)
        {
            if (marks[i] == null) continue;
            Color color = marks[i].color;
            color.a = alpha * 0.72f;
            marks[i].color = color;
        }

        if (label != null)
        {
            Color color = label.color;
            color.a = alpha;
            label.color = color;
        }

        if (targetCamera != null)
        {
            float fovPulse = Mathf.Sin(Mathf.Clamp01(elapsed / 0.55f) * Mathf.PI);
            targetCamera.fieldOfView =
                Mathf.Lerp(originalFov, originalFov - dip, fovPulse * envelope);
        }

        if (elapsed >= duration)
        {
            if (targetCamera != null)
                targetCamera.fieldOfView = originalFov;
            RookSeenOverlay.Finished();
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        // A scene unload or manual deletion must not leave the static guard stuck.
        if (targetCamera != null)
            targetCamera.fieldOfView = originalFov;
        RookSeenOverlay.Finished();
    }
}
