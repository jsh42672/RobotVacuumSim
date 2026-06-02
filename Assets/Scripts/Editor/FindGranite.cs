using UnityEngine;
using UnityEditor;

public class FindGranite
{
    public static string Execute()
    {
        // 모든 GameObject 이름에서 granite/Granite 포함하는 것 찾기
        var all = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var found = new System.Text.StringBuilder();
        foreach (var go in all)
            if (go.name.ToLower().Contains("granite") || go.name.ToLower().Contains("tile"))
                found.AppendLine($"  [{(go.activeSelf?"ON":"OFF")}] {go.name} | pos={go.transform.position}");

        // TestBench floorGameObjects 확인
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb?.floorGameObjects != null)
        {
            found.AppendLine($"TestBench floorGameObjects count: {tb.floorGameObjects.Length}");
            for (int i = 0; i < tb.floorGameObjects.Length; i++)
                found.AppendLine($"  [{i}] {(tb.floorGameObjects[i] != null ? tb.floorGameObjects[i].name : "NULL")}");
        }

        return found.Length > 0 ? found.ToString() : "Nothing found";
    }
}
