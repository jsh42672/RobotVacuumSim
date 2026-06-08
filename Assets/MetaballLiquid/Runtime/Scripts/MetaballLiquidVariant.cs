using System;
using UnityEngine;
using Random = System.Random;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MCBlob))]
[RequireComponent(typeof(MeshRenderer))]
public class MetaballLiquidVariant : MonoBehaviour
{
    public enum ShapePreset
    {
        SingleBlob,
        CompactPuddle,
        LongStreak,
        BranchingPuddle,
        SplitDrops,
        DensePuddle,
        RandomOvalPuddle,
        SurfaceTensionPuddle,
        RandomImpactSplat,
        SixSmallImpactSplats
    }

    public enum LiquidMaterialPreset
    {
        ClearWater,
        Cola
    }

    [Header("Shape")]
    [SerializeField] private ShapePreset shapePreset = ShapePreset.BranchingPuddle;
    [SerializeField] private int seed = 1207;
    [SerializeField, Range(1, 36)] private int sourceCount = 8;
    [SerializeField, Range(0.02f, 0.12f)] private float sourceRadius = 0.055f;
    [SerializeField, Range(0f, 0.45f)] private float radiusJitter = 0.16f;
    [SerializeField] private Vector2 localFootprint = new(0.72f, 0.42f);

    [Header("Drop Size")]
    [SerializeField] private bool configureDropController = true;
    [SerializeField] private Vector2 settledWorldSize = new(4.8f, 3.8f);
    [SerializeField, Range(0.03f, 0.45f)] private float settledThickness = 0.075f;
    [SerializeField, Min(0.5f)] private float startHeight = 2.1f;

    [Header("Material")]
    [SerializeField] private LiquidMaterialPreset materialPreset = LiquidMaterialPreset.ClearWater;
    [SerializeField] private bool applyMaterialOnEnable = true;
    [SerializeField] private bool generateOnPlay = false;

    // ── Cola 색상 / 외형 직접 조정 (materialPreset = Cola 일 때 적용) ──
    [Header("Cola Override")]
    [ColorUsage(false, false)]
    [SerializeField] private Color colaWaterColor       = new Color(0.12f, 0.04f, 0.01f);  // 바디 깊은색
    [ColorUsage(false, false)]
    [SerializeField] private Color colaShallowTint      = new Color(0.38f, 0.14f, 0.03f);  // 엣지/얕은 색
    [SerializeField, Range(0f,   1f  )] private float colaBodyAlpha          = 0.42f;  // 불투명도
    [SerializeField, Range(0f,   1f  )] private float colaFresnelMin         = 0.45f;  // 엣지 반사 시작
    [SerializeField, Range(0f,   1f  )] private float colaFresnelMax         = 0.88f;  // 엣지 반사 최대
    [SerializeField, Range(1f,   8f  )] private float colaFresnelPower       = 2.4f;   // 엣지 반사 폭
    [SerializeField, Range(0f,   1f  )] private float colaSmoothness         = 0.94f;  // 광택
    [SerializeField, Range(0f,  20f  )] private float colaSpecularStrength   = 4.8f;   // 스페큘러 강도
    [SerializeField, Range(0f,   2f  )] private float colaReflectionStr      = 0.6f;   // 반사 강도
    [SerializeField, Range(0f,   0.3f)] private float colaRefractionStr      = 0.02f;  // 굴절 강도
    [SerializeField, Range(0f,   1f  )] private float colaAbsorptionStrength = 0.5f;   // 빛 흡수
    [SerializeField, Range(0f,   1f  )] private float colaContactAlpha       = 0.70f;  // 바닥 접촉 알파
    [SerializeField, Range(0f,   1f  )] private float colaContactDarkening   = 0.70f;  // 바닥 접촉 어두움

    // MetaballCheapWater_URP 셰이더 실제 프로퍼티명과 일치
    private static readonly int WaterColorId             = Shader.PropertyToID("_WaterColor");
    private static readonly int ShallowBodyTintId        = Shader.PropertyToID("_ShallowBodyTint");
    private static readonly int SmoothnessId             = Shader.PropertyToID("_Smoothness");
    private static readonly int SpecularStrengthId       = Shader.PropertyToID("_SpecularStrength");
    private static readonly int FresnelPowerId           = Shader.PropertyToID("_FresnelPower");
    private static readonly int FresnelMinId             = Shader.PropertyToID("_FresnelMin");
    private static readonly int FresnelMaxId             = Shader.PropertyToID("_FresnelMax");
    private static readonly int RefractionStrId          = Shader.PropertyToID("_RefractionStr");
    private static readonly int RefractionLensStrengthId = Shader.PropertyToID("_RefractionLensStrength");
    private static readonly int ReflectionStrId          = Shader.PropertyToID("_ReflectionStr");
    private static readonly int BodyAlphaId              = Shader.PropertyToID("_BodyAlpha");
    private static readonly int AbsorptionStrengthId     = Shader.PropertyToID("_AbsorptionStrength");
    private static readonly int ContactAlphaId           = Shader.PropertyToID("_ContactAlpha");
    private static readonly int ContactDarkeningId       = Shader.PropertyToID("_ContactDarkening");
    private static readonly int NormalNoiseStrId         = Shader.PropertyToID("_NormalNoiseStr");
    private static readonly int MicroRippleStrId         = Shader.PropertyToID("_MicroRippleStr");
    // 색상 가시성을 결정하는 추가 프로퍼티
    // 기본 material(Metaball_CheapWater.mat)에서 모두 0으로 설정되어 있어
    // PropertyBlock에서 명시적으로 덮어쓰지 않으면 색이 보이지 않음
    private static readonly int TintStrengthId           = Shader.PropertyToID("_TintStrength");
    private static readonly int BodyTintStrengthId       = Shader.PropertyToID("_BodyTintStrength");
    private static readonly int BodyColorOverlayId       = Shader.PropertyToID("_BodyColorOverlay");
    private static readonly int ShallowBodyPresenceId    = Shader.PropertyToID("_ShallowBodyPresence");

