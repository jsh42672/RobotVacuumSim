using UnityEngine;
using UnityEditor;

public class SetupPhotoBatchCapture
{
    public static string Execute()
    {
        // PhotoBatchCapture 이미 있는지 확인
        var existing = Object.FindFirstObjectByType<PhotoBatchCapture>();
        if (existing != null)
            return $"PhotoBatchCapture already exists on: {existing.gameObject.name}";

        // TestBench 오브젝트 찾기
        var testBenchGo = GameObject.Find("RobotViewOnnxTestBench");
        if (testBenchGo == null) return "ERROR: RobotViewOnnxTestBench not found";

        var tb = testBenchGo.GetComponent<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: RobotViewOnnxTestBench component not found";

        // PhotoLightingPresetRig 찾기
        var rig = Object.FindFirstObjectByType<PhotoLightingPresetRig>();

        // BatchCapture GameObject 생성 및 컴포넌트 추가
        var batchGo = new GameObject("PhotoBatchCapture");
        var batch = batchGo.AddComponent<PhotoBatchCapture>();

        // 참조 연결
        batch.testBench = tb;
        batch.lightingRig = rig;
        batch.outputSubFolder = "LiquidPhotos";
        batch.settleFrames = 3;

        // 씬 dirty 마킹
        EditorUtility.SetDirty(batchGo);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(batchGo.scene);

        string rigStatus = rig != null ? $"connected ({rig.gameObject.name})" : "NOT FOUND (set manually)";
        return $"PhotoBatchCapture created. testBench=connected, lightingRig={rigStatus}";
    }
}
