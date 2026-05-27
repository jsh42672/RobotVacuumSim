using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter))]
public sealed class MetaballFallenPuddleShape : MonoBehaviour
{
    [Header("Fallen Puddle Profile")]
    [SerializeField, Range(0.02f, 0.8f)] private float centerFill = 0.24f;
    [SerializeField, Range(0f, 0.8f)] private float broadDome = 0.14f;
    [SerializeField, Range(0f, 1f)] private float rimLift = 0.58f;
    [SerializeField, Range(0.45f, 0.98f)] private float rimPosition = 0.82f;
    [SerializeField, Range(0.03f, 0.3f)] private float rimWidth = 0.11f;
    [SerializeField, Range(0.82f, 1f)] private float edgeDropStart = 0.94f;
    [SerializeField, Range(0f, 0.2f)] private float undersideBreathing = 0.025f;

    [Header("Source Tracking")]
    [SerializeField] private bool recaptureSourceMesh;

    private MeshFilter meshFilter;
    private Mesh mesh;
    private Vector3[] sourceVertices;
    private Vector3[] deformedVertices;
    private Vector3 sourceBoundsCenter;
    private Vector3 sourceBoundsExtents;
    private Mesh capturedMesh;
    private int capturedVertexCount;
    private bool deforming;

    private void OnEnable()
    {
        CaptureSourceMesh(true);
        DeformNow();
    }

    private void OnValidate()
    {
        centerFill = Mathf.Clamp(centerFill, 0.02f, 0.8f);
        broadDome = Mathf.Clamp01(broadDome);
        rimLift = Mathf.Clamp01(rimLift);
        rimPosition = Mathf.Clamp(rimPosition, 0.45f, 0.98f);
        rimWidth = Mathf.Clamp(rimWidth, 0.03f, 0.3f);
        edgeDropStart = Mathf.Clamp(edgeDropStart, 0.82f, 1f);
        undersideBreathing = Mathf.Clamp(undersideBreathing, 0f, 0.2f);

        if (recaptureSourceMesh)
        {
            CaptureSourceMesh(true);
            recaptureSourceMesh = false;
        }

        DeformNow();
    }

    private void LateUpdate()
    {
        DeformNow();
    }

    public void Configure(
        float newCenterFill,
        float newBroadDome,
        float newRimLift,
        float newRimPosition,
        float newRimWidth,
        float newEdgeDropStart)
    {
        centerFill = Mathf.Clamp(newCenterFill, 0.02f, 0.8f);
        broadDome = Mathf.Clamp01(newBroadDome);
        rimLift = Mathf.Clamp01(newRimLift);
        rimPosition = Mathf.Clamp(newRimPosition, 0.45f, 0.98f);
        rimWidth = Mathf.Clamp(newRimWidth, 0.03f, 0.3f);
        edgeDropStart = Mathf.Clamp(newEdgeDropStart, 0.82f, 1f);
        CaptureSourceMesh(sourceVertices == null || sourceVertices.Length == 0);
        DeformNow();
    }

    [ContextMenu("Recapture Source Mesh")]
    public void RecaptureSourceMesh()
    {
        CaptureSourceMesh(true);
        DeformNow();
    }

    private void CaptureSourceMesh(bool force)
    {
        if (deforming)
        {
            return;
        }

        if (meshFilter == null)
        {
            meshFilter = GetComponent<MeshFilter>();
        }

        mesh = meshFilter != null ? meshFilter.sharedMesh : null;
        if (mesh == null)
        {
            return;
        }

        if (!force && capturedMesh == mesh && capturedVertexCount == mesh.vertexCount && sourceVertices != null)
        {
            return;
        }

        sourceVertices = mesh.vertices;
        deformedVertices = new Vector3[sourceVertices.Length];
        Bounds bounds = mesh.bounds;
        sourceBoundsCenter = bounds.center;
        sourceBoundsExtents = bounds.extents;
        sourceBoundsExtents.x = Mathf.Max(sourceBoundsExtents.x, 0.0001f);
        sourceBoundsExtents.y = Mathf.Max(sourceBoundsExtents.y, 0.0001f);
        sourceBoundsExtents.z = Mathf.Max(sourceBoundsExtents.z, 0.0001f);
        capturedMesh = mesh;
        capturedVertexCount = mesh.vertexCount;
    }

    private void DeformNow()
    {
        if (deforming)
        {
            return;
        }

        CaptureSourceMesh(false);
        if (mesh == null || sourceVertices == null || sourceVertices.Length == 0)
        {
            return;
        }

        deforming = true;
        try
        {
            float bottomY = sourceBoundsCenter.y - sourceBoundsExtents.y;
            float topY = sourceBoundsCenter.y + sourceBoundsExtents.y;
            float height = Mathf.Max(0.0001f, topY - bottomY);

            for (int i = 0; i < sourceVertices.Length; i++)
            {
                Vector3 source = sourceVertices[i];
                float x01 = (source.x - sourceBoundsCenter.x) / sourceBoundsExtents.x;
                float z01 = (source.z - sourceBoundsCenter.z) / sourceBoundsExtents.z;
                float radial01 = Mathf.Clamp01(Mathf.Sqrt(x01 * x01 + z01 * z01));
                float vertical01 = Mathf.InverseLerp(bottomY, topY, source.y);

                float centerProfile = centerFill + broadDome * (1f - radial01 * radial01);
                float rimDistance = Mathf.Abs(radial01 - rimPosition) / Mathf.Max(0.0001f, rimWidth);
                float rimProfile = Mathf.Exp(-rimDistance * rimDistance * 2.2f) * rimLift;
                float edgeFade = edgeDropStart >= 0.999f
                    ? 1f
                    : 1f - Mathf.SmoothStep(edgeDropStart, 1f, radial01);
                float topProfile = Mathf.Clamp01((centerProfile + rimProfile) * edgeFade);
                float bottomProfile = undersideBreathing * Mathf.SmoothStep(0.25f, 0.85f, radial01) * edgeFade;

                source.y = bottomY + height * Mathf.Lerp(bottomProfile, topProfile, vertical01);
                deformedVertices[i] = source;
            }

            mesh.vertices = deformedVertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
        finally
        {
            deforming = false;
        }
    }
}
