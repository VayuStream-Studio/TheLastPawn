using System.Collections;
using UnityEngine;

/// <summary>
/// Small player-camera shake helper. Cinematic camera work can suppress it so
/// the Cinemachine follow target is never moved while the render camera is being
/// driven directly by a cutscene.
/// </summary>
public sealed class CameraShake : MonoBehaviour
{
    private static CameraShake instance;
    private static bool globallySuppressed;

    private Vector3 originalPosition;
    private bool hasOriginalPosition;
    private Coroutine activeShake;

    private void Awake()
    {
        if (instance == null || instance == this)
            instance = this;
        else
            Destroy(this);
    }

    public static void TriggerShake(float duration, float magnitude)
    {
        if (globallySuppressed || instance == null || !instance.isActiveAndEnabled)
            return;

        float multiplier = LastPawnAudioDirector.CameraShakeMultiplier;
        float scaledMagnitude = Mathf.Max(0f, magnitude) * Mathf.Max(0f, multiplier);
        if (scaledMagnitude <= 0.0001f)
            return;

        instance.CancelActiveShake(true);
        instance.activeShake = instance.StartCoroutine(
            instance.ShakeRoutine(Mathf.Max(0f, duration), scaledMagnitude));
    }

    /// <summary>Suppresses player-camera shakes and clears any shake already running.</summary>
    public static void SetSuppressed(bool suppressed)
    {
        globallySuppressed = suppressed;
        if (suppressed && instance != null)
            instance.CancelActiveShake(true);
    }

    /// <summary>Stops a running shake and restores the exact cached local camera position.</summary>
    public static void CancelAndReset()
    {
        if (instance != null)
            instance.CancelActiveShake(true);
    }

    private IEnumerator ShakeRoutine(float duration, float magnitude)
    {
        originalPosition = transform.localPosition;
        hasOriginalPosition = true;
        float elapsed = 0f;

        while (elapsed < duration && !globallySuppressed)
        {
            float fade = 1f - Mathf.Clamp01(elapsed / Mathf.Max(0.0001f, duration));
            float x = Random.Range(-1f, 1f) * magnitude * fade;
            float y = Random.Range(-1f, 1f) * magnitude * fade;
            transform.localPosition = originalPosition + new Vector3(x, y, 0f);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (hasOriginalPosition)
            transform.localPosition = originalPosition;
        hasOriginalPosition = false;
        activeShake = null;
    }

    private void CancelActiveShake(bool restorePosition)
    {
        if (activeShake != null)
        {
            StopCoroutine(activeShake);
            activeShake = null;
        }

        if (restorePosition && hasOriginalPosition)
            transform.localPosition = originalPosition;
        hasOriginalPosition = false;
    }

    private void OnDisable()
    {
        CancelActiveShake(true);
    }

    private void OnDestroy()
    {
        CancelActiveShake(true);
        if (instance == this)
            instance = null;
    }
}
