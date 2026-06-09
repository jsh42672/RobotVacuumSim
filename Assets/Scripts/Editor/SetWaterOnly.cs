using UnityEngine;
using UnityEditor;

public class SetWaterOnly
{
    public static string Execute()
    {
        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch == null) return "ERROR: PhotoBatchCapture not found";

        batch.liquidMaterialIndices = new int[] { 0 }; // 물만

        EditorUtility.SetDirty(batch.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(batch.gameObject.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        int total = batch.floorIndices.Length
                  * batch.lightingPresets.Length
                  * batch.liquidMaterialIndices.Length
                  * batch.liquidShapes.Length
                  * batch.captureDistances.Length
                  * batch.captureXOffsets.Length;

        return $"OK — 물만 사용. 예상 총 장수: {total}장";
    }
}
