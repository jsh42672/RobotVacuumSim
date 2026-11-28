using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// 방 크기를 동적으로 변경하고 관련 시스템에 반영합니다.
/// 지원 크기: 4×4, 8×8, 12×12
///
/// ※ 좌표 체계 주의
///   Office 오브젝트 월드 위치: (-0.13, 3.25, -12.30)
///   → 자식들의 로컬 좌표(예: Plane localPos=(0.13,-3.25,12.30))가
///     월드에서 (0,0,0) 즉 실제 바닥이 됨.
///   → 방 바닥 월드 기준: (0, 0, 0)
///   → 방/벽/천장은 localPosition/localScale 로 조정
///   → 조명·로봇·카메라는 월드 position 으로 조정
/// </summary>
public class RoomSizeManager : MonoBehaviour
{
    // ── 방 구조 오브젝트 ─────────────────────────────────────────────────
    [Header("Room Structure")]
    public Transform floorPlane;    // __Environment/Office/Plane
    public Transform wallLeft;      // Cube  (X- 방향)
    public Transform wallRight;     // Cube (1) (X+ 방향)
    public Transform wallBack;      // Cube (3) (Z+ 방향)
    public Transform wallFront;     // Cube (6) (Z- 방향)
    public Transform ceiling;       // Cube (7) (천장)

    // ── 연관 시스템 ──────────────────────────────────────────────────────
    [Header("Systems")]
    public NavMeshSurface navMeshSurface;
    public BasicRobotNavMovement robotMovement;
    public ExplorationCoverageTracker coverageTracker;
    public FurnitureManager furnitureRandomizer;
    public LiquidManager liquidRandomizer;
    public RobotStartRandomizer robotStartRandomizer;

    // ── 조명 & 카메라 ────────────────────────────────────────────────────
    [Header("Lights & Camera")]
    public Transform lightsRoot;             // Lights 오브젝트
    public Light[] ceilingLights;            // Spot/보조 조명 (RealtimeSpot_Key 등)
    public GameObject ceilingLightPrefab;    // 동적 천장 조명 프리팹 (null이면 기본 Point Light)
    public Transform mainCamera;             // Main Camera (관찰용)
    public Transform editModePreviewCamera;  // RobotView_EditModePreviewCamera
    public Transform robotTransform;         // Robot Transform

    // ── 베이크된 방 씬 (Room4/Room8/Room12, additive) ───────────────────
    [Header("Baked Room Scenes")]
    [Tooltip("Play 중 방 크기별 베이크 씬을 additive 로 불러와 라이트맵·Light Probe·반사 프로브를 사용. " +
             "MainScene 의 방 구조는 물리·NavMesh 용으로 남고 화면에서는 숨김. 천장 조명·Fill 은 베이크됨(실시간 끔).")]
    public bool useBakedRoomScenes = true;
    public string roomScenePrefix = "Room";

    string loadedRoomScene;
    string pendingRoomScene;
    public bool IsBakedRoomActive => !string.IsNullOrEmpty(loadedRoomScene);
    public bool IsRoomScenePending => !string.IsNullOrEmpty(pendingRoomScene);
    public string LoadedRoomScene => loadedRoomScene;
    // 방 씬 교체(로드·이전 씬 해제) 중이거나 직후 몇 프레임: 수동 Camera.Render 를 하면 해제 중인 반사 프로브로 URP 오류가 나고
    // 콘솔 Error Pause 가 켜져 있으면 에디터가 멈춤 → 탑뷰 수동 렌더는 이 동안 건너뜀
    bool _roomSceneUnloading; int _roomSwapBusyUntilFrame = -1;
    public bool IsRoomSceneSwapping => IsRoomScenePending || _roomSceneUnloading || Time.frameCount <= _roomSwapBusyUntilFrame;

    // 런타임에 동적으로 생성된 천장 조명 목록
    private readonly List<GameObject> _dynLightObjects = new List<GameObject>();

