using UnityEngine;
using System.Collections.Generic;

public struct LiquidDebugFootprint
{
    public string label;
    public Color debugColor;
    public Vector3 center;
    public float radiusX;
    public float radiusZ;
    public float rotationDegrees;
}

[DisallowMultipleComponent]
[RequireComponent(typeof(Solver))]
public class LiquidInstanceController : MonoBehaviour
{
    private static readonly List<LiquidInstanceController> activeInstances = new List<LiquidInstanceController>();

    public static IReadOnlyList<LiquidInstanceController> ActiveInstances => activeInstances;

    public LiquidPreset preset;
    public bool applyOnAwake = true;
    public bool applyInEditMode = true;
    public bool respawnOnApply = true;
    public bool useTransformPositionAsSpawnCenter = true;
    public float sizeMultiplier = 1f;

    private Solver solver;

    void Awake()
    {
        CacheSolver();

        if (applyOnAwake) {
            ApplyConfiguredPreset(respawnOnApply);
        }
    }

    void Reset()
    {
        CacheSolver();
    }

    void OnEnable()
    {
        if (!activeInstances.Contains(this)) {
            activeInstances.Add(this);
        }
    }

    void OnDisable()
    {
        activeInstances.Remove(this);
    }

    void OnValidate()
    {
        if (Application.isPlaying || !applyInEditMode) {
            return;
        }

        CacheSolver();
        ApplyConfiguredPreset(false);
    }

    [ContextMenu("Apply Preset")]
    public void ApplyConfiguredPreset()
    {
        ApplyConfiguredPreset(respawnOnApply);
    }

    public void ApplyConfiguredPreset(bool respawn)
    {
        if (preset == null) {
            return;
        }

        CacheSolver();

        if (solver == null) {
            return;
        }

        ApplyPresetToSolver(preset, Mathf.Max(0.01f, sizeMultiplier));

        if (respawn && Application.isPlaying && solver.IsInitialized()) {
            solver.RespawnPuddle();
        }
    }

    public void Configure(LiquidPreset liquidPreset, float nextSizeMultiplier, bool respawn = true)
    {
        preset = liquidPreset;
        sizeMultiplier = nextSizeMultiplier;
        ApplyConfiguredPreset(respawn);
    }

    [ContextMenu("Respawn Puddle")]
    public void Respawn()
    {
        CacheSolver();

        if (solver == null || !Application.isPlaying || !solver.IsInitialized()) {
            return;
        }

        solver.RespawnPuddle();
    }

    void CacheSolver()
    {
        if (solver == null) {
            solver = GetComponent<Solver>();
        }
    }

