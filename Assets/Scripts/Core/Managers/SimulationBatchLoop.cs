using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("RobotVacuumSim/Core/Simulation Batch Loop")]
public class SimulationBatchLoop : MonoBehaviour
{
    [Header("Bindings")]
    [SerializeField] private ExperimentScenarioRunner scenarioRunner;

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

        if (!isRunning) {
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
        nextRunTime = runImmediatelyWhenStarted ? Time.time : Time.time + Mathf.Max(0.1f, intervalSeconds);
    }

    [ContextMenu("Stop Batch Loop")]
    public void StopLoop()
    {
        isRunning = false;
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
        if (scenarioRunner == null) {
            scenarioRunner = GetComponent<ExperimentScenarioRunner>();
        }

        if (scenarioRunner == null) {
            scenarioRunner = FindAnyObjectByType<ExperimentScenarioRunner>();
        }
    }
}
