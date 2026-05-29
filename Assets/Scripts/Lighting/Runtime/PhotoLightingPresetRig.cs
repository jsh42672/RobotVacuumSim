using UnityEngine;

/// <summary>
/// 액체 촬영용 조명 프리셋 컨트롤러.
/// 2 각도(Top/SideLow) x 3 밝기(Dark/Normal/Bright) x 3 색온도(Warm/Neutral/Cool) = 18 프리셋.
/// </summary>
public sealed class PhotoLightingPresetRig : MonoBehaviour
{
    [Header("Light References")]
    public Light[] ceilingFills = new Light[4]; // CeilingFill_00~11
    public Light sideLowSpot;                   // Photo_SideLow_Spot

    [Header("Current Preset")]
    [Range(0, 1)] public int angle;       // 0=Top  1=SideLow
    [Range(0, 2)] public int brightness;  // 0=Dark  1=Normal  2=Bright
    [Range(0, 2)] public int colorTemp;   // 0=Warm  1=Neutral  2=Cool
    [SerializeField] string _currentPresetName = "Normal_Neutral_Top";

    public static readonly string[] AngleNames      = { "Top", "SideLow" };
    public static readonly string[] BrightnessNames = { "Dark", "Normal", "Bright" };
    public static readonly string[] ColorNames      = { "Warm", "Neutral", "Cool" };

    // --- CeilingFill intensity per brightness ---
    static readonly float[] CeilingIntensity = { 1.0f, 6.0f, 10.0f };
    // --- SideLow spot intensity per brightness ---
    static readonly float[] SpotIntensity    = { 2.0f, 5.0f, 8.0f };
    // --- RenderSettings.ambientIntensity per brightness ---
    static readonly float[] AmbientIntensity = { 0.10f, 0.42f, 0.60f };

    // --- Light color per color temperature ---
    static readonly Color[] LightColors =
    {
        new Color(1.00f, 0.75f, 0.45f), // Warm    ~2700K
        new Color(1.00f, 0.93f, 0.80f), // Neutral ~4000K
        new Color(0.85f, 0.92f, 1.00f), // Cool    ~6500K
    };

    public int CurrentAngle      => angle;
    public int CurrentBrightness => brightness;
    public int CurrentColorTemp  => colorTemp;

    /// <summary>프리셋 적용. 각 인덱스는 위 배열 기준.</summary>
    public void ApplyPreset(int a, int b, int c)
    {
        angle      = Mathf.Clamp(a, 0, AngleNames.Length - 1);
        brightness = Mathf.Clamp(b, 0, BrightnessNames.Length - 1);
        colorTemp  = Mathf.Clamp(c, 0, ColorNames.Length - 1);
        ApplyCurrentPreset();
    }

    [ContextMenu("Apply Current Preset")]
    public void ApplyCurrentPreset()
    {
        Color col     = LightColors[colorTemp];
        float ceilInt = CeilingIntensity[brightness];
        float spotInt = SpotIntensity[brightness];
        float ambInt  = AmbientIntensity[brightness];

        foreach (var l in ceilingFills)
        {
            if (l == null) continue;
            l.intensity = ceilInt;
            l.color     = col;
        }

        if (sideLowSpot != null)
        {
            sideLowSpot.gameObject.SetActive(angle == 1);
            sideLowSpot.intensity = spotInt;
            sideLowSpot.color     = col;
        }

        RenderSettings.ambientIntensity = ambInt;
        _currentPresetName = GetPresetName(angle, brightness, colorTemp);

#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    public static string GetPresetName(int angle, int brightness, int colorTemp)
        => $"{BrightnessNames[brightness]}_{ColorNames[colorTemp]}_{AngleNames[angle]}";

    /// <summary>씬에서 이름으로 자동 연결. Inspector Reset 또는 메뉴에서 호출.</summary>
    public void AutoFindLights()
    {
        var allLights = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        string[] ceilNames = { "CeilingFill_00", "CeilingFill_01", "CeilingFill_10", "CeilingFill_11" };
        ceilingFills = new Light[ceilNames.Length];
        for (int i = 0; i < ceilNames.Length; i++)
            foreach (var l in allLights)
                if (l.name == ceilNames[i]) { ceilingFills[i] = l; break; }

        sideLowSpot = null;
        foreach (var l in allLights)
            if (l.name == "Photo_SideLow_Spot") { sideLowSpot = l; break; }
    }

    void Reset() => AutoFindLights();
}
