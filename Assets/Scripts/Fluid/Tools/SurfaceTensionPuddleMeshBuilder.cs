using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
[AddComponentMenu("RobotVacuumSim/Fluid/Surface Tension Puddle Mesh Builder")]
public class SurfaceTensionPuddleMeshBuilder : MonoBehaviour
{
    private const string WetBaseName = "__GeminiLayer_WetBase";
    private const string ContactRimName = "__GeminiLayer_ContactRim";
    private const string SurfaceName = "__GeminiLayer_Surface";

    [Header("Build")]
    [SerializeField] private bool buildInEditMode = true;
    [SerializeField] private bool buildInPlayMode = true;
    [SerializeField] private bool disableSourceRenderer = true;

    [Header("Shape")]
    [SerializeField, Range(24, 192)] private int radialSegments = 96;
    [SerializeField, Range(4, 64)] private int rings = 14;
    [SerializeField] private float radiusX = 0.9f;
    [SerializeField] private float radiusZ = 0.42f;
    [SerializeField, Range(0f, 0.8f)] private float lobeStrength = 0.18f;
    [SerializeField, Range(0f, 0.5f)] private float edgeDetailStrength = 0f;
    [SerializeField, Range(0f, 0.8f)] private float notchStrength = 0f;
    [SerializeField, Range(0.02f, 0.25f)] private float notchWidth = 0.08f;
    [SerializeField, Range(1f, 6f)] private float radialDistributionPower = 1f;
    [SerializeField] private int seed = 4317;

    [Header("Surface Tension Height")]
    [SerializeField, Range(0f, 0.04f)] private float centerThickness = 0.006f;
    [SerializeField, Range(0f, 0.05f)] private float domeHeight = 0.006f;
    [SerializeField, Range(0f, 0.06f)] private float rimHeight = 0.021f;
    [SerializeField, Range(0f, 0.01f)] private float edgeContactHeight = 0.0007f;
    [SerializeField, Range(0.1f, 4f)] private float domeFalloff = 1.45f;
    [SerializeField, Range(0f, 1f)] private float rimInner = 0.66f;
    [SerializeField, Range(0f, 1f)] private float rimPeak = 0.84f;
    [SerializeField, Range(0f, 1f)] private float rimOuter = 0.96f;
    [SerializeField, Range(0f, 1f)] private float edgeDropStart = 0.93f;
    [SerializeField, Range(0f, 0.6f)] private float rimUnevenness = 0.16f;

    [Header("Materials")]
    [SerializeField] private Material wetBaseMaterial;
    [SerializeField] private Material contactRimMaterial;
    [SerializeField] private Material surfaceMaterial;

    [Header("Layer Offsets")]
    [SerializeField] private float wetBaseLocalYOffset = 0.0001f;
    [SerializeField] private float contactRimLocalYOffset = 0.00035f;
    [SerializeField] private float surfaceLocalYOffset = 0.00065f;
    [SerializeField] private float wetBaseScaleMultiplier = 1.012f;
    [SerializeField] private float contactRimScaleMultiplier = 1.006f;
    [SerializeField] private float surfaceScaleMultiplier = 1f;

    private Mesh surfaceMesh;
    private Mesh flatMesh;

#if UNITY_EDITOR
    private bool editorRebuildQueued;
#endif

    private void Reset()
    {
        AssignDefaultMaterials();
        RebuildPuddle();
    }

    private void OnEnable()
    {
        if ((Application.isPlaying && buildInPlayMode) || (!Application.isPlaying && buildInEditMode))
        {
            RebuildPuddle();
        }
    }

    private void OnDisable()
    {
        ReleaseGeneratedMeshes();
    }

    private void OnValidate()
    {
        ValidateSettings();

#if UNITY_EDITOR
        if (!Application.isPlaying && buildInEditMode && isActiveAndEnabled)
        {
            QueueEditorRebuild();
        }
#endif
    }

