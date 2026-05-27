using UnityEditor;
using UnityEngine;

public static class SimulationDashboardPrefabSetup
{
    [MenuItem("Tools/Robot Vacuum/Validate Dashboard Prefab")]
    public static void ValidateDashboardPrefab()
    {
        const string prefabPath = "Assets/Prefabs/Managers/SimulationDashboard.prefab";
        var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);

        var ui = prefabRoot.GetComponent<SimulationDashboardUI>();
        if (ui == null) { Debug.LogError("[DashboardSetup] SimulationDashboardUI not found"); }
        else { Debug.Log($"[DashboardSetup] OK — simulationManager={(ui.simulationManager != null ? ui.simulationManager.name : "null")}"); }

        PrefabUtility.UnloadPrefabContents(prefabRoot);
    }
}
