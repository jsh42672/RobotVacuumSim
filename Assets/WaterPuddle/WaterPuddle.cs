using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
[RequireComponent(typeof(MeshFilter))]
public class WaterPuddle : MonoBehaviour
{
    [Header("Look")]
    public Material materialTemplate;
    public Color albedoColor = new Color(0.85f, 0.93f, 1f, 0.38f);
    [Range(0f, 1f)] public float opacity = 0.38f;
    [Range(0f, 1f)] public float smoothness = 0.95f;
    [Range(0f, 1f)] public float fresnelStrength = 0.2f;
    [Range(0f, 1f)] public float rippleNormalStrength = 0.15f;
    public float normalTiling = 2.2f;
    public Vector2 normalScroll = new Vector2(0.03f, 0.02f);

    [Header("Placement")]
    public float size = 1f;
    public Vector2 ellipseScale = new Vector2(1.15f, 0.92f);
    public float floorOffset = 0.002f;

    [Header("Spread")]
    public bool animateSpreadOnSpawn = true;
    public float spreadDuration = 0.35f;

    [Header("Procedural Mask")]
    public bool generateMaskAtRuntime = true;
    public int maskTextureSize = 256;
    [Range(0f, 1f)] public float edgeIrregularity = 0.28f;
    [Range(0.001f, 0.3f)] public float edgeFeather = 0.08f;

    [Header("Procedural Ripple")]
    public bool generateNormalAtRuntime = true;
    public int normalTextureSize = 128;
    public float rippleFrequency = 8f;
    public float rippleAmplitude = 0.08f;

    MeshRenderer meshRendererComponent;
    Material runtimeMaterial;
    Texture2D runtimeMaskTexture;
    Texture2D runtimeNormalTexture;
    Coroutine spreadCoroutine;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    static readonly int FresnelStrengthId = Shader.PropertyToID("_FresnelStrength");
    static readonly int RippleNormalStrengthId = Shader.PropertyToID("_RippleNormalStrength");
    static readonly int NormalTilingId = Shader.PropertyToID("_NormalTiling");
    static readonly int NormalScrollId = Shader.PropertyToID("_NormalScroll");
    static readonly int MaskTexId = Shader.PropertyToID("_MaskTex");
    static readonly int NormalTexId = Shader.PropertyToID("_NormalTex");

    void Awake()
    {
        CacheComponents();
        EnsureRuntimeMaterial();
        ApplyVisualState();
    }

    void OnEnable()
    {
        CacheComponents();
        EnsureRuntimeMaterial();
        ApplyVisualState();

        if (animateSpreadOnSpawn) {
            PlaySpread();
        }
        else {
            ApplyScale(1f);
        }
    }

    void Reset()
    {
        CacheComponents();
    }

    void OnValidate()
    {
        size = Mathf.Max(0.05f, size);
        spreadDuration = Mathf.Max(0.01f, spreadDuration);
        maskTextureSize = Mathf.Clamp(maskTextureSize, 32, 1024);
        normalTextureSize = Mathf.Clamp(normalTextureSize, 32, 512);
        edgeFeather = Mathf.Clamp(edgeFeather, 0.001f, 0.3f);
        normalTiling = Mathf.Max(0.1f, normalTiling);

        if (!Application.isPlaying) {
            return;
        }

        EnsureRuntimeMaterial();
        ApplyVisualState();
    }

    void OnDestroy()
    {
        if (spreadCoroutine != null) {
            StopCoroutine(spreadCoroutine);
        }

        if (runtimeMaterial != null) {
            Destroy(runtimeMaterial);
        }

        if (runtimeMaskTexture != null) {
            Destroy(runtimeMaskTexture);
        }

        if (runtimeNormalTexture != null) {
            Destroy(runtimeNormalTexture);
        }
    }

    public void Configure(float nextSize, float nextOpacity)
    {
        size = Mathf.Max(0.05f, nextSize);
        opacity = Mathf.Clamp01(nextOpacity);
        EnsureRuntimeMaterial();
        ApplyVisualState();
        PlaySpread();
    }

