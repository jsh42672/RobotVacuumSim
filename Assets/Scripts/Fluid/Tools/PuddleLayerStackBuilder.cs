using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
[AddComponentMenu("RobotVacuumSim/Fluid/Puddle Layer Stack Builder")]
public class PuddleLayerStackBuilder : MonoBehaviour
{
    private const string ContactRimName = "__PuddleLayer_ContactRim";
    private const string WetBaseName = "__PuddleLayer_WetBase";
    private const string SurfaceName = "__PuddleLayer_Surface";

    [Header("Build")]
    [SerializeField] private bool buildInEditMode = true;
    [SerializeField] private bool buildInPlayMode = true;
    [SerializeField] private bool disableSourceRenderer = true;

    [Header("Materials")]
    [SerializeField] private Material contactRimMaterial;
    [SerializeField] private Material wetBaseMaterial;
    [SerializeField] private Material surfaceMaterial;

    [Header("Local Layer Offsets")]
    [SerializeField] private float wetBaseLocalYOffset = 0.0003f;
    [SerializeField] private float contactRimLocalYOffset = 0.0006f;
    [SerializeField] private float surfaceLocalYOffset = 0.0012f;

    [Header("Layer Scale Multipliers")]
    [SerializeField] private float wetBaseScaleMultiplier = 1.003f;
    [SerializeField] private float contactRimScaleMultiplier = 1.006f;
    [SerializeField] private float surfaceScaleMultiplier = 1.0f;

    private void Reset()
    {
        AssignDefaultMaterials();
    }

    private void OnEnable()
    {
        if ((Application.isPlaying && buildInPlayMode) || (!Application.isPlaying && buildInEditMode))
        {
            RebuildLayers();
        }
    }

    private void OnValidate()
    {
        if (wetBaseLocalYOffset < 0f) wetBaseLocalYOffset = 0f;
        if (contactRimLocalYOffset < wetBaseLocalYOffset) contactRimLocalYOffset = wetBaseLocalYOffset;
        if (surfaceLocalYOffset < contactRimLocalYOffset) surfaceLocalYOffset = contactRimLocalYOffset;

        if (wetBaseScaleMultiplier <= 0f) wetBaseScaleMultiplier = 1f;
        if (contactRimScaleMultiplier <= 0f) contactRimScaleMultiplier = 1f;
        if (surfaceScaleMultiplier <= 0f) surfaceScaleMultiplier = 1f;
    }

    [ContextMenu("Assign Default Puddle Materials")]
    public void AssignDefaultMaterials()
    {
#if UNITY_EDITOR
        contactRimMaterial = contactRimMaterial != null
            ? contactRimMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_A_SoftOval_ContactRim_LightAware.mat");

        wetBaseMaterial = wetBaseMaterial != null
            ? wetBaseMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_A_SoftOval_WetBase.mat");

        surfaceMaterial = surfaceMaterial != null
            ? surfaceMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_A_SoftOval_RiverAdapted_SubtleEdge.mat");
#endif
    }

    [ContextMenu("Rebuild Puddle Layers")]
    public void RebuildLayers()
    {
        MeshFilter sourceFilter = GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();

        if (sourceFilter == null || sourceFilter.sharedMesh == null || sourceRenderer == null)
        {
            return;
        }

        AssignDefaultMaterials();

        CreateOrUpdateLayer(WetBaseName, sourceFilter.sharedMesh, wetBaseMaterial, wetBaseLocalYOffset, wetBaseScaleMultiplier, 0);
        CreateOrUpdateLayer(ContactRimName, sourceFilter.sharedMesh, contactRimMaterial, contactRimLocalYOffset, contactRimScaleMultiplier, 1);
        CreateOrUpdateLayer(SurfaceName, sourceFilter.sharedMesh, surfaceMaterial, surfaceLocalYOffset, surfaceScaleMultiplier, 2);

        sourceRenderer.enabled = !disableSourceRenderer;
    }

    [ContextMenu("Remove Generated Puddle Layers")]
    public void RemoveGeneratedLayers()
    {
        DestroyChildIfExists(WetBaseName);
        DestroyChildIfExists(ContactRimName);
        DestroyChildIfExists(SurfaceName);

        MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();
        if (sourceRenderer != null)
        {
            sourceRenderer.enabled = true;
        }
    }

    private void CreateOrUpdateLayer(
        string layerName,
        Mesh mesh,
        Material material,
        float localYOffset,
        float scaleMultiplier,
        int siblingIndex)
    {
        Transform child = transform.Find(layerName);
        GameObject layerObject;

        if (child == null)
        {
            layerObject = new GameObject(layerName);
            layerObject.transform.SetParent(transform, false);
        }
        else
        {
            layerObject = child.gameObject;
        }

        layerObject.layer = gameObject.layer;
        layerObject.transform.localPosition = Vector3.up * localYOffset;
        layerObject.transform.localRotation = Quaternion.identity;
        layerObject.transform.localScale = Vector3.one * scaleMultiplier;
        layerObject.transform.SetSiblingIndex(siblingIndex);

        MeshFilter layerFilter = layerObject.GetComponent<MeshFilter>();
        if (layerFilter == null)
        {
            layerFilter = layerObject.AddComponent<MeshFilter>();
        }
        layerFilter.sharedMesh = mesh;

        MeshRenderer layerRenderer = layerObject.GetComponent<MeshRenderer>();
        if (layerRenderer == null)
        {
            layerRenderer = layerObject.AddComponent<MeshRenderer>();
        }

        layerRenderer.sharedMaterial = material;
        layerRenderer.shadowCastingMode = ShadowCastingMode.Off;
        layerRenderer.receiveShadows = false;
        layerRenderer.lightProbeUsage = LightProbeUsage.Off;
        layerRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        layerRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private void DestroyChildIfExists(string childName)
    {
        Transform child = transform.Find(childName);
        if (child == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(child.gameObject);
        }
        else
        {
            DestroyImmediate(child.gameObject);
        }
    }
}
