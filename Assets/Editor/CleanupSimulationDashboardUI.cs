using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 삭제된 SimulationDashboardUI 컴포넌트를 참조하는 모든 Button onClick을
/// 씬·프리팹에서 일괄 제거하는 Editor 유틸리티.
/// </summary>
public static class CleanupSimulationDashboardUI
{
    private const string OldTypeName = "SimulationDashboardUI";

    public static void Execute()
    {
        int totalRemoved   = 0;
        int buttonsChanged = 0;

        // ── 1. 현재 로드된 모든 씬의 Button 처리 ──────────────────────────
        Button[] allButtons = Resources.FindObjectsOfTypeAll<Button>();
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            // 씬에 속한 오브젝트만 처리 (에셋 파일은 별도 처리)
            if (!btn.gameObject.scene.IsValid()) continue;

            int removed = CleanButtonOnClick(btn, out string log);
            if (removed > 0)
            {
                Debug.Log($"[Cleanup] 씬 '{btn.gameObject.scene.name}' / '{btn.gameObject.name}': {removed}개 제거\n{log}");
                totalRemoved   += removed;
                buttonsChanged++;
            }
        }

        // 씬 저장
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
        {
            var scene = EditorSceneManager.GetSceneAt(i);
            if (scene.isLoaded && scene.isDirty)
            {
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[Cleanup] 씬 저장: {scene.path}");
            }
        }

        // ── 2. 프리팹 처리 ────────────────────────────────────────────────
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" });
        foreach (string guid in prefabGuids)
        {
            string path   = AssetDatabase.GUIDToAssetPath(guid);
            using var scope = new PrefabUtility.EditPrefabContentsScope(path);
            Button[] prefabButtons = scope.prefabContentsRoot.GetComponentsInChildren<Button>(true);
            bool prefabDirty = false;

            foreach (var btn in prefabButtons)
            {
                int removed = CleanButtonOnClick(btn, out string log);
                if (removed > 0)
                {
                    Debug.Log($"[Cleanup] 프리팹 '{path}' / '{btn.gameObject.name}': {removed}개 제거\n{log}");
                    totalRemoved   += removed;
                    buttonsChanged++;
                    prefabDirty = true;
                }
            }

            if (prefabDirty)
                Debug.Log($"[Cleanup] 프리팹 저장: {path}");
            // EditPrefabContentsScope가 scope 종료 시 자동 저장
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[Cleanup] ✅ 완료 — 버튼 {buttonsChanged}개에서 총 {totalRemoved}개 {OldTypeName} onClick 제거 및 저장 완료");
    }

    // ── 헬퍼: 버튼 하나의 onClick 정리 ───────────────────────────────────
    static int CleanButtonOnClick(Button btn, out string log)
    {
        var so         = new SerializedObject(btn);
        var callsProp  = so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
        var logLines   = new List<string>();

        if (callsProp == null || !callsProp.isArray)
        {
            log = "";
            return 0;
        }

        var toRemove = new List<int>();
        for (int i = 0; i < callsProp.arraySize; i++)
        {
            var call       = callsProp.GetArrayElementAtIndex(i);
            var targetProp = call.FindPropertyRelative("m_Target");
            var typeProp   = call.FindPropertyRelative("m_TargetAssemblyTypeName");
            var methodProp = call.FindPropertyRelative("m_MethodName");

            bool targetNull   = targetProp != null && targetProp.objectReferenceValue == null;
            bool isOldType    = typeProp   != null && typeProp.stringValue.Contains(OldTypeName);

            if (isOldType || (targetNull && typeProp != null && !string.IsNullOrEmpty(typeProp.stringValue)))
            {
                toRemove.Add(i);
                logLines.Add($"  [{i}] type={typeProp?.stringValue} method={methodProp?.stringValue}");
            }
        }

        if (toRemove.Count == 0)
        {
            log = "";
            return 0;
        }

        so.Update();
        for (int i = toRemove.Count - 1; i >= 0; i--)
            callsProp.DeleteArrayElementAtIndex(toRemove[i]);
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(btn);

        log = string.Join("\n", logLines);
        return toRemove.Count;
    }
}
