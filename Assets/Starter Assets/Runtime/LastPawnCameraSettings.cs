using UnityEngine;

/// <summary>Shared persistent mouse-look settings used by Starter Assets and the pause menu.</summary>
public static class LastPawnCameraSettings
{
    private const string X = "LP_SensitivityX";
    private const string Y = "LP_SensitivityY";
    private const string I = "LP_InvertY";
    private const string S = "LP_SprintToggle";
    public static bool UIRequiresUnlockedCursor { get; set; }
    public static bool SprintToggle
    {
        get { return PlayerPrefs.GetInt(S, 0) == 1; }
        set { PlayerPrefs.SetInt(S, value ? 1 : 0); }
    }

    public static float SensitivityX
    {
        get { return PlayerPrefs.GetFloat(X, 1f); }
        set { PlayerPrefs.SetFloat(X, Mathf.Clamp(value, 0.1f, 5f)); }
    }

    public static float SensitivityY
    {
        get { return PlayerPrefs.GetFloat(Y, 1f); }
        set { PlayerPrefs.SetFloat(Y, Mathf.Clamp(value, 0.1f, 5f)); }
    }

    public static bool InvertY
    {
        get { return PlayerPrefs.GetInt(I, 0) == 1; }
        set { PlayerPrefs.SetInt(I, value ? 1 : 0); }
    }

    public static void ResetToDefaults()
    {
        SensitivityX = 1f;
        SensitivityY = 1f;
        InvertY = false;
        SprintToggle = false;
        PlayerPrefs.Save();
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }
}
