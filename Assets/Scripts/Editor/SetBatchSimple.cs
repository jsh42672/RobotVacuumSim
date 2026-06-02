using UnityEngine;
using UnityEditor;

public class SetBatchSimple
{
    public static string Execute()
    {
        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch == null) return "ERROR: PhotoBatchCapture not found";

        // 물 1종
        batch.liquidMaterialIndices = new int[] { 0 };

        // 형태 3종 (Small_Round, Oval_Irregular, Branched_Puddle)
        batch.liquidShapes = new PhotoBatchCapture.LiquidShapeConfig[]
        {
            new PhotoBatchCapture.LiquidShapeConfig("S_Round",   0.22f, 0.030f),
            new PhotoBatchCapture.LiquidShapeConfig("M_Oval",    0.35f, 0.040f),
            new PhotoBatchCapture.LiquidShapeConfig("L_Branched",0.52f, 0.045f),
        };

        // 거리 고정 (중간 거리 1개)
        batch.captureDistances = new float[] { 0.85f };

        // X오프셋 고정 (중앙 1개)
        batch.captureXOffsets = new float[] { 0f };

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
