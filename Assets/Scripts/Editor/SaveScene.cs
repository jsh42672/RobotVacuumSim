using UnityEditor;
using UnityEditor.SceneManagement;

public class SaveScene
{
    public static string Execute()
    {
        bool saved = EditorSceneManager.SaveOpenScenes();
        return saved ? "Scene saved successfully" : "Scene save failed";
    }
}
