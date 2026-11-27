using UnityEngine;

/// <summary>
/// 바닥 잡동사니(Poly Haven CC0 실물 모델). 프리팹은 Resources/Clutter/CL_*.prefab, 피벗 = 바닥 중심.
/// 충돌체 없이 렌더링되는 바닥 소품. C3TrainingGroup은 C3 학습 세트의 포함 여부.
/// </summary>
[DisallowMultipleComponent]
public sealed class ClutterObject : MonoBehaviour
{
    [Tooltip("Poly Haven 자산 id")] public string assetId = "";
    [Tooltip("표시 이름")] public string label = "";
    [Tooltip("바닥 투영 반지름(m)")] public float radius = 0.1f;

    public float Radius => radius;
    public string Kind => string.IsNullOrEmpty(assetId) ? name.Replace("(Clone)", "") : assetId;
    public string C3TrainingGroup => Kind switch
    {
        "food_apple_01" or "dirty_football" or "food_pears_asian_01" or
        "fishermans_hat" or "gamepad" or "can_rusted" => "seen",
        _ => "unseen"
    };
}