    private MaterialPropertyBlock propertyBlock;

    private void OnEnable()
    {
        if (generateOnPlay && Application.isPlaying)
        {
            GenerateVariantNow();
            return;
        }

        if (applyMaterialOnEnable)
        {
            ApplyMaterialPreset();
        }

        // 씬에 추가될 때 LightingManager의 현재 조명 상태를 즉시 반영
        var lm = UnityEngine.Object.FindAnyObjectByType<LightingManager>();
        if (lm != null && TryGetComponent(out MeshRenderer mr))
            lm.RefreshSingleLiquidObject(mr);
    }

    private void OnValidate()
    {
        sourceCount = Mathf.Clamp(sourceCount, 1, 36);
        sourceRadius = Mathf.Clamp(sourceRadius, 0.02f, 0.12f);
        radiusJitter = Mathf.Clamp01(radiusJitter);
        localFootprint.x = Mathf.Clamp(localFootprint.x, 0.12f, 0.92f);
        localFootprint.y = Mathf.Clamp(localFootprint.y, 0.12f, 0.92f);
        settledWorldSize.x = Mathf.Max(0.5f, settledWorldSize.x);
        settledWorldSize.y = Mathf.Max(0.5f, settledWorldSize.y);
        settledThickness = Mathf.Clamp(settledThickness, 0.03f, 0.45f);
        startHeight = Mathf.Max(0.5f, startHeight);

        if (!Application.isPlaying)
        {
            GenerateSources();
            ApplyDropSize(false);
            RefreshSurface();
            if (applyMaterialOnEnable)
            {
                ApplyMaterialPreset();
            }
        }
    }

    [ContextMenu("Generate Variant Now")]
    public void GenerateVariantNow()
    {
        GenerateSources();
        ApplyDropSize();
        ApplyMaterialPreset();
        RefreshSurface();
    }

    [ContextMenu("Randomize Seed And Generate")]
    public void RandomizeSeedAndGenerate()
    {
        seed = UnityEngine.Random.Range(1, int.MaxValue);
        GenerateVariantNow();
    }

    public void ConfigureVariant(
        ShapePreset newShapePreset,
        LiquidMaterialPreset newMaterialPreset,
        int newSeed,
        int newSourceCount,
        Vector2 newLocalFootprint,
        float newSourceRadius,
        Vector2 newSettledWorldSize,
        float newSettledThickness,
        float newRadiusJitter = -1f)   // -1 = keep existing value
    {
        shapePreset = newShapePreset;
        materialPreset = newMaterialPreset;
        seed = newSeed;
        sourceCount = Mathf.Clamp(newSourceCount, 1, 36);
        localFootprint = newLocalFootprint;
        sourceRadius = newSourceRadius;
        if (newRadiusJitter >= 0f)
            radiusJitter = Mathf.Clamp01(newRadiusJitter);
        settledWorldSize = newSettledWorldSize;
        settledThickness = newSettledThickness;
        GenerateVariantNow();
    }

    public void ConfigureShapeOnly(
        ShapePreset newShapePreset,
        int newSeed,
        int newSourceCount,
        Vector2 newLocalFootprint,
        float newSourceRadius,
        Vector2 newSettledWorldSize,
        float newSettledThickness,
        bool resetDropTransform = true)
    {
        shapePreset = newShapePreset;
        seed = newSeed;
        sourceCount = Mathf.Clamp(newSourceCount, 1, 36);
        localFootprint = newLocalFootprint;
        sourceRadius = newSourceRadius;
        settledWorldSize = newSettledWorldSize;
        settledThickness = newSettledThickness;

        GenerateSources();
        ApplyDropSize(resetDropTransform);
        RefreshSurface();
    }

