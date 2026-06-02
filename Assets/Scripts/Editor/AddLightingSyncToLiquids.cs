using UnityEngine;
using UnityEditor;

public class AddLightingSyncToLiquids
{
    public static string Execute()
    {
        // "Liquid" 태그가 붙은 모든 오브젝트 찾기
        var liquidObjects = GameObject.FindGameObjectsWithTag("Liquid");
        int added = 0;
        int skipped = 0;

        foreach (var go in liquidObjects)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer == null) { skipped++; continue; }

            // 이미 있으면 스킵
            if (go.GetComponent<LiquidLightingSync>() != null) { skipped++; continue; }

            Undo.RecordObject(go, "Add LiquidLightingSync");
            go.AddComponent<LiquidLightingSync>();
            EditorUtility.SetDirty(go);
            added++;
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();

        return $"완료 — 추가: {added}개, 스킵: {skipped}개 (총 Liquid 태그: {liquidObjects.Length}개)";
    }
}
