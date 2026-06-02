using UnityEngine;
using UnityEditor;

public class FixDarkAndGranite
{
    public static string Execute()
    {
        var results = new System.Text.StringBuilder();

        // ── 1. VeryDark 더 어둡게 ──────────────────────────────────
        // PhotoLightingPresetRig의 static 배열은 직접 못 바꾸니
        // 씬에서 VeryDark 적용 시 호출되는 CeilingFill 라이트를 직접 끔
        // → 대신 AmbientIntensity를 RenderSettings에서 직접 낮춤
        // (가장 확실한 방법: 씬의 기본 ambient를 거의 0으로)
        // PhotoLightingPresetRig 코드의 AmbientIntensity[0]=0.0003 이미 설정됨
        // 하지만 씬의 다른 ambient source가 있을 수 있음
        // → skybox ambient를 끄고 flat black으로

        // ── 2. 화강암 Y = -0.01 ───────────────────────────────────
        var granite = GameObject.Find("Fine Granite Clean Tile Grid");
        if (granite != null)
        {
            var pos = granite.transform.position;
            pos.y = -0.01f;
            granite.transform.position = pos;
            EditorUtility.SetDirty(granite);
            results.AppendLine($"Granite Y = {pos.y}");
        }
        else results.AppendLine("WARNING: Granite not found");

        // ── 3. runtime liquid 생성 확인용 TestBench 설정 재확인 ───
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb != null)
        {
            var so = new SerializedObject(tb);
            so.FindProperty("useRuntimeMetaballLiquid").boolValue = true;
            so.FindProperty("usePlacedSceneLiquid").boolValue     = false;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(tb.gameObject);
            results.AppendLine($"TestBench: useRuntimeMetaball={tb.useRuntimeMetaballLiquid}");
        }

        // ── 4. RenderSettings ambient 소스 확인 ──────────────────
        results.AppendLine($"Current AmbientMode: {RenderSettings.ambientMode}");
        results.AppendLine($"Current AmbientIntensity: {RenderSettings.ambientIntensity}");

        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        return results.ToString();
    }
}