    private void GenerateSources()
    {
        int effectiveSourceCount = shapePreset == ShapePreset.SingleBlob ? 1 : sourceCount;
        SphereCollider[] sources = EnsureSourceCount(effectiveSourceCount);
        Random random = new(seed);

        for (int i = 0; i < sources.Length; i++)
        {
            Vector3 localPosition = shapePreset switch
            {
                ShapePreset.SingleBlob => Vector3.zero,
                ShapePreset.CompactPuddle => CompactPuddlePosition(i, sources.Length, random),
                ShapePreset.LongStreak => LongStreakPosition(i, sources.Length, random),
                ShapePreset.BranchingPuddle => BranchingPuddlePosition(i, sources.Length, random),
                ShapePreset.SplitDrops => SplitDropsPosition(i, sources.Length, random),
                ShapePreset.DensePuddle => DensePuddlePosition(i, sources.Length, random),
                ShapePreset.RandomOvalPuddle => RandomOvalPuddlePosition(i, sources.Length, random),
                ShapePreset.SurfaceTensionPuddle => SurfaceTensionPuddlePosition(i, sources.Length, random),
                ShapePreset.RandomImpactSplat => RandomImpactSplatPosition(i, sources.Length, random),
                ShapePreset.SixSmallImpactSplats => SixSmallImpactSplatsPosition(i, sources.Length, random),
                _ => CompactPuddlePosition(i, sources.Length, random)
            };

            float jitter = shapePreset switch
            {
                ShapePreset.RandomOvalPuddle => RandomOvalRadiusMultiplier(i, sources.Length, random),
                ShapePreset.SurfaceTensionPuddle => SurfaceTensionPuddleRadiusMultiplier(i, sources.Length, random),
                ShapePreset.RandomImpactSplat => RandomImpactSplatRadiusMultiplier(i, sources.Length, random),
                ShapePreset.SixSmallImpactSplats => SixSmallImpactSplatsRadiusMultiplier(i, sources.Length, random),
                _ => Mathf.Lerp(1f - radiusJitter, 1f + radiusJitter, Next01(random))
            };
            sources[i].transform.localPosition = localPosition;
            sources[i].transform.localRotation = Quaternion.identity;
            sources[i].transform.localScale = Vector3.one;
            sources[i].radius = Mathf.Clamp(sourceRadius * jitter, 0.018f, 0.13f);
            sources[i].enabled = false;

            if (sources[i].TryGetComponent(out BoxCollider box))
            {
                box.size = Vector3.one * (sources[i].radius * 1.65f);
                box.enabled = false;
            }
        }
    }

    private SphereCollider[] EnsureSourceCount(int count)
    {
        SphereCollider[] existing = GetDirectSourceColliders();
        for (int i = existing.Length; i < count; i++)
        {
            GameObject source = new($"Source {i + 1:00}", typeof(SphereCollider), typeof(BoxCollider));
            source.transform.SetParent(transform, false);
        }

        existing = GetDirectSourceColliders();
        for (int i = existing.Length - 1; i >= count; i--)
        {
            DestroySmart(existing[i].gameObject);
        }

        existing = GetDirectSourceColliders();
        Array.Sort(existing, (a, b) => string.CompareOrdinal(a.name, b.name));
        for (int i = 0; i < existing.Length; i++)
        {
            existing[i].name = $"Source {i + 1:00}";
        }

        return existing;
    }

    private SphereCollider[] GetDirectSourceColliders()
    {
        SphereCollider[] allSources = GetComponentsInChildren<SphereCollider>(true);
        int directCount = 0;
        for (int i = 0; i < allSources.Length; i++)
        {
            if (allSources[i].transform.parent == transform)
            {
                directCount++;
            }
        }

        SphereCollider[] directSources = new SphereCollider[directCount];
        int write = 0;
        for (int i = 0; i < allSources.Length; i++)
        {
            if (allSources[i].transform.parent == transform)
            {
                directSources[write++] = allSources[i];
            }
        }

        return directSources;
    }

    private Vector3 CompactPuddlePosition(int index, int count, Random random)
    {
        float t = (index + 0.5f) / count;
        float angle = index * 2.3999631f + NextSigned(random) * 0.25f;
        float radius = Mathf.Sqrt(t) * (0.72f + NextSigned(random) * 0.16f);
        return EllipsePoint(angle, radius);
    }

    private Vector3 LongStreakPosition(int index, int count, Random random)
    {
        float u = count <= 1 ? 0f : (index / (count - 1f)) - 0.5f;
        float bend = Mathf.Sin((u + 0.5f) * Mathf.PI * 1.35f + seed * 0.031f) * 0.13f;
        float side = NextSigned(random) * (0.16f + 0.22f * (1f - Mathf.Abs(u) * 2f));
        float x = u * localFootprint.x;
        float z = (bend + side) * localFootprint.y;
        return ClampToMetaballDomain(new Vector3(x, 0f, z));
    }

    private Vector3 BranchingPuddlePosition(int index, int count, Random random)
    {
        int mainCount = Mathf.Clamp(Mathf.RoundToInt(count * 0.62f), 1, count);
        if (index < mainCount)
        {
            float u = mainCount <= 1 ? 0f : (index / (mainCount - 1f)) - 0.5f;
            float bend = Mathf.Sin((u + 0.5f) * Mathf.PI * 1.7f) * 0.16f;
            return ClampToMetaballDomain(new Vector3(
                u * localFootprint.x,
                0f,
                (bend + NextSigned(random) * 0.11f) * localFootprint.y));
        }

        float branchIndex = index - mainCount;
        float branchCount = Mathf.Max(1, count - mainCount);
        float branchSide = branchIndex % 2f < 1f ? -1f : 1f;
        float branchT = (branchIndex + 1f) / (branchCount + 1f);
        float branchAngle = Mathf.Lerp(0.35f, 0.82f, branchT) * Mathf.PI * branchSide;
        float branchRadius = Mathf.Lerp(0.18f, 0.52f, branchT) + NextSigned(random) * 0.06f;
        return EllipsePoint(branchAngle, branchRadius);
    }

