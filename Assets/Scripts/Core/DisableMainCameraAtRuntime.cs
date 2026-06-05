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
        var cam = GetComponent<Camera>();
        if (cam != null)
        {
            cam.enabled = false;
#if UNITY_EDITOR
            // 에디터 콘솔 경고 억제를 위해 태그 제거
            if (gameObject.CompareTag("MainCamera"))
                gameObject.tag = "Untagged";
#endif
        }
    }
}
