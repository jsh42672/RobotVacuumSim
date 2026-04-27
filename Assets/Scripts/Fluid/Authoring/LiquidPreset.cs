using UnityEngine;

[CreateAssetMenu(fileName = "LiquidPreset", menuName = "RobotVacuumSim/Fluid/Liquid Preset")]
public class LiquidPreset : ScriptableObject
{
    public string displayName = "Liquid";

    [Header("Look")]
    public Material renderMaterial;
    public Color primaryColor = new Color(1f, 1f, 1f, 0.3f);
    public Color secondaryColor = new Color(1f, 1f, 1f, 0f);

    [Header("Spawn Shape")]
    public int particleCount = 100000;
    public float puddleRadius = 0.18f;
    public float puddleDepth = 0.03f;
    public float particleRenderSize = 0.01f;
    public float puddleSpawnJitter = 0.005f;
    [Range(0f, 1f)] public float puddleEdgeIrregularity = 0.22f;
    [Range(0f, 0.75f)] public float puddleEllipticity = 0.16f;
    public Vector2 sizeMultiplierRange = new Vector2(0.9f, 1.1f);

    [Header("Motion Feel")]
    public float floorFriction = 0.55f;
    public float viscosity = 0.35f;
    public float floorDrag = 10f;
    public float floorDragHeight = 0.8f;
    public float cohesionStrength = 12f;
    public float maxParticleSpeed = 5f;
    public float settleAfterSeconds = 1.5f;
    public float settleBlendSeconds = 0.5f;
    public float settledPressureScale = 0.04438f;
    public float settledVelocityDrag = 28f;
    public float radialOutwardDrag = 18f;
    public float settledFloorDrag = 35f;
    public float sleepSpeed = 0.12f;
    public float floorSleepHeight = 0.11964f;
    public float settledUpwardSpeedLimit = 0.011472f;
    public float settledSurfaceHeight = 0.03982f;
    public float surfaceFlattenStrength = 22.984f;
    public float spreadLimitRadiusMultiplier = 1.08f;
    public float spreadLimitStrength = 18f;
    [Header("Height Profile")]
    [Range(0f, 1f)] public float edgeHeightDrop = 0.65f;
    [Range(0f, 1f)] public float edgeHeightStartNormalized = 0.45f;
    [Range(0.5f, 4f)] public float edgeHeightExponent = 1.6f;

    [Header("Edge Fill Mask")]
    public bool useFrozenProxyRenderer = true;
    public float frozenProxyRadiusScale = 1.05f;
    public float frozenProxyHeightOffset = 0.015f;
    [Range(0f, 1f)] public float frozenProxyOpacity = 0.42f;

    [Header("Freeze")]
    public bool autoFreezeSimulation = true;
    public float freezeAfterSeconds = 2f;

    public float GetRandomSizeMultiplier()
    {
        float min = Mathf.Min(sizeMultiplierRange.x, sizeMultiplierRange.y);
        float max = Mathf.Max(sizeMultiplierRange.x, sizeMultiplierRange.y);
        return Random.Range(min, max);
    }

    void OnValidate()
    {
        particleCount = Mathf.Max(1, particleCount);
        puddleRadius = Mathf.Max(0.02f, puddleRadius);
        puddleDepth = Mathf.Max(0.005f, puddleDepth);
        particleRenderSize = Mathf.Max(0.001f, particleRenderSize);
        puddleSpawnJitter = Mathf.Max(0f, puddleSpawnJitter);
        floorDragHeight = Mathf.Max(0f, floorDragHeight);
        settleAfterSeconds = Mathf.Max(0f, settleAfterSeconds);
        settleBlendSeconds = Mathf.Max(0f, settleBlendSeconds);
        frozenProxyRadiusScale = Mathf.Max(0.1f, frozenProxyRadiusScale);
        freezeAfterSeconds = Mathf.Max(0f, freezeAfterSeconds);
    }
}
