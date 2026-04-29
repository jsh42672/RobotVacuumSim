using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum DecalLiquidType
{
    Water,
    Milk,
    Honey,
    Aloe
}

public class LiquidDecalPuddle : MonoBehaviour
{
    [Header("Type")]
    public DecalLiquidType liquidType = DecalLiquidType.Water;

    [Header("Size")]
    public float width = 0.8f;
    public float height = 0.8f;

    [Header("Materials [0]=Water [1]=Milk [2]=Honey [3]=Aloe")]
    public Material[] decalMaterials;
    public Material[] surfaceMaterials;
    public Material[] specularMaterials;

    [Header("Visibility")]
    [SerializeField, Range(0f, 1f)]
    private float waterFadeFactor = 0.12f;

    [Header("Surface Layer")]
    [SerializeField]
    private bool enableSurfaceLayer = true;
    [SerializeField, Min(0f)]
    private float surfaceHeightOffset = 0.002f;

    private DecalProjector projector;
    private MeshRenderer surfaceRenderer;
    private MeshRenderer specularRenderer;
    private static Mesh sharedSurfaceMesh;

    void Awake()
    {
        Setup();
    }

    void Setup()
    {
        GameObject decalGO = new GameObject("DecalLayer");
        decalGO.transform.SetParent(transform, false);
        decalGO.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        decalGO.transform.localPosition = Vector3.up * 0.05f;

        projector = decalGO.AddComponent<DecalProjector>();
        projector.fadeFactor = 1f;

        SetupSurfaceLayer();
        Apply();
    }

    void SetupSpecularLayer(Material specularMat)
    {
        RemoveSpecularLayer();

        if (specularMat == null)
        {
            return;
        }

        GameObject specularGO = GameObject.CreatePrimitive(PrimitiveType.Quad);
        specularGO.name = "SpecularLayer";
        specularGO.transform.SetParent(transform, false);
        specularGO.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        specularGO.transform.localPosition = Vector3.up * 0.003f;
        specularGO.transform.localScale = new Vector3(width, height, 1f);

        MeshCollider meshCollider = specularGO.GetComponent<MeshCollider>();
        if (meshCollider != null)
        {
            Destroy(meshCollider);
        }

        specularRenderer = specularGO.GetComponent<MeshRenderer>();
        specularRenderer.shadowCastingMode = ShadowCastingMode.Off;
        specularRenderer.receiveShadows = false;
        specularMat.renderQueue = 3001;
        specularRenderer.sharedMaterial = specularMat;
    }

    void RemoveSpecularLayer()
    {
        Transform oldSpecular = transform.Find("SpecularLayer");
        if (oldSpecular == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(oldSpecular.gameObject);
        }
        else
        {
            DestroyImmediate(oldSpecular.gameObject);
        }

        specularRenderer = null;
    }

    void SetupSurfaceLayer()
    {
        Transform existingSurface = transform.Find("SurfaceLayer");
        GameObject surfaceGO = existingSurface != null
            ? existingSurface.gameObject
            : new GameObject("SurfaceLayer");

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

    public void Apply()
    {
        if (projector == null)
        {
            return;
        }

        int idx = (int)liquidType;
        projector.size = new Vector3(width, height, 1f);

        if (decalMaterials != null && idx < decalMaterials.Length)
        {
            projector.material = decalMaterials[idx];
        }

        projector.fadeFactor = liquidType == DecalLiquidType.Water
            ? waterFadeFactor
            : 1f;

        if (liquidType == DecalLiquidType.Water)
        {
            Material specularMat = specularMaterials != null && specularMaterials.Length > 0
                ? specularMaterials[0]
                : null;

            SetupSpecularLayer(specularMat);
        }
        else
        {
            RemoveSpecularLayer();
        }

        ApplySurfaceLayer(idx);
    }

    void ApplySurfaceLayer(int materialIndex)
    {
        if (surfaceRenderer == null)
        {
            return;
        }

        bool hasSurfaceMaterial = surfaceMaterials != null
            && materialIndex >= 0
            && materialIndex < surfaceMaterials.Length
            && surfaceMaterials[materialIndex] != null;

        bool useSurfaceLayer = liquidType != DecalLiquidType.Water
            && enableSurfaceLayer
            && hasSurfaceMaterial;

        surfaceRenderer.gameObject.SetActive(useSurfaceLayer);
        if (!surfaceRenderer.gameObject.activeSelf)
        {
            return;
        }

        Transform surfaceTransform = surfaceRenderer.transform;
        surfaceTransform.localPosition = Vector3.up * surfaceHeightOffset;
        surfaceTransform.localRotation = Quaternion.identity;
        surfaceTransform.localScale = new Vector3(width, 1f, height);

        Material material = surfaceMaterials[materialIndex];
        surfaceRenderer.sharedMaterial = material;
        material.renderQueue = 3001;
    }

    static Mesh GetSurfaceMesh()
    {
        if (sharedSurfaceMesh != null)
        {
            return sharedSurfaceMesh;
        }

        sharedSurfaceMesh = new Mesh
        {
            name = "Decal Liquid Surface Quad",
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

    void OnValidate()
    {
        if (Application.isPlaying)
        {
            Apply();
        }
    }
}
