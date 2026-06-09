using UnityEngine;
using UnityEditor;

public class FixAllBatchIssues
{
    public static string Execute()
    {
        var results = new System.Text.StringBuilder();

        // ── 1. TestBench: Runtime Metaball 사용 ─────────────────────
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: TestBench not found";

        var tbSo = new SerializedObject(tb);
        tbSo.FindProperty("useRuntimeMetaballLiquid").boolValue = true;
        tbSo.FindProperty("usePlacedSceneLiquid").boolValue     = false;

        // ── 2. TestBench: Floor Game Objects에 화강암 추가 ──────────
        var granite = GameObject.Find("Fine Granite Clean Tile Grid");
        if (granite != null)
        {
            var floorGoProp = tbSo.FindProperty("floorGameObjects");
            // 이미 있는지 확인
            bool alreadyAdded = false;
            for (int i = 0; i < floorGoProp.arraySize; i++)
                if (floorGoProp.GetArrayElementAtIndex(i).objectReferenceValue == granite)
                { alreadyAdded = true; break; }

            if (!alreadyAdded)
            {
                floorGoProp.arraySize++;
                floorGoProp.GetArrayElementAtIndex(floorGoProp.arraySize - 1).objectReferenceValue = granite;
            }
            results.AppendLine($"Granite added at floorGameObjects[{floorGoProp.arraySize - 1}]");
        }
        else
        {
            results.AppendLine("WARNING: 'Fine Granite Clean Tile Grid' not found in scene");
        }

        tbSo.ApplyModifiedProperties();
        EditorUtility.SetDirty(tb.gameObject);
        results.AppendLine("TestBench: useRuntimeMetaball=True, usePlacedScene=False");

        // ── 3. PhotoLightingPresetRig: AutoFindLights ────────────────
        var rig = Object.FindAnyObjectByType<PhotoLightingPresetRig>();
        if (rig != null)
        {
            rig.AutoFindLights();
            EditorUtility.SetDirty(rig.gameObject);
            results.AppendLine($"LightingRig: AutoFindLights done, extraLights={rig.extraLightsToDisableInVeryDark?.Length}");
        }
        else results.AppendLine("WARNING: PhotoLightingPresetRig not found");

        // ── 4. PhotoBatchCapture: 설정 정리 ──────────────────────────
        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch != null)
        {
            // liquidMaterialIndices = [0] 하나만
            batch.liquidMaterialIndices = new int[] { 0 };

            // Bright = brightness index 3, VeryDark = 0
            batch.lightingPresets = new PhotoBatchCapture.LightingConfig[]
            {
                new PhotoBatchCapture.LightingConfig("VeryDark", 0, 0, 1),
                new PhotoBatchCapture.LightingConfig("Bright",   0, 3, 1),
            };

            // floorIndices: 0~4 (4=granite gameobject)
            int graniteIdx = (tb.floorMaterials != null ? tb.floorMaterials.Length : 0); // plain 없으니 바로 뒤
            batch.floorIndices = new int[] { 0, 1, 2, 3, graniteIdx };

            EditorUtility.SetDirty(batch.gameObject);

            int total = batch.floorIndices.Length
                      * batch.lightingPresets.Length
                      * batch.liquidMaterialIndices.Length
                      * batch.liquidShapes.Length
                      * batch.captureDistances.Length
                      * batch.captureXOffsets.Length;

            results.AppendLine($"BatchCapture: fixed. graniteIdx={graniteIdx}, total={total}장");
        }
        else results.AppendLine("WARNING: PhotoBatchCapture not found");

        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        return results.ToString();
    }
}
