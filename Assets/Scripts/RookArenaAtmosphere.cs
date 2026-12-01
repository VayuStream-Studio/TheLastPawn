using UnityEngine;

/// <summary>Subtle persistent arena dust and a restrained rim light around Rook.</summary>
[DisallowMultipleComponent]
public sealed class RookArenaAtmosphere : MonoBehaviour
{
    private ParticleSystem dust;
    private Light rim;

    private void Awake()
    {
        GameObject dustObject = new GameObject("Rook Arena Ambient Dust");
        dustObject.transform.SetParent(transform, false);
        dustObject.transform.localPosition = new Vector3(0f, 1.7f, 0f);
        dust = dustObject.AddComponent<ParticleSystem>();
        var main = dust.main;
        main.loop = true;
        main.duration = 8f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.015f, 0.11f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
        main.startColor = new Color(0.72f, 0.66f, 0.57f, 0.28f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 90;
        var emission = dust.emission;
        emission.rateOverTime = 7f;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(11f, 4.2f, 11f);
        var velocity = dust.velocityOverLifetime;
        velocity.enabled = true;
        velocity.y = new ParticleSystem.MinMaxCurve(0.015f, 0.055f);
        var particleRenderer = dust.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        dust.Play();

        GameObject lightObject = new GameObject("Rook Arena Rim Light");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.localPosition = new Vector3(-3.4f, 3.5f, -2.8f);
        rim = lightObject.AddComponent<Light>();
        rim.type = LightType.Point;
        rim.color = new Color(0.42f, 0.24f, 0.68f);
        rim.intensity = 1.15f;
        rim.range = 12f;
        rim.shadows = LightShadows.None;
    }

    private void OnDestroy()
    {
        if (dust != null) Destroy(dust.gameObject);
        if (rim != null) Destroy(rim.gameObject);
    }
}