    [ContextMenu("Assign Default Gemini Puddle Materials")]
    public void AssignDefaultMaterials()
    {
#if UNITY_EDITOR
        wetBaseMaterial = wetBaseMaterial != null
            ? wetBaseMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_GeminiSurfaceTension_WetBase.mat");

        contactRimMaterial = contactRimMaterial != null
            ? contactRimMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_GeminiSurfaceTension_ContactRim.mat");

        surfaceMaterial = surfaceMaterial != null
            ? surfaceMaterial
            : UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_GeminiSurfaceTension_Surface.mat");
#endif
    }

    [ContextMenu("Rebuild Gemini Surface Tension Puddle")]
    public void RebuildPuddle()
    {
        ValidateSettings();
        AssignDefaultMaterials();
        ReleaseGeneratedMeshes();

        surfaceMesh = BuildMesh(false);
        flatMesh = BuildMesh(true);

        MeshFilter sourceFilter = GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();
        sourceFilter.sharedMesh = surfaceMesh;
        sourceRenderer.sharedMaterial = surfaceMaterial;
        ConfigureRenderer(sourceRenderer);
        sourceRenderer.enabled = !disableSourceRenderer;

        CreateOrUpdateLayer(WetBaseName, flatMesh, wetBaseMaterial, wetBaseLocalYOffset, wetBaseScaleMultiplier, 0);
        CreateOrUpdateLayer(ContactRimName, flatMesh, contactRimMaterial, contactRimLocalYOffset, contactRimScaleMultiplier, 1);
        CreateOrUpdateLayer(SurfaceName, surfaceMesh, surfaceMaterial, surfaceLocalYOffset, surfaceScaleMultiplier, 2);
    }

    [ContextMenu("Remove Gemini Generated Layers")]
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

#if UNITY_EDITOR
    private void QueueEditorRebuild()
    {
        if (editorRebuildQueued)
        {
            return;
        }

        editorRebuildQueued = true;
        UnityEditor.EditorApplication.delayCall += DelayedEditorRebuild;
    }

    private void DelayedEditorRebuild()
    {
        editorRebuildQueued = false;
        if (this == null || Application.isPlaying || !isActiveAndEnabled)
        {
            return;
        }

        RebuildPuddle();
    }
#endif

    private void ValidateSettings()
    {
        radialSegments = Mathf.Max(24, radialSegments);
        rings = Mathf.Max(4, rings);
        radiusX = Mathf.Max(0.01f, radiusX);
        radiusZ = Mathf.Max(0.01f, radiusZ);
        notchWidth = Mathf.Max(0.02f, notchWidth);
        radialDistributionPower = Mathf.Max(1f, radialDistributionPower);
        rimInner = Mathf.Clamp01(rimInner);
        rimPeak = Mathf.Clamp(rimPeak, rimInner + 0.01f, 0.99f);
        rimOuter = Mathf.Clamp(rimOuter, rimPeak + 0.01f, 1f);
        edgeDropStart = Mathf.Clamp(edgeDropStart, rimPeak, 0.995f);

        wetBaseLocalYOffset = Mathf.Max(0f, wetBaseLocalYOffset);
        contactRimLocalYOffset = Mathf.Max(wetBaseLocalYOffset, contactRimLocalYOffset);
        surfaceLocalYOffset = Mathf.Max(contactRimLocalYOffset, surfaceLocalYOffset);
        wetBaseScaleMultiplier = Mathf.Max(0.01f, wetBaseScaleMultiplier);
        contactRimScaleMultiplier = Mathf.Max(0.01f, contactRimScaleMultiplier);
        surfaceScaleMultiplier = Mathf.Max(0.01f, surfaceScaleMultiplier);
    }