    void ApplyPresetToSolver(LiquidPreset liquidPreset, float appliedSizeMultiplier)
    {
        float scaledRadius = liquidPreset.puddleRadius * appliedSizeMultiplier;
        float scaledDepth = liquidPreset.puddleDepth * Mathf.Lerp(0.9f, 1.15f, Mathf.InverseLerp(0.5f, 1.5f, appliedSizeMultiplier));

        solver.usePuddlePreset = true;
        solver.useTransformAsPuddleCenter = useTransformPositionAsSpawnCenter;

        if (useTransformPositionAsSpawnCenter) {
            solver.puddleCenter = transform.position;
        }

        if (!solver.IsInitialized()) {
            solver.numParticles = liquidPreset.particleCount;
        }
        else if (solver.numParticles != liquidPreset.particleCount) {
            Debug.LogWarning($"{name}: particleCount changes require a freshly spawned Solver instance. Keeping the existing runtime buffer size.");
        }

        solver.puddleRadius = scaledRadius;
        solver.puddleDepth = scaledDepth;
        solver.particleRenderSize = liquidPreset.particleRenderSize;
        solver.puddleSpawnJitter = liquidPreset.puddleSpawnJitter * appliedSizeMultiplier;
        solver.puddleEdgeIrregularity = liquidPreset.puddleEdgeIrregularity;
        solver.puddleEllipticity = liquidPreset.puddleEllipticity;

        solver.floorFriction = liquidPreset.floorFriction;
        solver.viscosity = liquidPreset.viscosity;
        solver.floorDrag = liquidPreset.floorDrag;
        solver.floorDragHeight = liquidPreset.floorDragHeight;
        solver.cohesionStrength = liquidPreset.cohesionStrength;
        solver.maxParticleSpeed = liquidPreset.maxParticleSpeed;
        solver.settleAfterSeconds = liquidPreset.settleAfterSeconds;
        solver.settleBlendSeconds = liquidPreset.settleBlendSeconds;
        solver.settledPressureScale = liquidPreset.settledPressureScale;
        solver.settledVelocityDrag = liquidPreset.settledVelocityDrag;
        solver.radialOutwardDrag = liquidPreset.radialOutwardDrag;
        solver.settledFloorDrag = liquidPreset.settledFloorDrag;
        solver.sleepSpeed = liquidPreset.sleepSpeed;
        solver.floorSleepHeight = liquidPreset.floorSleepHeight;
        solver.settledUpwardSpeedLimit = liquidPreset.settledUpwardSpeedLimit;
        solver.settledSurfaceHeight = liquidPreset.settledSurfaceHeight;
        solver.surfaceFlattenStrength = liquidPreset.surfaceFlattenStrength;
        solver.spreadLimitRadius = scaledRadius * liquidPreset.spreadLimitRadiusMultiplier;
        solver.spreadLimitStrength = liquidPreset.spreadLimitStrength;
        solver.edgeHeightDrop = liquidPreset.edgeHeightDrop;
        solver.edgeHeightStartNormalized = liquidPreset.edgeHeightStartNormalized;
        solver.edgeHeightExponent = liquidPreset.edgeHeightExponent;

        solver.useFrozenProxyRenderer = liquidPreset.useFrozenProxyRenderer;
        solver.frozenProxyRadiusScale = liquidPreset.frozenProxyRadiusScale;
        solver.frozenProxyHeightOffset = liquidPreset.frozenProxyHeightOffset;
        solver.frozenProxyOpacity = liquidPreset.frozenProxyOpacity;
        solver.autoFreezeSimulation = liquidPreset.autoFreezeSimulation;
        solver.freezeAfterSeconds = liquidPreset.freezeAfterSeconds;

        Vector3 bounds = new Vector3(
            Mathf.Max(0.3f, scaledRadius * 1.35f),
            Mathf.Max(0.25f, scaledRadius * 0.8f),
            Mathf.Max(0.3f, scaledRadius * 1.35f)
        );

        solver.minBounds = -bounds;
        solver.maxBounds = bounds;
        solver.primaryColor = liquidPreset.primaryColor;
        solver.secondaryColor = liquidPreset.secondaryColor;

        if (liquidPreset.renderMaterial != null) {
            solver.SetRenderMaterialTemplate(liquidPreset.renderMaterial);
        }
        else {
            solver.RefreshRenderMaterialBindings();
        }
    }

    public bool TryGetDebugFootprint(out LiquidDebugFootprint footprint)
    {
        CacheSolver();

        footprint = default;

        if (preset == null || solver == null) {
            return false;
        }

        Vector3 center = solver.useTransformAsPuddleCenter ? transform.position : solver.puddleCenter;
        float centerHash = Mathf.Abs(Mathf.Sin(Vector3.Dot(center, new Vector3(12.9898f, 78.233f, 37.719f))) * 43758.5453f);
        float rotationDegrees = Mathf.Repeat(centerHash * 4.7123f, Mathf.PI * 2f) * Mathf.Rad2Deg;
        float ellipticity = Mathf.Clamp(solver.puddleEllipticity, 0f, 0.75f);
        float radius = Mathf.Max(0.02f, solver.puddleRadius);
        float radiusScale = solver.useFrozenProxyRenderer ? solver.frozenProxyRadiusScale : 1f;

        footprint = new LiquidDebugFootprint {
            label = string.IsNullOrWhiteSpace(preset.displayName) ? preset.name : preset.displayName,
            debugColor = solver.primaryColor,
            center = new Vector3(center.x, solver.floorY, center.z),
            radiusX = radius * (1f + ellipticity) * radiusScale,
            radiusZ = radius * Mathf.Max(0.6f, 1f - ellipticity * 0.75f) * radiusScale,
            rotationDegrees = rotationDegrees
        };

        return true;
    }
}
