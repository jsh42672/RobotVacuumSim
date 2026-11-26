using UnityEngine;

/// <summary>
/// 바닥 잡동사니(Poly Haven CC0 실물 모델). 프리팹은 Resources/Clutter/CL_*.prefab, 피벗 = 바닥 중심.
/// 충돌체 없음(로봇 주행에 영향 주지 않고 카메라에만 보임). 학습 데이터에는 쓰지 않음.
/// </summary>
[DisallowMultipleComponent]
public sealed class ClutterObject : MonoBehaviour
{
    [Tooltip("Poly Haven 자산 id")] public string assetId = "";
    [Tooltip("표시 이름")] public string label = "";
    [Tooltip("바닥 투영 반지름(m)")] public float radius = 0.1f;

    public float Radius => radius;
    public string Kind => string.IsNullOrEmpty(assetId) ? name.Replace("(Clone)", "") : assetId;
}
