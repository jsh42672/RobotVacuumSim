using UnityEngine;
using UnityEditor;

public class PrepBatchAndPlay
{
    public static string Execute()
    {
        // TestBench liquidYOffset 를 반쯤 묻히는 값으로 설정
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: TestBench not found";

        // liquidYOffset: 음수 = 바닥 아래로 묻힘
        // 현재 BakeScaleY=0.045, thickness=0.025 기준 메시 높이 약 0.04~0.06
        // 절반 = ~0.02~0.03 → -0.022 정도
        var so = new SerializedObject(tb);
        var prop = so.FindProperty("liquidYOffset");
        if (prop != null)
        {
            prop.floatValue = -0.018f;
            so.ApplyModifiedProperties();
        }

        EditorUtility.SetDirty(tb.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        return $"OK — liquidYOffset = {tb.liquidYOffset:0.000}";
    }
}
