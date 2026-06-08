using UnityEngine;
using UnityEditor;

public class FixBatchSetup
{
    public static string Execute()
    {
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: TestBench not found";

        var so = new SerializedObject(tb);

        // 매번 새 형태를 런타임으로 생성
        so.FindProperty("useRuntimeMetaballLiquid").boolValue = true;
        so.FindProperty("usePlacedSceneLiquid").boolValue     = false;

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(tb.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        // 씬에서 제어되지 않는 다른 라이트 목록 확인
        var allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        string otherLights = "";
        foreach (var l in allLights)
        {
            if (l.gameObject.activeSelf && l.intensity > 0.1f)
                otherLights += $"\n  [{l.type}] {l.gameObject.name} intensity={l.intensity:0.0}";
        }

        return $"useRuntimeMetaball=True, usePlacedScene=False\n활성 라이트:{otherLights}";
    }
}
