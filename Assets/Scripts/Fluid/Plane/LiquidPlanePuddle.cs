using UnityEngine;
using UnityEngine.Rendering;

public class LiquidPlanePuddle : MonoBehaviour
{
    private const float SurfaceHeightOffset = 0.002f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int RefractionStrengthId = Shader.PropertyToID("_RefractionStrength");
    private static readonly int NormalStrengthId = Shader.PropertyToID("_NormalStrength");

    [Header("Size")]
    public float width = 0.75f;
    public float height = 0.5f;

    [Header("Visual")]
    public Material waterMaterial;
    public Color tint = new Color(0.85f, 0.95f, 1f, 1f);
    [Range(0f, 1f)] public float alpha = 0.12f;
    [Range(0f, 1f)] public float smoothness = 0.88f;
    [Range(0f, 0.05f)] public float refractionStrength = 0.012f;
    [Range(0f, 1f)] public float normalStrength = 0.12f;

    private MeshRenderer surfaceRenderer;
    private MaterialPropertyBlock propertyBlock;
    private static Mesh sharedSurfaceMesh;

    void Awake()
    {
        SetupSurface();
        Apply();
    }

    public void Apply()
    {
        if (surfaceRenderer == null)
        {
            SetupSurface();
        }

        surfaceRenderer.transform.localPosition = Vector3.up * SurfaceHeightOffset;
        surfaceRenderer.transform.localRotation = Quaternion.identity;
        surfaceRenderer.transform.localScale = new Vector3(width, 1f, height);

        Material material = waterMaterial != null ? waterMaterial : CreateFallbackMaterial();
        surfaceRenderer.sharedMaterial = material;

        if (material != null)
        {
            material.renderQueue = 3000;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        propertyBlock.Clear();
        propertyBlock.SetColor(BaseColorId, tint);
        propertyBlock.SetFloat(AlphaId, alpha);
        propertyBlock.SetFloat(SmoothnessId, smoothness);
        propertyBlock.SetFloat(RefractionStrengthId, refractionStrength);
        propertyBlock.SetFloat(NormalStrengthId, normalStrength);
        surfaceRenderer.SetPropertyBlock(propertyBlock);
    }

    void SetupSurface()
    {
        Transform layer = transform.Find("PlaneSurface");
        GameObject surfaceGO = layer != null ? layer.gameObject : new GameObject("PlaneSurface");
        surfaceGO.transform.SetParent(transform, false);

        MeshFilter meshFilter = surfaceGO.GetComponent<MeshFilter>();
        if (meshFilter == null)
        {
            meshFilter = surfaceGO.AddComponent<MeshFilter>();
        }

        meshFilter.sharedMesh = GetSurfaceMesh();

        Collider surfaceCollider = surfaceGO.GetComponent<Collider>();
        if (surfaceCollider != null)
        {
            Destroy(surfaceCollider);
        }

        surfaceRenderer = surfaceGO.GetComponent<MeshRenderer>();
        if (surfaceRenderer == null)
        {
            surfaceRenderer = surfaceGO.AddComponent<MeshRenderer>();
        }

        surfaceRenderer.shadowCastingMode = ShadowCastingMode.Off;
        surfaceRenderer.receiveShadows = false;
    }

    static Mesh GetSurfaceMesh()
    {
        if (sharedSurfaceMesh != null)
        {
            return sharedSurfaceMesh;
        }

        sharedSurfaceMesh = new Mesh
        {
            name = "Simple Liquid Plane Quad",
            vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f)
            },
            uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            },
            triangles = new[] { 0, 2, 1, 2, 3, 1 }
        };
        sharedSurfaceMesh.RecalculateNormals();
        sharedSurfaceMesh.RecalculateBounds();
        return sharedSurfaceMesh;
    }

    static Material CreateFallbackMaterial()
    {
        Shader shader = Shader.Find("RobotVacuumSim/Liquid/Simple Transparent Plane");
        if (shader == null)
        {
            Debug.LogWarning("LiquidPlanePuddle could not find RobotVacuumSim/Liquid/Simple Transparent Plane.");
            return null;
        }

        Material material = new Material(shader)
        {
            name = "Runtime Liquid Plane Water",
            renderQueue = 3000
        };
        return material;
    }

    void OnValidate()
    {
        if (Application.isPlaying)
        {
            Apply();
        }
    }
}
