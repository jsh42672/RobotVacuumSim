using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class DashboardNamedSetupButtonBinder
{
    static readonly ButtonBinding[] Bindings =
    {
        new ButtonBinding("VeryDarkLightButton", nameof(SimulationDashboardUI.SelectVeryDarkLight)),
        new ButtonBinding("DarkLightButton", nameof(SimulationDashboardUI.SelectDarkLight)),
        new ButtonBinding("BrightLightButton", nameof(SimulationDashboardUI.SelectBrightLight)),
        new ButtonBinding("VeryBrightLightButton", nameof(SimulationDashboardUI.SelectVeryBrightLight)),

        new ButtonBinding("BulbColorTemperatureButton", nameof(SimulationDashboardUI.SelectBulbColorTemperature)),
        new ButtonBinding("WhiteColorTemperatureButton", nameof(SimulationDashboardUI.SelectWhiteColorTemperature)),
        new ButtonBinding("DaylightColorTemperatureButton", nameof(SimulationDashboardUI.SelectDaylightColorTemperature)),

        new ButtonBinding("RandomFloorButton", nameof(SimulationDashboardUI.SelectRandomFloor)),
        new ButtonBinding("IndoorTileFloorButton", nameof(SimulationDashboardUI.SelectIndoorTileFloor)),
        new ButtonBinding("LaminateFloorButton", nameof(SimulationDashboardUI.SelectLaminateFloor)),
        new ButtonBinding("WoodPlankFloorButton", nameof(SimulationDashboardUI.SelectWoodPlankFloor)),
        new ButtonBinding("DefaultFloorButton", nameof(SimulationDashboardUI.SelectDefaultFloor)),
    };

    static readonly Dictionary<string, ButtonBinding> BindingsByObjectName = BuildBindingsByObjectName();
    static readonly HashSet<string> KnownMethodNames = BuildKnownMethodNames();

    [MenuItem("Tools/Robot Vacuum/Bind Named Setup Buttons")]
    public static void BindNamedSetupButtons()
    {
        SimulationDashboardUI dashboard = FindSceneDashboard();
        if (dashboard == null) {
            Debug.LogError("[DashboardNamedSetupButtonBinder] SimulationDashboardUI was not found in the open scene.");
            return;
        }

        int boundCount = 0;
        int missingCount = 0;
        HashSet<string> seenNames = new HashSet<string>();
        Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();

        foreach (Button button in buttons) {
            if (button == null || !button.gameObject.scene.IsValid()) continue;
            if (!BindingsByObjectName.TryGetValue(button.gameObject.name, out ButtonBinding binding)) continue;

            BindButton(button, dashboard, binding.MethodName);
            seenNames.Add(binding.ObjectName);
            boundCount++;
        }

        foreach (ButtonBinding binding in Bindings) {
            if (!seenNames.Contains(binding.ObjectName)) {
                Debug.LogWarning("[DashboardNamedSetupButtonBinder] Missing setup button: " + binding.ObjectName);
                missingCount++;
            }
        }

        EditorUtility.SetDirty(dashboard);
        EditorSceneManager.MarkSceneDirty(dashboard.gameObject.scene);
        Debug.Log("[DashboardNamedSetupButtonBinder] Bound named setup buttons: " + boundCount + ", missing: " + missingCount);
    }

    [MenuItem("Tools/Robot Vacuum/Bind Selected Named Setup Buttons")]
    public static void BindSelectedNamedSetupButtons()
    {
        SimulationDashboardUI dashboard = FindSceneDashboard();
        if (dashboard == null) {
            Debug.LogError("[DashboardNamedSetupButtonBinder] SimulationDashboardUI was not found in the open scene.");
            return;
        }

        int boundCount = 0;
        List<Button> buttons = CollectSelectedButtons();
        foreach (Button button in buttons) {
            if (button == null) continue;
            if (!BindingsByObjectName.TryGetValue(button.gameObject.name, out ButtonBinding binding)) {
                Debug.LogWarning("[DashboardNamedSetupButtonBinder] Skipped unnamed setup button: " + button.gameObject.name);
                continue;
            }

            BindButton(button, dashboard, binding.MethodName);
            boundCount++;
        }

        EditorUtility.SetDirty(dashboard);
        EditorSceneManager.MarkSceneDirty(dashboard.gameObject.scene);
        Debug.Log("[DashboardNamedSetupButtonBinder] Bound selected named setup buttons: " + boundCount);
    }

    static SimulationDashboardUI FindSceneDashboard()
    {
        SimulationDashboardUI[] dashboards = Resources.FindObjectsOfTypeAll<SimulationDashboardUI>();
        foreach (SimulationDashboardUI dashboard in dashboards) {
            if (dashboard != null && dashboard.gameObject.scene.IsValid()) return dashboard;
        }

        return null;
    }

    static List<Button> CollectSelectedButtons()
    {
        List<Button> buttons = new List<Button>();
        GameObject[] selectedObjects = Selection.gameObjects;
        foreach (GameObject selectedObject in selectedObjects) {
            if (selectedObject == null) continue;

            Button button = selectedObject.GetComponent<Button>();
            if (button != null && !buttons.Contains(button)) buttons.Add(button);

            Button[] childButtons = selectedObject.GetComponentsInChildren<Button>(true);
            foreach (Button childButton in childButtons) {
                if (childButton != null && !buttons.Contains(childButton)) buttons.Add(childButton);
            }
        }

        return buttons;
    }

    static void BindButton(Button button, SimulationDashboardUI dashboard, string methodName)
    {
        Undo.RecordObject(button, "Bind Named Dashboard Setup Button");
        RemoveKnownDashboardListeners(button, dashboard);

        UnityAction action = (UnityAction)Delegate.CreateDelegate(typeof(UnityAction), dashboard, methodName);
        UnityEventTools.AddPersistentListener(button.onClick, action);
        EditorUtility.SetDirty(button);
    }

    static void RemoveKnownDashboardListeners(Button button, SimulationDashboardUI dashboard)
    {
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--) {
            UnityEngine.Object target = button.onClick.GetPersistentTarget(i);
            string methodName = button.onClick.GetPersistentMethodName(i);
            if (target == dashboard && KnownMethodNames.Contains(methodName)) {
                UnityEventTools.RemovePersistentListener(button.onClick, i);
            }
        }
    }

    static Dictionary<string, ButtonBinding> BuildBindingsByObjectName()
    {
        Dictionary<string, ButtonBinding> result = new Dictionary<string, ButtonBinding>();
        foreach (ButtonBinding binding in Bindings) {
            result[binding.ObjectName] = binding;
        }

        return result;
    }

    static HashSet<string> BuildKnownMethodNames()
    {
        HashSet<string> result = new HashSet<string>();
        foreach (ButtonBinding binding in Bindings) {
            result.Add(binding.MethodName);
        }

        return result;
    }

    struct ButtonBinding
    {
        public readonly string ObjectName;
        public readonly string MethodName;

        public ButtonBinding(string objectName, string methodName)
        {
            ObjectName = objectName;
            MethodName = methodName;
        }
    }
}
