using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
public sealed class MetaballIrregularPuddleMesh : MonoBehaviour
{
    [Header("Shape")]
    [SerializeField] private int seed = 18371;
    [SerializeField, Range(24, 160)] private int segments = 88;
    [SerializeField, Range(3, 20)] private int radialRings = 7;
    [SerializeField, Min(0.05f)] private float length = 1.02f;
    [SerializeField, Min(0.05f)] private float width = 0.42f;
    [SerializeField, Range(0f, 0.35f)] private float edgeIrregularity = 0.18f;
    [SerializeField, Range(0f, 0.3f)] private float lobeStrength = 0.12f;

    [Header("Silhouette Profile")]
    [SerializeField, Range(0f, 0.5f)] private float waistStrength = 0.16f;
    [SerializeField, Range(-0.5f, 0.5f)] private float waistOffset = 0.04f;
    [SerializeField, Range(0.08f, 0.6f)] private float waistWidth = 0.24f;
    [SerializeField, Range(0.6f, 1.4f)] private float leftLobeWidth = 1.06f;
    [SerializeField, Range(0.6f, 1.4f)] private float rightLobeWidth = 0.88f;
    [SerializeField, Range(-0.25f, 0.25f)] private float centerlineBend = 0.04f;

    [Header("Surface Tension")]
    [SerializeField, Range(0f, 0.035f)] private float rimHeight = 0.012f;
    [SerializeField, Range(0.01f, 0.12f)] private float rimWidth = 0.045f;
    [SerializeField, Range(0f, 0.025f)] private float centerSag = 0.004f;
    [SerializeField, Range(0f, 0.012f)] private float surfaceNoise = 0.0025f;
    [SerializeField, Range(0f, 0.04f)] private float skirtDepth = 0.012f;

    private Mesh generatedMesh;

    private void OnEnable()
    {
        Rebuild();
    }

    private void OnValidate()
    {
        segments = Mathf.Max(8, segments);
        radialRings = Mathf.Max(3, radialRings);
        length = Mathf.Max(0.05f, length);
        width = Mathf.Max(0.05f, width);
        rimWidth = Mathf.Min(rimWidth, Mathf.Min(length, width) * 0.22f);
        Rebuild();
    }

    [ContextMenu("Rebuild Puddle Mesh")]
    public void Rebuild()
    {
        EnsureMesh();

        int ringCount = radialRings;
        int topVertexCount = ringCount * segments;
        int skirtVertexStart = topVertexCount;
        int vertexCount = topVertexCount + segments;
        Vector3[] vertices = new Vector3[vertexCount];
        Vector2[] uvs = new Vector2[vertexCount];
        Color[] colors = new Color[vertexCount];

        float[] edgeRadii = BuildEdgeRadii();
        float halfLength = length * 0.5f;
        float halfWidth = width * 0.5f;

        for (int ring = 0; ring < ringCount; ring++)
        {
            float t = ring / (float)(ringCount - 1);
            float eased = Mathf.SmoothStep(0f, 1f, t);

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 outline = EvaluateOutlinePoint(angle, edgeRadii[i], halfLength, halfWidth);
                Vector2 position = Vector2.Lerp(dir * 0.035f * Mathf.Min(halfLength, halfWidth), outline, eased);

                float meniscusStart = 1f - Mathf.Clamp01(rimWidth / Mathf.Max(0.001f, Mathf.Min(length, width)));
                float contactStart = 1f - Mathf.Clamp01((rimWidth * 1.55f) / Mathf.Max(0.001f, Mathf.Min(length, width)));
                float meniscusT = Mathf.InverseLerp(meniscusStart, 1f, t);
                float meniscus = Mathf.SmoothStep(0f, 1f, meniscusT);
                float contactWetness = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contactStart, 1f, t));
                float thinFilmBody = Mathf.Lerp(1f, 0.34f, meniscus);
                float sag = -centerSag * (1f - t) * (1f - t);
                float ripple = SurfaceRipple(angle, t) * surfaceNoise;
                float y = sag + meniscus * rimHeight + ripple;

