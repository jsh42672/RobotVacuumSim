using UnityEngine;
using UnityEditor;

public class AddExplorationHUD
{
    public static void Execute()
    {
        GameObject systems = GameObject.Find("SimulationSystems");
        if (systems == null) { Debug.LogError("SimulationSystems not found"); return; }

        ExplorationHUD hud = systems.GetComponent<ExplorationHUD>();
        if (hud == null)
            hud = systems.AddComponent<ExplorationHUD>();

        GameObject robot = GameObject.Find("Robot");
        if (robot != null)
        {
            BasicRobotNavMovement movement = robot.GetComponent<BasicRobotNavMovement>();
            if (movement != null) hud.robotMovement = movement;
        }

        EditorUtility.SetDirty(systems);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(systems.scene);
        Debug.Log("ExplorationHUD added and configured.");
    }
}

