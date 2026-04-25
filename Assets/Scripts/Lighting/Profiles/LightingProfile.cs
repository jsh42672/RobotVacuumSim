using UnityEngine;

[CreateAssetMenu(fileName = "LightingProfile", menuName = "RobotVacuumSim/Lighting/Lighting Profile")]
public class LightingProfile : ScriptableObject
{
    public string displayName = "Indoor Neutral";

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
}