                int index = ring * segments + i;
                vertices[index] = new Vector3(position.x, y, position.y);
                uvs[index] = new Vector2(
                    0.5f + position.x / Mathf.Max(0.001f, length),
                    0.5f + position.y / Mathf.Max(0.001f, width));
                // Vertex colors provide stable liquid masks independent of the floor:
                // R = raised meniscus rim, G = radial position, B = wet contact fringe, A = thin body.
                colors[index] = new Color(meniscus, t, contactWetness, thinFilmBody);
            }
        }

        for (int i = 0; i < segments; i++)
        {
            Vector3 edge = vertices[(ringCount - 1) * segments + i];
            vertices[skirtVertexStart + i] = new Vector3(edge.x, edge.y - skirtDepth, edge.z);
            uvs[skirtVertexStart + i] = uvs[(ringCount - 1) * segments + i];
            colors[skirtVertexStart + i] = new Color(1f, 1f, 1f, 0.25f);
        }

        int topQuadCount = (ringCount - 1) * segments;
        int skirtQuadCount = segments;
        int[] triangles = new int[(topQuadCount + skirtQuadCount) * 6];
        int write = 0;

        for (int ring = 0; ring < ringCount - 1; ring++)
        {
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                int a = ring * segments + i;
                int b = ring * segments + next;
                int c = (ring + 1) * segments + i;
                int d = (ring + 1) * segments + next;

                triangles[write++] = a;
                triangles[write++] = b;
                triangles[write++] = c;
                triangles[write++] = b;
                triangles[write++] = d;
                triangles[write++] = c;
            }
        }

        int outerStart = (ringCount - 1) * segments;
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % segments;
            int topA = outerStart + i;
            int topB = outerStart + next;
            int bottomA = skirtVertexStart + i;
            int bottomB = skirtVertexStart + next;

            triangles[write++] = topA;
            triangles[write++] = bottomA;
            triangles[write++] = topB;
            triangles[write++] = topB;
            triangles[write++] = bottomA;
            triangles[write++] = bottomB;
        }

        generatedMesh.Clear();
        generatedMesh.name = "Generated Irregular Puddle Mesh";
        generatedMesh.vertices = vertices;
        generatedMesh.uv = uvs;
        generatedMesh.colors = colors;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();
    }

    public void Configure(int newSeed, float newLength, float newWidth, float newIrregularity, float newRimHeight, float newRimWidth)
    {
        seed = newSeed;
        length = newLength;
        width = newWidth;
        edgeIrregularity = newIrregularity;
        rimHeight = newRimHeight;
        rimWidth = newRimWidth;
        Rebuild();
    }

    public void ConfigureSilhouetteProfile(
        float newWaistStrength,
        float newWaistOffset,
        float newWaistWidth,
        float newLeftLobeWidth,
        float newRightLobeWidth,
        float newCenterlineBend)
    {
        waistStrength = Mathf.Clamp01(newWaistStrength);
        waistOffset = Mathf.Clamp(newWaistOffset, -0.5f, 0.5f);
        waistWidth = Mathf.Clamp(newWaistWidth, 0.08f, 0.6f);
        leftLobeWidth = Mathf.Clamp(newLeftLobeWidth, 0.6f, 1.4f);
        rightLobeWidth = Mathf.Clamp(newRightLobeWidth, 0.6f, 1.4f);
        centerlineBend = Mathf.Clamp(newCenterlineBend, -0.25f, 0.25f);
        Rebuild();
    }

    private void EnsureMesh()
    {
        MeshFilter filter = GetComponent<MeshFilter>();
        if (generatedMesh == null)
        {
            generatedMesh = new Mesh();
            generatedMesh.hideFlags = HideFlags.DontSave;
        }

        if (filter.sharedMesh != generatedMesh)
        {
            filter.sharedMesh = generatedMesh;
        }
    }

    private float[] BuildEdgeRadii()
    {
        float[] radii = new float[segments];
        float phaseA = seed * 0.017f;
        float phaseB = seed * 0.031f;
        float phaseC = seed * 0.047f;

        for (int i = 0; i < segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            float lobe =
                Mathf.Sin(angle * 2.0f + phaseA) * lobeStrength +
                Mathf.Sin(angle * 3.0f + phaseB) * edgeIrregularity * 0.55f +
                Mathf.Sin(angle * 5.0f + phaseC) * edgeIrregularity * 0.35f +
                Mathf.Sin(angle * 9.0f + phaseA * 0.7f) * edgeIrregularity * 0.16f;

            float dent = Mathf.Sin(angle * 7.0f + seed * 0.011f) > 0.86f ? -edgeIrregularity * 0.22f : 0f;
            float frontBias = Mathf.SmoothStep(0.18f, 1f, Mathf.Max(0f, -Mathf.Sin(angle)));
            float sideBias = Mathf.Abs(Mathf.Cos(angle));
            float chippedNoise =
                (Hash01(i * 37 + seed) - 0.5f) * edgeIrregularity * Mathf.Lerp(0.16f, 0.42f, frontBias) +
                (Hash01(i * 71 + seed * 3) - 0.5f) * edgeIrregularity * 0.13f;
            float frontNotch = Hash01(i * 19 + seed * 5) > 0.92f && frontBias > 0.2f
                ? -edgeIrregularity * Mathf.Lerp(0.16f, 0.34f, frontBias)
                : 0f;
            float sideBulge = sideBias > 0.82f
                ? (Hash01(i * 53 + seed * 7) - 0.38f) * edgeIrregularity * 0.24f
                : 0f;

            radii[i] = Mathf.Clamp(1f + lobe + dent + chippedNoise + frontNotch + sideBulge, 0.68f, 1.28f);
        }

        return SmoothCircular(radii, 2);
    }

    private Vector2 EvaluateOutlinePoint(float angle, float radiusScale, float halfLength, float halfWidth)
    {
        float axis = Mathf.Cos(angle);
        float side = Mathf.Sin(angle);
        float sideBlend = Mathf.InverseLerp(-1f, 1f, axis);
        float lobeWidth = Mathf.Lerp(leftLobeWidth, rightLobeWidth, sideBlend);
        float waistDistance = (axis - waistOffset) / Mathf.Max(0.08f, waistWidth);
        float waist = Mathf.Exp(-waistDistance * waistDistance) * waistStrength * Mathf.Pow(Mathf.Abs(side), 0.65f);
        float widthScale = Mathf.Max(0.46f, lobeWidth - waist);
        float bend = centerlineBend * (1f - axis * axis) * Mathf.Sin(angle * 0.5f + seed * 0.013f);

        return new Vector2(
            axis * halfLength * radiusScale,
            (side * widthScale + bend) * halfWidth * radiusScale);
    }

    private float SurfaceRipple(float angle, float radius)
    {
        return Mathf.Sin(angle * 4.0f + seed * 0.013f + radius * 2.1f)
            + Mathf.Cos(angle * 7.0f + seed * 0.019f - radius * 1.6f) * 0.45f;
    }

    private static float[] SmoothCircular(float[] values, int iterations)
    {
        float[] current = values;
        float[] next = new float[values.Length];

        for (int pass = 0; pass < iterations; pass++)
        {
            for (int i = 0; i < current.Length; i++)
            {
                float prev = current[(i - 1 + current.Length) % current.Length];
                float center = current[i];
                float following = current[(i + 1) % current.Length];
                next[i] = prev * 0.22f + center * 0.56f + following * 0.22f;
            }

            float[] swap = current;
            current = next;
            next = swap;
        }

        return current;
    }

    private static float Hash01(int value)
    {
        unchecked
        {
            uint x = (uint)value;
            x ^= x >> 16;
            x *= 0x7feb352dU;
            x ^= x >> 15;
            x *= 0x846ca68bU;
            x ^= x >> 16;
            return (x & 0x00FFFFFF) / 16777215f;
        }
    }
}
