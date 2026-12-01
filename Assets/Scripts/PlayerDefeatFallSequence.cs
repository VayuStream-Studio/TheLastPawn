using System.Collections;
using UnityEngine;

/// <summary>Plays a brief fall/landing beat once the Rook is defeated.</summary>
[DisallowMultipleComponent]
public sealed class PlayerDefeatFallSequence : MonoBehaviour
{
    [Min(0.1f)] public float fallDuration = 0.62f;
    [Min(0.1f)] public float landingShakeDuration = 0.42f;
    [Min(0f)] public float landingShakeMagnitude = 0.22f;

    private RookBossController rook;
    private Animator visualAnimator;
    private LastPawnAudioDirector audioDirector;
    private bool sequencePlayed;

    private void Awake()
    {
        rook = FindFirstObjectByType<RookBossController>();
        visualAnimator = GetComponentInChildren<Animator>(true);
        audioDirector = GetComponent<LastPawnAudioDirector>();
    }

    private void Update()
    {
        if (sequencePlayed) return;
        if (rook == null) rook = FindFirstObjectByType<RookBossController>();
        if (rook != null && rook.IsDead)
        {
            sequencePlayed = true;
            StartCoroutine(PlaySequence());
        }
    }

    private IEnumerator PlaySequence()
    {
        if (visualAnimator != null)
        {
            if (HasParameter("Grounded")) visualAnimator.SetBool("Grounded", false);
            if (HasParameter("FreeFall")) visualAnimator.SetBool("FreeFall", true);
        }

        float elapsed = 0f;
        while (elapsed < fallDuration)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (visualAnimator != null)
        {
            if (HasParameter("FreeFall")) visualAnimator.SetBool("FreeFall", false);
            if (HasParameter("Grounded")) visualAnimator.SetBool("Grounded", true);
        }

        CameraShake.TriggerShake(landingShakeDuration, landingShakeMagnitude);
        if (audioDirector != null && audioDirector.landingClip != null)
            AudioSource.PlayClipAtPoint(audioDirector.landingClip, transform.position, 0.95f);
        else
            LastPawnAudioDirector.PlaySfx("BossImpact", transform.position, 0.9f);
    }

    private bool HasParameter(string parameterName)
    {
        if (visualAnimator == null) return false;
        foreach (AnimatorControllerParameter parameter in visualAnimator.parameters)
            if (parameter.name == parameterName) return true;
        return false;
    }
}
