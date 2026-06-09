using UnityEngine;

/// <summary>
/// 비활성(Inactive) GameObject를 포함한 씬 탐색 유틸리티.
/// <para>
/// <see cref="GameObject.Find"/> 는 비활성 오브젝트를 탐색하지 못해
/// 빌드 버전에서 초기화 순서에 따라 오작동할 수 있습니다.
/// 이 클래스는 <see cref="Resources.FindObjectsOfTypeAll{T}"/> 를 이용해
/// 활성/비활성 여부와 관계없이 씬 오브젝트를 탐색합니다.
/// </para>
/// </summary>
public static class SceneSearchUtils
{
    /// <summary>
    /// 이름으로 씬 내 GameObject를 탐색합니다 (비활성 포함).
    /// 프리팹 에셋은 제외하고 씬 인스턴스만 반환합니다.
    /// </summary>
    public static GameObject Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.name == name
                && go.scene.IsValid()      // 씬 인스턴스 (에셋 제외)
                && go.hideFlags == HideFlags.None)
                return go;
        }
        return null;
    }

    /// <summary>
    /// 이름으로 씬 내 GameObject를 탐색하고 컴포넌트를 반환합니다 (비활성 포함).
    /// </summary>
    public static T FindComponent<T>(string name) where T : Component
    {
        var go = Find(name);
        return go != null ? go.GetComponent<T>() : null;
    }

    /// <summary>
    /// 여러 후보 이름 중 첫 번째로 발견된 GameObject를 반환합니다 (비활성 포함).
    /// </summary>
    public static GameObject FindAny(params string[] names)
    {
        foreach (var name in names)
        {
            var go = Find(name);
            if (go != null) return go;
        }
        return null;
    }
}
