using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class LiquidTest3Generator
{
    const string DoneKey = "LiquidTest3_v3";

    static LiquidTest3Generator()
    {
        if (SessionState.GetBool(DoneKey, false)) return;
        EditorApplication.delayCall += Generate;
    }

    [MenuItem("Tools/Generate 3 Liquid Tests")]
    static void Generate()
    {
        SessionState.SetBool(DoneKey, true);

        foreach (var n in new[] { "LiquidTest_Dynamic", "LiquidTest_A", "LiquidTest_B", "LiquidTest_C" })
        {
            var obj = GameObject.Find(n);
            if (obj != null) Object.DestroyImmediate(obj);
        }

        const string prefabPath = "Assets/Prefabs/Liquid/MetaballWater_FinalB_SourceBased.prefab";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) { Debug.LogError("[LiquidTest3] Prefab not found: " + prefabPath); return; }

        Place(prefab, "LiquidTest_A", new Vector3(-0.5f, 0.004f, 1.2f),
            MetaballLiquidVariant.ShapePreset.SingleBlob,
            100, 1, new Vector2(0.25f, 0.25f), 0.042f, new Vector2(0.08f, 0.07f));

        Place(prefab, "LiquidTest_B", new Vector3(0.1f, 0.004f, 1.2f),
            MetaballLiquidVariant.ShapePreset.LongStreak,
            200, 3, new Vector2(0.45f, 0.28f), 0.040f, new Vector2(0.13f, 0.09f));

        Place(prefab, "LiquidTest_C", new Vector3(0.7f, 0.004f, 1.2f),
            MetaballLiquidVariant.ShapePreset.RandomOvalPuddle,
            300, 5, new Vector2(0.62f, 0.55f), 0.048f, new Vector2(0.19f, 0.16f));

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[LiquidTest3] v3 placed. A=SingleBlob 8cm, B=LongStreak 13cm(3src), C=OvalPuddle 19cm(5src)");
    }

    static void Place(GameObject prefab, string objName, Vector3 pos,
        MetaballLiquidVariant.ShapePreset shape, int seed, int srcCount,
        Vector2 footprint, float radius, Vector2 worldSize)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        inst.name = objName;
        inst.transform.position = pos;

        if (inst.TryGetComponent<MetaballLiquidVariant>(out var v))
            v.ConfigureShapeOnly(shape, seed, srcCount, footprint, radius, worldSize, 0.12f);

        if (!inst.TryGetComponent<MetaballDropController>(out _))
        {
            var s = inst.transform.localScale;
            s.x = worldSize.x;
            s.z = worldSize.y;
            inst.transform.localScale = s;
        }

        var fc = inst.GetComponent<MonoBehaviour>() != null
            ? inst.GetComponents<MonoBehaviour>()
            : null;

        // SerializedObject로 FloorContact 필드 직접 설정 (컴파일 의존성 없음)
        foreach (var comp in inst.GetComponents<Component>())
        {
            if (comp == null || comp.GetType().Name != "MetaballLiquidFloorContact") continue;
            var so = new SerializedObject(comp);
            var thickness = so.FindProperty("targetWorldThickness");
            var offset = so.FindProperty("floorContactOffset");
            if (thickness != null) thickness.floatValue = Mathf.Clamp(worldSize.x * 0.055f, 0.006f, 0.016f);
            if (offset != null) offset.floatValue = -0.004f;
            so.ApplyModifiedProperties();
            break;
        }
    }
}
