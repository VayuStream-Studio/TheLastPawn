
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime surface pass for the existing dagger and Rook sword.
/// It keeps source textures and base colours, only improving metal response.
/// </summary>
[DisallowMultipleComponent]
public class WeaponSurfacePolish : MonoBehaviour
{
    [Range(0f, 1f)] public float metallic = 0.72f;
    [Range(0f, 1f)] public float smoothness = 0.82f;
    [Range(0f, 1f)] public float emissionStrength = 0.05f;
    public Color subtleEmission = new Color(0.22f, 0.04f, 0.05f, 1f);

    private readonly List<Material> runtimeMaterials = new List<Material>();

    private void Awake()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int r = 0; r < renderers.Length; r++)
        {
            if (renderers[r] == null || renderers[r] is TrailRenderer)
                continue;

            Material[] sourceMaterials = renderers[r].sharedMaterials;
            Material[] copies = new Material[sourceMaterials.Length];

            for (int m = 0; m < sourceMaterials.Length; m++)
            {
                Material source = sourceMaterials[m];
                if (source == null)
                    continue;

                Material copy = new Material(source);
                copy.name = source.name + " (Last Pawn Runtime Polish)";
                if (copy.HasProperty("_Metallic"))
                    copy.SetFloat("_Metallic", Mathf.Max(copy.GetFloat("_Metallic"), metallic));
                if (copy.HasProperty("_Smoothness"))
                    copy.SetFloat("_Smoothness", Mathf.Max(copy.GetFloat("_Smoothness"), smoothness));

                if (emissionStrength > 0f && copy.HasProperty("_EmissionColor"))
                {
                    copy.EnableKeyword("_EMISSION");
                    Color original = copy.GetColor("_EmissionColor");
                    copy.SetColor("_EmissionColor",
                        Color.Lerp(original, subtleEmission, emissionStrength));
                }

                copies[m] = copy;
                runtimeMaterials.Add(copy);
            }

            renderers[r].materials = copies;
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < runtimeMaterials.Count; i++)
        {
            if (runtimeMaterials[i] != null)
                Destroy(runtimeMaterials[i]);
        }
        runtimeMaterials.Clear();
    }
}
