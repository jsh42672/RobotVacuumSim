using UnityEngine;
using UnityEditor;

public class CheckRuntimeLiquid
{
    public static string Execute()
    {
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "TestBench not found";

        var so = new SerializedObject(tb);
        bool useRuntime = so.FindProperty("useRuntimeMetaballLiquid").boolValue;
        bool usePlaced  = so.FindProperty("usePlacedSceneLiquid").boolValue;

        // liquidMaterials 상태 확인
        string matInfo = "";
        if (tb.liquidMaterials != null)
            for (int i = 0; i < tb.liquidMaterials.Length; i++)
                matInfo += $"\n  mat[{i}]={(tb.liquidMaterials[i] != null ? tb.liquidMaterials[i].name : "NULL")}";

        // metaballLiquidMaterial 확인
        var metaProp = so.FindProperty("metaballLiquidMaterial");
        string metaMatName = metaProp?.objectReferenceValue != null
            ? ((Material)metaProp.objectReferenceValue).name : "NULL";

        // liquidPrefabs 확인
        string prefabInfo = "";
        if (tb.liquidPrefabs != null)
            for (int i = 0; i < tb.liquidPrefabs.Length; i++)
                prefabInfo += $"\n  prefab[{i}]={(tb.liquidPrefabs[i] != null ? tb.liquidPrefabs[i].name : "NULL")}";

        return $"useRuntimeMetaball={useRuntime}\nusePlacedScene={usePlaced}\n" +
               $"metaballLiquidMaterial={metaMatName}\n" +
               $"liquidMaterials:{matInfo}\n" +
               $"liquidPrefabs:{(string.IsNullOrEmpty(prefabInfo) ? " 없음" : prefabInfo)}";
    }
}