    private Vector3 SplitDropsPosition(int index, int count, Random random)
    {
        int satelliteStart = Mathf.Clamp(Mathf.RoundToInt(count * 0.72f), 1, count);
        if (index < satelliteStart)
        {
            float angle = index * 2.3999631f + 0.4f;
            float radius = Mathf.Sqrt((index + 0.5f) / satelliteStart) * 0.56f;
            Vector3 center = new(-localFootprint.x * 0.14f, 0f, 0f);
            return ClampToMetaballDomain(center + EllipsePoint(angle, radius));
        }

        float t = (index - satelliteStart + 0.5f) / Mathf.Max(1f, count - satelliteStart);
        float angleOffset = NextSigned(random) * 0.34f;
        Vector3 satelliteCenter = new(localFootprint.x * 0.43f, 0f, localFootprint.y * 0.28f);
        return ClampToMetaballDomain(satelliteCenter + EllipsePoint(t * Mathf.PI * 2f + angleOffset, 0.22f));
    }

    private Vector3 DensePuddlePosition(int index, int count, Random random)
    {
        float group = index / Mathf.Max(1f, count - 1f);
        float angle = group * Mathf.PI * 2f + NextSigned(random) * 0.6f;
        float radius = Mathf.Lerp(0.08f, 0.62f, Mathf.Sqrt(Next01(random)));
        Vector3 offset = new(
            Mathf.Sin(group * Mathf.PI * 2f) * localFootprint.x * 0.12f,
            0f,
            Mathf.Cos(group * Mathf.PI * 1.5f) * localFootprint.y * 0.08f);
        return ClampToMetaballDomain(offset + EllipsePoint(angle, radius));
    }

    private Vector3 RandomOvalPuddlePosition(int index, int count, Random random)
    {
        if (index == 0)
        {
            return Vector3.zero;
        }

        int coreCount = Mathf.Clamp(Mathf.RoundToInt(count * 0.42f), 2, count);
        float goldenAngle = 2.3999631f;
        if (index < coreCount)
        {
            float t = (index + 0.25f) / Mathf.Max(1f, coreCount);
            float coreAngle = index * goldenAngle + seed * 0.019f + NextSigned(random) * 0.36f;
            float coreRadius = Mathf.Sqrt(t) * (0.50f + NextSigned(random) * 0.16f);
            Vector3 corePosition = EllipsePoint(coreAngle, coreRadius);
            corePosition.x += NextSigned(random) * localFootprint.x * 0.05f;
            corePosition.z += NextSigned(random) * localFootprint.y * 0.05f;
            return ClampToMetaballDomain(corePosition);
        }

        float rimIndex = index - coreCount;
        float rimCount = Mathf.Max(1f, count - coreCount);
        float angleStep = (rimIndex / rimCount) * Mathf.PI * 2f;
        float rimAngle = angleStep + seed * 0.013f + NextSigned(random) * 0.32f;
        float lobe = 1f
            + Mathf.Sin(rimAngle * 3.0f + seed * 0.07f) * 0.20f
            + Mathf.Sin(rimAngle * 5.0f + seed * 0.031f) * 0.13f
            + Mathf.Sin(rimAngle * 7.0f + seed * 0.011f) * 0.06f
            + NextSigned(random) * 0.17f;
        if (((index + seed) % 7) == 0)
        {
            lobe += 0.20f;
        }
        if (((index + seed) % 5) == 0)
        {
            lobe -= 0.14f;
        }

        float rimRadius = Mathf.Clamp(0.80f * lobe, 0.54f, 1.12f);
        Vector3 position = EllipsePoint(rimAngle, rimRadius);
        float tangentJitter = NextSigned(random) * 0.08f;
        float normalJitter = NextSigned(random) * 0.05f;
        position.x += Mathf.Cos(rimAngle + Mathf.PI * 0.5f) * localFootprint.x * tangentJitter;
        position.z += Mathf.Sin(rimAngle + Mathf.PI * 0.5f) * localFootprint.y * tangentJitter;
        position.x += Mathf.Cos(rimAngle) * localFootprint.x * normalJitter;
        position.z += Mathf.Sin(rimAngle) * localFootprint.y * normalJitter;
        return ClampToMetaballDomain(position);
    }

    private float RandomOvalRadiusMultiplier(int index, int count, Random random)
    {
        if (index == 0)
        {
            return 1.15f;
        }

        int coreCount = Mathf.Clamp(Mathf.RoundToInt(count * 0.42f), 2, count);
        if (index < coreCount)
        {
            return Mathf.Lerp(0.78f, 1.08f, Next01(random));
        }

        float rimMultiplier = Mathf.Lerp(0.70f, 1.52f, Next01(random));
        if (((index + seed) % 7) == 0)
        {
            rimMultiplier += 0.24f;
        }

        if (((index + seed) % 5) == 0)
        {
            rimMultiplier -= 0.22f;
        }

        return Mathf.Clamp(rimMultiplier, 0.62f, 1.68f);
    }