    private Mesh BuildMesh(bool flat)
    {
        int segmentCount = Mathf.Max(24, radialSegments);
        int ringCount = Mathf.Max(4, rings);
        int vertexCount = 1 + segmentCount * ringCount;

        List<Vector3> vertices = new List<Vector3>(vertexCount);
        List<Vector2> uvs = new List<Vector2>(vertexCount);
        List<Color> colors = new List<Color>(vertexCount);
        List<int> triangles = new List<int>(segmentCount * (1 + (ringCount - 1) * 2) * 3);

        vertices.Add(new Vector3(0f, flat ? 0f : EvaluateHeight(0f, 0f), 0f));
        uvs.Add(new Vector2(0.5f, 0.5f));
        colors.Add(new Color(1f, flat ? 0f : 1f, 0f, 1f));

        for (int ring = 1; ring <= ringCount; ring++)
        {
            float radial01 = EvaluateRadialRing(ring / (float)ringCount);
            float radialBlend = Mathf.Pow(radial01, 0.82f);

            for (int segment = 0; segment < segmentCount; segment++)
            {
                float angle01 = segment / (float)segmentCount;
                float angle = angle01 * Mathf.PI * 2f;
                float radiusMultiplier = Mathf.Lerp(1f, EvaluateEdgeRadius(angle), radialBlend);
                float angularRipple = EvaluateAngularRipple(angle);

                float x = Mathf.Cos(angle) * radiusX * radial01 * radiusMultiplier;
                float z = Mathf.Sin(angle) * radiusZ * radial01 * radiusMultiplier;
                float y = flat ? 0f : EvaluateHeight(radial01, angularRipple);

                float rimBand = EvaluateRimBand(radial01);
                float height01 = Mathf.InverseLerp(edgeContactHeight, centerThickness + domeHeight + rimHeight, y);
                float edgeFade = 1f - Mathf.SmoothStep(0.88f, 1f, radial01);

                vertices.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * radial01 * 0.5f, 0.5f + Mathf.Sin(angle) * radial01 * 0.5f));
                colors.Add(new Color(edgeFade, Mathf.Clamp01(height01), rimBand, 1f));
            }
        }

        for (int segment = 0; segment < segmentCount; segment++)
        {
            int next = (segment + 1) % segmentCount;
            triangles.Add(0);
            triangles.Add(VertexIndex(1, next, segmentCount));
            triangles.Add(VertexIndex(1, segment, segmentCount));
        }

        for (int ring = 2; ring <= ringCount; ring++)
        {
            for (int segment = 0; segment < segmentCount; segment++)
            {
                int next = (segment + 1) % segmentCount;
                int innerCurrent = VertexIndex(ring - 1, segment, segmentCount);
                int innerNext = VertexIndex(ring - 1, next, segmentCount);
                int outerCurrent = VertexIndex(ring, segment, segmentCount);
                int outerNext = VertexIndex(ring, next, segmentCount);

                triangles.Add(innerCurrent);
                triangles.Add(innerNext);
                triangles.Add(outerCurrent);

                triangles.Add(innerNext);
                triangles.Add(outerNext);
                triangles.Add(outerCurrent);
            }
        }

        Mesh mesh = new Mesh
        {
            name = flat ? "GeminiSurfaceTensionPuddle_Flat" : "GeminiSurfaceTensionPuddle_Dome"
        };

        if (vertexCount > 65535)
        {
            mesh.indexFormat = IndexFormat.UInt32;
        }

        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.hideFlags = HideFlags.DontSave;
        return mesh;
    }

    private static int VertexIndex(int ring, int segment, int segmentCount)
    {
        return 1 + (ring - 1) * segmentCount + segment;
    }

    private float EvaluateEdgeRadius(float angle)
    {
        float seedRadians = seed * 0.0174532924f;
        float broadLobes =
            Mathf.Sin(angle * 2.0f + seedRadians) * 0.54f +
            Mathf.Sin(angle * 3.0f - seedRadians * 1.37f) * 0.31f +
            Mathf.Cos(angle * 5.0f + seedRadians * 0.63f) * 0.18f;

        float edgeDetail =
            Mathf.Sin(angle * 7.0f + seedRadians * 0.41f) * 0.35f +
            Mathf.Cos(angle * 11.0f - seedRadians * 0.79f) * 0.24f +
            Mathf.Sin(angle * 17.0f + seedRadians * 1.19f) * 0.13f;

        float notch = 0f;
        for (int i = 0; i < 10; i++)
        {
            float indexSeed = seed * 0.017f + i * 11.37f;
            float notchAngle = Hash01(indexSeed) * Mathf.PI * 2f;
            float notchDepth = Mathf.Lerp(0.25f, 1f, Hash01(indexSeed + 3.19f));
            float localWidth = notchWidth * Mathf.Lerp(0.65f, 1.45f, Hash01(indexSeed + 7.83f));
            float delta = AngularDistance(angle, notchAngle);
            float notchMask = Mathf.Pow(Mathf.Clamp01(1f - delta / localWidth), 2.4f);
            notch += notchMask * notchDepth;
        }

        float minRadius = Mathf.Lerp(0.62f, 0.36f, notchStrength);
        float radius =
            1f +
            broadLobes * lobeStrength +
            edgeDetail * edgeDetailStrength -
            notch * notchStrength * 0.42f;

        return Mathf.Max(minRadius, radius);
    }

    private float EvaluateAngularRipple(float angle)
    {
        float seedRadians = seed * 0.0174532924f;
        return
            Mathf.Sin(angle * 4.0f + seedRadians * 0.71f) * 0.55f +
            Mathf.Cos(angle * 7.0f - seedRadians * 1.11f) * 0.45f;
    }

    private static float Hash01(float value)
    {
        return Mathf.Repeat(Mathf.Sin(value * 12.9898f) * 43758.5453f, 1f);
    }

    private static float AngularDistance(float a, float b)
    {
        return Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
    }

    private float EvaluateRadialRing(float ring01)
    {
        float t = Mathf.Clamp01(ring01);
        return 1f - Mathf.Pow(1f - t, radialDistributionPower);
    }

    private float EvaluateHeight(float radial01, float angularRipple)
    {
        float t = Mathf.Clamp01(radial01);
        float dome = Mathf.Pow(1f - t, domeFalloff);
        float rimBand = EvaluateRimBand(t);
        float edgeDrop = 1f - Mathf.SmoothStep(edgeDropStart, 1f, t);
        float rimVariation = 1f + angularRipple * rimUnevenness * rimBand;

        float height = centerThickness + domeHeight * dome + rimHeight * rimBand * rimVariation;
        return Mathf.Lerp(edgeContactHeight, height, edgeDrop);
    }

    private float EvaluateRimBand(float radial01)
    {
        float steepOuterRise = Mathf.SmoothStep(rimInner, rimPeak, radial01);
        float contactFalloff = 1f - Mathf.SmoothStep(rimOuter, 1f, radial01);
        return Mathf.Clamp01(steepOuterRise * contactFalloff);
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

        MeshFilter meshFilter = layerObject.GetComponent<MeshFilter>();
        if (meshFilter == null)
        {
            meshFilter = layerObject.AddComponent<MeshFilter>();
        }
        meshFilter.sharedMesh = mesh;

        MeshRenderer meshRenderer = layerObject.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
        {
            meshRenderer = layerObject.AddComponent<MeshRenderer>();
        }
        meshRenderer.sharedMaterial = material;
        ConfigureRenderer(meshRenderer);
    }

    private static void ConfigureRenderer(MeshRenderer meshRenderer)
    {
        if (meshRenderer == null)
        {
            return;
        }

        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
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

    private void ReleaseGeneratedMeshes()
    {
        ReleaseMesh(ref surfaceMesh);
        ReleaseMesh(ref flatMesh);
    }

    private static void ReleaseMesh(ref Mesh mesh)
    {
        if (mesh == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(mesh);
        }
        else
        {
            DestroyImmediate(mesh);
        }

        mesh = null;
    }
}
