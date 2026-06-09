using UnityEngine;
using UnityEngine.Rendering;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class ThinPuddlePrototype : MonoBehaviour
{
    [SerializeField, Min(8)]
    private int edgeSegments = 40;

    [SerializeField]
    private Vector2 size = new Vector2(10f, 5.5f);

    [SerializeField, Min(0f)]
    private float surfaceCrown = 0.006f;

    [SerializeField, Min(0f)]
    private float edgeWidth = 0.06f;

    [SerializeField, Min(0f)]
    private float edgeHeight = 0.006f;

    [SerializeField, Min(0f)]
    private float wetStainExpansion = 1.05f;

    [SerializeField]
    private Material waterMaterial;

    [SerializeField]
    private Material wetStainMaterial;

    [SerializeField]
    private Material edgeMaterial;

    private Mesh surfaceMesh;
    private Mesh wetStainMesh;
    private Mesh edgeMesh;

    private void OnEnable()
    {
        Generate();
    }

    private void OnValidate()
    {
        edgeSegments = Mathf.Max(8, edgeSegments);
        size.x = Mathf.Max(0.1f, size.x);
        size.y = Mathf.Max(0.1f, size.y);
        Generate();
    }

    private void Generate()
    {
        ResolveMaterials();

        MeshFilter surfaceFilter = GetComponent<MeshFilter>();
        MeshRenderer surfaceRenderer = GetComponent<MeshRenderer>();
        surfaceMesh = EnsureMesh(surfaceFilter, surfaceMesh, "Thin Puddle Surface");
        BuildFilledPuddleMesh(surfaceMesh, 1f, surfaceCrown, true);
        ConfigureRenderer(surfaceRenderer, waterMaterial, true);

        Transform wetStain = EnsureChild("Wet Stain");
        MeshFilter wetFilter = wetStain.GetComponent<MeshFilter>();
        MeshRenderer wetRenderer = wetStain.GetComponent<MeshRenderer>();
        wetStainMesh = EnsureMesh(wetFilter, wetStainMesh, "Thin Puddle Wet Stain");
        BuildFilledPuddleMesh(wetStainMesh, wetStainExpansion, -0.004f, false);
        ConfigureRenderer(wetRenderer, wetStainMaterial, false);

        Transform edge = EnsureChild("Edge Meniscus");
        MeshFilter edgeFilter = edge.GetComponent<MeshFilter>();
        MeshRenderer edgeRenderer = edge.GetComponent<MeshRenderer>();
        edgeMesh = EnsureMesh(edgeFilter, edgeMesh, "Thin Puddle Edge Meniscus");
        BuildEdgeMesh(edgeMesh);
        ConfigureRenderer(edgeRenderer, edgeMaterial != null ? edgeMaterial : waterMaterial, true);
    }

    private void ResolveMaterials()
    {
        if (waterMaterial == null)
            waterMaterial = Resources.Load<Material>("Water_mat_01");
        if (wetStainMaterial == null)
            wetStainMaterial = Resources.Load<Material>("PuddleWetStain");
        if (edgeMaterial == null)
            edgeMaterial = Resources.Load<Material>("PuddleEdgeMeniscus");
    }

    private Transform EnsureChild(string childName)
    {
        Transform child = transform.Find(childName);
        if (child == null)
        {
            GameObject childObject = new GameObject(childName);
            child = childObject.transform;
            child.SetParent(transform, false);
        }

        if (child.GetComponent<MeshFilter>() == null)
            child.gameObject.AddComponent<MeshFilter>();
        if (child.GetComponent<MeshRenderer>() == null)
            child.gameObject.AddComponent<MeshRenderer>();

        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale = Vector3.one;
        return child;
    }

    private static Mesh EnsureMesh(MeshFilter filter, Mesh cachedMesh, string meshName)
    {
        if (cachedMesh != null)
            return cachedMesh;

        Mesh existing = filter.sharedMesh;
        if (existing != null && existing.name == meshName)
            return existing;

        Mesh mesh = new Mesh { name = meshName };
        mesh.hideFlags = HideFlags.DontSaveInBuild;
        filter.sharedMesh = mesh;
        return mesh;
    }

    private static void ConfigureRenderer(MeshRenderer renderer, Material material, bool receiveShadows)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = receiveShadows;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
    }

    private void BuildFilledPuddleMesh(Mesh mesh, float scale, float yOffset, bool subtleCrown)
    {
        Vector3[] vertices = new Vector3[edgeSegments + 1];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[edgeSegments * 3];

        vertices[0] = new Vector3(0f, subtleCrown ? surfaceCrown : yOffset, 0f);
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < edgeSegments; i++)
        {
            float angle = i / (float)edgeSegments * Mathf.PI * 2f;
            float radius = BoundaryRadius(angle) * scale;
            float x = Mathf.Cos(angle) * size.x * 0.5f * radius;
            float z = Mathf.Sin(angle) * size.y * 0.5f * radius;
            float edgeDip = subtleCrown ? EdgeHeightVariation(angle) * 0.003f : yOffset;

            vertices[i + 1] = new Vector3(x, edgeDip, z);
            uvs[i + 1] = new Vector2(x / size.x + 0.5f, z / size.y + 0.5f);

            int triangle = i * 3;
            triangles[triangle] = 0;
            triangles[triangle + 1] = i + 1;
            triangles[triangle + 2] = i == edgeSegments - 1 ? 1 : i + 2;
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    private void BuildEdgeMesh(Mesh mesh)
    {
        Vector3[] vertices = new Vector3[edgeSegments * 2];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[edgeSegments * 6];

        float innerOffsetX = Mathf.Max(0f, size.x * 0.5f - edgeWidth);
        float innerOffsetZ = Mathf.Max(0f, size.y * 0.5f - edgeWidth);
        float outerOffsetX = size.x * 0.5f + edgeWidth;
        float outerOffsetZ = size.y * 0.5f + edgeWidth;

        for (int i = 0; i < edgeSegments; i++)
        {
            float angle = i / (float)edgeSegments * Mathf.PI * 2f;
            float radius = BoundaryRadius(angle);
            float c = Mathf.Cos(angle);
            float s = Mathf.Sin(angle);
            float unevenHeight = edgeHeight * (0.55f + 0.45f * EdgeHeightVariation(angle));

            vertices[i * 2] = new Vector3(c * innerOffsetX * radius, 0.002f, s * innerOffsetZ * radius);
            vertices[i * 2 + 1] = new Vector3(c * outerOffsetX * radius, unevenHeight, s * outerOffsetZ * radius);
            uvs[i * 2] = new Vector2(i / (float)edgeSegments, 0f);
            uvs[i * 2 + 1] = new Vector2(i / (float)edgeSegments, 1f);

            int next = (i + 1) % edgeSegments;
            int triangle = i * 6;
            triangles[triangle] = i * 2;
            triangles[triangle + 1] = next * 2;
            triangles[triangle + 2] = i * 2 + 1;
            triangles[triangle + 3] = i * 2 + 1;
            triangles[triangle + 4] = next * 2;
            triangles[triangle + 5] = next * 2 + 1;
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    private static float BoundaryRadius(float angle)
    {
        float broad = Mathf.Sin(angle * 2.3f + 0.8f) * 0.08f;
        float local = Mathf.Sin(angle * 5.1f - 1.7f) * 0.035f;
        float tiny = Mathf.Sin(angle * 9.0f + 2.2f) * 0.015f;
        return 1f + broad + local + tiny;
    }

    private static float EdgeHeightVariation(float angle)
    {
        return Mathf.Clamp01(0.5f + Mathf.Sin(angle * 3.7f + 0.4f) * 0.28f + Mathf.Sin(angle * 8.2f) * 0.18f);
    }
}