    private Vector3 SurfaceTensionPuddlePosition(int index, int count, Random random)
    {
        if (index == 0)
        {
            return new Vector3(0f, -0.026f, 0f);
        }

        int coreCount = Mathf.Clamp(Mathf.RoundToInt(count * 0.38f), 3, count);
        float goldenAngle = 2.3999631f;
        if (index < coreCount)
        {
            float t = (index + 0.35f) / Mathf.Max(1f, coreCount);
            float angle = index * goldenAngle + seed * 0.017f + NextSigned(random) * 0.45f;
            float radius = Mathf.Sqrt(t) * Mathf.Lerp(0.18f, 0.58f, Next01(random));
            Vector3 position = EllipsePoint(angle, radius);
            position.y = Mathf.Lerp(-0.026f, -0.010f, t) + NextSigned(random) * 0.006f;
            return ClampToMetaballDomain(position);
        }

        int rimIndex = index - coreCount;
        int rimCount = Mathf.Max(1, count - coreCount);
        float rimT = rimIndex / Mathf.Max(1f, rimCount);
        float rimAngle = rimT * Mathf.PI * 2f
            + seed * 0.021f
            + Mathf.Sin(rimT * Mathf.PI * 6f + seed * 0.03f) * 0.12f
            + NextSigned(random) * 0.28f;
        float lobe = 1f
            + Mathf.Sin(rimAngle * 2.0f + seed * 0.051f) * 0.18f
            + Mathf.Sin(rimAngle * 4.0f + seed * 0.019f) * 0.26f
            + Mathf.Sin(rimAngle * 7.0f + seed * 0.007f) * 0.08f
            + NextSigned(random) * 0.16f;

        if (((index + seed) % 6) == 0)
        {
            lobe += 0.22f;
        }
        else if (((index + seed) % 5) == 0)
        {
            lobe -= 0.18f;
        }

        float rimRadius = Mathf.Clamp(0.92f * lobe, 0.60f, 1.18f);
        Vector3 rimPosition = EllipsePoint(rimAngle, rimRadius);
        float tangentJitter = NextSigned(random) * 0.075f;
        rimPosition.x += Mathf.Cos(rimAngle + Mathf.PI * 0.5f) * localFootprint.x * tangentJitter;
        rimPosition.z += Mathf.Sin(rimAngle + Mathf.PI * 0.5f) * localFootprint.y * tangentJitter;

        // Raise the rim sources while the center stays low. After the object is flattened,
        // this creates the rounded meniscus bead that reads as surface tension.
        float beadPulse = ((index + seed) % 4) == 0 ? 1f : 0f;
        rimPosition.y = Mathf.Lerp(0.012f, 0.046f, Next01(random)) + beadPulse * 0.010f;
        return ClampToMetaballDomain(rimPosition);
    }

    private float SurfaceTensionPuddleRadiusMultiplier(int index, int count, Random random)
    {
        if (index == 0)
        {
            return 1.18f;
        }

        int coreCount = Mathf.Clamp(Mathf.RoundToInt(count * 0.38f), 3, count);
        if (index < coreCount)
        {
            return Mathf.Lerp(0.82f, 1.12f, Next01(random));
        }

        float rimT = (index - coreCount) / Mathf.Max(1f, count - coreCount - 1f);
        float baseSize = Mathf.Lerp(1.26f, 0.76f, rimT);
        float bead = ((index + seed) % 4) == 0 ? 0.22f : 0f;
        float notch = ((index + seed) % 7) == 0 ? -0.18f : 0f;
        float scatter = Mathf.Lerp(-0.18f, 0.24f, Next01(random));
        return Mathf.Clamp(baseSize + bead + notch + scatter, 0.58f, 1.52f);
    }

    private Vector3 RandomImpactSplatPosition(int index, int count, Random random)
    {
        if (index == 0)
        {
            return new Vector3(
                NextSigned(random) * localFootprint.x * 0.035f,
                0f,
                NextSigned(random) * localFootprint.y * 0.035f);
        }

        Random clusterRandom = new(seed * 37 + 1301);
        Vector3[] clusterCenters =
        {
            Vector3.zero,
            new Vector3(NextSigned(clusterRandom) * localFootprint.x * 0.15f, 0f, NextSigned(clusterRandom) * localFootprint.y * 0.14f),
            new Vector3(-localFootprint.x * (0.22f + Next01(clusterRandom) * 0.11f), 0f, localFootprint.y * NextSigned(clusterRandom) * 0.18f),
            new Vector3(localFootprint.x * (0.18f + Next01(clusterRandom) * 0.16f), 0f, localFootprint.y * NextSigned(clusterRandom) * 0.22f),
            new Vector3(NextSigned(clusterRandom) * localFootprint.x * 0.34f, 0f, localFootprint.y * (0.22f + Next01(clusterRandom) * 0.15f)),
            new Vector3(NextSigned(clusterRandom) * localFootprint.x * 0.38f, 0f, -localFootprint.y * (0.18f + Next01(clusterRandom) * 0.18f))
        };

        float choice = Next01(random);
        int clusterIndex = choice < 0.42f ? 0
            : choice < 0.62f ? 1
            : choice < 0.76f ? 2
            : choice < 0.88f ? 3
            : choice < 0.94f ? 4
            : 5;

        float angle = Next01(random) * Mathf.PI * 2f;
        float spread = Mathf.Pow(Next01(random), 1.65f);
        float clusterScale = clusterIndex <= 1 ? 0.21f : 0.15f;
        Vector3 offset = new(
            Mathf.Cos(angle) * localFootprint.x * clusterScale * spread,
            0f,
            Mathf.Sin(angle) * localFootprint.y * clusterScale * spread);

        if (index > count * 0.72f)
        {
            float streakAngle = Mathf.Lerp(-0.55f, 0.55f, Next01(random)) + (Next01(random) > 0.5f ? Mathf.PI : 0f);
            offset += new Vector3(
                Mathf.Cos(streakAngle) * localFootprint.x * Mathf.Lerp(0.12f, 0.26f, Next01(random)),
                0f,
                Mathf.Sin(streakAngle) * localFootprint.y * Mathf.Lerp(0.05f, 0.18f, Next01(random)));
        }

        return ClampToMetaballDomain(clusterCenters[clusterIndex] + offset);
    }

