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
    public LiquidSpawner liquidSpawner;
    public LightingManager lightingManager;
    public RobotController robotController;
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

        if (spawnRandomLiquids && liquidSpawner != null) {
            liquidSpawner.SpawnLiquids();
        }
        else if (spawnRandomLiquids && randomizeExistingLiquidsWhenSpawnerMissing) {
            RandomizeExistingLiquids();
        }

        if (randomizeLighting && lightingManager != null) {
            lightingManager.RandomizeLighting();
        }
        else if (lightingManager != null) {
            lightingManager.ApplyActiveProfile();
        }

        if (rebuildNavMesh && navMeshSurface != null) {
            BuildNavigationSurface();
        }

        if (initializeRobot && robotController != null) {
            if (!TryRandomizeRobotStartIfNeeded()) {
                ResetRobotTransformIfNeeded();
            }

            robotController.InitializeRobot();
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
        Quaternion nextRotation = robotController.transform.rotation;

        if (alignRobotYawToSpawnPoint) {
            Vector3 euler = robotSpawnPoint.eulerAngles;
            nextRotation = Quaternion.Euler(0f, euler.y, 0f);
        }

        Rigidbody body = robotController.GetComponent<Rigidbody>();
        if (body != null && body.isKinematic) {
            body.MovePosition(nextPosition);
            body.MoveRotation(nextRotation);
        }
        else {
            robotController.transform.SetPositionAndRotation(nextPosition, nextRotation);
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
            liquidSpawner ??= simulationManager.liquidSpawner;
            lightingManager ??= simulationManager.lightingManager;
            robotController ??= simulationManager.robotController;
            robotDownCamera ??= simulationManager.robotDownCamera;
        }

        lightingManager ??= FindAnyObjectByType<LightingManager>();
        robotController ??= FindAnyObjectByType<RobotController>();
        robotDownCamera ??= FindAnyObjectByType<RobotDownCameraController>();
        navMeshSurface ??= GetComponent<NavMeshSurface>();
        liquidSpawner ??= FindAnyObjectByType<LiquidSpawner>();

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

        if (environmentRandomizer.reservedTransform == null && robotController != null) {
            environmentRandomizer.reservedTransform = robotController.transform;
        }

        environmentRandomizer.autoCollectSceneRootTargets = true;
        if (!environmentRandomizer.excludedRootNames.Contains("Main Camera")) environmentRandomizer.excludedRootNames.Add("Main Camera");
        if (!environmentRandomizer.excludedRootNames.Contains("Directional Light")) environmentRandomizer.excludedRootNames.Add("Directional Light");
        if (!environmentRandomizer.excludedRootNames.Contains("Robot")) environmentRandomizer.excludedRootNames.Add("Robot");
        if (!environmentRandomizer.excludedRootNames.Contains("Plane")) environmentRandomizer.excludedRootNames.Add("Plane");
        if (!environmentRandomizer.excludedRootNames.Contains("SimulationSystems")) environmentRandomizer.excludedRootNames.Add("SimulationSystems");
        if (!environmentRandomizer.excludedRootNames.Contains("FluidSystem")) environmentRandomizer.excludedRootNames.Add("FluidSystem");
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
            robotController != null ? robotController.transform : null,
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

        IReadOnlyList<LiquidInstanceController> activeInstances = LiquidInstanceController.ActiveInstances;
        if (activeInstances == null || activeInstances.Count == 0) {
            return;
        }

        List<LiquidPreset> availablePresets = new List<LiquidPreset>();
        List<Vector3> usedPositions = new List<Vector3>();
        Vector3 robotPosition = robotController != null ? robotController.transform.position : Vector3.zero;

        for (int i = 0; i < activeInstances.Count; i++) {
            LiquidInstanceController instance = activeInstances[i];
            if (instance != null && instance.preset != null && !availablePresets.Contains(instance.preset)) {
                availablePresets.Add(instance.preset);
            }
        }

        if (availablePresets.Count == 0) {
            return;
        }

        float minX = bounds.min.x + fallbackLiquidRoomPadding;
        float maxX = bounds.max.x - fallbackLiquidRoomPadding;
        float minZ = bounds.min.z + fallbackLiquidRoomPadding;
        float maxZ = bounds.max.z - fallbackLiquidRoomPadding;

        for (int i = 0; i < activeInstances.Count; i++) {
            LiquidInstanceController instance = activeInstances[i];
            if (instance == null) {
                continue;
            }

            Vector3 candidate = instance.transform.position;
            bool found = false;

            for (int attempt = 0; attempt < 40; attempt++) {
                candidate = new Vector3(
                    Random.Range(minX, maxX),
                    instance.transform.position.y,
                    Random.Range(minZ, maxZ)
                );

                if (robotController != null && Vector3.Distance(candidate, robotPosition) < fallbackLiquidRobotAvoidRadius) {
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

            if (!found) {
                candidate = instance.transform.position;
            }

            LiquidPreset nextPreset = availablePresets[Random.Range(0, availablePresets.Count)];
            float nextSizeMultiplier = nextPreset.GetRandomSizeMultiplier();

            instance.transform.position = candidate;
            instance.Configure(nextPreset, nextSizeMultiplier, true);
            usedPositions.Add(candidate);
        }
    }
}
