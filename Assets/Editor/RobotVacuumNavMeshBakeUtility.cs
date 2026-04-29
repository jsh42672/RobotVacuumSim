using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RobotVacuumNavMeshBakeUtility
{
    private const string MainScenePath = "Assets/Scenes/MainScene.unity";

    [MenuItem("Tools/RobotVacuumSim/Bake NavMesh In Open Scene")]
    public static void BakeOpenScene()
    {
        BakeSurfacesInActiveScene(saveScene: true);
    }

    [MenuItem("Tools/RobotVacuumSim/Bake MainScene NavMesh")]
    public static void BakeMainScene()
    {
        EditorSceneManager.OpenScene(MainScenePath);
        BakeSurfacesInActiveScene(saveScene: true);
    }

    public static void BakeMainSceneFromCommandLine()
    {
        BakeMainScene();
        EditorApplication.Exit(0);
    }

    private static void BakeSurfacesInActiveScene(bool saveScene)
    {
        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );

        surfaces = surfaces.Where(surface => surface != null && surface.enabled).ToArray();
        if (surfaces.Length == 0) {
            Debug.LogWarning("[RobotVacuumNavMeshBakeUtility] No enabled NavMeshSurface found in the active scene.");
            return;
        }

        foreach (NavMeshSurface surface in surfaces) {
            BakeSurface(surface);
        }

        AssetDatabase.SaveAssets();

        if (saveScene) {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        Debug.Log($"[RobotVacuumNavMeshBakeUtility] Baked {surfaces.Length} NavMeshSurface object(s).");
    }

    private static void BakeSurface(NavMeshSurface surface)
    {
        string previousAssetPath = surface.navMeshData != null
            ? AssetDatabase.GetAssetPath(surface.navMeshData)
            : string.Empty;

        surface.BuildNavMesh();

        if (surface.navMeshData == null) {
            Debug.LogWarning($"[RobotVacuumNavMeshBakeUtility] Failed to build NavMesh for {surface.name}.", surface);
            return;
        }

        if (!AssetDatabase.Contains(surface.navMeshData)) {
            string assetPath = string.IsNullOrEmpty(previousAssetPath)
                ? CreateNavMeshAssetPath(surface)
                : previousAssetPath;

            if (!string.IsNullOrEmpty(previousAssetPath)) {
                AssetDatabase.DeleteAsset(previousAssetPath);
            }

            AssetDatabase.CreateAsset(surface.navMeshData, assetPath);
        }

        EditorUtility.SetDirty(surface);
    }

    private static string CreateNavMeshAssetPath(NavMeshSurface surface)
    {
        string scenePath = surface.gameObject.scene.path;
        string sceneDirectory = string.IsNullOrEmpty(scenePath)
            ? "Assets"
            : Path.Combine(Path.GetDirectoryName(scenePath), Path.GetFileNameWithoutExtension(scenePath));

        if (!Directory.Exists(sceneDirectory)) {
            Directory.CreateDirectory(sceneDirectory);
        }

        string safeName = string.Concat(surface.gameObject.name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string assetPath = Path.Combine(sceneDirectory, $"NavMesh-{safeName}.asset").Replace("\\", "/");
        return AssetDatabase.GenerateUniqueAssetPath(assetPath);
    }
}
