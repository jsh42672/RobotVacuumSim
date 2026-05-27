using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("RobotVacuumSim/Core/Simulation Batch Loop")]
public class SimulationBatchLoop : MonoBehaviour
{
    [Header("Bindings")]
    [SerializeField] private ExperimentScenarioRunner scenarioRunner;
    [SerializeField] private SimulationManager simulationManager;

    [Header("Execution")]
    [SerializeField] private bool runOnStart = false;
    [SerializeField] private KeyCode toggleLoopKey = KeyCode.None;
    [SerializeField] private bool runImmediatelyWhenStarted = true;
    [SerializeField] private float intervalSeconds = 8f;
    [SerializeField] private int maxIterations = 0;

    [Header("State")]
    [SerializeField] private bool isRunning;
    [SerializeField] private int completedIterations;

    private float nextRunTime;

    public bool IsRunning => isRunning;
    public int CompletedIterations => completedIterations;

    void Start()
    {
        AutoBind();

        if (runOnStart) {
            StartLoop();
        }
    }

    void Update()
    {
        if (toggleLoopKey != KeyCode.None && Input.GetKeyDown(toggleLoopKey)) {
            ToggleLoop();
        }

        if (simulationManager != null) {
            completedIterations = simulationManager.CompletedIterations;
            if (isRunning && !simulationManager.IsSimulationRunning && completedIterations > 0) {
                isRunning = false;
            }
        }

        if (!isRunning) {
            return;
        }

        if (simulationManager != null) {
            return;
        }

        if (Time.time >= nextRunTime) {
            RunNextIteration();
        }
    }

    [ContextMenu("Start Batch Loop")]
    public void StartLoop()
    {
        AutoBind();

        completedIterations = 0;
        isRunning = true;

        if (simulationManager != null) {
            if (maxIterations > 0) {
                simulationManager.totalIterations = maxIterations;
            }

            simulationManager.StartSimulation();
            return;
        }

        nextRunTime = runImmediatelyWhenStarted ? Time.time : Time.time + Mathf.Max(0.1f, intervalSeconds);
    }

    [ContextMenu("Stop Batch Loop")]
    public void StopLoop()
    {
        isRunning = false;
        if (simulationManager != null && simulationManager.IsSimulationRunning) {
            simulationManager.StopSimulation();
        }
    }

    [ContextMenu("Toggle Batch Loop")]
    public void ToggleLoop()
    {
        if (isRunning) {
            StopLoop();
        }
        else {
            StartLoop();
        }
    }

    [ContextMenu("Run One Scenario Iteration")]
    public void RunOneIteration()
    {
        AutoBind();
        RunScenarioIfAvailable();
        completedIterations++;
    }

    private void RunNextIteration()
    {
        RunScenarioIfAvailable();
        completedIterations++;

        if (maxIterations > 0 && completedIterations >= maxIterations) {
            StopLoop();
            return;
        }

        nextRunTime = Time.time + Mathf.Max(0.1f, intervalSeconds);
    }

    private void RunScenarioIfAvailable()
    {
        if (scenarioRunner == null) {
            Debug.LogWarning($"{name}: SimulationBatchLoop has no ExperimentScenarioRunner.");
            return;
        }

        scenarioRunner.RunScenario();
    }

    private void AutoBind()
    {
        if (simulationManager == null) {
            simulationManager = GetComponent<SimulationManager>();
        }

        if (simulationManager == null) {
            simulationManager = FindAnyObjectByType<SimulationManager>();
        }

        if (scenarioRunner == null) {
            scenarioRunner = GetComponent<ExperimentScenarioRunner>();
        }

        if (scenarioRunner == null) {
            scenarioRunner = FindAnyObjectByType<ExperimentScenarioRunner>();
        }
    }
}