    // ── 방 크기 옵션 ─────────────────────────────────────────────────────
    public enum RoomSize { Small4x4 = 4, Medium8x8 = 8, Large12x12 = 12 }

    [Header("Current Setting")]
    [SerializeField] private RoomSize currentSize = RoomSize.Large12x12;

    public RoomSize CurrentSize => currentSize;
    public float CurrentSizeValue => (float)currentSize;
    public string CurrentSizeLabel => GetSizeLabel(currentSize);

    // ── 좌표 상수 ────────────────────────────────────────────────────────
    // Office 자식들의 로컬 좌표 기준값 (→ 월드에서 바닥=y0, 중심=x0,z0)
    private const float LocalCX       = 0.13f;
    private const float LocalCZ       = 12.30f;
    private const float LocalFloorY   = -3.25f;   // 바닥 로컬 Y
    private const float LocalWallY    = -1.75f;   // 벽 중심 로컬 Y
    private const float LocalCeilingY = -0.1f;    // 천장 로컬 Y
    private const float WallThickness = 0.3f;
    private const float WallHeight    = 3.0f;

    // 월드 좌표 기준값 (조명·로봇·카메라용)
    private const float WorldCX    = 0f;   // 방 중심 월드 X
    private const float WorldCZ    = 0f;   // 방 중심 월드 Z
    private const float WorldFloorY = 0f;  // 바닥 월드 Y
    private const float WorldWallH  = 3.0f; // 벽 높이 (월드 기준)

    // ── Unity 생명주기 ────────────────────────────────────────────────────

    void Awake()
    {
        // Inspector 미할당 시 Lights 자식에서 Spot/Fill 조명 자동 탐색
        // 씬에 null 만 든 배열로 저장된 경우도 비어 있는 것으로 보고 자동 탐색
        bool noLights = ceilingLights == null || System.Array.TrueForAll(ceilingLights, l => l == null);
        if (lightsRoot != null && noLights)
        {
            var all = lightsRoot.GetComponentsInChildren<Light>();
            var spots = new List<Light>();
            foreach (var lt in all)
                if (lt.gameObject.name.StartsWith("RealtimeSpot"))
                    spots.Add(lt);
            ceilingLights = spots.ToArray();
        }
    }

    // ── Public API ───────────────────────────────────────────────────────

    public void ApplySize(RoomSize size)
    {
        currentSize = size;
        Apply((float)size);
    }

    public void ApplySize(int sizeValue)
    {
        if (sizeValue == 4)       ApplySize(RoomSize.Small4x4);
        else if (sizeValue == 8)  ApplySize(RoomSize.Medium8x8);
        else                      ApplySize(RoomSize.Large12x12);
    }

    public static string GetSizeLabel(RoomSize size) => size switch
    {
        RoomSize.Small4x4   => "4×4",
        RoomSize.Medium8x8  => "8×8",
        RoomSize.Large12x12 => "12×12",
        _ => "12×12"
    };

    // ── 핵심 적용 로직 ────────────────────────────────────────────────────

