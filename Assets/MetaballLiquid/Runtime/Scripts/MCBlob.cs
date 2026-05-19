/**
 * Metaball implementation by Brian R. Cowan http://www.briancowan.net/ 
 * Metaball tables at http://local.wasp.uwa.edu.au/~pbourke/geometry/polygonise/
 * Examples at http://www.briancowan.net/unity/fx
 *
 * Code provided as-is. You agree by using this code that I am not liable for any damage
 * it could possibly cause to you, your machine, or anything else. And the code is not meant
 * to be used for any medical uses or to run nuclear reactors or robots or such and so. 
 * 
 * Should be easily portable to any other language, all Unity Specific code is labeled so,
 * adapt it to any other environment. To use, attach the script to an empty object with a
 * Mesh Renderer and Mesh Filter. The created cubes will be one unit in size in XYZ.
 * Modify Update() and Start() to change the amount and movement and size of the blobs.
 *
 * Id love to see any project you use the code in.
 *
 * Mail any comments to: brian@briancowan.net (Vector or Vector426 on #otee-unity)
 *
 * Cheers & God bless
 */

/**
*There is a small bug in this code that produces 1 to 4 overlapping triangles 
*mostly in the centre of the mesh, sometimes on a side resulting in a white patch
*it appears in other shapes than Metaballs.
*if it's too hard to fix the code, scanning duplicate triangles is possible
*the duplicates occur in the 1st 4 triangles and anywhere after
*it seems the code doesn't check duplicates for the 1st 4 triangles
*the above issue is probably relate to the march() function doCube 1x time
*and then sending recurse() function docube in the same space
* so perhaps delete   if(doCube(cube)) {  condition in march() and just recurse
*also it processes 278700 pts instead of 32768 pts if made to march all spaces
*/

/*Unity Specific*/
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter))]
[RequireComponent(typeof(MeshRenderer))]
[ExecuteAlways]
public class MCBlob : MonoBehaviour
{
    /*Amount of cubes in X/Y/Z directions.
      domainHalfExtent defaults to .5f for the original one-unit lattice, and can be expanded
      for wide puddles so the generated surface does not get cut by the lattice boundary.
      remember to call Regen() if changing!
    */
    [SerializeField, Min(2)] private int _dimX = 30;
    [SerializeField, Min(2)] private int _dimY = 30;
    [SerializeField, Min(2)] private int _dimZ = 30;
    [SerializeField, Range(0.5f, 0.8f)] private float domainHalfExtent = 0.5f;

    public int dimX
    {
        get { return _dimX; }
        set { _dimX = Mathf.Max(2, value); Regen(); }
    }
    public int dimY
    {
        get { return _dimY; }
        set { _dimY = Mathf.Max(2, value); Regen(); }
    }
    public int dimZ
    {
        get { return _dimZ; }
        set { _dimZ = Mathf.Max(2, value); Regen(); }
    }
    public float DomainHalfExtent => domainHalfExtent;

    public void SetDomainHalfExtent(float value)
    {
        float next = Mathf.Clamp(value, 0.5f, 0.8f);
        if (Mathf.Approximately(domainHalfExtent, next))
        {
            return;
        }

        domainHalfExtent = next;
        Regen();
        if (isActiveAndEnabled && blobs != null && blobs.Length > 0)
        {
            RebuildMesh();
        }
    }
    /*Blobs are a staggered array of floats, where first index is blob, and second is 0=x, 1=y 2=z 3=power
      Multidim might be slightly faster, but staggered made the code a little cleaner IMO*/
    public float[][] blobs;

    /*Cutoff intensity, where the surface of mesh will be created*/
    [Min(0.001f)]
    public float isoLevel = 2.25f;

    /*Scratch buffers for Vertices/Normals/Tris */
    private Vector3[] newVertex;
    private Vector3[] newNormal;
    private int[] newTri;

    /*Pointer into scratch buffers for tris and vertices(also used for UVs and Normals)
      at the end of a frame it will give the total amount of each*/
    private int triP = 0;
    private int vertP = 0;

    /*Generated at startup for dimX,dimY,dimZ, 
      all the points, edges, cubes in the 3D lattice*/
    private mcPoint[] _points;
    private mcEdge[] _edges;
    private mcCube[] _cubes;


    /*Scratch buffers for use within functions, to eliminate the usage of new almost entirely each frame*/
    private Vector3[] tada;
    private Vector2[] tada2;
    private int tadac, tadac2;
    private int tadam = 50000;

    /*Current frame counter*/
    private int pctr = 0;

    [Header("Blob Sources")]
    [SerializeField] private bool autoCollectSources = true;
    [SerializeField] private SphereCollider[] BlobObjectsLocations;

    [Header("Runtime Mesh")]
    [SerializeField] private bool autoUpdateMesh = false;
    [SerializeField] private bool rebuildOnEnable = true;
    [SerializeField] private bool updateInEditMode = true;
    [SerializeField] private bool rebuildWhenSourcesMoveInEditMode = true;
    [SerializeField] private bool generateTangents = false;

    [Header("Mesh Finish")]
    [SerializeField, Range(0, 4)] private int smoothingIterations = 1;
    [SerializeField, Range(0f, 0.75f)] private float smoothingStrength = 0.22f;
    [SerializeField, Range(0, 2)] private int surfaceSubdivisionIterations = 2;
    [SerializeField, Range(0, 4)] private int surfaceProjectionSteps = 3;

    [Header("Scene View Preview")]
    [SerializeField] private bool drawSceneViewPreview = false;
    [SerializeField] private Color sceneViewPreviewColor = new Color(0.3f, 0.85f, 1f, 0.16f);
    [SerializeField] private Color sceneViewPreviewOutlineColor = new Color(0.3f, 0.95f, 1f, 0.85f);
    [SerializeField, Min(0.001f)] private float sceneViewPreviewHeight = 0.01f;

    private MeshFilter meshFilter;
    private Mesh dynamicMesh;
    private Vector3[] lastSourcePositions;
    private Vector3[] lastSourceScales;
    private float[] lastSourceRadii;
    private Vector3[] smoothAccumulation;
    private Vector3[] smoothScratch;
    private int[] smoothNeighborCounts;
    private Vector3[] subdivisionVertices;
    private int[] subdivisionTriangles;
    private readonly Dictionary<long, int> subdivisionEdgeCache = new();

    private void Reset()
    {
        CollectBlobSources();
    }

    private void OnEnable()
    {
        if (autoCollectSources || BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            CollectBlobSources();
        }

        EnsureMesh();
        UpdateBlobs();

        if (rebuildOnEnable)
        {
            RebuildMesh();
        }
    }

    private void OnDisable()
    {
        if (dynamicMesh == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(dynamicMesh);
        }
        else
        {
            DestroyImmediate(dynamicMesh);
        }

        dynamicMesh = null;
    }

    private void OnValidate()
    {
        _dimX = Mathf.Max(2, _dimX);
        _dimY = Mathf.Max(2, _dimY);
        _dimZ = Mathf.Max(2, _dimZ);
        domainHalfExtent = Mathf.Clamp(domainHalfExtent, 0.5f, 0.8f);
        isoLevel = Mathf.Max(0.001f, isoLevel);
        sceneViewPreviewHeight = Mathf.Max(0.001f, sceneViewPreviewHeight);
    }

    private void OnDrawGizmos()
    {
        DrawSceneViewPreview();
    }

    private void DrawSceneViewPreview()
    {
        if (!drawSceneViewPreview)
        {
            return;
        }

        if (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            CollectBlobSources();
        }

        if (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            return;
        }

        if (!TryGetSourceBounds(out Bounds localBounds))
        {
            return;
        }

        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;

        Vector3 center = localBounds.center;
        center.y = Mathf.Max(localBounds.min.y, 0f) + sceneViewPreviewHeight * 0.5f;
        Vector3 size = new Vector3(
            Mathf.Max(0.01f, localBounds.size.x),
            sceneViewPreviewHeight,
            Mathf.Max(0.01f, localBounds.size.z));

        Gizmos.color = sceneViewPreviewColor;
        Gizmos.DrawCube(center, size);

        Gizmos.color = sceneViewPreviewOutlineColor;
        DrawPreviewEllipse(center, size);

        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }

    private bool TryGetSourceBounds(out Bounds localBounds)
    {
        localBounds = default;
        bool hasBounds = false;

        for (int i = 0; i < BlobObjectsLocations.Length; i++)
        {
            SphereCollider source = BlobObjectsLocations[i];
            if (source == null)
            {
                continue;
            }

            float radius = source.radius * Mathf.Max(
                source.transform.localScale.x,
                Mathf.Max(source.transform.localScale.y, source.transform.localScale.z));
            Vector3 center = source.transform.localPosition + source.center;
            Bounds sourceBounds = new Bounds(center, Vector3.one * radius * 2f);

            if (!hasBounds)
            {
                localBounds = sourceBounds;
                hasBounds = true;
            }
            else
            {
                localBounds.Encapsulate(sourceBounds);
            }
        }

        return hasBounds;
    }

