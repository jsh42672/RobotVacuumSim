using UnityEngine;

public class RoomBuilder : MonoBehaviour
{
    public bool buildOnStart = true;

    [Header("Room Size")]
    public int width = 10;
    public int height = 10;
    public float tileSize = 1f;
    public float wallHeight = 3f;
    public float wallThickness = 0.2f;

    [Header("Parents")]
    public Transform floorRoot;
    public Transform wallRoot;
    public Transform obstacleRoot;
    public Transform liquidRoot;

    [Header("Materials")]
    public Material floorMaterial;
    public Material wallMaterial;
    public Material obstacleMaterial;
    public Material liquidMaterial;

    [Header("Obstacle Settings")]
    [Range(3, 5)]
    public int obstacleCount = 4;

    private void Start()
    {
        if (buildOnStart) {
            BuildRoom();
        }
    }

    [ContextMenu("Build Room")]
    public void BuildRoom()
    {
        ClearChildren(floorRoot);
        ClearChildren(wallRoot);
        ClearChildren(obstacleRoot);
        ClearChildren(liquidRoot);

        BuildFloor();
        BuildWalls();
        BuildObstacles();
        BuildLiquids();
    }

    private void BuildFloor()
    {
        for (int x = 0; x < width; x++)
        {
            for (int z = 0; z < height; z++)
            {
                GameObject tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = $"Tile_{x}_{z}";
                tile.transform.SetParent(floorRoot);

                tile.transform.position = new Vector3(
                    x * tileSize + tileSize * 0.5f,
                    -0.05f,
                    z * tileSize + tileSize * 0.5f
                );

                tile.transform.localScale = new Vector3(tileSize, 0.1f, tileSize);

                if (floorMaterial != null)
                    tile.GetComponent<Renderer>().material = floorMaterial;
            }
        }
    }

    private void BuildWalls()
    {
        float roomWidth = width * tileSize;
        float roomHeight = height * tileSize;
        float halfWallY = wallHeight * 0.5f;

        CreateWall(
            "Wall_North",
            new Vector3(roomWidth * 0.5f, halfWallY, roomHeight + wallThickness * 0.5f),
            new Vector3(roomWidth, wallHeight, wallThickness)
        );

        CreateWall(
            "Wall_South",
            new Vector3(roomWidth * 0.5f, halfWallY, -wallThickness * 0.5f),
            new Vector3(roomWidth, wallHeight, wallThickness)
        );

        CreateWall(
            "Wall_East",
            new Vector3(roomWidth + wallThickness * 0.5f, halfWallY, roomHeight * 0.5f),
            new Vector3(wallThickness, wallHeight, roomHeight)
        );

        CreateWall(
            "Wall_West",
            new Vector3(-wallThickness * 0.5f, halfWallY, roomHeight * 0.5f),
            new Vector3(wallThickness, wallHeight, roomHeight)
        );
    }

    private void CreateWall(string wallName, Vector3 position, Vector3 scale)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = wallName;
        wall.transform.SetParent(wallRoot);
        wall.transform.position = position;
        wall.transform.localScale = scale;

        if (wallMaterial != null)
            wall.GetComponent<Renderer>().material = wallMaterial;
    }

    private void BuildObstacles()
    {
        Vector3[] obstacleScales =
        {
            new Vector3(2f, 1f, 1f),
            new Vector3(1.5f, 1f, 1.5f),
            new Vector3(1f, 1.5f, 0.5f),
            new Vector3(1f, 1f, 1f),
            new Vector3(2f, 0.8f, 1.2f)
        };

        Vector3[] obstaclePositions =
        {
            new Vector3(2f, 0.5f, 2f),
            new Vector3(6f, 0.5f, 3f),
            new Vector3(4f, 0.75f, 7f),
            new Vector3(8f, 0.5f, 6f),
            new Vector3(2.5f, 0.4f, 8f)
        };

        int count = Mathf.Min(obstacleCount, obstaclePositions.Length);

        for (int i = 0; i < count; i++)
        {
            GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.name = $"Obstacle_{i}";
            obstacle.transform.SetParent(obstacleRoot);
            obstacle.transform.position = obstaclePositions[i];
            obstacle.transform.localScale = obstacleScales[i];

            if (obstacleMaterial != null)
                obstacle.GetComponent<Renderer>().material = obstacleMaterial;
        }
    }

    private void BuildLiquids()
    {
        CreateLiquid("Liquid_0", new Vector3(3f, 0.01f, 3f), new Vector3(0.08f, 1f, 0.08f));
        CreateLiquid("Liquid_1", new Vector3(7f, 0.01f, 5f), new Vector3(0.12f, 1f, 0.06f));
    }

    private void CreateLiquid(string liquidName, Vector3 position, Vector3 scale)
    {
        GameObject liquid = GameObject.CreatePrimitive(PrimitiveType.Plane);
        liquid.name = liquidName;
        liquid.transform.SetParent(liquidRoot);
        liquid.transform.position = position;
        liquid.transform.localScale = scale;

        if (liquidMaterial != null)
            liquid.GetComponent<Renderer>().material = liquidMaterial;
    }

    private void ClearChildren(Transform root)
    {
        if (root == null) return;

        for (int i = root.childCount - 1; i >= 0; i--)
        {
#if UNITY_EDITOR
            DestroyImmediate(root.GetChild(i).gameObject);
#else
            Destroy(root.GetChild(i).gameObject);
#endif
        }
    }
}