    private float RandomImpactSplatRadiusMultiplier(int index, int count, Random random)
    {
        if (index == 0)
        {
            return 1.25f;
        }

        float edgeT = index / Mathf.Max(1f, count - 1f);
        float baseSize = Mathf.Lerp(1.16f, 0.64f, edgeT);
        float scatter = Mathf.Lerp(-0.24f, 0.30f, Next01(random));
        if (index > count * 0.76f)
        {
            scatter -= 0.12f;
        }

        return Mathf.Clamp(baseSize + scatter, 0.48f, 1.36f);
    }

    private Vector3 SixSmallImpactSplatsPosition(int index, int count, Random random)
    {
        const int clusterCount = 6;
        int clusterIndex = Mathf.Clamp((index * clusterCount) / Mathf.Max(1, count), 0, clusterCount - 1);
        int clusterStart = Mathf.FloorToInt(count * (clusterIndex / (float)clusterCount));
        int clusterEnd = Mathf.FloorToInt(count * ((clusterIndex + 1f) / clusterCount));
        int localIndex = index - clusterStart;
        int localCount = Mathf.Max(1, clusterEnd - clusterStart);
        Vector3 center = SixSmallImpactSplatCenter(clusterIndex);

        if (localIndex == 0)
        {
            return ClampToMetaballDomain(center + new Vector3(
                NextSigned(random) * localFootprint.x * 0.014f,
                0f,
                NextSigned(random) * localFootprint.y * 0.014f));
        }

        if (localIndex == 1)
        {
            float coreAngle = clusterIndex * 1.17f + seed * 0.009f;
            return ClampToMetaballDomain(center + new Vector3(
                Mathf.Cos(coreAngle) * localFootprint.x * 0.032f,
                0f,
                Mathf.Sin(coreAngle) * localFootprint.y * 0.026f));
        }

        int rimIndex = localIndex - 2;
        int rimCount = Mathf.Max(1, localCount - 2);
        float localT = rimIndex / Mathf.Max(1f, rimCount);
        float baseAngle = localT * Mathf.PI * 2f;
        float angle = baseAngle
            + seed * 0.011f
            + clusterIndex * 0.83f
            + NextSigned(random) * 0.52f;
        float lobe = 1f
            + Mathf.Sin(angle * 2.0f + clusterIndex * 0.9f) * 0.30f
            + Mathf.Sin(angle * 5.0f + seed * 0.017f) * 0.22f
            + NextSigned(random) * 0.25f;

        if (((rimIndex + clusterIndex) % 3) == 0)
        {
            lobe += 0.42f;
        }
        else if (((rimIndex + seed) % 4) == 0)
        {
            lobe -= 0.34f;
        }

        float radial = Mathf.Lerp(0.52f, 1.24f, Mathf.Pow(Next01(random), 0.48f));
        float clusterWide = localFootprint.x * Mathf.Lerp(0.045f, 0.075f, ((clusterIndex * 19 + seed) % 11) / 10f);
        float clusterDeep = localFootprint.y * Mathf.Lerp(0.040f, 0.070f, ((clusterIndex * 13 + seed) % 9) / 8f);
        Vector3 offset = new(
            Mathf.Cos(angle) * clusterWide * radial * lobe,
            0f,
            Mathf.Sin(angle) * clusterDeep * radial * lobe);

        if (localIndex >= localCount - 3)
        {
            float tailAngle = angle + NextSigned(random) * 0.35f;
            offset += new Vector3(
                Mathf.Cos(tailAngle) * clusterWide * Mathf.Lerp(0.12f, 0.26f, Next01(random)),
                0f,
                Mathf.Sin(tailAngle) * clusterDeep * Mathf.Lerp(0.10f, 0.22f, Next01(random)));
        }

        return ClampToMetaballDomain(center + offset);
    }

    private Vector3 SixSmallImpactSplatCenter(int clusterIndex)
    {
        Vector2[] centers =
        {
            new(-0.62f, 0.36f),
            new(-0.02f, 0.38f),
            new(0.62f, 0.30f),
            new(-0.52f, -0.32f),
            new(0.10f, -0.28f),
            new(0.64f, -0.38f)
        };

        Vector2 center = centers[Mathf.Clamp(clusterIndex, 0, centers.Length - 1)];
        return ClampToMetaballDomain(new Vector3(
            center.x * localFootprint.x,
            0f,
            center.y * localFootprint.y));
    }

