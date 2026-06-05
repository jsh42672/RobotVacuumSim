using UnityEngine;

/// <summary>
/// Main Camera처럼 에디터에서는 활성화가 필요하지만
/// 런타임 시뮬레이션에서는 사용하지 않는 카메라에 부착.
/// Play Mode 진입 시 Camera 컴포넌트를 비활성화하여 렌더링 부하를 제거.
/// 에디터 Scene/Game 뷰에서는 정상 동작.
/// </summary>
[DisallowMultipleComponent]
public class DisableMainCameraAtRuntime : MonoBehaviour
{
    private void Awake()
    {
        // Edit Mode에서 호출되는 경우 무시 (Domain Reload 설정에 따라 발생 가능)
        if (!Application.isPlaying) return;

        var cam = GetComponent<Camera>();
        if (cam != null)
            cam.enabled = false;
    }

    /// <summary>
    /// Edit Mode에서 Main Camera가 항상 활성화 상태를 유지하도록 보장.
    /// </summary>
    private void OnValidate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            var cam = GetComponent<Camera>();
            if (cam != null && !cam.enabled)
            {
                cam.enabled = true;
                Debug.Log("[DisableMainCameraAtRuntime] Edit Mode에서 카메라 활성화 복구");
            }
        }
#endif
    }
}
