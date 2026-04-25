using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class CreateLiquidMesh : MonoBehaviour
{
    public int resolution = 50;
    public float size = 2f;

    void Start()
    {
        GetComponent<MeshFilter>().mesh = CreateMesh();
    }

    Mesh CreateMesh()
    {
        Mesh mesh = new Mesh();
        int count = resolution + 1;
        Vector3[] verts = new Vector3[count * count];
        Vector2[] uvs = new Vector2[count * count];
        int[] tris = new int[resolution * resolution * 6];

        for (int y = 0; y < count; y++)
            for (int x = 0; x < count; x++)
            {
                int i = y * count + x;
                verts[i] = new Vector3((x / (float)resolution - 0.5f) * size, 0,
                                       (y / (float)resolution - 0.5f) * size);
                uvs[i] = new Vector2(x / (float)resolution, y / (float)resolution);
            }

        int t = 0;
        for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                int i = y * count + x;
                tris[t++] = i; tris[t++] = i + count; tris[t++] = i + 1;
                tris[t++] = i + 1; tris[t++] = i + count; tris[t++] = i + count + 1;
            }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        return mesh;
    }
}