    public void Configure(float nextSize, float nextOpacity, float nextSpreadDuration)
    {
        spreadDuration = Mathf.Max(0.01f, nextSpreadDuration);
        Configure(nextSize, nextOpacity);
    }

    public void PlaceAt(Vector3 worldPosition)
    {
        PlaceAt(worldPosition, Vector3.up);
    }

    public void PlaceAt(Vector3 worldPosition, Vector3 surfaceNormal)
    {
        Vector3 safeNormal = surfaceNormal.sqrMagnitude > 0.0001f ? surfaceNormal.normalized : Vector3.up;
        transform.position = worldPosition + safeNormal * floorOffset;
        transform.rotation = Quaternion.FromToRotation(Vector3.forward, safeNormal);
    }

    public void PlaySpread()
    {
        if (!gameObject.activeInHierarchy) {
            ApplyScale(1f);
            return;
        }

        if (spreadCoroutine != null) {
            StopCoroutine(spreadCoroutine);
        }

        spreadCoroutine = StartCoroutine(SpreadRoutine());
    }

    public static WaterPuddle CreateAt(Vector3 worldPosition, Vector3 surfaceNormal, float puddleSize, float puddleOpacity, float puddleSpreadDuration = 0.35f, Transform parent = null, Material template = null)
    {
        GameObject puddleObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
        puddleObject.name = "WaterPuddle";

        Collider colliderComponent = puddleObject.GetComponent<Collider>();
        if (colliderComponent != null) {
            Destroy(colliderComponent);
        }

        if (parent != null) {
            puddleObject.transform.SetParent(parent, true);
        }

        WaterPuddle puddle = puddleObject.AddComponent<WaterPuddle>();
        puddle.materialTemplate = template;
        puddle.Configure(puddleSize, puddleOpacity, puddleSpreadDuration);
        puddle.PlaceAt(worldPosition, surfaceNormal);
        return puddle;
    }

    void CacheComponents()
    {
        if (meshRendererComponent == null) {
            meshRendererComponent = GetComponent<MeshRenderer>();
        }
    }

    void EnsureRuntimeMaterial()
    {
        if (runtimeMaterial != null) {
            return;
        }

        Shader shader = Shader.Find("WaterPuddle/URPThinPuddle");
        if (shader == null) {
            Debug.LogError("WaterPuddle/URPThinPuddle shader could not be found.");
            return;
        }

        if (materialTemplate != null) {
            runtimeMaterial = new Material(materialTemplate);
            runtimeMaterial.name = $"{materialTemplate.name} ({name})";
        }
        else {
            runtimeMaterial = new Material(shader);
            runtimeMaterial.name = $"WaterPuddleMaterial ({name})";
        }

        if (meshRendererComponent != null) {
            meshRendererComponent.sharedMaterial = runtimeMaterial;
        }

        if (generateMaskAtRuntime) {
            runtimeMaskTexture = CreateProceduralMask(maskTextureSize);
            runtimeMaterial.SetTexture(MaskTexId, runtimeMaskTexture);
        }

        if (generateNormalAtRuntime) {
            runtimeNormalTexture = CreateProceduralNormal(normalTextureSize);
            runtimeMaterial.SetTexture(NormalTexId, runtimeNormalTexture);
        }
    }

    void ApplyVisualState()
    {
        if (runtimeMaterial == null) {
            return;
        }

        Color finalColor = albedoColor;
        finalColor.a = Mathf.Clamp(opacity, 0.3f, 0.45f);

        runtimeMaterial.SetColor(BaseColorId, finalColor);
        runtimeMaterial.SetFloat(OpacityId, Mathf.Clamp(opacity, 0f, 1f));
        runtimeMaterial.SetFloat(SmoothnessId, smoothness);
        runtimeMaterial.SetFloat(FresnelStrengthId, fresnelStrength);
        runtimeMaterial.SetFloat(RippleNormalStrengthId, rippleNormalStrength);
        runtimeMaterial.SetFloat(NormalTilingId, normalTiling);
        runtimeMaterial.SetVector(NormalScrollId, new Vector4(normalScroll.x, normalScroll.y, 0f, 0f));

        if (!animateSpreadOnSpawn) {
            ApplyScale(1f);
        }
    }

