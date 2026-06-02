using UnityEngine;
using UnityEditor;

public class FixMaterialIndex
{
    public static string Execute()
    {
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "TestBench not found";

        // liquidMaterials 인덱스 확인
        string matList = "";
        if (tb.liquidMaterials != null)
            for (int i = 0; i < tb.liquidMaterials.Length; i++)
                matList += $"\n  [{i}] {(tb.liquidMaterials[i] != null ? tb.liquidMaterials[i].name : "NULL")}";

        // Liquid_Water_URP 인덱스 찾기
        int waterUrpIdx = -1;
        if (tb.liquidMaterials != null)
            for (int i = 0; i < tb.liquidMaterials.Length; i++)
                if (tb.liquidMaterials[i] != null && tb.liquidMaterials[i].name == "Liquid_Water_URP")
                { waterUrpIdx = i; break; }

        // PhotoBatchCapture 인덱스 업데이트
        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch != null && waterUrpIdx >= 0)
        {
            batch.liquidMaterialIndices = new int[] { waterUrpIdx };
            batch.settleFrames = 5; // 안정화 프레임 늘리기
            EditorUtility.SetDirty(batch.gameObject);
        }

        // LiquidLightingSync 컴포넌트들도 Liquid_Water_URP 머티리얼 사용 확인
        EditorUtility.SetDirty(tb.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        return $"liquidMaterials:{matList}\n\nLiquid_Water_URP idx={waterUrpIdx}\nBatch liquidMaterialIndices=[{waterUrpIdx}]\nsettleFrames=5";
    }
}
