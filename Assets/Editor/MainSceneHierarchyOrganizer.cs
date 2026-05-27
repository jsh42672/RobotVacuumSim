using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MainSceneHierarchyOrganizer
{
    const string SystemsRootName = "__Systems";
    const string EnvironmentRootName = "__Environment";
    const string UiRootName = "__UI";
    const string ReferenceRootName = "__Reference";

    enum RootGroup
    {
        Systems,
        Environment,
        UI,
        Reference
    }

    [MenuItem("Tools/Robot Vacuum/Analyze Main Scene Hierarchy")]
    public static void AnalyzeMainSceneHierarchy()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) {
            Debug.LogWarning("[HierarchyOrganizer] No loaded active scene.");
            return;
        }

        List<string> lines = new List<string>();
        foreach (GameObject root in scene.GetRootGameObjects()) {
            if (IsOrganizerRoot(root.name)) {
                continue;
            }

            lines.Add($"- {root.name} => {ClassifyRoot(root)} (active={root.activeSelf}, components={string.Join(", ", GetComponentNames(root))})");
        }

        Debug.Log("[HierarchyOrganizer] Root analysis\n" + string.Join("\n", lines));
    }

    [MenuItem("Tools/Robot Vacuum/Organize Main Scene Hierarchy")]
    public static void OrganizeMainSceneHierarchy()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) {
            Debug.LogWarning("[HierarchyOrganizer] No loaded active scene.");
            return;
        }

        Dictionary<RootGroup, Transform> groupRoots = new Dictionary<RootGroup, Transform>
        {
            { RootGroup.Systems, EnsureRoot(scene, SystemsRootName, 0) },
            { RootGroup.Environment, EnsureRoot(scene, EnvironmentRootName, 1) },
            { RootGroup.UI, EnsureRoot(scene, UiRootName, 2) },
            { RootGroup.Reference, EnsureRoot(scene, ReferenceRootName, 3) },
        };

        int movedCount = 0;
        foreach (GameObject root in scene.GetRootGameObjects()) {
            if (IsOrganizerRoot(root.name)) {
                continue;
            }

            RootGroup group = ClassifyRoot(root);
            Transform targetParent = groupRoots[group];
            if (root.transform.parent == targetParent) {
                continue;
            }

            Undo.SetTransformParent(root.transform, targetParent, "Organize Main Scene Hierarchy");
            movedCount++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[HierarchyOrganizer] Organized '{scene.name}' roots. moved={movedCount}");
    }

    static Transform EnsureRoot(Scene scene, string name, int siblingIndex)
    {
        GameObject existing = FindRoot(scene, name);
        if (existing == null) {
            existing = new GameObject(name);
            SceneManager.MoveGameObjectToScene(existing, scene);
            Undo.RegisterCreatedObjectUndo(existing, $"Create {name}");
        }

        Transform transform = existing.transform;
        transform.SetParent(null);
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;
        transform.SetSiblingIndex(siblingIndex);
        return transform;
    }

    static GameObject FindRoot(Scene scene, string name)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++) {
            if (roots[i].name == name) {
                return roots[i];
            }
        }

        return null;
    }

    static bool IsOrganizerRoot(string rootName)
    {
        return rootName == SystemsRootName
            || rootName == EnvironmentRootName
            || rootName == UiRootName
            || rootName == ReferenceRootName;
    }

    static RootGroup ClassifyRoot(GameObject root)
    {
        if (root == null) {
            return RootGroup.Reference;
        }

        if (root.GetComponent<SimulationDashboardUI>() != null
            || root.GetComponentInChildren<Canvas>(true) != null
            || root.name.Contains("Dashboard")) {
            return RootGroup.UI;
        }

        if (root.GetComponent<SimulationManager>() != null
            || root.GetComponent<LightingManager>() != null
            || root.GetComponent<NavMeshSurface>() != null
            || root.GetComponent<Camera>() != null
            || root.GetComponent<Light>() != null
            || root.name.Contains("Simulation")
            || root.name.Contains("Camera")) {
            return RootGroup.Systems;
        }

        if (!root.activeSelf) {
            return RootGroup.Reference;
        }

        return RootGroup.Environment;
    }

    static string[] GetComponentNames(GameObject target)
    {
        Component[] components = target.GetComponents<Component>();
        List<string> names = new List<string>(components.Length);
        for (int i = 0; i < components.Length; i++) {
            if (components[i] == null) {
                names.Add("Missing");
                continue;
            }

            names.Add(components[i].GetType().Name);
        }

        return names.ToArray();
    }
}