    void Apply(float S)
    {
        float h  = S / 2f;
        float th = WallThickness / 2f;

        // 바닥 (localPosition / localScale 사용) ────────────────────────
        if (floorPlane != null)
        {
            floorPlane.localPosition = new Vector3(LocalCX, LocalFloorY, LocalCZ);
            floorPlane.localScale    = new Vector3(S / 10f, 1f, S / 10f);
        }

        // 왼쪽 벽 (X-) ────────────────────────────────────────────────
        if (wallLeft != null)
        {
            wallLeft.localPosition = new Vector3(LocalCX - h - th, LocalWallY, LocalCZ);
            wallLeft.localScale    = new Vector3(WallThickness, WallHeight, S);
            wallLeft.localRotation = Quaternion.identity;
        }

        // 오른쪽 벽 (X+) ──────────────────────────────────────────────
        if (wallRight != null)
        {
            wallRight.localPosition = new Vector3(LocalCX + h + th, LocalWallY, LocalCZ);
            wallRight.localScale    = new Vector3(WallThickness, WallHeight, S);
            wallRight.localRotation = Quaternion.identity;
        }

        // 뒤쪽 벽 (Z+) ────────────────────────────────────────────────
        if (wallBack != null)
        {
            wallBack.localPosition = new Vector3(LocalCX, LocalWallY, LocalCZ + h + th);
            wallBack.localScale    = new Vector3(WallThickness, WallHeight, S + WallThickness * 2f);
            wallBack.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        // 앞쪽 벽 (Z-) ────────────────────────────────────────────────
        if (wallFront != null)
        {
            wallFront.localPosition = new Vector3(LocalCX, LocalWallY, LocalCZ - h - th);
            wallFront.localScale    = new Vector3(WallThickness, WallHeight, S + WallThickness * 2f);
            wallFront.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        // 천장 ────────────────────────────────────────────────────────
        if (ceiling != null)
        {
            ceiling.localPosition = new Vector3(LocalCX, LocalCeilingY, LocalCZ);
            ceiling.localScale    = new Vector3(WallThickness, S + WallThickness * 2f, S + WallThickness * 2f);
            ceiling.localRotation = Quaternion.Euler(0f, 90f, 90f);
        }

        if (BakedRoomsEnabled) RequestRoomScene((int)S);

        // 연관 시스템 업데이트 ──────────────────────────────────────────
        UpdateRobotPosition();
        UpdateLights(S);
        UpdateCameras(S);
        UpdateRobotMovement(S);
        UpdateCoverageTracker(S);
        UpdateFurnitureManager(S);
        UpdateLiquidManager(S);
        UpdateRobotStartRandomizer(S);
        RebuildNavMesh(S);

        Debug.Log($"[RoomSizeManager] 방 크기 적용: {S}x{S}");
    }

    // ── 조명 (동적 N×N 그리드 + Spot 보조) ──────────────────────────────

    void UpdateLights(float S)
    {
        if (lightsRoot == null) return;

        // Lights 루트를 방 중심 월드 좌표로 이동
        lightsRoot.position = new Vector3(WorldCX, 0f, WorldCZ);

        float lightY     = WorldWallH - 0.1f;          // 천장 바로 아래 (≈ 2.9)
        float lightRange;

        // ── 기존 PrimaryAreaLight 비활성화 (동적 그리드로 대체) ──────
        var staticAreaLights = lightsRoot.GetComponentsInChildren<Light>(true);
        foreach (var lt in staticAreaLights)
            if (lt.gameObject.name.StartsWith("PrimaryAreaLight"))
                lt.gameObject.SetActive(false);

        // ── 기존 동적 조명 제거 ──────────────────────────────────────
        for (int i = lightsRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = lightsRoot.GetChild(i);
            if (child != null && child.name.StartsWith("CeilLight_"))
                DestroyLightObject(child.gameObject);
        }

        foreach (var go in _dynLightObjects)
        {
            if (go == null) continue;
            DestroyLightObject(go);
        }
        _dynLightObjects.Clear();

        // 베이크 방 씬 사용 시: 천장 조명·Fill 은 방 씬에 Baked 로 들어 있음 → 실시간 조명 생성 안 함.
        // 실시간 그림자 조명은 Key 스팟 1개만 남김.
        bool baked = BakedRoomsEnabled;

        // ── N×N 그리드 생성 ─────────────────────────────────────────
        //   4×4  → 2×2 (간격 S/3)
        //   8×8  → 2×2 (간격 S/3)
        //   12×12 → 3×3 (간격 S/4)
        int   N         = S <= 4f ? 2 : 3;
        float step      = S / (N + 1f);          // 균등 간격
        float areaW     = Mathf.Max(1f, step * 0.75f);
        lightRange      = Mathf.Max(3.2f, step * 2.15f);
        float intensity = S <= 4f ? 0.85f : S < 10f ? 0.78f : 0.68f;

        for (int row = 0; row < N && !baked; row++)
        {
            for (int col = 0; col < N; col++)
            {
                // 방 중심(0,0) 기준으로 고르게 분포
                float x = -S / 2f + step * (col + 1);
                float z = -S / 2f + step * (row + 1);

                GameObject go;
                if (ceilingLightPrefab != null)
                {
#if UNITY_EDITOR
                    go = UnityEditor.PrefabUtility.InstantiatePrefab(
                             ceilingLightPrefab, lightsRoot) as GameObject;
#else
                    go = Instantiate(ceilingLightPrefab, lightsRoot);
#endif
                }
                else
                {
                    go = new GameObject($"CeilLight_{row}_{col}");
                    go.transform.SetParent(lightsRoot);

                    Light lt       = go.AddComponent<Light>();
                    lt.type        = LightType.Point;
                    lt.range       = lightRange;
                    lt.intensity   = intensity;
                    lt.color       = new Color(0.97f, 0.97f, 0.96f);
                    lt.shadows     = LightShadows.Soft;

                    // URP 필수 컴포넌트
                    go.AddComponent<UniversalAdditionalLightData>();
                }

                go.transform.localPosition = new Vector3(x, lightY, z);
                go.transform.localRotation = Quaternion.identity;
                _dynLightObjects.Add(go);
            }
        }

        // ── Realtime Spot 조명 (Key / Fill) ─────────────────────────
        //   로봇은 항상 (0, 0, 0)에 있으므로 그 주변에 비례 배치
        Vector3 spotKeyPos  = new Vector3(-S * 0.20f, lightY - 0.1f,  S * 0.02f);
        Vector3 spotFillPos = new Vector3( S * 0.20f, lightY - 0.1f,  S * 0.15f);

        if (ceilingLights != null)
        {
            foreach (Light lt in ceilingLights)
            {
                if (lt == null) continue;
                string nm = lt.gameObject.name;
                if (nm == "RealtimeSpot_Key")
                {
                    lt.gameObject.SetActive(true);
                    lt.transform.localPosition = spotKeyPos;
                    lt.range = lightRange;
                }
                else if (nm == "RealtimeSpot_Fill")
                {
                    // 베이크 방 씬에 BakedSpot_Fill 로 들어 있음 → 실시간 Fill 은 끔 (LightingManager 가 다시 켜지 않도록 표시)
                    var marker = lt.GetComponent<BakedRoomReplacedLight>();
                    if (baked && marker == null) lt.gameObject.AddComponent<BakedRoomReplacedLight>();
                    else if (!baked && marker != null) Destroy(marker);
                    lt.gameObject.SetActive(!baked);
                    lt.transform.localPosition = spotFillPos;
                    lt.range = lightRange;
                }
                if (nm.StartsWith("RealtimeSpot_"))
                    lt.intensity = Mathf.Min(lt.intensity, 2f);
            }
        }

        Debug.Log($"[RoomSizeManager] 조명 그리드 {N}×{N} 생성 " +
                  $"(step={step:F1}, range={lightRange:F1}, areaW={areaW:F1})");
    }

    // ── 베이크 방 씬 로드 ─────────────────────────────────────────────────
    bool BakedRoomsEnabled => useBakedRoomScenes && Application.isPlaying;

    public static string RoomSceneName(string prefix, int size) => prefix + size;

    void RequestRoomScene(int size)
    {
        string sceneName = RoomSceneName(roomScenePrefix, size);
        if (sceneName == loadedRoomScene || sceneName == pendingRoomScene) return;
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogWarning($"[RoomSizeManager] 베이크 방 씬 '{sceneName}' 없음(Build Settings 확인) → 실시간 방 사용");
            return;
        }
        pendingRoomScene = sceneName;
        _roomSwapBusyUntilFrame = int.MaxValue;
        // 조명 모델이 바꾼 라이트맵을 원래대로 돌려 둔 뒤 교체(교체 뒤 다시 적용)
        LiveLightingModel.SuspendForRoomSwap();
        var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        op.completed += _ => OnRoomSceneLoaded(sceneName);
    }

    void OnRoomSceneLoaded(string sceneName)
    {
        if (pendingRoomScene != sceneName)
        {
            // 로드 중에 다른 크기가 요청됨 → 이 씬은 버림
            SceneManager.UnloadSceneAsync(sceneName);
            return;
        }
        pendingRoomScene = null;

        // 이전 방 씬 해제 (미러 소유권 때문에 새 방 바인딩 전에 해제 요청)
        string previous = loadedRoomScene;
        Scene scene = SceneManager.GetSceneByName(sceneName);
        Transform office = floorPlane != null ? floorPlane.parent : null;
        int bound = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var mirror in root.GetComponentsInChildren<RoomVisualMirror>(true))
            {
                Transform src = office != null ? office.Find(mirror.sourceName) : null;
                var srcRenderer = src != null ? src.GetComponent<Renderer>() : null;
                if (srcRenderer != null) { mirror.Bind(srcRenderer); bound++; }
                else Debug.LogWarning($"[RoomSizeManager] 미러 원본 없음: {mirror.sourceName}");
            }
        }
        LightProbes.TetrahedralizeAsync();
        PublishSpecLights(scene);
        loadedRoomScene = sceneName;
        _roomSwapBusyUntilFrame = Time.frameCount + 5;
        if (!string.IsNullOrEmpty(previous) && previous != sceneName)
        {
            var unload = SceneManager.UnloadSceneAsync(previous);
            if (unload != null)
            {
                _roomSceneUnloading = true;
                unload.completed += _ => { LightProbes.TetrahedralizeAsync(); _roomSceneUnloading = false; _roomSwapBusyUntilFrame = Time.frameCount + 5; LiveLightingModel.Reapply(); };
            }
            else LiveLightingModel.Reapply();
        }
        else LiveLightingModel.Reapply();
        Debug.Log($"[RoomSizeManager] 베이크 방 씬 적용: {sceneName} (미러 {bound}개)");
    }

    // 액체 셰이더 전용 스펙큘러 조명: 베이크된 천장 조명 위치를 전역 배열로 전달
    // (실시간 조명을 추가하지 않으므로 바닥·가구 밝기에는 영향 없음. 물 표면 점 반짝임용)
    public const int MaxSpecLights = 16;
    static readonly int s_SpecLightPosId = Shader.PropertyToID("_SpecLightPos");
    static readonly int s_SpecLightCountId = Shader.PropertyToID("_SpecLightCount");
    static void PublishSpecLights(Scene scene)
    {
        var arr = new Vector4[MaxSpecLights];
        int n = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                if (n < MaxSpecLights && l.name.StartsWith("CeilLight_"))
                    arr[n++] = new Vector4(l.transform.position.x, CaptureLightingModel.FixtureY(scene, l.transform.position), l.transform.position.z, l.intensity);
        Shader.SetGlobalVectorArray(s_SpecLightPosId, arr);
        Shader.SetGlobalFloat(s_SpecLightCountId, n);
    }

    static void DestroyLightObject(GameObject go)
    {
        if (go == null) return;
#if UNITY_EDITOR
        if (!Application.isPlaying) DestroyImmediate(go);
        else Destroy(go);
#else
        Destroy(go);
#endif
    }

    // ── 카메라 (월드 좌표 기준) ───────────────────────────────────────────

    void UpdateCameras(float S)
    {
        // 메인 관찰 카메라: 방 앞쪽 위에서 내려다보는 위치 (월드 기준)
        if (mainCamera != null)
        {
            float dist   = S * 0.65f + 2.5f;
            float height = S * 0.22f + 1.8f;
            mainCamera.position = new Vector3(WorldCX, height, WorldCZ - dist);
        }

        // Edit Mode Preview Camera: 로봇 위치 기준 근접 시점
        if (editModePreviewCamera != null && robotTransform != null)
        {
            Vector3 rp = robotTransform.position;
            editModePreviewCamera.position = new Vector3(rp.x + 0.1f, rp.y + 0.12f, rp.z - 0.2f);
        }
    }

    // ── 로봇 (월드 좌표 기준) ─────────────────────────────────────────────

    void UpdateRobotPosition()
    {
        if (robotTransform == null) return;
        // 방 바닥 월드 Y=0, 로봇 반지름 고려해서 살짝 위
        robotTransform.position = new Vector3(WorldCX, WorldFloorY + 0.02f, WorldCZ);
        Debug.Log($"[RoomSizeManager] 로봇 방 중앙으로 이동 ({WorldCX}, {WorldFloorY + 0.02f}, {WorldCZ})");
    }

    // ── 시스템 업데이트 ───────────────────────────────────────────────────

    void UpdateRobotMovement(float S)
    {
        if (robotMovement == null) return;
        float inner = Mathf.Max(1f, S - 1.5f);
        robotMovement.roomSizeOverride = new Vector2(inner, inner);
    }

    void UpdateCoverageTracker(float S)
    {
        if (coverageTracker == null) return;
        float inner = Mathf.Max(1f, S - 1f);
        coverageTracker.roomSizeOverride = new Vector2(inner, inner);
    }

    void UpdateFurnitureManager(float S)
    {
        if (furnitureRandomizer == null) return;
        float inner = Mathf.Max(1f, S - 2f);
        furnitureRandomizer.roomSizeOverride = new Vector2(inner, inner);
        furnitureRandomizer.PerimeterRoomSize = Vector2.one * (S - 0.5f);
    }

    void UpdateLiquidManager(float S)
    {
        if (liquidRandomizer == null) return;
        float inner = Mathf.Max(1f, S - 1f);
        // LiquidManager는 월드 좌표 roomCenter 사용
        liquidRandomizer.roomCenter = new Vector3(WorldCX, 0f, WorldCZ);
        liquidRandomizer.roomSize   = new Vector2(inner, inner);
    }

    void UpdateRobotStartRandomizer(float S)
    {
        if (robotStartRandomizer == null) return;
        float inner = Mathf.Max(1f, S - 2f);
        robotStartRandomizer.roomSizeOverride = new Vector2(inner, inner);
    }

    void RebuildNavMesh(float S)
    {
        if (navMeshSurface == null) return;
        // NavMesh는 월드 기준 (방 중심=0,0, 바닥 y=0)
        navMeshSurface.size   = new Vector3(S + 1f, 10f, S + 1f);
        navMeshSurface.center = new Vector3(WorldCX, 2f, WorldCZ);
        navMeshSurface.BuildNavMesh();
        Debug.Log($"[RoomSizeManager] NavMesh 재빌드 완료 ({S + 1f}x{S + 1f})");
    }

    // ── Inspector 편의 버튼 ───────────────────────────────────────────────
    [ContextMenu("Apply Current Size")]
    public void ApplyCurrentSize() => Apply((float)currentSize);

    [ContextMenu("Apply 4x4")]
    public void ApplySmall() => ApplySize(RoomSize.Small4x4);

    [ContextMenu("Apply 8x8")]
    public void ApplyMedium() => ApplySize(RoomSize.Medium8x8);

    [ContextMenu("Apply 12x12")]
    public void ApplyLarge() => ApplySize(RoomSize.Large12x12);
}

/// <summary>베이크 방 씬이 대체한 실시간 조명 표시. LightingManager 는 이 조명을 켜지 않는다.</summary>
public sealed class BakedRoomReplacedLight : MonoBehaviour { }