    void ApplyScale(float normalized)
    {
        float currentSize = Mathf.Max(0.05f, size) * Mathf.Clamp01(normalized);
        transform.localScale = new Vector3(
            currentSize * ellipseScale.x,
            currentSize * ellipseScale.y,
            1f
        );
    }

    IEnumerator SpreadRoutine()
    {
        ApplyScale(0f);

        float duration = Mathf.Max(0.01f, spreadDuration);
        float elapsed = 0f;

        while (elapsed < duration) {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            ApplyScale(eased);
            yield return null;
        }

        ApplyScale(1f);
        spreadCoroutine = null;
    }

    Texture2D CreateProceduralMask(int resolution)
    {
        Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true);
        texture.name = $"{name}_Mask";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Vector2 seed = new Vector2(Random.value * 10f, Random.value * 10f);

        for (int y = 0; y < resolution; y++) {
            for (int x = 0; x < resolution; x++) {
                float u = (x / (float)(resolution - 1)) * 2f - 1f;
                float v = (y / (float)(resolution - 1)) * 2f - 1f;

                float angle = Mathf.Atan2(v, u);
                float radial = Mathf.Sqrt(u * u + v * v);

                float coarse = Mathf.PerlinNoise(seed.x + Mathf.Cos(angle) * 0.7f, seed.y + Mathf.Sin(angle) * 0.7f) * 2f - 1f;
                float detail = Mathf.PerlinNoise(seed.x + Mathf.Cos(angle * 1.8f) * 2.1f + 5.4f, seed.y + Mathf.Sin(angle * 1.8f) * 2.1f + 7.8f) * 2f - 1f;
                float lobe = Mathf.Sin(angle * 3.0f + seed.x * 2f) * 0.5f + 0.5f;

                float radius = 0.78f +
                    coarse * edgeIrregularity * 0.18f +
                    detail * edgeIrregularity * 0.08f +
                    Mathf.Lerp(-0.05f, 0.06f, lobe);

                float alpha = Mathf.SmoothStep(radius + edgeFeather, radius - edgeFeather, radial);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha)));
            }
        }

        texture.Apply(false, false);
        return texture;
    }

    Texture2D CreateProceduralNormal(int resolution)
    {
        Texture2D texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false, true);
        texture.name = $"{name}_Normal";
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Bilinear;

        float inv = 1f / Mathf.Max(1, resolution - 1);
        for (int y = 0; y < resolution; y++) {
            for (int x = 0; x < resolution; x++) {
                float u = x * inv;
                float v = y * inv;

                float hL = SampleRippleHeight(u - inv, v);
                float hR = SampleRippleHeight(u + inv, v);
                float hD = SampleRippleHeight(u, v - inv);
                float hU = SampleRippleHeight(u, v + inv);

                Vector3 normal = new Vector3(hL - hR, hD - hU, 1f).normalized;
                Color encoded = new Color(
                    normal.x * 0.5f + 0.5f,
                    normal.y * 0.5f + 0.5f,
                    normal.z * 0.5f + 0.5f,
                    1f
                );

                texture.SetPixel(x, y, encoded);
            }
        }

        texture.Apply(false, false);
        return texture;
    }

    float SampleRippleHeight(float u, float v)
    {
        float waveA = Mathf.Sin((u + v * 0.6f) * rippleFrequency * Mathf.PI * 2f);
        float waveB = Mathf.Sin((u * 1.8f - v * 1.2f) * rippleFrequency * 0.65f * Mathf.PI * 2f + 1.3f);
        float waveC = Mathf.Cos((u * 0.9f + v * 1.4f) * rippleFrequency * 0.4f * Mathf.PI * 2f + 0.7f);
        return (waveA + waveB * 0.6f + waveC * 0.4f) * rippleAmplitude;
    }
}
