using System.IO;
using UnityEditor;
using UnityEngine;

public static class DashboardUITest
{
    const string ResultPath = "Assets/StreamingAssets/Logs/dashboard_test_result.txt";

    [MenuItem("Tools/Robot Vacuum/Test Dashboard UI")]
    public static void Run()
    {
        var lines = new System.Collections.Generic.List<string>();
        lines.Add("=== Dashboard UI Test ===");

        var ui = Object.FindAnyObjectByType<SimulationDashboardUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            lines.Add("ERROR: SimulationDashboardUI not found");
            Write(lines);
            return;
        }
        lines.Add("FOUND: " + ui.gameObject.name);

        // 칩 버튼 persistent listener 연결 검증
        lines.Add("--- Chip onClick wiring ---");
        void CheckChips(string label, UnityEngine.UI.Image[] chips) {
            for (int i = 0; i < chips.Length; i++) {
                var btn = chips[i]?.GetComponent<UnityEngine.UI.Button>();
                int cnt = btn != null ? btn.onClick.GetPersistentEventCount() : -1;
                lines.Add((cnt > 0 ? "OK  " : "FAIL") + $" {label}[{i}] listeners={cnt}");
            }
        }
        var so = new UnityEditor.SerializedObject(ui);
        UnityEngine.UI.Image[] GetChips(string field) {
            var p = so.FindProperty(field);
            if (p == null) return new UnityEngine.UI.Image[0];
            var arr = new UnityEngine.UI.Image[p.arraySize];
            for (int i = 0; i < p.arraySize; i++) arr[i] = p.GetArrayElementAtIndex(i).objectReferenceValue as UnityEngine.UI.Image;
            return arr;
        }
        CheckChips("modelSlot",    GetChips("modelSlotChipsArray"));
        CheckChips("map",          GetChips("mapChipsArray"));
        CheckChips("temperature",  GetChips("temperatureChipsArray"));
        CheckChips("floor",        GetChips("floorChipsArray"));
        CheckChips("liquid",       GetChips("liquidChipsArray"));
        CheckChips("overlay",      GetChips("overlayModeChipsArray"));
        CheckChips("placement",    GetChips("placementChipsArray"));
        CheckChips("shape",        GetChips("shapeChipsArray"));
        CheckChips("batchMode",    GetChips("batchModeChipsArray"));
        CheckChips("speed",        GetChips("speedChipsArray"));

        int ok = 0, fail = 0;
        void Try(string name, System.Action act) {
            try { act(); lines.Add("OK  " + name); ok++; }
            catch (System.Exception e) { lines.Add("FAIL " + name + ": " + e.Message); fail++; }
        }

        Try("OnLightIntensityChanged(0.8)",  () => ui.OnLightIntensityChanged(0.8f));
        Try("OnFurnitureCountChanged(0.5)",  () => ui.OnFurnitureCountChanged(0.5f));
        Try("OnLiquidCountChanged(0.3)",     () => ui.OnLiquidCountChanged(0.3f));
        Try("OnColorTempChanged(0.6)",       () => ui.OnColorTempChanged(0.6f));
        Try("OnIterationCountChanged(0.2)",  () => ui.OnIterationCountChanged(0.2f));
        Try("OnBatchLightMinChanged(0.2)",   () => ui.OnBatchLightMinChanged(0.2f));
        Try("OnBatchLightMaxChanged(0.8)",   () => ui.OnBatchLightMaxChanged(0.8f));
        Try("OnBatchFurnitureMinChanged(0.1)", () => ui.OnBatchFurnitureMinChanged(0.1f));
        Try("OnBatchFurnitureMaxChanged(0.4)", () => ui.OnBatchFurnitureMaxChanged(0.4f));
        Try("OnBatchLiquidMinChanged(0.2)",  () => ui.OnBatchLiquidMinChanged(0.2f));
        Try("OnBatchLiquidMaxChanged(0.7)",  () => ui.OnBatchLiquidMaxChanged(0.7f));
        Try("ToggleNightMode",               () => ui.ToggleNightMode());
        Try("SelectMap(1)",                  () => ui.SelectMap(1));
        Try("SelectMap(2)",                  () => ui.SelectMap(2));
        Try("SelectFloor(2)",                () => ui.SelectFloor(2));
        Try("SelectLiquid(1)",               () => ui.SelectLiquid(1));
        Try("SelectLiquid(2)",               () => ui.SelectLiquid(2));
        Try("SelectPlacement(1)",            () => ui.SelectPlacement(1));
        Try("SelectShape(0)",                () => ui.SelectShape(0));
        Try("SelectBatchMode(1)",            () => ui.SelectBatchMode(1));
        Try("SelectSimulationSpeed(2)",      () => ui.SelectSimulationSpeed(2));
        Try("SelectTemperatureMode(1)",      () => ui.SelectTemperatureMode(1));
        Try("SwitchModelSlot(1)",            () => ui.SwitchModelSlot(1));
        Try("SelectOverlayMode(1)",          () => ui.SelectOverlayMode(1));
        Try("SaveFinalSummaryCsv",           () => ui.SaveFinalSummaryCsv());
        Try("GoToSimulationPage",            () => ui.GoToSimulationPage());
        Try("GoToResultPage",                () => ui.GoToResultPage());
        Try("GoToSetupPage",                 () => ui.GoToSetupPage());

        lines.Add($"RESULT: {ok} OK / {fail} FAIL");
        Write(lines);
        Debug.Log("[Test] 완료 — " + ok + " OK / " + fail + " FAIL → " + ResultPath);
    }

    static void Write(System.Collections.Generic.List<string> lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
        File.WriteAllLines(ResultPath, lines);
    }
}
