using UnityEngine;
using UnityEditor;

public class AddAutoStart
{
    public static string Execute()
    {
        // 이미 있으면 스킵
        var existing = Object.FindAnyObjectByType<BatchCaptureAutoStart>();
        if (existing != null) return $"Already exists on: {existing.gameObject.name}";

        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch == null) return "ERROR: PhotoBatchCapture not found";

        batch.gameObject.AddComponent<BatchCaptureAutoStart>();
        EditorUtility.SetDirty(batch.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        return "BatchCaptureAutoStart added and scene saved.";
    }

    [MenuItem("RobotVacuumSim/Capture/Remove AutoStart")]
    static void RemoveAutoStart()
    {
        var existing = Object.FindAnyObjectByType<BatchCaptureAutoStart>();
        if (existing != null) {
            Object.DestroyImmediate(existing);
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            Debug.Log("BatchCaptureAutoStart removed.");
        }
    }
}
