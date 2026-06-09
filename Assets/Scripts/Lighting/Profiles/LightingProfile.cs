using UnityEngine;

[CreateAssetMenu(fileName = "LightingProfile", menuName = "Simulation/LightingProfile")]
public class LightingProfile : ScriptableObject
{
    public string displayName = "Indoor Neutral";

    [Header("Intensity")]
    public float intensityMin = 0.3f;
    public float intensityMax = 2.0f;

    [Header("Color Temperature (Kelvin)")]
    public float colorTempMin = 2700f;
    public float colorTempMax = 6500f;

    [Header("Direction")]
    public float rotationXMin = 30f;
    public float rotationXMax = 60f;
    public float rotationYMin = -60f;
    public float rotationYMax = 60f;

    [Header("Primary Light")]
    public Vector3 primaryLightLocalPosition = new Vector3(0f, 3f, 0f);
    public Vector3 primaryLightEulerAngles = new Vector3(50f, -30f, 0f);
    public Color lightColor = Color.white;
    public bool useColorTemperature = true;
    public float colorTemperature = 6500f;
    public float intensity = 1.2f;

    [Header("Environment")]
    public Color ambientLightColor = Color.white;
    [Range(0f, 2f)] public float ambientIntensity = 1f;
    public Color fogColor = new Color(0.85f, 0.88f, 0.92f, 1f);
    public bool enableFog;

    [Header("Indoor Random Local Lights")]
    public bool randomizeLocalLights = true;
    public Vector2Int localLightCountRange = new Vector2Int(1, 4);
    public Vector3 localLightAreaCenter = new Vector3(0f, 2.4f, 0f);
    public Vector3 localLightAreaHalfExtents = new Vector3(4f, 0.35f, 4f);
    [Range(0f, 1f)] public float spotLightProbability = 0.85f;
    public Vector2 localLightIntensityRange = new Vector2(0.8f, 2.6f);
    public Vector2 localLightRangeRange = new Vector2(2.5f, 6f);
    public Vector2 localLightSpotAngleRange = new Vector2(35f, 75f);
    public Vector2 localLightColorTemperatureRange = new Vector2(3000f, 7200f);
    public Color localLightWarmColor = new Color(1f, 0.82f, 0.62f, 1f);
    public Color localLightCoolColor = new Color(0.72f, 0.86f, 1f, 1f);
    public bool localLightsCastShadows;

    [Header("Liquid Response")]
    public bool affectLiquids = true;
    public Color liquidTint = Color.white;
    [Range(0.5f, 2f)] public float liquidBrightness = 1f;
    [Range(0.5f, 1.5f)] public float liquidOpacityMultiplier = 1f;
    [Range(0.5f, 2.5f)] public float liquidSpecularBoost = 1.1f;
    [Range(0.5f, 1.5f)] public float frozenProxyOpacityMultiplier = 1f;
}
