using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class RobotVacuumSceneDebugVisibility
{
    private const string DisableNavMeshPreferenceKey = "RobotVacuumSim.DisableNavMeshSceneOverlay";

    static RobotVacuumSceneDebugVisibility()
    {
        EditorApplication.delayCall += ApplyStartupVisibilityDefaults;
    }

    [MenuItem("Tools/RobotVacuumSim/Scene Visibility/Hide NavMesh And Robot Debug Gizmos")]
    public static void HideDebugVisuals()
    {
        EditorPrefs.SetBool(DisableNavMeshPreferenceKey, true);
        SetNavMeshVisualization(false);
        SetRobotDebugGizmos(false);
        SceneView.RepaintAll();
    }

    [MenuItem("Tools/RobotVacuumSim/Scene Visibility/Show NavMesh Overlay")]
    public static void ShowNavMeshOverlay()
    {
        EditorPrefs.SetBool(DisableNavMeshPreferenceKey, false);
        SetNavMeshVisualization(true);
        SceneView.RepaintAll();
    }

    private static void ApplyStartupVisibilityDefaults()
    {
        if (EditorPrefs.GetBool(DisableNavMeshPreferenceKey, true)) {
            SetNavMeshVisualization(false);
        }
    }

    private static void SetRobotDebugGizmos(bool visible)
    {
        bool changed = false;
        changed |= SetCoverageGizmos(visible);
        changed |= SetBoustrophedonGizmos(visible);

        if (changed && !Application.isPlaying) {
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
    }

    private static bool SetCoverageGizmos(bool visible)
    {
        bool changed = false;
        ExplorationCoverageTracker[] trackers = Resources.FindObjectsOfTypeAll<ExplorationCoverageTracker>();
        foreach (ExplorationCoverageTracker tracker in trackers) {
            if (tracker == null || !tracker.gameObject.scene.isLoaded || tracker.showGizmos == visible) {
                continue;
            }

            Undo.RecordObject(tracker, "Toggle coverage gizmos");
            tracker.showGizmos = visible;
            EditorUtility.SetDirty(tracker);
            changed = true;
        }

        return changed;
    }

    private static bool SetBoustrophedonGizmos(bool visible)
    {
        bool changed = false;
        BoustrophedonNavigator[] navigators = Resources.FindObjectsOfTypeAll<BoustrophedonNavigator>();
        FieldInfo field = typeof(BoustrophedonNavigator).GetField(
            "showGizmos",
            BindingFlags.Instance | BindingFlags.NonPublic);

        if (field == null) {
            return false;
        }

        foreach (BoustrophedonNavigator navigator in navigators) {
            if (navigator == null || !navigator.gameObject.scene.isLoaded) {
                continue;
            }

            bool current = (bool)field.GetValue(navigator);
            if (current == visible) {
                continue;
            }

            Undo.RecordObject(navigator, "Toggle boustrophedon gizmos");
            field.SetValue(navigator, visible);
            EditorUtility.SetDirty(navigator);
            changed = true;
        }

        return changed;
    }

    private static bool SetNavMeshVisualization(bool visible)
    {
        Type settingsType = FindType("UnityEditor.AI.NavMeshVisualizationSettings");
        if (settingsType == null) {
            return false;
        }

        PropertyInfo showNavigationProperty = settingsType.GetProperty(
            "showNavigation",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        if (showNavigationProperty != null && showNavigationProperty.PropertyType == typeof(bool)) {
            showNavigationProperty.SetValue(null, visible);
            return true;
        }

        FieldInfo showNavigationField = settingsType.GetField(
            "showNavigation",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        if (showNavigationField != null && showNavigationField.FieldType == typeof(bool)) {
            showNavigationField.SetValue(null, visible);
            return true;
        }

        return false;
    }

    private static Type FindType(string fullName)
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++) {
            Type type = assemblies[i].GetType(fullName);
            if (type != null) {
                return type;
            }
        }

        return null;
    }
}