    private static void DrawPreviewEllipse(Vector3 center, Vector3 size)
    {
        const int segments = 64;
        float radiusX = size.x * 0.5f;
        float radiusZ = size.z * 0.5f;
        Vector3 previous = center + new Vector3(radiusX, 0f, 0f);

        for (int i = 1; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(
                Mathf.Cos(angle) * radiusX,
                0f,
                Mathf.Sin(angle) * radiusZ);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private void CollectBlobSources()
    {
        BlobObjectsLocations = GetComponentsInChildren<SphereCollider>();
    }

    private void UpdateBlobs()
    {
        if (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            blobs = null;
            ClearMesh();
            return;
        }

        if (blobs == null || blobs.Length != BlobObjectsLocations.Length)
        {
            blobs = new float[BlobObjectsLocations.Length][];
            for (int i = 0; i < blobs.Length; i++)
            {
                blobs[i] = new float[] {
                    BlobObjectsLocations[i].transform.localPosition.x,
                    BlobObjectsLocations[i].transform.localPosition.y,
                    BlobObjectsLocations[i].transform.localPosition.z,
                    BlobObjectsLocations[i].radius * BlobObjectsLocations[i].transform.localScale.x * 2
                };
            }
            Regen();
        }
        else
        {
            for (int i = 0; i < blobs.Length; i++)
            {
                blobs[i][0] = BlobObjectsLocations[i].transform.localPosition.x;
                blobs[i][1] = BlobObjectsLocations[i].transform.localPosition.y;
                blobs[i][2] = BlobObjectsLocations[i].transform.localPosition.z;
                blobs[i][3] = BlobObjectsLocations[i].radius * BlobObjectsLocations[i].transform.localScale.x * 2;
            }
        }
    }

    public void RefreshBlobSources()
    {
        CollectBlobSources();
        blobs = null;
        UpdateBlobs();
        RebuildMesh();
    }

    [ContextMenu("Rebuild Mesh Now")]
    public void RebuildMesh()
    {
        doFrame();
        CaptureSourceSnapshot();
    }

    public void SetAutoUpdateMesh(bool enabled)
    {
        autoUpdateMesh = enabled;
    }

    public void FreezeMesh()
    {
        autoUpdateMesh = false;
    }

    public void SetMeshSmoothing(int iterations, float strength)
    {
        smoothingIterations = Mathf.Clamp(iterations, 0, 4);
        smoothingStrength = Mathf.Clamp(strength, 0f, 0.75f);
    }

    public void SetSurfaceSubdivision(int iterations, int projectionSteps)
    {
        surfaceSubdivisionIterations = Mathf.Clamp(iterations, 0, 2);
        surfaceProjectionSteps = Mathf.Clamp(projectionSteps, 0, 4);
    }


    //Unity and Sample specific
    private void LateUpdate()
    {
        if (!Application.isPlaying && !updateInEditMode)
        {
            return;
        }

        if (autoCollectSources && (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0))
        {
            CollectBlobSources();
        }

        bool shouldRebuild = autoUpdateMesh
            || (!Application.isPlaying
                && rebuildWhenSourcesMoveInEditMode
                && HaveSourcesChangedSinceLastRebuild());

        if (!shouldRebuild)
        {
            return;
        }

        UpdateBlobs();
        doFrame();
        CaptureSourceSnapshot();
    }

    private bool HaveSourcesChangedSinceLastRebuild()
    {
        if (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            return false;
        }

        if (lastSourcePositions == null
            || lastSourceScales == null
            || lastSourceRadii == null
            || lastSourcePositions.Length != BlobObjectsLocations.Length)
        {
            return true;
        }

        const float positionEpsilon = 0.000001f;
        const float radiusEpsilon = 0.00001f;
        for (int i = 0; i < BlobObjectsLocations.Length; i++)
        {
            SphereCollider source = BlobObjectsLocations[i];
            if (source == null)
            {
                return true;
            }

            Transform sourceTransform = source.transform;
            if ((sourceTransform.localPosition - lastSourcePositions[i]).sqrMagnitude > positionEpsilon)
            {
                return true;
            }

            if ((sourceTransform.localScale - lastSourceScales[i]).sqrMagnitude > positionEpsilon)
            {
                return true;
            }

            if (Mathf.Abs(source.radius - lastSourceRadii[i]) > radiusEpsilon)
            {
                return true;
            }
        }

        return false;
    }

    private void CaptureSourceSnapshot()
    {
        if (BlobObjectsLocations == null || BlobObjectsLocations.Length == 0)
        {
            lastSourcePositions = null;
            lastSourceScales = null;
            lastSourceRadii = null;
            return;
        }

        int count = BlobObjectsLocations.Length;
        if (lastSourcePositions == null || lastSourcePositions.Length != count)
        {
            lastSourcePositions = new Vector3[count];
            lastSourceScales = new Vector3[count];
            lastSourceRadii = new float[count];
        }

        for (int i = 0; i < count; i++)
        {
            SphereCollider source = BlobObjectsLocations[i];
            if (source == null)
            {
                continue;
            }

            lastSourcePositions[i] = source.transform.localPosition;
            lastSourceScales[i] = source.transform.localScale;
            lastSourceRadii[i] = source.radius;
        }
    }

    /*Cube Class*/
    private class mcCube
    {

        public mcCube()
        {
            cntr = 0;
            edges = new mcEdge[12];
            for (int i = 0; i < 12; i++)
            {
                edges[i] = null;
            }
            points = new mcPoint[8];
        }


        /*12 Edges, see march() for their positioning*/
        public mcEdge[] edges;

        /*8 Points, see march() for their positioning*/
        public mcPoint[] points;

        /*last frame this cube was processed*/
        public int cntr;

        /*Pointers into the latice array*/
        public int px;
        public int py;
        public int pz;
    }

    /*Edge class*/
    private class mcEdge
    {

        /*the vector of the calculated point*/
        public Vector3 v3;

        /*index into newVertex/Normal/Uv of calculated point*/
        public int vi;

        /*Last frame this was calculated at*/
        public int cntr;

        /*axis of edge*/
        public int axisI;

        public mcEdge(int axisI)
        {
            this.cntr = 0;
            this.axisI = axisI;
        }

    }

    /*Point (in lattice) class*/
    public class mcPoint
    {



        /*Calculated Intensity or Power of point*/
        public float _i;

        public int px, py, pz;

        private MCBlob mcblob;

        public int cntr;

        /*Object Space position of point*/
        public float[] index;


        public mcPoint(float x, float y, float z, int px, int py, int pz, MCBlob thismcblob)
        {
            this.index = new float[3];
            index[0] = x; index[1] = y; index[2] = z;

            this.px = px;
            this.py = py;
            this.pz = pz;
            this.cntr = 0;
            this.mcblob = thismcblob;
        }

        /*Axis letter accessors*/
        public float x
        {
            get { return index[0]; }
            set { index[0] = value; }
        }
        public float y
        {
            get { return index[1]; }
            set { index[1] = value; }
        }
        public float z
        {
            get { return index[2]; }
            set { index[2] = value; }
        }



        /*Calculate the power of a point only if it hasn't been calculated already for this frame*/
        public float i()
        {
            float pwr;
            if (cntr < mcblob.pctr)
            {
                cntr = mcblob.pctr;
                pwr = 0f;
                for (int jc = 0; jc < this.mcblob.blobs.Length; jc++)
                {
                    float[] pb = this.mcblob.blobs[jc];
                    float dx = pb[0] - this.x;
                    float dy = pb[1] - this.y;
                    float dz = pb[2] - this.z;
                    float sqrDistance = (dx * dx) + (dy * dy) + (dz * dz);
                    float distance = Mathf.Sqrt(Mathf.Max(0.000001f, sqrDistance));
                    pwr += pb[3] / distance;
                }
                this._i = MCBlob.IsFinite(pwr) ? pwr : 0f;
            }
            return this._i;
        }

        public float this[int idx]
        {
            get
            {
                return index[idx];
            }
            set
            {
                index[idx] = value;
            }
        }
    }

    /* Normals are calculated by 'averaging' all the derivatives of the Blob power functions*/
    private Vector3 calcNormal(Vector3 pnt)
    {
        int jc;
        Vector3 result = TakeTada();
        result.x = 0; result.y = 0; result.z = 0;
        for (jc = 0; jc < blobs.Length; jc++)
        {
            float[] pb = blobs[jc];

            Vector3 current = TakeTada();
            current.x = pnt.x - pb[0];
            current.y = pnt.y - pb[1];
            current.z = pnt.z - pb[2];
            float mag = current.magnitude;
            if (mag < 0.00001f)
            {
                continue;
            }

            float pwr = .5f * (1f / (mag * mag * mag)) * pb[3];
            result = result + (current * pwr);
        }
        return SafeNormalized(result, Vector3.up);
    }


    /*Given xyz indices into lattice, return referring cube */
    private mcCube getCube(int x, int y, int z)
    {
        if (x < 0 || y < 0 || z < 0 || x >= dimX || y >= dimY || z >= dimZ) { return null; }
        return _cubes[z + (y * (dimZ)) + (x * (dimZ) * (dimY))];
    }

    /*Given xyz indices into lattice, return referring vertex */
    private mcPoint getPoint(int x, int y, int z)
    {
        if (x < 0 || y < 0 || z < 0 || x > dimX || y > dimY || z > dimZ) { return null; }
        return _points[z + (y * (dimZ + 1)) + (x * (dimZ + 1) * (dimY + 1))];
    }

    /*Return the interpolated position of point on an Axis*/
    private Vector3 mPos(mcPoint a, mcPoint b, int axisI)
    {
        axisI = Mathf.Clamp(axisI, 0, 2);
        float ai = a.i();
        float bi = b.i();
        float denominator = bi - ai;
        float mu = IsFinite(denominator) && Mathf.Abs(denominator) > 0.00001f
            ? (isoLevel - ai) / denominator
            : 0.5f;
        if (!IsFinite(mu))
        {
            mu = 0.5f;
        }

        mu = Mathf.Clamp01(mu);

        Vector3 tmp = TakeTada();
        tmp[0] = a[0]; tmp[1] = a[1]; tmp[2] = a[2];
        tmp[axisI] = a[axisI] + (mu * (b[axisI] - a[axisI]));

        return tmp;
    }

    /*If an edge of a cube has not been processed, find the interpolated point for 
      that edge (assumes the boundary crosses the edge) and compute the normal
      for that point, as well as assigning it an index into the vertex list*/
    private void genEdge(mcCube cube, int edgei, int p1i, int p2i)
    {
        Vector3 v;
        mcEdge e = cube.edges[edgei];
        if (e == null
            || e.axisI < 0
            || e.axisI > 2
            || cube.points[p1i] == null
            || cube.points[p2i] == null)
        {
            return;
        }

        if (e.cntr < pctr)
        {

            v = mPos(cube.points[p1i], cube.points[p2i], e.axisI);
            e.v3 = v;
            EnsureGeneratedVertexCapacity(vertP + 1);
            e.vi = vertP;
            newNormal[vertP] = calcNormal(v);
            newVertex[vertP++] = v;
            e.cntr = pctr;

        }

    }

    /*Calculate a cube:
      First set a boolean pointer made up of all the vertices within the cube
      then (if not all in or out of the surface) go through all the edges that 
      are crossed by the surface and make sure that a vertex&normal is assigned 
      at the point of crossing. Then add all the triangles that cover the surface
      within the cube.
      Returns true if the surface crosses the cube, false otherwise.*/
    private bool doCube(mcCube cube)
    {
        int edgec, vertc;
        edgec = 0; vertc = 0;

        int cubeIndex = 0;

        if (cube.points[0].i() > isoLevel) { cubeIndex |= 1; }
        if (cube.points[1].i() > isoLevel) { cubeIndex |= 2; }
        if (cube.points[2].i() > isoLevel) { cubeIndex |= 4; }
        if (cube.points[3].i() > isoLevel) { cubeIndex |= 8; }
        if (cube.points[4].i() > isoLevel) { cubeIndex |= 16; }
        if (cube.points[5].i() > isoLevel) { cubeIndex |= 32; }
        if (cube.points[6].i() > isoLevel) { cubeIndex |= 64; }
        if (cube.points[7].i() > isoLevel) { cubeIndex |= 128; }

        int edgeIndex = edgeTable[cubeIndex];
        edgec += edgeIndex;
        if (edgeIndex != 0)
        {
            if ((edgeIndex & 1) > 0) { genEdge(cube, 0, 0, 1); }
            if ((edgeIndex & 2) > 0) { genEdge(cube, 1, 1, 2); }
            if ((edgeIndex & 4) > 0) { genEdge(cube, 2, 2, 3); }
            if ((edgeIndex & 0x8) > 0) { genEdge(cube, 3, 3, 0); }
            if ((edgeIndex & 0x10) > 0) { genEdge(cube, 4, 4, 5); }
            if ((edgeIndex & 0x20) > 0) { genEdge(cube, 5, 5, 6); }
            if ((edgeIndex & 0x40) > 0) { genEdge(cube, 6, 6, 7); }
            if ((edgeIndex & 0x80) > 0) { genEdge(cube, 7, 7, 4); }
            if ((edgeIndex & 0x100) > 0) { genEdge(cube, 8, 0, 4); }
            if ((edgeIndex & 0x200) > 0) { genEdge(cube, 9, 1, 5); }
            if ((edgeIndex & 0x400) > 0) { genEdge(cube, 10, 2, 6); }
            if ((edgeIndex & 0x800) > 0) { genEdge(cube, 11, 3, 7); }

            int tpi = 0;
            int tmp;
            while (triTable[cubeIndex, tpi] != -1)
            {
                EnsureGeneratedTriangleCapacity(triP + 3);
                tmp = cube.edges[triTable[cubeIndex, tpi + 2]].vi;
                newTri[triP++] = tmp; vertc += tmp;
                tmp = cube.edges[triTable[cubeIndex, tpi + 1]].vi;
                newTri[triP++] = tmp; vertc += tmp;
                tmp = cube.edges[triTable[cubeIndex, tpi]].vi;
                newTri[triP++] = tmp; vertc += tmp;
                tpi += 3;
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    /*Recurse all the neighboring cubes where thy contain part of the surface*/
    /*Counter to see how many cubes where processed*/
    int cubec;
    private readonly Stack<mcCube> cubeTraversalStack = new Stack<mcCube>(1024);

    private void recurseCube(mcCube cube)
    {
        if (cube == null)
        {
            return;
        }

        cube.cntr = pctr;
        cubeTraversalStack.Clear();
        cubeTraversalStack.Push(cube);

        while (cubeTraversalStack.Count > 0)
        {
            cube = cubeTraversalStack.Pop();
            int jx = cube.px;
            int jy = cube.py;
            int jz = cube.pz;
            cubec++;

            /* Test 6 axis cases. This seems to work well, no need to test all 26 cases */
            QueueSurfaceCube(jx + 1, jy, jz);
            QueueSurfaceCube(jx - 1, jy, jz);
            QueueSurfaceCube(jx, jy + 1, jz);
            QueueSurfaceCube(jx, jy - 1, jz);
            QueueSurfaceCube(jx, jy, jz + 1);
            QueueSurfaceCube(jx, jy, jz - 1);
        }
    }

    private void QueueSurfaceCube(int x, int y, int z)
    {
        mcCube nCube = getCube(x, y, z);
        if (nCube == null || nCube.cntr >= pctr)
        {
            return;
        }

        nCube.cntr = pctr;
        if (doCube(nCube))
        {
            cubeTraversalStack.Push(nCube);
        }
    }

    /*Go through all the Blobs, and travel from the center outwards in a negative Z direction
    until we reach the surface, then begin to recurse around the surface. This isn't flawless
    if the blob isn't completely within the lattice boundaries in the minimal Z axis and no
    other blob that does check out is in contact with it. The blob will dissapear, but otherwise
    works well*/
    private void march()
    {
        int i, jx, jy, jz;
        float domainSize = domainHalfExtent * 2f;
        for (i = 0; i < blobs.Length; i++)
        {
            float[] pb = blobs[i];
            jx = Mathf.Clamp((int)(((pb[0] / domainSize) + .5f) * dimX), 0, dimX - 1);
            jy = Mathf.Clamp((int)(((pb[1] / domainSize) + .5f) * dimY), 0, dimY - 1);
            jz = Mathf.Clamp((int)(((pb[2] / domainSize) + .5f) * dimZ), 0, dimZ - 1);


            while (jz >= 0)
            {
                mcCube cube = getCube(jx, jy, jz);
                if (cube != null && cube.cntr < pctr)
                {
                    if (doCube(cube))
                    {
                        recurseCube(cube);
                        jz = -1;
                    }
                    cube.cntr = pctr;
                }
                else
                {
                    jz = -1;
                }
                jz -= 1;
            }
        }


    }




    /*Unity and Sample Specific, scratch caches to not reallocate vertices/tris/etc...*/
    Vector3[] fv, fn;
    int[] ft;
    Vector2[] fuv;

    /*Unity and Sample Specific*/
    private void renderMesh()
    {
        int i;

        EnsureRenderBufferCapacity();

        /*Clear the Vertices that don't have any real information assigned to them */
        for (i = 0; i < vertP; i++)
        {
            fv[i] = IsFinite(newVertex[i]) ? newVertex[i] : Vector3.zero;
            fn[i] = newNormal[i];
            fuv[i] = TakeTada2();
            fn[i] = SafeNormalized(fn[i], Vector3.up);
            Vector3 fuvt = SafeNormalized(transform.TransformDirection(fn[i]), Vector3.up);
            fuv[i].x = (fuvt.x + 1f) * .5f; fuv[i].y = (fuvt.y + 1f) * .5f;
        }
        //							  fuv[i].x=fn[i].x;fuv[i].y=fn[i].y;}

        for (i = vertP; i < fv.Length; i++)
        {
            fv[i][0] = 0; fn[i][0] = 0; fuv[i][0] = 0;
            fv[i][1] = 0; fn[i][1] = 0; fuv[i][1] = 0;
            fv[i][2] = 0;
        }


        for (i = 0; i < triP; i++)
        {
            int vertexIndex = newTri[i];
            ft[i] = vertexIndex >= 0 && vertexIndex < vertP ? vertexIndex : 0;
        }
        for (i = triP; i < ft.Length; i++) { ft[i] = 0; }

        SubdivideSurfaceIfNeeded();
        SmoothGeneratedMeshIfNeeded();
        RecalculateRenderNormalsAndUvs();
        SanitizeRenderNormalsAndUvs();

        Mesh mesh = EnsureMesh();

        mesh.Clear(false);
        if (vertP <= 0 || triP <= 0)
        {
            mesh.RecalculateBounds();
            return;
        }

        mesh.indexFormat = vertP > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(fv, 0, vertP);
        mesh.SetUVs(0, fuv, 0, vertP);
        mesh.SetTriangles(ft, 0, triP, 0, true, 0);
        mesh.SetNormals(fn, 0, vertP);
        mesh.RecalculateBounds();
        if (generateTangents)
        {
            mesh.RecalculateTangents();
        }
        /*For Disco Ball Effect*/
        //mesh.RecalculateNormals();	


    }

    private void SmoothGeneratedMeshIfNeeded()
    {
        if (smoothingIterations <= 0 || smoothingStrength <= 0f || vertP <= 0 || triP <= 0)
        {
            return;
        }

        EnsureSmoothingBufferCapacity(vertP);
        for (int iteration = 0; iteration < smoothingIterations; iteration++)
        {
            System.Array.Clear(smoothAccumulation, 0, vertP);
            System.Array.Clear(smoothNeighborCounts, 0, vertP);

            for (int triangleIndex = 0; triangleIndex + 2 < triP; triangleIndex += 3)
            {
                int a = ft[triangleIndex];
                int b = ft[triangleIndex + 1];
                int c = ft[triangleIndex + 2];
                if (!IsValidVertexIndex(a) || !IsValidVertexIndex(b) || !IsValidVertexIndex(c))
                {
                    continue;
                }

                AccumulateNeighbor(a, b);
                AccumulateNeighbor(a, c);
                AccumulateNeighbor(b, a);
                AccumulateNeighbor(b, c);
                AccumulateNeighbor(c, a);
                AccumulateNeighbor(c, b);
            }

            for (int vertexIndex = 0; vertexIndex < vertP; vertexIndex++)
            {
                int neighborCount = smoothNeighborCounts[vertexIndex];
                if (neighborCount == 0)
                {
                    smoothScratch[vertexIndex] = fv[vertexIndex];
                    continue;
                }

                Vector3 average = smoothAccumulation[vertexIndex] / neighborCount;
                smoothScratch[vertexIndex] = Vector3.Lerp(fv[vertexIndex], average, smoothingStrength);
            }

            for (int vertexIndex = 0; vertexIndex < vertP; vertexIndex++)
            {
                fv[vertexIndex] = smoothScratch[vertexIndex];
            }
        }
    }

    private void SubdivideSurfaceIfNeeded()
    {
        int iterations = Mathf.Clamp(surfaceSubdivisionIterations, 0, 2);
        if (iterations <= 0 || vertP <= 0 || triP <= 0)
        {
            return;
        }

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            EnsureSubdivisionVertexCapacity(vertP + triP);
            EnsureSubdivisionTriangleCapacity(triP * 4);
            System.Array.Copy(fv, subdivisionVertices, vertP);
            subdivisionEdgeCache.Clear();

            int nextVertexCount = vertP;
            int nextTriangleCount = 0;

            for (int triangleIndex = 0; triangleIndex + 2 < triP; triangleIndex += 3)
            {
                int a = ft[triangleIndex];
                int b = ft[triangleIndex + 1];
                int c = ft[triangleIndex + 2];
                if (!IsValidVertexIndex(a) || !IsValidVertexIndex(b) || !IsValidVertexIndex(c))
                {
                    continue;
                }

                int ab = GetSubdivisionMidpoint(a, b, ref nextVertexCount);
                int bc = GetSubdivisionMidpoint(b, c, ref nextVertexCount);
                int ca = GetSubdivisionMidpoint(c, a, ref nextVertexCount);

                AddSubdivisionTriangle(a, ab, ca, ref nextTriangleCount);
                AddSubdivisionTriangle(ab, b, bc, ref nextTriangleCount);
                AddSubdivisionTriangle(ca, bc, c, ref nextTriangleCount);
                AddSubdivisionTriangle(ab, bc, ca, ref nextTriangleCount);
            }

            vertP = nextVertexCount;
            triP = nextTriangleCount;
            EnsureRenderBufferCapacity();
            System.Array.Copy(subdivisionVertices, fv, vertP);
            System.Array.Copy(subdivisionTriangles, ft, triP);
        }
    }

    private int GetSubdivisionMidpoint(int a, int b, ref int nextVertexCount)
    {
        long key = MakeEdgeKey(a, b);
        if (subdivisionEdgeCache.TryGetValue(key, out int existingIndex))
        {
            return existingIndex;
        }

        EnsureSubdivisionVertexCapacity(nextVertexCount + 1);
        Vector3 midpoint = (fv[a] + fv[b]) * 0.5f;
        midpoint = ProjectPointToSurface(midpoint);
        int newIndex = nextVertexCount++;
        subdivisionVertices[newIndex] = midpoint;
        subdivisionEdgeCache.Add(key, newIndex);
        return newIndex;
    }

    private void AddSubdivisionTriangle(int a, int b, int c, ref int nextTriangleCount)
    {
        EnsureSubdivisionTriangleCapacity(nextTriangleCount + 3);
        subdivisionTriangles[nextTriangleCount++] = a;
        subdivisionTriangles[nextTriangleCount++] = b;
        subdivisionTriangles[nextTriangleCount++] = c;
    }

    private Vector3 ProjectPointToSurface(Vector3 point)
    {
        int steps = Mathf.Clamp(surfaceProjectionSteps, 0, 4);
        if (steps <= 0 || blobs == null || blobs.Length == 0)
        {
            return point;
        }

        float domainSize = domainHalfExtent * 2f;
        float maxStep = domainSize / Mathf.Max(dimX, Mathf.Max(dimY, dimZ)) * 1.8f;
        for (int i = 0; i < steps; i++)
        {
            float field = EvaluateField(point);
            Vector3 outward = EvaluateOutwardGradient(point);
            float gradientMagnitude = outward.magnitude;
            if (gradientMagnitude < 0.00001f)
            {
                break;
            }

            float signedDistance = Mathf.Clamp((field - isoLevel) / gradientMagnitude, -maxStep, maxStep);
            point += SafeNormalized(outward, Vector3.zero) * signedDistance;
        }

        return point;
    }

    private float EvaluateField(Vector3 point)
    {
        float result = 0f;
        for (int i = 0; i < blobs.Length; i++)
        {
            float[] source = blobs[i];
            float dx = point.x - source[0];
            float dy = point.y - source[1];
            float dz = point.z - source[2];
            float distance = Mathf.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (distance < 0.00001f)
            {
                continue;
            }

            result += source[3] / distance;
        }

        return result;
    }

    private Vector3 EvaluateOutwardGradient(Vector3 point)
    {
        Vector3 result = Vector3.zero;
        for (int i = 0; i < blobs.Length; i++)
        {
            float[] source = blobs[i];
            Vector3 delta = new(point.x - source[0], point.y - source[1], point.z - source[2]);
            float distance = delta.magnitude;
            if (distance < 0.00001f)
            {
                continue;
            }

            result += delta * (source[3] / (distance * distance * distance));
        }

        return result;
    }

    private static long MakeEdgeKey(int a, int b)
    {
        if (a > b)
        {
            (a, b) = (b, a);
        }

        return ((long)a << 32) | (uint)b;
    }

    private void RecalculateRenderNormalsAndUvs()
    {
        for (int i = 0; i < vertP; i++)
        {
            fn[i] = SafeNormalized(calcNormal(fv[i]), Vector3.up);
            Vector3 fuvt = SafeNormalized(transform.TransformDirection(fn[i]), Vector3.up);
            fuv[i].x = (fuvt.x + 1f) * 0.5f;
            fuv[i].y = (fuvt.y + 1f) * 0.5f;
        }
    }

    private void SanitizeRenderNormalsAndUvs()
    {
        for (int i = 0; i < vertP; i++)
        {
            fn[i] = SafeNormalized(fn[i], Vector3.up);
            Vector3 fuvt = SafeNormalized(transform.TransformDirection(fn[i]), Vector3.up);
            fuv[i].x = (fuvt.x + 1f) * 0.5f;
            fuv[i].y = (fuvt.y + 1f) * 0.5f;
        }
    }

    private static Vector3 SafeNormalized(Vector3 value, Vector3 fallback)
    {
        if (!IsFinite(value))
        {
            return fallback;
        }

        float sqrMagnitude = value.sqrMagnitude;
        if (sqrMagnitude < 0.0000000001f)
        {
            return fallback;
        }

        return value / Mathf.Sqrt(sqrMagnitude);
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x)
            && !float.IsNaN(value.y)
            && !float.IsNaN(value.z)
            && !float.IsInfinity(value.x)
            && !float.IsInfinity(value.y)
            && !float.IsInfinity(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private bool IsValidVertexIndex(int index)
    {
        return index >= 0 && index < vertP;
    }

    private void AccumulateNeighbor(int vertexIndex, int neighborIndex)
    {
        smoothAccumulation[vertexIndex] += fv[neighborIndex];
        smoothNeighborCounts[vertexIndex]++;
    }

    private void EnsureSmoothingBufferCapacity(int required)
    {
        if (smoothAccumulation != null && smoothAccumulation.Length >= required)
        {
            return;
        }

        int nextLength = Mathf.Max(required, smoothAccumulation != null ? smoothAccumulation.Length * 2 : 1024);
        System.Array.Resize(ref smoothAccumulation, nextLength);
        System.Array.Resize(ref smoothScratch, nextLength);
        System.Array.Resize(ref smoothNeighborCounts, nextLength);
    }

    private void EnsureSubdivisionVertexCapacity(int required)
    {
        if (subdivisionVertices != null && subdivisionVertices.Length >= required)
        {
            return;
        }

        int nextLength = Mathf.Max(required, subdivisionVertices != null ? subdivisionVertices.Length * 2 : 1024);
        System.Array.Resize(ref subdivisionVertices, nextLength);
    }

    private void EnsureSubdivisionTriangleCapacity(int required)
    {
        if (subdivisionTriangles != null && subdivisionTriangles.Length >= required)
        {
            return;
        }

        int nextLength = Mathf.Max(required, subdivisionTriangles != null ? subdivisionTriangles.Length * 2 : 1024);
        System.Array.Resize(ref subdivisionTriangles, nextLength);
    }

    /*What is needed to do every frame for the calculation and rendering of the Metaballs*/
    void doFrame()
    {
        if (blobs != null && blobs.Length > 0)
        {
            tadac = 0;
            tadac2 = 0;
            cubec = 0;
            pctr++;
            triP = 0;
            vertP = 0;
            march();
            renderMesh();
        }
    }

    /*Regenerate Lattice and Connections, when changing Dimensions of Lattice*/
    void Regen()
    {
        startObjs();
        startEngine();
    }


    /*Unity Specific starting of engine*/
    void startEngine()
    {
        EnsureMesh();
    }

    private Mesh EnsureMesh()
    {
        if (meshFilter == null)
        {
            meshFilter = GetComponent<MeshFilter>();
        }

        if (dynamicMesh == null)
        {
            dynamicMesh = new Mesh
            {
                name = "Generated Metaball Surface",
                indexFormat = IndexFormat.UInt32,
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
            };
            dynamicMesh.MarkDynamic();
            meshFilter.sharedMesh = dynamicMesh;
        }
        else if (meshFilter.sharedMesh != dynamicMesh)
        {
            meshFilter.sharedMesh = dynamicMesh;
        }

        return dynamicMesh;
    }

    private void ClearMesh()
    {
        if (dynamicMesh != null)
        {
            dynamicMesh.Clear();
        }
    }

    private Vector3 TakeTada()
    {
        if (tada == null || tada.Length == 0)
        {
            tada = new Vector3[1024];
        }

        if (tadac >= tada.Length)
        {
            System.Array.Resize(ref tada, Mathf.Max(tadac + 1, tada.Length * 2));
        }

        return tada[tadac++];
    }

    private Vector2 TakeTada2()
    {
        if (tada2 == null || tada2.Length == 0)
        {
            tada2 = new Vector2[1024];
        }

        if (tadac2 >= tada2.Length)
        {
            System.Array.Resize(ref tada2, Mathf.Max(tadac2 + 1, tada2.Length * 2));
        }

        return tada2[tadac2++];
    }

    private void EnsureGeneratedVertexCapacity(int required)
    {
        if (newVertex == null || newVertex.Length == 0)
        {
            newVertex = new Vector3[Mathf.Max(1024, required)];
            newNormal = new Vector3[newVertex.Length];
            return;
        }

        if (required <= newVertex.Length)
        {
            return;
        }

        int nextLength = Mathf.Max(required, newVertex.Length * 2);
        System.Array.Resize(ref newVertex, nextLength);
        System.Array.Resize(ref newNormal, nextLength);
    }

    private void EnsureGeneratedTriangleCapacity(int required)
    {
        if (newTri == null || newTri.Length == 0)
        {
            newTri = new int[Mathf.Max(1024, required)];
            return;
        }

        if (required <= newTri.Length)
        {
            return;
        }

        System.Array.Resize(ref newTri, Mathf.Max(required, newTri.Length * 2));
    }

    private void EnsureRenderBufferCapacity()
    {
        if (fv == null || fn == null || fuv == null || fv.Length < vertP)
        {
            int nextVertexLength = Mathf.Max(vertP, fv != null ? fv.Length * 2 : 1024);
            System.Array.Resize(ref fv, nextVertexLength);
            System.Array.Resize(ref fn, nextVertexLength);
            System.Array.Resize(ref fuv, nextVertexLength);
        }

        if (ft == null || ft.Length < triP)
        {
            int nextTriangleLength = Mathf.Max(triP, ft != null ? ft.Length * 2 : 1024);
            System.Array.Resize(ref ft, nextTriangleLength);
        }
    }


    /*Generate the Cube Lattice
      All shared vertices and edges are connected across cubes,
      it's not perfect in that the edges along the lower index borders
      are not connected, but all the rest are, this shouldn't make any
      noticeable visual impact, and have no performance impact unless
      a blob lies along those borders*/
    private void startObjs()
    {
        int i;
        float jx, jy, jz;
        float domainSize = domainHalfExtent * 2f;
        int ijx, ijy, ijz;
        int pointCount = ((dimX + 1) * (dimY + 1) * (dimZ + 1));
        int cubeCount = (dimX * dimY * dimZ);
        int edgeCount = (cubeCount * 3) + ((2 * dimX * dimY) + (2 * dimX * dimZ) + (2 * dimY * dimZ)) + dimX + dimY + dimZ; //Ideal Edge Count
        int edgeNow = edgeCount + ((dimX * dimY) + (dimY * dimZ) + (dimZ * dimX)) * 2; //Haven't combined the edges of the 0 index borders

        //Should be a pretty safe amount
        int tmpv = (int)(dimX * dimY * dimZ / 7);
        tadam = tmpv * 4;
        fv = new Vector3[tmpv];
        fn = new Vector3[tmpv];
        fuv = new Vector2[tmpv];


        //Pretty save amount of Tris as well
        ft = new int[(int)(cubeCount * .75)];

        newVertex = new Vector3[300000];
        newTri = new int[300000];
        newNormal = new Vector3[300000];
        tada = new Vector3[tadam * 2];
        tada2 = new Vector2[tadam * 2];

        //newUV=new Vector2[300000];

        _cubes = new mcCube[cubeCount];
        _points = new mcPoint[pointCount];
        _edges = new mcEdge[edgeNow];

        for (i = 0; i < tadam * 2; i++)
        {
            tada[i] = new Vector3(0, 0, 0);
            tada2[i] = new Vector2(0, 0);
        }

        for (i = 0; i < edgeNow; i++)
        {
            _edges[i] = new mcEdge(-1);
        }


        i = 0;
        for (jx = 0.0f; jx <= dimX; jx++)
        {
            for (jy = 0.0f; jy <= dimY; jy++)
            {
                for (jz = 0.0f; jz <= dimZ; jz++)
                {
                    _points[i] = new mcPoint(
                        ((jx / dimX) - .5f) * domainSize,
                        ((jy / dimY) - .5f) * domainSize,
                        ((jz / dimZ) - .5f) * domainSize,
                        (int)jx,
                        (int)jy,
                        (int)jz,
                        this);

                    i++;
                }
            }
        }

        for (i = 0; i < cubeCount; i++)
        {
            _cubes[i] = new mcCube();
        }
        int ep = 0;

        mcCube c;
        mcCube tc;

        i = 0;


        int topo = 0;
        for (ijx = 0; ijx < dimX; ijx++)
        {
            for (ijy = 0; ijy < dimY; ijy++)
            {
                for (ijz = 0; ijz < dimZ; ijz++)
                {


                    c = _cubes[i];
                    i++;
                    c.px = ijx; c.py = ijy; c.pz = ijz;



                    mcPoint[] cpt = c.points;
                    cpt[0] = getPoint(ijx, ijy, ijz);
                    cpt[1] = getPoint(ijx + 1, ijy, ijz);
                    cpt[2] = getPoint(ijx + 1, ijy + 1, ijz);
                    cpt[3] = getPoint(ijx, ijy + 1, ijz);
                    cpt[4] = getPoint(ijx, ijy, ijz + 1);
                    cpt[5] = getPoint(ijx + 1, ijy, ijz + 1);
                    cpt[6] = getPoint(ijx + 1, ijy + 1, ijz + 1);
                    cpt[7] = getPoint(ijx, ijy + 1, ijz + 1);


                    mcEdge[] e = c.edges;


                    e[5] = _edges[ep++]; e[5].axisI = 1;
                    e[6] = _edges[ep++]; e[6].axisI = 0;
                    e[10] = _edges[ep++]; e[10].axisI = 2;

                    tc = getCube(ijx + 1, ijy, ijz);
                    if (tc != null) { tc.edges[11] = e[10]; tc.edges[7] = e[5]; }

                    tc = getCube(ijx, ijy + 1, ijz);
                    if (tc != null) { tc.edges[4] = c.edges[6]; tc.edges[9] = c.edges[10]; }

                    tc = getCube(ijx, ijy + 1, ijz + 1);
                    if (tc != null) { tc.edges[0] = c.edges[6]; }

                    tc = getCube(ijx + 1, ijy, ijz + 1);
                    if (tc != null) { tc.edges[3] = c.edges[5]; }

                    tc = getCube(ijx + 1, ijy + 1, ijz);
                    if (tc != null) { tc.edges[8] = c.edges[10]; }

                    tc = getCube(ijx, ijy, ijz + 1);
                    if (tc != null) { tc.edges[1] = c.edges[5]; tc.edges[2] = c.edges[6]; }

                    if (e[0] == null)
                    {
                        e[0] = _edges[ep++]; e[0].axisI = 0;
                    }
                    if (e[1] == null)
                    {
                        e[1] = _edges[ep++]; e[1].axisI = 1;
                    }
                    if (e[2] == null)
                    {
                        e[2] = _edges[ep++]; e[2].axisI = 0;
                    }
                    else { topo++; }
                    if (e[3] == null)
                    {
                        e[3] = _edges[ep++]; e[3].axisI = 1;
                    }
                    if (e[4] == null)
                    {
                        e[4] = _edges[ep++]; e[4].axisI = 0;
                    }
                    if (e[7] == null)
                    {
                        e[7] = _edges[ep++]; e[7].axisI = 1;
                    }
                    if (e[8] == null)
                    {
                        e[8] = _edges[ep++]; e[8].axisI = 2;
                    }
                    if (e[9] == null)
                    {
                        e[9] = _edges[ep++]; e[9].axisI = 2;
                    }
                    if (e[11] == null)
                    {
                        e[11] = _edges[ep++]; e[11].axisI = 2;
                    }



                }
            }
        }

    }

    /*Courtesy of http://local.wasp.uwa.edu.au/~pbourke/geometry/polygonise/*/
    private int[,] triTable = new int[,]
        {{-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 1, 9, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 8, 3, 9, 8, 1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, 1, 2, 10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 2, 10, 0, 2, 9, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {2, 8, 3, 2, 10, 8, 10, 9, 8, -1, -1, -1, -1, -1, -1, -1},
        {3, 11, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 11, 2, 8, 11, 0, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 9, 0, 2, 3, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 11, 2, 1, 9, 11, 9, 8, 11, -1, -1, -1, -1, -1, -1, -1},
        {3, 10, 1, 11, 10, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 10, 1, 0, 8, 10, 8, 11, 10, -1, -1, -1, -1, -1, -1, -1},
        {3, 9, 0, 3, 11, 9, 11, 10, 9, -1, -1, -1, -1, -1, -1, -1},
        {9, 8, 10, 10, 8, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 7, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 3, 0, 7, 3, 4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 1, 9, 8, 4, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 1, 9, 4, 7, 1, 7, 3, 1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, 8, 4, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 4, 7, 3, 0, 4, 1, 2, 10, -1, -1, -1, -1, -1, -1, -1},
        {9, 2, 10, 9, 0, 2, 8, 4, 7, -1, -1, -1, -1, -1, -1, -1},
        {2, 10, 9, 2, 9, 7, 2, 7, 3, 7, 9, 4, -1, -1, -1, -1},
        {8, 4, 7, 3, 11, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {11, 4, 7, 11, 2, 4, 2, 0, 4, -1, -1, -1, -1, -1, -1, -1},
        {9, 0, 1, 8, 4, 7, 2, 3, 11, -1, -1, -1, -1, -1, -1, -1},
        {4, 7, 11, 9, 4, 11, 9, 11, 2, 9, 2, 1, -1, -1, -1, -1},
        {3, 10, 1, 3, 11, 10, 7, 8, 4, -1, -1, -1, -1, -1, -1, -1},
        {1, 11, 10, 1, 4, 11, 1, 0, 4, 7, 11, 4, -1, -1, -1, -1},
        {4, 7, 8, 9, 0, 11, 9, 11, 10, 11, 0, 3, -1, -1, -1, -1},
        {4, 7, 11, 4, 11, 9, 9, 11, 10, -1, -1, -1, -1, -1, -1, -1},
        {9, 5, 4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 5, 4, 0, 8, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 5, 4, 1, 5, 0, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {8, 5, 4, 8, 3, 5, 3, 1, 5, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, 9, 5, 4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 0, 8, 1, 2, 10, 4, 9, 5, -1, -1, -1, -1, -1, -1, -1},
        {5, 2, 10, 5, 4, 2, 4, 0, 2, -1, -1, -1, -1, -1, -1, -1},
        {2, 10, 5, 3, 2, 5, 3, 5, 4, 3, 4, 8, -1, -1, -1, -1},
        {9, 5, 4, 2, 3, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 11, 2, 0, 8, 11, 4, 9, 5, -1, -1, -1, -1, -1, -1, -1},
        {0, 5, 4, 0, 1, 5, 2, 3, 11, -1, -1, -1, -1, -1, -1, -1},
        {2, 1, 5, 2, 5, 8, 2, 8, 11, 4, 8, 5, -1, -1, -1, -1},
        {10, 3, 11, 10, 1, 3, 9, 5, 4, -1, -1, -1, -1, -1, -1, -1},
        {4, 9, 5, 0, 8, 1, 8, 10, 1, 8, 11, 10, -1, -1, -1, -1},
        {5, 4, 0, 5, 0, 11, 5, 11, 10, 11, 0, 3, -1, -1, -1, -1},
        {5, 4, 8, 5, 8, 10, 10, 8, 11, -1, -1, -1, -1, -1, -1, -1},
        {9, 7, 8, 5, 7, 9, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 3, 0, 9, 5, 3, 5, 7, 3, -1, -1, -1, -1, -1, -1, -1},
        {0, 7, 8, 0, 1, 7, 1, 5, 7, -1, -1, -1, -1, -1, -1, -1},
        {1, 5, 3, 3, 5, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 7, 8, 9, 5, 7, 10, 1, 2, -1, -1, -1, -1, -1, -1, -1},
        {10, 1, 2, 9, 5, 0, 5, 3, 0, 5, 7, 3, -1, -1, -1, -1},
        {8, 0, 2, 8, 2, 5, 8, 5, 7, 10, 5, 2, -1, -1, -1, -1},
        {2, 10, 5, 2, 5, 3, 3, 5, 7, -1, -1, -1, -1, -1, -1, -1},
        {7, 9, 5, 7, 8, 9, 3, 11, 2, -1, -1, -1, -1, -1, -1, -1},
        {9, 5, 7, 9, 7, 2, 9, 2, 0, 2, 7, 11, -1, -1, -1, -1},
        {2, 3, 11, 0, 1, 8, 1, 7, 8, 1, 5, 7, -1, -1, -1, -1},
        {11, 2, 1, 11, 1, 7, 7, 1, 5, -1, -1, -1, -1, -1, -1, -1},
        {9, 5, 8, 8, 5, 7, 10, 1, 3, 10, 3, 11, -1, -1, -1, -1},
        {5, 7, 0, 5, 0, 9, 7, 11, 0, 1, 0, 10, 11, 10, 0, -1},
        {11, 10, 0, 11, 0, 3, 10, 5, 0, 8, 0, 7, 5, 7, 0, -1},
        {11, 10, 5, 7, 11, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {10, 6, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, 5, 10, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 0, 1, 5, 10, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 8, 3, 1, 9, 8, 5, 10, 6, -1, -1, -1, -1, -1, -1, -1},
        {1, 6, 5, 2, 6, 1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 6, 5, 1, 2, 6, 3, 0, 8, -1, -1, -1, -1, -1, -1, -1},
        {9, 6, 5, 9, 0, 6, 0, 2, 6, -1, -1, -1, -1, -1, -1, -1},
        {5, 9, 8, 5, 8, 2, 5, 2, 6, 3, 2, 8, -1, -1, -1, -1},
        {2, 3, 11, 10, 6, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {11, 0, 8, 11, 2, 0, 10, 6, 5, -1, -1, -1, -1, -1, -1, -1},
        {0, 1, 9, 2, 3, 11, 5, 10, 6, -1, -1, -1, -1, -1, -1, -1},
        {5, 10, 6, 1, 9, 2, 9, 11, 2, 9, 8, 11, -1, -1, -1, -1},
        {6, 3, 11, 6, 5, 3, 5, 1, 3, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 11, 0, 11, 5, 0, 5, 1, 5, 11, 6, -1, -1, -1, -1},
        {3, 11, 6, 0, 3, 6, 0, 6, 5, 0, 5, 9, -1, -1, -1, -1},
        {6, 5, 9, 6, 9, 11, 11, 9, 8, -1, -1, -1, -1, -1, -1, -1},
        {5, 10, 6, 4, 7, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 3, 0, 4, 7, 3, 6, 5, 10, -1, -1, -1, -1, -1, -1, -1},
        {1, 9, 0, 5, 10, 6, 8, 4, 7, -1, -1, -1, -1, -1, -1, -1},
        {10, 6, 5, 1, 9, 7, 1, 7, 3, 7, 9, 4, -1, -1, -1, -1},
        {6, 1, 2, 6, 5, 1, 4, 7, 8, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 5, 5, 2, 6, 3, 0, 4, 3, 4, 7, -1, -1, -1, -1},
        {8, 4, 7, 9, 0, 5, 0, 6, 5, 0, 2, 6, -1, -1, -1, -1},
        {7, 3, 9, 7, 9, 4, 3, 2, 9, 5, 9, 6, 2, 6, 9, -1},
        {3, 11, 2, 7, 8, 4, 10, 6, 5, -1, -1, -1, -1, -1, -1, -1},
        {5, 10, 6, 4, 7, 2, 4, 2, 0, 2, 7, 11, -1, -1, -1, -1},
        {0, 1, 9, 4, 7, 8, 2, 3, 11, 5, 10, 6, -1, -1, -1, -1},
        {9, 2, 1, 9, 11, 2, 9, 4, 11, 7, 11, 4, 5, 10, 6, -1},
        {8, 4, 7, 3, 11, 5, 3, 5, 1, 5, 11, 6, -1, -1, -1, -1},
        {5, 1, 11, 5, 11, 6, 1, 0, 11, 7, 11, 4, 0, 4, 11, -1},
        {0, 5, 9, 0, 6, 5, 0, 3, 6, 11, 6, 3, 8, 4, 7, -1},
        {6, 5, 9, 6, 9, 11, 4, 7, 9, 7, 11, 9, -1, -1, -1, -1},
        {10, 4, 9, 6, 4, 10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 10, 6, 4, 9, 10, 0, 8, 3, -1, -1, -1, -1, -1, -1, -1},

        {10, 0, 1, 10, 6, 0, 6, 4, 0, -1, -1, -1, -1, -1, -1, -1},
        {8, 3, 1, 8, 1, 6, 8, 6, 4, 6, 1, 10, -1, -1, -1, -1},
        {1, 4, 9, 1, 2, 4, 2, 6, 4, -1, -1, -1, -1, -1, -1, -1},
        {3, 0, 8, 1, 2, 9, 2, 4, 9, 2, 6, 4, -1, -1, -1, -1},
        {0, 2, 4, 4, 2, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {8, 3, 2, 8, 2, 4, 4, 2, 6, -1, -1, -1, -1, -1, -1, -1},
        {10, 4, 9, 10, 6, 4, 11, 2, 3, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 2, 2, 8, 11, 4, 9, 10, 4, 10, 6, -1, -1, -1, -1},
        {3, 11, 2, 0, 1, 6, 0, 6, 4, 6, 1, 10, -1, -1, -1, -1},
        {6, 4, 1, 6, 1, 10, 4, 8, 1, 2, 1, 11, 8, 11, 1, -1},
        {9, 6, 4, 9, 3, 6, 9, 1, 3, 11, 6, 3, -1, -1, -1, -1},
        {8, 11, 1, 8, 1, 0, 11, 6, 1, 9, 1, 4, 6, 4, 1, -1},
        {3, 11, 6, 3, 6, 0, 0, 6, 4, -1, -1, -1, -1, -1, -1, -1},
        {6, 4, 8, 11, 6, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {7, 10, 6, 7, 8, 10, 8, 9, 10, -1, -1, -1, -1, -1, -1, -1},
        {0, 7, 3, 0, 10, 7, 0, 9, 10, 6, 7, 10, -1, -1, -1, -1},
        {10, 6, 7, 1, 10, 7, 1, 7, 8, 1, 8, 0, -1, -1, -1, -1},
        {10, 6, 7, 10, 7, 1, 1, 7, 3, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 6, 1, 6, 8, 1, 8, 9, 8, 6, 7, -1, -1, -1, -1},
        {2, 6, 9, 2, 9, 1, 6, 7, 9, 0, 9, 3, 7, 3, 9, -1},
        {7, 8, 0, 7, 0, 6, 6, 0, 2, -1, -1, -1, -1, -1, -1, -1},
        {7, 3, 2, 6, 7, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {2, 3, 11, 10, 6, 8, 10, 8, 9, 8, 6, 7, -1, -1, -1, -1},
        {2, 0, 7, 2, 7, 11, 0, 9, 7, 6, 7, 10, 9, 10, 7, -1},
        {1, 8, 0, 1, 7, 8, 1, 10, 7, 6, 7, 10, 2, 3, 11, -1},
        {11, 2, 1, 11, 1, 7, 10, 6, 1, 6, 7, 1, -1, -1, -1, -1},
        {8, 9, 6, 8, 6, 7, 9, 1, 6, 11, 6, 3, 1, 3, 6, -1},
        {0, 9, 1, 11, 6, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {7, 8, 0, 7, 0, 6, 3, 11, 0, 11, 6, 0, -1, -1, -1, -1},
        {7, 11, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {7, 6, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 0, 8, 11, 7, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 1, 9, 11, 7, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {8, 1, 9, 8, 3, 1, 11, 7, 6, -1, -1, -1, -1, -1, -1, -1},
        {10, 1, 2, 6, 11, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, 3, 0, 8, 6, 11, 7, -1, -1, -1, -1, -1, -1, -1},
        {2, 9, 0, 2, 10, 9, 6, 11, 7, -1, -1, -1, -1, -1, -1, -1},
        {6, 11, 7, 2, 10, 3, 10, 8, 3, 10, 9, 8, -1, -1, -1, -1},
        {7, 2, 3, 6, 2, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {7, 0, 8, 7, 6, 0, 6, 2, 0, -1, -1, -1, -1, -1, -1, -1},
        {2, 7, 6, 2, 3, 7, 0, 1, 9, -1, -1, -1, -1, -1, -1, -1},
        {1, 6, 2, 1, 8, 6, 1, 9, 8, 8, 7, 6, -1, -1, -1, -1},
        {10, 7, 6, 10, 1, 7, 1, 3, 7, -1, -1, -1, -1, -1, -1, -1},
        {10, 7, 6, 1, 7, 10, 1, 8, 7, 1, 0, 8, -1, -1, -1, -1},
        {0, 3, 7, 0, 7, 10, 0, 10, 9, 6, 10, 7, -1, -1, -1, -1},
        {7, 6, 10, 7, 10, 8, 8, 10, 9, -1, -1, -1, -1, -1, -1, -1},
        {6, 8, 4, 11, 8, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 6, 11, 3, 0, 6, 0, 4, 6, -1, -1, -1, -1, -1, -1, -1},
        {8, 6, 11, 8, 4, 6, 9, 0, 1, -1, -1, -1, -1, -1, -1, -1},
        {9, 4, 6, 9, 6, 3, 9, 3, 1, 11, 3, 6, -1, -1, -1, -1},
        {6, 8, 4, 6, 11, 8, 2, 10, 1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, 3, 0, 11, 0, 6, 11, 0, 4, 6, -1, -1, -1, -1},
        {4, 11, 8, 4, 6, 11, 0, 2, 9, 2, 10, 9, -1, -1, -1, -1},
        {10, 9, 3, 10, 3, 2, 9, 4, 3, 11, 3, 6, 4, 6, 3, -1},
        {8, 2, 3, 8, 4, 2, 4, 6, 2, -1, -1, -1, -1, -1, -1, -1},
        {0, 4, 2, 4, 6, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 9, 0, 2, 3, 4, 2, 4, 6, 4, 3, 8, -1, -1, -1, -1},
        {1, 9, 4, 1, 4, 2, 2, 4, 6, -1, -1, -1, -1, -1, -1, -1},

        {8, 1, 3, 8, 6, 1, 8, 4, 6, 6, 10, 1, -1, -1, -1, -1},
        {10, 1, 0, 10, 0, 6, 6, 0, 4, -1, -1, -1, -1, -1, -1, -1},
        {4, 6, 3, 4, 3, 8, 6, 10, 3, 0, 3, 9, 10, 9, 3, -1},
        {10, 9, 4, 6, 10, 4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 9, 5, 7, 6, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, 4, 9, 5, 11, 7, 6, -1, -1, -1, -1, -1, -1, -1},
        {5, 0, 1, 5, 4, 0, 7, 6, 11, -1, -1, -1, -1, -1, -1, -1},
        {11, 7, 6, 8, 3, 4, 3, 5, 4, 3, 1, 5, -1, -1, -1, -1},
        {9, 5, 4, 10, 1, 2, 7, 6, 11, -1, -1, -1, -1, -1, -1, -1},
        {6, 11, 7, 1, 2, 10, 0, 8, 3, 4, 9, 5, -1, -1, -1, -1},
        {7, 6, 11, 5, 4, 10, 4, 2, 10, 4, 0, 2, -1, -1, -1, -1},
        {3, 4, 8, 3, 5, 4, 3, 2, 5, 10, 5, 2, 11, 7, 6, -1},
        {7, 2, 3, 7, 6, 2, 5, 4, 9, -1, -1, -1, -1, -1, -1, -1},
        {9, 5, 4, 0, 8, 6, 0, 6, 2, 6, 8, 7, -1, -1, -1, -1},
        {3, 6, 2, 3, 7, 6, 1, 5, 0, 5, 4, 0, -1, -1, -1, -1},
        {6, 2, 8, 6, 8, 7, 2, 1, 8, 4, 8, 5, 1, 5, 8, -1},
        {9, 5, 4, 10, 1, 6, 1, 7, 6, 1, 3, 7, -1, -1, -1, -1},
        {1, 6, 10, 1, 7, 6, 1, 0, 7, 8, 7, 0, 9, 5, 4, -1},
        {4, 0, 10, 4, 10, 5, 0, 3, 10, 6, 10, 7, 3, 7, 10, -1},
        {7, 6, 10, 7, 10, 8, 5, 4, 10, 4, 8, 10, -1, -1, -1, -1},
        {6, 9, 5, 6, 11, 9, 11, 8, 9, -1, -1, -1, -1, -1, -1, -1},
        {3, 6, 11, 0, 6, 3, 0, 5, 6, 0, 9, 5, -1, -1, -1, -1},
        {0, 11, 8, 0, 5, 11, 0, 1, 5, 5, 6, 11, -1, -1, -1, -1},
        {6, 11, 3, 6, 3, 5, 5, 3, 1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 10, 9, 5, 11, 9, 11, 8, 11, 5, 6, -1, -1, -1, -1},
        {0, 11, 3, 0, 6, 11, 0, 9, 6, 5, 6, 9, 1, 2, 10, -1},
        {11, 8, 5, 11, 5, 6, 8, 0, 5, 10, 5, 2, 0, 2, 5, -1},
        {6, 11, 3, 6, 3, 5, 2, 10, 3, 10, 5, 3, -1, -1, -1, -1},
        {5, 8, 9, 5, 2, 8, 5, 6, 2, 3, 8, 2, -1, -1, -1, -1},
        {9, 5, 6, 9, 6, 0, 0, 6, 2, -1, -1, -1, -1, -1, -1, -1},
        {1, 5, 8, 1, 8, 0, 5, 6, 8, 3, 8, 2, 6, 2, 8, -1},
        {1, 5, 6, 2, 1, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 3, 6, 1, 6, 10, 3, 8, 6, 5, 6, 9, 8, 9, 6, -1},
        {10, 1, 0, 10, 0, 6, 9, 5, 0, 5, 6, 0, -1, -1, -1, -1},
        {0, 3, 8, 5, 6, 10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {10, 5, 6, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {11, 5, 10, 7, 5, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {11, 5, 10, 11, 7, 5, 8, 3, 0, -1, -1, -1, -1, -1, -1, -1},
        {5, 11, 7, 5, 10, 11, 1, 9, 0, -1, -1, -1, -1, -1, -1, -1},
        {10, 7, 5, 10, 11, 7, 9, 8, 1, 8, 3, 1, -1, -1, -1, -1},
        {11, 1, 2, 11, 7, 1, 7, 5, 1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, 1, 2, 7, 1, 7, 5, 7, 2, 11, -1, -1, -1, -1},
        {9, 7, 5, 9, 2, 7, 9, 0, 2, 2, 11, 7, -1, -1, -1, -1},
        {7, 5, 2, 7, 2, 11, 5, 9, 2, 3, 2, 8, 9, 8, 2, -1},
        {2, 5, 10, 2, 3, 5, 3, 7, 5, -1, -1, -1, -1, -1, -1, -1},
        {8, 2, 0, 8, 5, 2, 8, 7, 5, 10, 2, 5, -1, -1, -1, -1},
        {9, 0, 1, 5, 10, 3, 5, 3, 7, 3, 10, 2, -1, -1, -1, -1},
        {9, 8, 2, 9, 2, 1, 8, 7, 2, 10, 2, 5, 7, 5, 2, -1},
        {1, 3, 5, 3, 7, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 7, 0, 7, 1, 1, 7, 5, -1, -1, -1, -1, -1, -1, -1},
        {9, 0, 3, 9, 3, 5, 5, 3, 7, -1, -1, -1, -1, -1, -1, -1},
        {9, 8, 7, 5, 9, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {5, 8, 4, 5, 10, 8, 10, 11, 8, -1, -1, -1, -1, -1, -1, -1},
        {5, 0, 4, 5, 11, 0, 5, 10, 11, 11, 3, 0, -1, -1, -1, -1},
        {0, 1, 9, 8, 4, 10, 8, 10, 11, 10, 4, 5, -1, -1, -1, -1},
        {10, 11, 4, 10, 4, 5, 11, 3, 4, 9, 4, 1, 3, 1, 4, -1},
        {2, 5, 1, 2, 8, 5, 2, 11, 8, 4, 5, 8, -1, -1, -1, -1},
        {0, 4, 11, 0, 11, 3, 4, 5, 11, 2, 11, 1, 5, 1, 11, -1},
        {0, 2, 5, 0, 5, 9, 2, 11, 5, 4, 5, 8, 11, 8, 5, -1},
        {9, 4, 5, 2, 11, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {2, 5, 10, 3, 5, 2, 3, 4, 5, 3, 8, 4, -1, -1, -1, -1},
        {5, 10, 2, 5, 2, 4, 4, 2, 0, -1, -1, -1, -1, -1, -1, -1},
        {3, 10, 2, 3, 5, 10, 3, 8, 5, 4, 5, 8, 0, 1, 9, -1},
        {5, 10, 2, 5, 2, 4, 1, 9, 2, 9, 4, 2, -1, -1, -1, -1},
        {8, 4, 5, 8, 5, 3, 3, 5, 1, -1, -1, -1, -1, -1, -1, -1},
        {0, 4, 5, 1, 0, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {8, 4, 5, 8, 5, 3, 9, 0, 5, 0, 3, 5, -1, -1, -1, -1},
        {9, 4, 5, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 11, 7, 4, 9, 11, 9, 10, 11, -1, -1, -1, -1, -1, -1, -1},
        {0, 8, 3, 4, 9, 7, 9, 11, 7, 9, 10, 11, -1, -1, -1, -1},
        {1, 10, 11, 1, 11, 4, 1, 4, 0, 7, 4, 11, -1, -1, -1, -1},
        {3, 1, 4, 3, 4, 8, 1, 10, 4, 7, 4, 11, 10, 11, 4, -1},
        {4, 11, 7, 9, 11, 4, 9, 2, 11, 9, 1, 2, -1, -1, -1, -1},
        {9, 7, 4, 9, 11, 7, 9, 1, 11, 2, 11, 1, 0, 8, 3, -1},
        {11, 7, 4, 11, 4, 2, 2, 4, 0, -1, -1, -1, -1, -1, -1, -1},
        {11, 7, 4, 11, 4, 2, 8, 3, 4, 3, 2, 4, -1, -1, -1, -1},
        {2, 9, 10, 2, 7, 9, 2, 3, 7, 7, 4, 9, -1, -1, -1, -1},
        {9, 10, 7, 9, 7, 4, 10, 2, 7, 8, 7, 0, 2, 0, 7, -1},
        {3, 7, 10, 3, 10, 2, 7, 4, 10, 1, 10, 0, 4, 0, 10, -1},
        {1, 10, 2, 8, 7, 4, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 9, 1, 4, 1, 7, 7, 1, 3, -1, -1, -1, -1, -1, -1, -1},
        {4, 9, 1, 4, 1, 7, 0, 8, 1, 8, 7, 1, -1, -1, -1, -1},
        {4, 0, 3, 7, 4, 3, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {4, 8, 7, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {9, 10, 8, 10, 11, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 0, 9, 3, 9, 11, 11, 9, 10, -1, -1, -1, -1, -1, -1, -1},
        {0, 1, 10, 0, 10, 8, 8, 10, 11, -1, -1, -1, -1, -1, -1, -1},
        {3, 1, 10, 11, 3, 10, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 2, 11, 1, 11, 9, 9, 11, 8, -1, -1, -1, -1, -1, -1, -1},
        {3, 0, 9, 3, 9, 11, 1, 2, 9, 2, 11, 9, -1, -1, -1, -1},
        {0, 2, 11, 8, 0, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {3, 2, 11, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {2, 3, 8, 2, 8, 10, 10, 8, 9, -1, -1, -1, -1, -1, -1, -1},
        {9, 10, 2, 0, 9, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {2, 3, 8, 2, 8, 10, 0, 1, 8, 1, 10, 8, -1, -1, -1, -1},
        {1, 10, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {1, 3, 8, 9, 1, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 9, 1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {0, 3, 8, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1},
        {-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1}};

    private int[] edgeTable = new int[] {
        0x0  , 0x109, 0x203, 0x30a, 0x406, 0x50f, 0x605, 0x70c,
        0x80c, 0x905, 0xa0f, 0xb06, 0xc0a, 0xd03, 0xe09, 0xf00,
        0x190, 0x99 , 0x393, 0x29a, 0x596, 0x49f, 0x795, 0x69c,
        0x99c, 0x895, 0xb9f, 0xa96, 0xd9a, 0xc93, 0xf99, 0xe90,
        0x230, 0x339, 0x33 , 0x13a, 0x636, 0x73f, 0x435, 0x53c,
        0xa3c, 0xb35, 0x83f, 0x936, 0xe3a, 0xf33, 0xc39, 0xd30,
        0x3a0, 0x2a9, 0x1a3, 0xaa , 0x7a6, 0x6af, 0x5a5, 0x4ac,
        0xbac, 0xaa5, 0x9af, 0x8a6, 0xfaa, 0xea3, 0xda9, 0xca0,
        0x460, 0x569, 0x663, 0x76a, 0x66 , 0x16f, 0x265, 0x36c,
        0xc6c, 0xd65, 0xe6f, 0xf66, 0x86a, 0x963, 0xa69, 0xb60,
        0x5f0, 0x4f9, 0x7f3, 0x6fa, 0x1f6, 0xff , 0x3f5, 0x2fc,
        0xdfc, 0xcf5, 0xfff, 0xef6, 0x9fa, 0x8f3, 0xbf9, 0xaf0,
        0x650, 0x759, 0x453, 0x55a, 0x256, 0x35f, 0x55 , 0x15c,
        0xe5c, 0xf55, 0xc5f, 0xd56, 0xa5a, 0xb53, 0x859, 0x950,
        0x7c0, 0x6c9, 0x5c3, 0x4ca, 0x3c6, 0x2cf, 0x1c5, 0xcc ,
        0xfcc, 0xec5, 0xdcf, 0xcc6, 0xbca, 0xac3, 0x9c9, 0x8c0,
        0x8c0, 0x9c9, 0xac3, 0xbca, 0xcc6, 0xdcf, 0xec5, 0xfcc,
        0xcc , 0x1c5, 0x2cf, 0x3c6, 0x4ca, 0x5c3, 0x6c9, 0x7c0,
        0x950, 0x859, 0xb53, 0xa5a, 0xd56, 0xc5f, 0xf55, 0xe5c,
        0x15c, 0x55 , 0x35f, 0x256, 0x55a, 0x453, 0x759, 0x650,
        0xaf0, 0xbf9, 0x8f3, 0x9fa, 0xef6, 0xfff, 0xcf5, 0xdfc,
        0x2fc, 0x3f5, 0xff , 0x1f6, 0x6fa, 0x7f3, 0x4f9, 0x5f0,
        0xb60, 0xa69, 0x963, 0x86a, 0xf66, 0xe6f, 0xd65, 0xc6c,
        0x36c, 0x265, 0x16f, 0x66 , 0x76a, 0x663, 0x569, 0x460,
        0xca0, 0xda9, 0xea3, 0xfaa, 0x8a6, 0x9af, 0xaa5, 0xbac,
        0x4ac, 0x5a5, 0x6af, 0x7a6, 0xaa , 0x1a3, 0x2a9, 0x3a0,
        0xd30, 0xc39, 0xf33, 0xe3a, 0x936, 0x83f, 0xb35, 0xa3c,
        0x53c, 0x435, 0x73f, 0x636, 0x13a, 0x33 , 0x339, 0x230,
        0xe90, 0xf99, 0xc93, 0xd9a, 0xa96, 0xb9f, 0x895, 0x99c,
        0x69c, 0x795, 0x49f, 0x596, 0x29a, 0x393, 0x99 , 0x190,
        0xf00, 0xe09, 0xd03, 0xc0a, 0xb06, 0xa0f, 0x905, 0x80c,
        0x70c, 0x605, 0x50f, 0x406, 0x30a, 0x203, 0x109, 0x0   };


}
