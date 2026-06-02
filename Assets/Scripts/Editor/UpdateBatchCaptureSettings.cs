using UnityEngine;
using UnityEditor;

public class UpdateBatchCaptureSettings
{
    public static string Execute()
    {
        var batch = Object.FindFirstObjectByType<PhotoBatchCapture>();
        if (batch == null) return "ERROR: PhotoBatchCapture not found";

        var tb = Object.FindFirstObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: TestBench not found";

        // liquidLabels 확인 - Water(0) 와 Cola 인덱스 찾기
        var labels = tb.liquidLabels ?? new string[0];
        int waterIdx = -1;
        int colaIdx  = -1;
        for (int i = 0; i < labels.Length; i++) {
            string l = labels[i].ToLower();
            if (waterIdx < 0 && (l.Contains("water") || l.Contains("물"))) waterIdx = i;
            if (colaIdx  < 0 && l.Contains("cola"))  colaIdx  = i;
        }

        if (waterIdx < 0) waterIdx = 0;
        if (colaIdx  < 0) colaIdx  = labels.Length - 1;

        // 액체 종류: 물(waterIdx) + 콜라(colaIdx) 2종
        batch.liquidMaterialIndices = new int[] { waterIdx, colaIdx };

        // 조명: 밝기 3종 × 색온도 3종 = 9 preset
        // (angle=0 Top만, 색온도: 0=Warm전구색, 1=Neutral주백색, 2=Cool주광색)
        batch.lightingPresets = new PhotoBatchCapture.LightingConfig[] {
            // Dark(어두움)
            new PhotoBatchCapture.LightingConfig("Dark_Warm",    0, 0, 0),
            new PhotoBatchCapture.LightingConfig("Dark_Neutral", 0, 0, 1),
            new PhotoBatchCapture.LightingConfig("Dark_Cool",    0, 0, 2),
            // Normal(보통)
            new PhotoBatchCapture.LightingConfig("Normal_Warm",    0, 1, 0),
            new PhotoBatchCapture.LightingConfig("Normal_Neutral", 0, 1, 1),
            new PhotoBatchCapture.LightingConfig("Normal_Cool",    0, 1, 2),
            // Bright(밝음)
            new PhotoBatchCapture.LightingConfig("Bright_Warm",    0, 2, 0),
            new PhotoBatchCapture.LightingConfig("Bright_Neutral", 0, 2, 1),
            new PhotoBatchCapture.LightingConfig("Bright_Cool",    0, 2, 2),
        };

        // 바닥: 5종 (인덱스 0~4)
        batch.floorIndices = new int[] { 0, 1, 2, 3, 4 };

        // 거리: 3종 (가까움, 중간, 멈)
        batch.captureDistances = new float[] { 0.55f, 0.85f, 1.15f };

        // X오프셋: 3종 (왼, 중, 오)
        batch.captureXOffsets = new float[] { -0.06f, 0f, 0.06f };

        // settle 프레임
        batch.settleFrames = 3;

        EditorUtility.SetDirty(batch.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(batch.gameObject.scene);

        int total = batch.floorIndices.Length
                  * batch.lightingPresets.Length
                  * batch.liquidMaterialIndices.Length
                  * batch.liquidShapes.Length
                  * batch.captureDistances.Length
                  * batch.captureXOffsets.Length;

        return $"OK | waterIdx={waterIdx} colaIdx={colaIdx}\n"
             + $"floors={batch.floorIndices.Length} × lighting={batch.lightingPresets.Length} × mats={batch.liquidMaterialIndices.Length} × shapes={batch.liquidShapes.Length} × dist={batch.captureDistances.Length} × xOff={batch.captureXOffsets.Length}\n"
             + $"예상 총 장수: {total}장";
    }
}
