using UnityEngine;
using UnityEditor;

public class SetBatchFinal
{
    public static string Execute()
    {
        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch == null) return "ERROR: PhotoBatchCapture not found";

        // 조명 2종만 (Very Dark / Bright)
        batch.lightingPresets = new PhotoBatchCapture.LightingConfig[]
        {
            new PhotoBatchCapture.LightingConfig("VeryDark",  0, 0, 1),  // angle=Top, brightness=VeryDark(0), colorTemp=Neutral
            new PhotoBatchCapture.LightingConfig("Bright",    0, 3, 1),  // angle=Top, brightness=Bright(3), colorTemp=Neutral
        };

        EditorUtility.SetDirty(batch.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(batch.gameObject.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        int total = batch.floorIndices.Length
                  * batch.lightingPresets.Length
                  * batch.liquidMaterialIndices.Length
                  * batch.liquidShapes.Length
                  * batch.captureDistances.Length
                  * batch.captureXOffsets.Length;

        return $"OK | floors={batch.floorIndices.Length} × lighting={batch.lightingPresets.Length} × mats={batch.liquidMaterialIndices.Length} × shapes={batch.liquidShapes.Length} × dist={batch.captureDistances.Length} × xOff={batch.captureXOffsets.Length} = {total}장";
    }
}
