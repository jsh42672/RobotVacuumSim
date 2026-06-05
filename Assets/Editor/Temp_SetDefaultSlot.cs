using UnityEngine;
using UnityEditor;

public static class Temp_SetDefaultSlot
{
    public static void Execute()
    {
        var detector = Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        if (detector == null) { Debug.LogError("[Slot] Detector not found!"); return; }

        int before = detector.activeSlotIndex;
        detector.activeSlotIndex = 0;
        EditorUtility.SetDirty(detector);

        // 씬 저장 (Inspector 변경사항 유지)
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(detector.gameObject.scene);

        Debug.Log($"[Slot] activeSlotIndex {before} → 0 (SegFormer가 기본 슬롯으로 설정됨)");

        // 현재 슬롯 config 확인
        if (detector.modelSlots != null && detector.modelSlots.Length > 0) {
            var slot = detector.modelSlots[0];
            Debug.Log($"[Slot] Slot[0]: label={slot.label}, config={slot.config?.name ?? "NULL"}, model={slot.config?.modelAsset?.name ?? "NULL"}");
        }
    }
}