    private float SixSmallImpactSplatsRadiusMultiplier(int index, int count, Random random)
    {
        const int clusterCount = 6;
        int clusterIndex = Mathf.Clamp((index * clusterCount) / Mathf.Max(1, count), 0, clusterCount - 1);
        int clusterStart = Mathf.FloorToInt(count * (clusterIndex / (float)clusterCount));
        int clusterEnd = Mathf.FloorToInt(count * ((clusterIndex + 1f) / clusterCount));
        int localIndex = index - clusterStart;
        int localCount = Mathf.Max(1, clusterEnd - clusterStart);

        if (localIndex == 0)
        {
            return Mathf.Lerp(1.08f, 1.22f, (clusterIndex % 3) * 0.5f);
        }

        if (localIndex == 1)
        {
            return Mathf.Lerp(0.92f, 1.12f, ((clusterIndex + seed) % 5) * 0.25f);
        }

        float edgeT = (localIndex - 2) / Mathf.Max(1f, localCount - 3f);
        float baseSize = Mathf.Lerp(1.18f, 0.48f, edgeT);
        float clusterScale = Mathf.Lerp(0.88f, 1.16f, ((clusterIndex * 7 + seed) % 10) / 9f);
        float scatter = Mathf.Lerp(-0.34f, 0.38f, Next01(random));
        if (((localIndex + clusterIndex) % 3) == 0)
        {
            scatter += 0.22f;
        }
        else if (((localIndex + seed) % 4) == 0)
        {
            scatter -= 0.24f;
        }

        if (localIndex >= localCount - 3)
        {
            scatter -= 0.14f;
        }

        return Mathf.Clamp((baseSize + scatter) * clusterScale, 0.34f, 1.42f);
    }

    private Vector3 EllipsePoint(float angle, float normalizedRadius)
    {
        float x = Mathf.Cos(angle) * localFootprint.x * 0.5f * normalizedRadius;
        float z = Mathf.Sin(angle) * localFootprint.y * 0.5f * normalizedRadius;
        return ClampToMetaballDomain(new Vector3(x, 0f, z));
    }

    private Vector3 ClampToMetaballDomain(Vector3 value)
    {
        float safeHalfExtent = GetSafeSourceHalfExtent();
        value.x = Mathf.Clamp(value.x, -safeHalfExtent, safeHalfExtent);
        value.y = Mathf.Clamp(value.y, -0.08f, 0.08f);
        value.z = Mathf.Clamp(value.z, -safeHalfExtent, safeHalfExtent);
        return value;
    }

    private float GetSafeSourceHalfExtent()
    {
        float radiusWithJitter = sourceRadius * (1f + radiusJitter);
        if (shapePreset == ShapePreset.RandomOvalPuddle)
        {
            radiusWithJitter = Mathf.Max(radiusWithJitter, sourceRadius * 1.52f);
        }
        else if (shapePreset == ShapePreset.SurfaceTensionPuddle)
        {
            radiusWithJitter = Mathf.Max(radiusWithJitter, sourceRadius * 1.56f);
        }
        else if (shapePreset == ShapePreset.RandomImpactSplat)
        {
            radiusWithJitter = Mathf.Max(radiusWithJitter, sourceRadius * 1.36f);
        }
        else if (shapePreset == ShapePreset.SixSmallImpactSplats)
        {
            radiusWithJitter = Mathf.Max(radiusWithJitter, sourceRadius * 1.28f);
            float expandedCountPressure = Mathf.InverseLerp(8f, 36f, sourceCount) * 0.025f;
            float expandedMargin = Mathf.Clamp(radiusWithJitter * 1.35f + expandedCountPressure, 0.04f, 0.07f);
            return 0.68f - expandedMargin;
        }

        float countPressure = Mathf.InverseLerp(8f, 36f, sourceCount) * 0.035f;
        float surfaceMargin = Mathf.Clamp(radiusWithJitter * 1.65f + countPressure, 0.07f, 0.15f);
        return 0.5f - surfaceMargin;
    }

    private void ApplyDropSize(bool resetDropTransform = true)
    {
        if (!configureDropController || !TryGetComponent(out MetaballDropController dropController))
        {
            return;
        }

        float laneX = transform.localPosition.x;
        float laneZ = transform.localPosition.z;
        float fallDiameter = Mathf.Max(1.25f, Mathf.Min(settledWorldSize.x, settledWorldSize.y) * 0.43f);
        float settledHeight = Mathf.Max(0.018f, settledThickness * 0.48f);
        float impactHeight = Mathf.Max(0.12f, settledHeight + 0.08f);
        Vector3 startPosition = new(laneX, startHeight, laneZ);
        Vector3 impactPosition = new(laneX, impactHeight, laneZ);
        Vector3 settledPosition = new(laneX, settledHeight, laneZ);
        Vector3 fallingStartScale = Vector3.one * fallDiameter;
        Vector3 fallingEndScale = new(fallDiameter * 0.78f, Mathf.Max(2.1f, fallDiameter * 1.85f), fallDiameter * 0.78f);
        Vector3 settledScale = new(settledWorldSize.x, settledThickness, settledWorldSize.y);

        dropController.Configure(
            startPosition,
            impactPosition,
            settledPosition,
            fallingStartScale,
            fallingEndScale,
            settledScale,
            settledScale,
            resetDropTransform);
    }

    /// <summary>런타임에서 매티리얼 프리셋을 변경하고 즉시 적용합니다.</summary>
    public void SetPreset(LiquidMaterialPreset preset)
    {
        materialPreset = preset;
        ApplyMaterialPreset();
    }

    /// <summary>현재 설정된 materialPreset을 반환합니다.</summary>
    public LiquidMaterialPreset GetPreset() => materialPreset;

