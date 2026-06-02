using UnityEngine;
using UnityEditor;

public class SetupTestBenchSettings
{
    public static string Execute()
    {
        var go = GameObject.Find("RobotViewOnnxTestBench");
        if (go == null) return "ERROR: RobotViewOnnxTestBench not found";

        var tb = go.GetComponent<RobotViewOnnxTestBench>();
        if (tb == null) return "ERROR: Component not found";

        // 1. Plain 바닥 제거
        tb.includePlainFloorMaterials = false;

        // 2. liquidLabels에 Cola 추가
        var labels = tb.liquidLabels ?? new string[0];
        bool hasCola = System.Array.Exists(labels, l => l == "Cola");
        if (!hasCola) {
            var list = new System.Collections.Generic.List<string>(labels);
            list.Add("Cola");
            tb.liquidLabels = list.ToArray();
        }

        // 3. Cola 머티리얼 추가
        var colaMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/MetaballLiquid/Runtime/Materials/Liquid_Cola_URP.mat");
        if (colaMat == null) {
            AssetDatabase.Refresh();
            colaMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/MetaballLiquid/Runtime/Materials/Liquid_Cola_URP.mat");
        }

        if (colaMat != null) {
            var mats = tb.liquidMaterials ?? new Material[0];
            bool hasColaM = System.Array.Exists(mats, m => m != null && m.name == "Liquid_Cola_URP");
            if (!hasColaM) {
                System.Array.Resize(ref mats, mats.Length + 1);
                mats[mats.Length - 1] = colaMat;
                tb.liquidMaterials = mats;
            }
        }

        // 4. 화강암 바닥 추가
        var graniteMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/MetaballLiquid/Runtime/Materials/FineGranite_TiledFloor_URP.mat");
        if (graniteMat != null) {
            var floors = tb.floorMaterials ?? new Material[0];
            bool hasGranite = System.Array.Exists(floors, m => m != null && m.name.Contains("Granite") || m != null && m.name.Contains("granite"));
            if (!hasGranite) {
                System.Array.Resize(ref floors, floors.Length + 1);
                floors[floors.Length - 1] = graniteMat;
                tb.floorMaterials = floors;
            }
        }

        // 5. 씬 dirty 마킹
        EditorUtility.SetDirty(go);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);

        return $"OK | includePlainFloor={tb.includePlainFloorMaterials} | labels=[{string.Join(",", tb.liquidLabels)}] | liquidMats={tb.liquidMaterials?.Length} | floorMats={tb.floorMaterials?.Length} | colaMat={(colaMat != null ? "found" : "MISSING")} | graniteMat={(graniteMat != null ? "found" : "MISSING")}";
    }
}
