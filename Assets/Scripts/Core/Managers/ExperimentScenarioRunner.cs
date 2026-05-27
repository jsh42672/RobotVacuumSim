using Unity.AI.Navigation;
using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public class ExperimentScenarioRunner : MonoBehaviour
{
    [Header("Bindings")]
    public SimulationManager simulationManager;
    public RoomBuilder roomBuilder;
    public SceneAutoLayout sceneAutoLayout;
    public EnvironmentRandomizer environmentRandomizer;
    public FloorMaterialRandomizer floorMaterialRandomizer;
    public RobotStartRandomizer robotStartRandomizer;
    public SimulationBatchLoop simulationBatchLoop;
    public NavMeshSurface navMeshSurface;
    public LightingManager lightingManager;
    public BasicRobotNavMovement robotMovement;
    public RobotDownCameraController robotDownCamera;

    [Header("Execution")]
    public bool runOnStart;
    public KeyCode rerunScenarioKey = KeyCode.F7;

    [Header("Scenario Steps")]
    public bool rebuildEnvironment;
    public bool applyFixedLayoutBeforeRandomization;
    public bool randomizeEnvironment = true;
    public bool randomizeFloorMaterial = true;
    public bool randomizeRobotStart = true;
    public bool rebuildNavMesh = true;
    public bool spawnRandomLiquids = true;
    public bool randomizeLighting = true;
    public bool initializeRobot = true;
    public bool applyRobotCameraSettings = true;
    public bool randomizeExistingLiquidsWhenSpawnerMissing = true;

    [Header("Robot Reset")]
    public bool resetRobotToSpawnPoint = true;
    public Transform robotSpawnPoint;
    public bool alignRobotYawToSpawnPoint = true;

    [Header("Fallback Liquid Randomization")]
    public float fallbackLiquidRoomPadding = 0.8f;
    public float fallbackLiquidRobotAvoidRadius = 1.1f;
    public float fallbackLiquidSpacing = 0.65f;

    void Start()
    {
        AutoBindMissingReferences();

        if (runOnStart) {
            RunScenario();
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(rerunScenarioKey)) {
            RunScenario();
        }
    }

    [ContextMenu("Run Scenario")]
    public void RunScenario()
    {
        AutoBindMissingReferences();

        if (rebuildEnvironment && roomBuilder != null) {
            roomBuilder.BuildRoom();
        }

        if (applyFixedLayoutBeforeRandomization && sceneAutoLayout != null) {
            sceneAutoLayout.ApplyLayout();
        }

        if (randomizeEnvironment && environmentRandomizer != null) {
            environmentRandomizer.ApplyRandomization();
        }

        if (randomizeFloorMaterial && floorMaterialRandomizer != null) {
            floorMaterialRandomizer.RandomizeFloorMaterials();
        }

        if (rebuildNavMesh && navMeshSurface != null) {
            BuildNavigationSurface();
        }
        if (spawnRandomLiquids && randomizeExistingLiquidsWhenSpawnerMissing) {
            RandomizeExistingLiquids();
        }

        if (randomizeLighting && lightingManager != null) {
            lightingManager.RandomizeLighting();
        }
        else if (lightingManager != null) {
            lightingManager.ApplyActiveProfile();
        }

        if (initializeRobot && robotMovement != null) {
            if (!TryRandomizeRobotStartIfNeeded()) {
                ResetRobotTransformIfNeeded();
            }

            robotMovement.InitializeRobot();
        }

        if (applyRobotCameraSettings && robotDownCamera != null) {
            robotDownCamera.ApplySettings();
        }

        simulationManager?.RefreshRobotViewAnalysisNow();
    }

    void BuildNavigationSurface()
    {
        if (simulationManager != null) {
            navMeshSurface.collectObjects = simulationManager.navMeshCollectObjects;
            navMeshSurface.layerMask = simulationManager.navMeshBuildLayerMask;
            navMeshSurface.useGeometry = simulationManager.navMeshCollectGeometry;
            navMeshSurface.ignoreNavMeshAgent = simulationManager.ignoreNavMeshAgentsWhileBuilding;
            navMeshSurface.ignoreNavMeshObstacle = simulationManager.ignoreNavMeshObstaclesWhileBuilding;
        }

        navMeshSurface.BuildNavMesh();
    }

    void ResetRobotTransformIfNeeded()
    {
        if (!resetRobotToSpawnPoint || robotSpawnPoint == null) {
            return;
        }

        Vector3 nextPosition = robotSpawnPoint.position;
        Quaternion nextRotation = robotMovement.transform.rotation;

        if (alignRobotYawToSpawnPoint) {
            Vector3 euler = robotSpawnPoint.eulerAngles;
            nextRotation = Quaternion.Euler(0f, euler.y, 0f);
        }

        Rigidbody body = robotMovement.GetComponent<Rigidbody>();
        if (body != null && body.isKinematic) {
            body.MovePosition(nextPosition);
            body.MoveRotation(nextRotation);
        }
        else {
            robotMovement.transform.SetPositionAndRotation(nextPosition, nextRotation);
        }
    }

    void AutoBindMissingReferences()
    {
        if (simulationManager == null) {
            simulationManager = GetComponent<SimulationManager>();
        }

        if (simulationManager != null) {
            roomBuilder ??= simulationManager.roomBuilder;
            sceneAutoLayout ??= simulationManager.sceneAutoLayout;
            environmentRandomizer ??= simulationManager.environmentRandomizer;
            navMeshSurface ??= simulationManager.navMeshSurface;
            lightingManager ??= simulationManager.lightingManager;
            robotMovement ??= simulationManager.robotMovement;
            robotDownCamera ??= simulationManager.robotDownCamera;
        }

        lightingManager ??= FindAnyObjectByType<LightingManager>();
        robotMovement ??= FindAnyObjectByType<BasicRobotNavMovement>();
        robotDownCamera ??= FindAnyObjectByType<RobotDownCameraController>();
        navMeshSurface ??= GetComponent<NavMeshSurface>();
        if (environmentRandomizer == null) {
            environmentRandomizer = GetComponent<EnvironmentRandomizer>();
        }

        if (environmentRandomizer == null) {
            environmentRandomizer = gameObject.AddComponent<EnvironmentRandomizer>();
        }

        if (floorMaterialRandomizer == null) {
            floorMaterialRandomizer = GetComponent<FloorMaterialRandomizer>();
        }

        if (floorMaterialRandomizer == null) {
            floorMaterialRandomizer = gameObject.AddComponent<FloorMaterialRandomizer>();
        }

        if (robotStartRandomizer == null) {
            robotStartRandomizer = GetComponent<RobotStartRandomizer>();
        }

        if (robotStartRandomizer == null) {
            robotStartRandomizer = gameObject.AddComponent<RobotStartRandomizer>();
        }

        if (simulationBatchLoop == null) {
            simulationBatchLoop = GetComponent<SimulationBatchLoop>();
        }

        if (simulationBatchLoop == null) {
            simulationBatchLoop = gameObject.AddComponent<SimulationBatchLoop>();
        }

        ConfigureDefaultEnvironmentRandomizer();
        ConfigureDefaultRobotStartRandomizer();
    }

    void ConfigureDefaultEnvironmentRandomizer()
    {
        if (environmentRandomizer == null) {
            return;
        }

        if (environmentRandomizer.floorCollider == null) {
            GameObject floor = GameObject.Find("Plane");
            if (floor != null) {
                environmentRandomizer.floorCollider = floor.GetComponent<Collider>();
                environmentRandomizer.floorRenderer = floor.GetComponent<Renderer>();
            }
        }

        if (environmentRandomizer.reservedTransform == null && robotMovement != null) {
            environmentRandomizer.reservedTransform = robotMovement.transform;
        }

        environmentRandomizer.autoCollectSceneRootTargets = true;
        if (!environmentRandomizer.excludedRootNames.Contains("Main Camera")) environmentRandomizer.excludedRootNames.Add("Main Camera");
        if (!environmentRandomizer.excludedRootNames.Contains("Directional Light")) environmentRandomizer.excludedRootNames.Add("Directional Light");
        if (!environmentRandomizer.excludedRootNames.Contains("Robot")) environmentRandomizer.excludedRootNames.Add("Robot");
        if (!environmentRandomizer.excludedRootNames.Contains("Plane")) environmentRandomizer.excludedRootNames.Add("Plane");
        if (!environmentRandomizer.excludedRootNames.Contains("Plane (1)")) environmentRandomizer.excludedRootNames.Add("Plane (1)");
        if (!environmentRandomizer.excludedRootNames.Contains("SimulationSystems")) environmentRandomizer.excludedRootNames.Add("SimulationSystems");
        if (!environmentRandomizer.excludedRootNames.Contains("SimulationDashboard")) environmentRandomizer.excludedRootNames.Add("SimulationDashboard");
        if (!environmentRandomizer.excludedRootNames.Contains("SimulationDashboardCanvas")) environmentRandomizer.excludedRootNames.Add("SimulationDashboardCanvas");
        if (!environmentRandomizer.excludedRootNames.Contains("RobotView_EditModePreviewCamera")) environmentRandomizer.excludedRootNames.Add("RobotView_EditModePreviewCamera");
        if (!environmentRandomizer.excludedRootNames.Contains("FluidSystem")) environmentRandomizer.excludedRootNames.Add("FluidSystem");
        if (!environmentRandomizer.excludedRootNames.Contains("__GeneratedScenarioLights")) environmentRandomizer.excludedRootNames.Add("__GeneratedScenarioLights");
        if (!environmentRandomizer.excludedRootNames.Contains("__Systems")) environmentRandomizer.excludedRootNames.Add("__Systems");
        if (!environmentRandomizer.excludedRootNames.Contains("__Environment")) environmentRandomizer.excludedRootNames.Add("__Environment");
        if (!environmentRandomizer.excludedRootNames.Contains("__UI")) environmentRandomizer.excludedRootNames.Add("__UI");
        if (!environmentRandomizer.excludedRootNames.Contains("__Reference")) environmentRandomizer.excludedRootNames.Add("__Reference");
    }

    bool TryRandomizeRobotStartIfNeeded()
    {
        if (!randomizeRobotStart || robotStartRandomizer == null) {
            return false;
        }

        return robotStartRandomizer.TryRandomizeStart(out _, out _);
    }

    void ConfigureDefaultRobotStartRandomizer()
    {
        if (robotStartRandomizer == null) {
            return;
        }

        Collider floorCollider = environmentRandomizer != null ? environmentRandomizer.floorCollider : null;
        Renderer floorRenderer = environmentRandomizer != null ? environmentRandomizer.floorRenderer : null;
        Transform fallbackBounds = environmentRandomizer != null ? environmentRandomizer.fallbackBoundsTransform : null;

        if (floorCollider == null || floorRenderer == null) {
            GameObject floor = GameObject.Find("Plane");
            if (floor != null) {
                floorCollider ??= floor.GetComponent<Collider>();
                floorRenderer ??= floor.GetComponent<Renderer>();
            }
        }

        robotStartRandomizer.ConfigureDefaults(
            robotMovement != null ? robotMovement.transform : null,
            floorCollider,
            floorRenderer,
            fallbackBounds
        );
    }

    void RandomizeExistingLiquids()
    {
        if (environmentRandomizer == null || !environmentRandomizer.TryGetPlacementBounds(out Bounds bounds)) {
            return;
        }

        GameObject[] liquidObjects;
        try {
            liquidObjects = GameObject.FindGameObjectsWithTag("Liquid");
        }
        catch (UnityException) {
            return;
        }

        if (liquidObjects == null || liquidObjects.Length == 0) {
            return;
        }

        List<Vector3> usedPositions = new List<Vector3>();
        Vector3 robotPosition = robotMovement != null ? robotMovement.transform.position : Vector3.zero;
        float minX = bounds.min.x + fallbackLiquidRoomPadding;
        float maxX = bounds.max.x - fallbackLiquidRoomPadding;
        float minZ = bounds.min.z + fallbackLiquidRoomPadding;
        float maxZ = bounds.max.z - fallbackLiquidRoomPadding;

        for (int i = 0; i < liquidObjects.Length; i++) {
            GameObject liquid = liquidObjects[i];
            if (liquid == null) {
                continue;
            }

            Vector3 candidate = liquid.transform.position;
            bool found = false;

            for (int attempt = 0; attempt < 40; attempt++) {
                candidate = new Vector3(
                    Random.Range(minX, maxX),
                    liquid.transform.position.y,
                    Random.Range(minZ, maxZ)
                );

                if (robotMovement != null && Vector3.Distance(candidate, robotPosition) < fallbackLiquidRobotAvoidRadius) {
                    continue;
                }

                bool overlaps = false;
                for (int j = 0; j < usedPositions.Count; j++) {
                    if (Vector3.Distance(candidate, usedPositions[j]) < fallbackLiquidSpacing) {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps) {
                    found = true;
                    break;
                }
            }

            if (found) {
                liquid.transform.position = candidate;
                usedPositions.Add(candidate);
            }
        }
    }
}



