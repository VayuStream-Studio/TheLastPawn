using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tracks detached attack warnings, beams, hitbox objects, particles and
/// projectiles by owning Rook so they can all be removed on the death frame.
/// </summary>
public static class RookMoveVfxRegistry
{
    private static readonly Dictionary<int, HashSet<GameObject>> EffectsByBoss =
        new Dictionary<int, HashSet<GameObject>>();

    public static void Register(RookBossController owner, GameObject effect)
    {
        if (owner == null || effect == null)
            return;

        int ownerId = owner.GetInstanceID();
        if (!EffectsByBoss.TryGetValue(ownerId, out HashSet<GameObject> effects))
        {
            effects = new HashSet<GameObject>();
            EffectsByBoss.Add(ownerId, effects);
        }

        effects.Add(effect);
    }

    /// <summary>Immediately disables every tracked attack effect before deferred destruction.</summary>
    public static void ClearForOwner(RookBossController owner)
    {
        if (owner == null)
            return;

        int ownerId = owner.GetInstanceID();
        if (!EffectsByBoss.TryGetValue(ownerId, out HashSet<GameObject> effects))
            return;

        EffectsByBoss.Remove(ownerId);
        foreach (GameObject effect in effects)
        {
            if (effect == null)
                continue;

            ParticleSystem[] particles = effect.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null)
                    particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            TrailRenderer[] trails = effect.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                if (trails[i] != null)
                {
                    trails[i].Clear();
                    trails[i].enabled = false;
                }
            }

            Collider[] colliders = effect.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].enabled = false;

            Renderer[] renderers = effect.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = false;

            effect.SetActive(false);
            Object.Destroy(effect);
        }

        effects.Clear();
    }
}