    private void ApplyMaterialPreset()
    {
        if (!TryGetComponent(out MeshRenderer meshRenderer))
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(propertyBlock);

        switch (materialPreset)
        {
            case LiquidMaterialPreset.ClearWater:
                SetWaterProperties(
                    waterColor:            new Color(0.72f, 0.95f, 1.00f, 1f),
                    shallowTint:           new Color(0.85f, 0.97f, 1.00f, 1f),
                    fresnelMin:            0.012f,
                    fresnelMax:            0.39f,
                    fresnelPower:          3.4f,
                    smoothness:            0.995f,
                    specularStrength:      9f,
                    refractionStr:         0.105f,
                    refractionLensStr:     0.76f,
                    reflectionStr:         1.16f,
                    bodyAlpha:             0.026f,
                    absorptionStrength:    0f,
                    contactAlpha:          0.16f,
                    contactDarkening:      0.45f,
                    normalNoiseStr:        0.016f,
                    microRippleStr:        0.015f);
                break;
            case LiquidMaterialPreset.Cola:
                SetWaterProperties(
                    waterColor:            new Color(colaWaterColor.r,  colaWaterColor.g,  colaWaterColor.b,  1f),
                    shallowTint:           new Color(colaShallowTint.r, colaShallowTint.g, colaShallowTint.b, 1f),
                    fresnelMin:            colaFresnelMin,
                    fresnelMax:            colaFresnelMax,
                    fresnelPower:          colaFresnelPower,
                    smoothness:            colaSmoothness,
                    specularStrength:      colaSpecularStrength,
                    refractionStr:         colaRefractionStr,
                    refractionLensStr:     0.20f,
                    reflectionStr:         colaReflectionStr,
                    bodyAlpha:             colaBodyAlpha,
                    absorptionStrength:    colaAbsorptionStrength,
                    contactAlpha:          colaContactAlpha,
                    contactDarkening:      colaContactDarkening,
                    normalNoiseStr:        0.008f,
                    microRippleStr:        0.005f,
                    tintStrength:          1f,    // 색 가시성 활성화 (기본 mat에서 0)
                    bodyTintStrength:      1f,    // 바디 틴트 활성화  (기본 mat에서 0)
                    bodyColorOverlay:      0.88f, // 바디 색상 오버레이 (Liquid_Cola_URP.mat 기준)
                    shallowBodyPresence:   1f);   // 얕은 부분 색 활성화 (기본 mat에서 0)
                break;
        }

        meshRenderer.SetPropertyBlock(propertyBlock);
    }

    private void SetWaterProperties(
        Color waterColor,
        Color shallowTint,
        float fresnelMin,
        float fresnelMax,
        float fresnelPower,
        float smoothness,
        float specularStrength,
        float refractionStr,
        float refractionLensStr,
        float reflectionStr,
        float bodyAlpha,
        float absorptionStrength,
        float contactAlpha,
        float contactDarkening,
        float normalNoiseStr,
        float microRippleStr,
        float tintStrength      = 0f,
        float bodyTintStrength  = 0f,
        float bodyColorOverlay  = 0f,
        float shallowBodyPresence = 0f)
    {
        propertyBlock.SetColor(WaterColorId,             waterColor);
        propertyBlock.SetColor(ShallowBodyTintId,        shallowTint);
        propertyBlock.SetFloat(FresnelMinId,             fresnelMin);
        propertyBlock.SetFloat(FresnelMaxId,             fresnelMax);
        propertyBlock.SetFloat(FresnelPowerId,           fresnelPower);
        propertyBlock.SetFloat(SmoothnessId,             smoothness);
        propertyBlock.SetFloat(SpecularStrengthId,       specularStrength);
        propertyBlock.SetFloat(RefractionStrId,          refractionStr);
        propertyBlock.SetFloat(RefractionLensStrengthId, refractionLensStr);
        propertyBlock.SetFloat(ReflectionStrId,          reflectionStr);
        propertyBlock.SetFloat(BodyAlphaId,              bodyAlpha);
        propertyBlock.SetFloat(AbsorptionStrengthId,     absorptionStrength);
        propertyBlock.SetFloat(ContactAlphaId,           contactAlpha);
        propertyBlock.SetFloat(ContactDarkeningId,       contactDarkening);
        propertyBlock.SetFloat(NormalNoiseStrId,         normalNoiseStr);
        propertyBlock.SetFloat(MicroRippleStrId,         microRippleStr);
        // 색상 가시성 제어 — 기본값 0이면 _WaterColor 등이 보이지 않음
        propertyBlock.SetFloat(TintStrengthId,           tintStrength);
        propertyBlock.SetFloat(BodyTintStrengthId,       bodyTintStrength);
        propertyBlock.SetFloat(BodyColorOverlayId,       bodyColorOverlay);
        propertyBlock.SetFloat(ShallowBodyPresenceId,    shallowBodyPresence);
    }

    private void RefreshSurface()
    {
        if (TryGetComponent(out MCBlob blob))
        {
            blob.RefreshBlobSources();
        }
    }

    private static float Next01(Random random)
    {
        return (float)random.NextDouble();
    }

    private static float NextSigned(Random random)
    {
        return (Next01(random) * 2f) - 1f;
    }

    private static void DestroySmart(GameObject target)
    {
        // Source child GameObjects have disabled colliders and no renderer.
        // Always use DestroyImmediate so that EnsureSourceCount's subsequent
        // GetComponentsInChildren call returns the correct count immediately.
        // Using Destroy() (deferred) causes a count mismatch on the same frame
        // which leads to wrong source counts when regenerating at runtime.
        DestroyImmediate(target);
    }
}
