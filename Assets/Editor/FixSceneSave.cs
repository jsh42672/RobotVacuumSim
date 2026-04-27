using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class FixSceneSave
{
    public static void Execute()
    {
        // Save current scene to original path
        bool saved = EditorSceneManager.SaveScene(
            EditorSceneManager.GetActiveScene(),
            "Assets/Scenes/MainScene.unity"
        );

        if (saved)
        {
            // Delete the incorrectly placed duplicate
            AssetDatabase.DeleteAsset("Assets/MainScene.unity");
            AssetDatabase.Refresh();
            Debug.Log("Scene saved to Assets/Scenes/MainScene.unity and duplicate removed.");
        }
        else
        {
            Debug.LogError("Failed to save scene.");
        }
    }
}
