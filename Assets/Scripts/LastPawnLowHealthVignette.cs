using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Soft URP vignette that responds to actual player health, never blocks input.</summary>
[DisallowMultipleComponent]
public sealed class LastPawnLowHealthVignette : MonoBehaviour
{
    [Range(0f, 1f)] public float activationHealthFraction = 0.42f;
    [Range(0f, 1f)] public float maximumIntensity = 0.42f;
    [Min(0.1f)] public float responseSpeed = 2.8f;
    private PlayerHealth health;
    private Volume volume;
    private VolumeProfile profile;
    private Vignette vignette;
    private float current;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        GameObject volumeObject = new GameObject("Last Pawn Low Health Vignette Volume");
        volumeObject.transform.SetParent(transform, false);
        volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 8f;
        volume.weight = 1f;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        vignette = profile.Add<Vignette>(true);
        vignette.active = true;
        vignette.color.Override(new Color(0.22f, 0.015f, 0.025f, 1f));
        vignette.center.Override(new Vector2(0.5f, 0.5f));
        vignette.smoothness.Override(0.72f);
        vignette.rounded.Override(true);
        vignette.intensity.Override(0f);
        volume.sharedProfile = profile;
    }

    private void Update()
    {
        float target = 0f;
        if (health != null && !health.IsDead && health.MaxHealth > 0)
        {
            float fraction = (float)health.CurrentHealth / health.MaxHealth;
            float t = Mathf.InverseLerp(activationHealthFraction, 0.08f, fraction);
            target = maximumIntensity * Mathf.SmoothStep(0f, 1f, t);
        }
        current = Mathf.MoveTowards(current, target, responseSpeed * Time.unscaledDeltaTime);
        if (vignette != null) vignette.intensity.Override(current);
    }

    private void OnDestroy()
    {
        if (profile != null) Destroy(profile);
        if (volume != null) Destroy(volume.gameObject);
    }
}
