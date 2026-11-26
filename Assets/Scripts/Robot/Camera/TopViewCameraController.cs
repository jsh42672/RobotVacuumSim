using UnityEngine;

/// <summary>
/// 씬 전체를 위에서 내려다보는 탑뷰 카메라.
/// 런타임에 RenderTexture를 자동 생성하며, SimulationPanelUI에 텍스처를 제공합니다.
/// 추론은 RobotCamera에서 독립적으로 계속 동작합니다.
/// </summary>
[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public class TopViewCameraController : MonoBehaviour
{
    [Header("렌더 설정")]
    [Tooltip("탑뷰 RenderTexture 해상도 (정사각형)")]
    public int renderResolution = 1024;

    [Header("카메라 설정")]
    [Tooltip("카메라 높이 (y) — 천장(3m) 직하방. 천장 위에 두면 검은 화면")]
    public float cameraHeight = 2.8f;
    [Tooltip("기본 Orthographic size — roomSizeManager 없을 때 사용 (12×12 기준 7)")]
    public float orthographicSize = 7f;
    [Tooltip("방 크기에 맞춰 orthographic size 자동 계산 (optional)")]
    public RoomSizeManager roomSizeManager;
    [Tooltip("orthographic size = 방 반폭 + margin (여백)")]
    public float roomMargin = 1f;

    Camera _cam;
    RenderTexture _rt;

    /// <summary>SimulationPanelUI에서 읽는 RenderTexture</summary>
    public RenderTexture TargetTexture => _rt;

    void Awake()
    {
        _cam = GetComponent<Camera>();

        // RenderTexture 생성
        _rt = new RenderTexture(renderResolution, renderResolution, 16, RenderTextureFormat.ARGB32);
        _rt.name = "TopViewRT";
        _rt.Create();
        _cam.targetTexture = _rt;

        // 직하방 Orthographic 카메라 설정
        _cam.orthographic     = true;
        _cam.orthographicSize = orthographicSize;
        _cam.nearClipPlane    = 0.1f;
        _cam.farClipPlane     = 60f;
        _cam.clearFlags       = CameraClearFlags.SolidColor;
        _cam.backgroundColor  = new Color(0.08f, 0.08f, 0.08f, 1f);
        // 카메라 높이(2.8m)에서 바닥(0m)까지의 거리를 커버
        _cam.nearClipPlane    = 0.01f;
        _cam.farClipPlane     = cameraHeight + 0.5f; // 카메라 높이 + 여유

        // 위에서 아래 방향 (천장 직하방)
        transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var p = transform.position;
        p.y = cameraHeight;
        transform.position = p;
    }

    [Tooltip("0 보다 크면 카메라를 끈 채 이 주기(Hz)로만 직접 렌더 — 시뮬레이션 화면에 상시 표시할 때 GPU 부하 절약")]
    public float manualRenderHz = 0f;
    bool _active;
    float _nextRender;
    [Tooltip("수동 렌더(manualRenderHz>0) 때만 잠깐 끄는 렌더러")]
    public System.Collections.Generic.List<Renderer> hideInRender = new System.Collections.Generic.List<Renderer>();
    readonly System.Collections.Generic.List<Renderer> _hidden = new System.Collections.Generic.List<Renderer>();
    public Camera Cam => _cam;

    /// <summary>탑뷰 UI가 표시될 때만 렌더링. false면 카메라 비활성화로 GPU 부하 제거.</summary>
    public void SetRenderingActive(bool active)
    {
        _active = active;
        if (_cam != null) _cam.enabled = active && manualRenderHz <= 0f;
    }

    void LateUpdate()
    {
        if (_cam == null) return;
        if (manualRenderHz > 0f)
        {
            _cam.enabled = false;
            if (!_active) return;
            Place();
            if (roomSizeManager == null) roomSizeManager = FindAnyObjectByType<RoomSizeManager>();
            if (roomSizeManager != null && roomSizeManager.IsRoomSceneSwapping) return;   // 방 씬 교체 중 수동 렌더 금지(URP 반사 프로브 오류 → Error Pause 멈춤)
            if (Time.unscaledTime >= _nextRender)
            {
                _nextRender = Time.unscaledTime + 1f / manualRenderHz;
                // 탑뷰에서만 숨길 렌더러(예: 로봇 모델 — UI 기호 하나로 표시)
                _hidden.Clear();
                foreach (var r in hideInRender) if (r != null && r.enabled) { r.enabled = false; _hidden.Add(r); }
                _cam.Render();
                foreach (var r in _hidden) if (r != null) r.enabled = true;
            }
            return;
        }
        if (!_cam.enabled) return;
        Place();
    }

    void Place()
    {

        // 방 크기에 맞춰 orthographic size 자동 조정
        // 4×4 → size=3 / 8×8 → size=5 / 12×12 → size=7
        if (roomSizeManager != null)
        {
            float halfSize = roomSizeManager.CurrentSizeValue * 0.5f;
            _cam.orthographicSize = halfSize + roomMargin;
        }

        // farClipPlane을 cameraHeight 기준으로 갱신 (방 크기 변경 시 대비)
        _cam.farClipPlane = cameraHeight + 0.5f;

        // 천장 직하방 y=2.8, 수평은 방 중심(0, *, 0)에 고정
        var pos = transform.position;
        pos.y = cameraHeight;
        pos.x = 0f;
        pos.z = 0f;
        transform.position = pos;

        // 항상 직하방 (수평 회전 없음)
        transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    void OnDestroy()
    {
        if (_rt != null)
        {
            _rt.Release();
            Destroy(_rt);
        }
    }
}
