using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class LiquidManager : MonoBehaviour
{
    public enum LiquidStyle { Metaball, Flat }

    [Header("Liquid Prefabs")]
    [Tooltip("각 프리팹이 하나의 형태 변형입니다. 스폰 시 랜덤 선택됩니다.\n" +
             "새 형태 추가 = 프리팹 하나 더 만들어서 배열에 추가.")]
    public GameObject[] liquidPrefabs;

    [Header("Liquid Style")]
    [Tooltip("Metaball: 기존 메타볼 액체만. Flat: 플랫 셰이더 액체만.\n" +
             "SetLiquidStyle() 또는 liquidStyle 필드를 코드에서 직접 설정 가능.")]
    public LiquidStyle liquidStyle = LiquidStyle.Flat;

    [Header("Liquid Type Selection")]
    [Tooltip("스폰 시 허용할 액체 종류를 선택합니다.\n" +
             "복수 선택 시 스폰마다 랜덤하게 결정됩니다.")]
    public bool allowWater = true;
    public bool allowCola  = false;

    [Header("Spawn Settings")]
    [Range(1, 30)] public int liquidCountMin = 2;
    [Range(1, 30)] public int liquidCountMax = 5;
    public Transform liquidParent;

    [Header("Scale Randomization (X/Z only)")]
    [Tooltip("Y축은 MetaballLiquidFloorContact가 자동 조정합니다.")]
    public float scaleMin = 0.5f;
    public float scaleMax = 0.7f;

    [Header("Surface Placement")]
    [HideInInspector] public float floorSinkOffset = -0.025f;
    [Tooltip("바닥 면에서 액체 면까지 높이(m). 데이터 캡처(EvalSetCaptureRunner)와 같은 0.5cm")]
    public float surfaceClearance = 0.005f;
    [Tooltip("바닥 렌더러(비우면 FloorManager 에서 찾음). NavMesh 높이는 실제 바닥보다 떠 있어 쓰지 않는다")]
    public Renderer floorRenderer;

    float SurfaceY
    {
        get
        {
            if (floorRenderer == null)
            {
                var fm = FindAnyObjectByType<FloorManager>();
                if (fm != null) floorRenderer = fm.floorRenderer;
            }
            return (floorRenderer != null ? floorRenderer.bounds.max.y : roomCenter.y) + surfaceClearance;
        }
    }

    [Header("Room Bounds")]
    public Vector3 roomCenter = Vector3.zero;
    public Vector2 roomSize = new Vector2(7f, 7f);
    public float wallMargin = 0.5f;

    [Header("Placement Rules")]
    public float minDistanceBetweenLiquids = 0.8f;
    public int maxRetries = 200;

    [Header("Nav Path Placement")]
    [Tooltip("ON: 액체를 Boustrophedon 경로 위에 배치합니다.\n" +
             "로봇이 반드시 지나가는 경로 위에 놓아 감지율을 높입니다.\n" +
             "OFF: 룸 내 랜덤 배치 (기존 방식).")]
    public bool spawnOnNavPath = false;

    [Tooltip("경로 위 스폰 시 웨이포인트 주변 랜덤 오프셋 반경 (m).\n" +
             "0이면 웨이포인트 정확히 위에 배치.")]
    [Range(0f, 0.5f)]
    public float navPathPointRadius = 0.15f;

    [Tooltip("ON: 전체 청소 경로가 아니라 로봇 시작 위치 기준 초반 진행 경로에 액체를 우선 배치합니다.")]
    public bool preferEarlyNavPathCandidates = true;

    [Tooltip("Nav Path 후보 중 앞쪽 몇 %를 우선 스폰 후보로 사용할지 결정합니다.")]
    [Range(0.05f, 1f)]
    public float navPathEarlyCandidateFraction = 0.35f;

    [Tooltip("초반 경로 우선 배치 시 최소 후보 수입니다.")]
    [Range(1, 80)]
    public int navPathMinimumCandidateCount = 12;

    [Tooltip("Nav Path 후보를 몇 개 구간으로 나눠 고르게 배치할지 결정합니다.")]
    [Range(1, 8)]
    public int navPathSegmentCount = 3;

    [Tooltip("Nav Path 모드에서 경로 격자 행 간격 (BoustrophedonNavigator의 rowSpacing과 맞춤).\n" +
             "Navigator가 이미 초기화된 경우 자동으로 그 값을 사용합니다.")]
    public float navPathRowSpacing = 0.35f;

    [Tooltip("Nav Path 모드에서 벽 여백 (BoustrophedonNavigator의 marginFromWall과 맞춤).")]
    public float navPathMargin = 0.3f;

    private readonly List<GameObject> _spawned = new List<GameObject>();
    public bool StrictPlacementSpacing { get; set; }
    readonly List<Bounds> placementFurnitureBounds = new List<Bounds>();
    private Vector3 _activeNavPathCenter;
    private Vector2 _activeNavPathSize;
    private float _activeNavPathMargin;

    /// <summary>
    /// allowWater / allowCola 설정을 기반으로 허용된 프리셋 목록을 반환합니다.
    /// 아무것도 선택하지 않으면 Water를 기본으로 사용합니다.
    /// </summary>
    private MetaballLiquidVariant.LiquidMaterialPreset[] BuildAllowedPresets()
    {
        var list = new List<MetaballLiquidVariant.LiquidMaterialPreset>();
        if (allowWater) list.Add(MetaballLiquidVariant.LiquidMaterialPreset.ClearWater);
        if (allowCola)  list.Add(MetaballLiquidVariant.LiquidMaterialPreset.Cola);

        // 아무것도 선택 안 된 경우 Water 기본 사용
        if (list.Count == 0) list.Add(MetaballLiquidVariant.LiquidMaterialPreset.ClearWater);
        return list.ToArray();
    }

    public void Randomize()
    {
        GameObject[] existingLiquids = GameObject.FindGameObjectsWithTag("Liquid");
        foreach (GameObject liquid in existingLiquids)
        {
            if (Application.isPlaying) Destroy(liquid);
            else DestroyImmediate(liquid);
        }
        _spawned.Clear();
        placementFurnitureBounds.Clear();
        if (StrictPlacementSpacing)
        {
            var furniture = FindAnyObjectByType<FurnitureManager>();
            if (furniture != null)
                foreach (var item in furniture.Spawned)
                    foreach (var collider in item.GetComponentsInChildren<Collider>())
                        if (collider.enabled) placementFurnitureBounds.Add(collider.bounds);
        }

        if (liquidPrefabs == null || liquidPrefabs.Length == 0)
        {
            Debug.LogWarning("[LiquidManager] No prefabs assigned.");
            return;
        }

        GameObject[] activePrefabs = FilterPrefabsByStyle(liquidPrefabs, liquidStyle);
        if (activePrefabs.Length == 0)
        {
            Debug.LogWarning($"[LiquidManager] No prefabs match liquidStyle={liquidStyle}. Check liquidPrefabs array.");
            return;
        }

        var allowedPresets = BuildAllowedPresets();

        liquidCountMin = Mathf.Clamp(liquidCountMin, 1, 30);
        liquidCountMax = Mathf.Clamp(liquidCountMax, liquidCountMin, 30);
        int count = Random.Range(liquidCountMin, liquidCountMax + 1);

        List<Vector3> placedPositions = new List<Vector3>();
        List<List<Vector3>> candidateSegments = null;
        int[] segmentUsageCounts = null;
        if (spawnOnNavPath)
        {
            candidateSegments = BuildNavPathCandidateSegments(BuildNavPathCandidates());
            segmentUsageCounts = new int[candidateSegments.Count];
        }
        List<Vector3> strictPositions = StrictPlacementSpacing
            ? PlanStrictPositions(count, candidateSegments, segmentUsageCounts)
            : null;

        for (int i = 0; i < count; i++)
        {
            Vector3 spawnPosition = Vector3.zero;
            bool found;
            if (strictPositions != null)
            {
                found = i < strictPositions.Count;
                if (found) spawnPosition = strictPositions[i];
            }
            else found = spawnOnNavPath
                ? TryPickSegmentedNavPathPosition(candidateSegments, segmentUsageCounts, placedPositions, out spawnPosition)
                : TryPickRandomPosition(placedPositions, out spawnPosition);

            if (!found)
            {
                Debug.LogWarning($"[LiquidManager] Could not place liquid {i}.");
                continue;
            }

            GameObject prefab = activePrefabs[Random.Range(0, activePrefabs.Length)];
            // M2(11/24): Flat 은 액체 종류를 먼저 정하고 그 종류의 프리팹을 씀.
            // 이전에는 프리팹을 종류와 무관하게 골라 '물'로 정해진 웅덩이가 콜라 프리팹(콜라 머티리얼)으로 생성됨
            // → 물 전용 설정이 빠지고 콜라 머티리얼의 고정 가장자리 하이라이트가 캡처 노출 보정으로 하얀 고리가 됨
            FlatLiquidController.LiquidType? flatType = null;
            if (prefab.GetComponent<FlatLiquidController>() != null)
            {
                flatType = PickFlatLiquidType();
                foreach (var cand in activePrefabs)
                {
                    var fc = cand != null ? cand.GetComponent<FlatLiquidController>() : null;
                    if (fc != null && fc.liquidType == flatType.Value) { prefab = cand; break; }
                }
            }
            float yaw = Random.Range(0f, 360f);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;

            GameObject spawned = Instantiate(prefab, spawnPosition, rotation, liquidParent);
            spawned.tag = "Liquid";

            if (spawned.TryGetComponent(out FlatLiquidController flatCtrl))
            {
                // ── FlatLiquid 처리 ───────────────────────────────────
                flatCtrl.liquidType = flatType ?? PickFlatLiquidType();
                var sysRng = new System.Random(Random.Range(int.MinValue, int.MaxValue));
                flatCtrl.RandomizeMask(sysRng);
                flatCtrl.RandomizeTransform(sysRng);
                if (flatCtrl.liquidType == FlatLiquidController.LiquidType.Cola)
                    SetFlatLiquidColaTint(spawned);
            }
            else
            {
                // ── 기존 Metaball 처리 ────────────────────────────────
                float scl = Random.Range(Mathf.Min(scaleMin, scaleMax), Mathf.Max(scaleMin, scaleMax));
                Vector3 origScale = spawned.transform.localScale;
                spawned.transform.localScale = new Vector3(origScale.x * scl, origScale.y, origScale.z * scl);

                if (spawnOnNavPath)
                    AlignLiquidVisualCenterToPath(spawned, spawnPosition);

                ApplyRandomPreset(spawned, allowedPresets);

                if (spawned.TryGetComponent(out MetaballLiquidFloorContact floorContact))
                    floorContact.ContactOffset = floorSinkOffset;
            }

            _spawned.Add(spawned);
            placedPositions.Add(spawnPosition);
        }

        if (liquidStyle == LiquidStyle.Flat) DisableMetaballReflections();

        string mode = spawnOnNavPath ? "NavPath" : "Random";
        Debug.Log($"[LiquidManager] Spawned {_spawned.Count}/{count} liquids. " +
                  $"Mode: {mode} | Style: {liquidStyle} | Presets: {string.Join(", ", allowedPresets)}");
    }

    // Flat 모드: Metaball 전용 액체별 Planar Reflection·실시간 반사 프로브·보조 조명을 완전히 끔
    // (Flat 은 로봇 카메라 공유 바닥 반사 + 베이크 반사 프로브 사용)
    public static int DisableMetaballReflections()
    {
        int n = 0;
        foreach (var c in FindObjectsByType<MetaballPlanarReflection>(FindObjectsInactive.Include))
            if (c != null && c.enabled) { c.enabled = false; n++; }
        foreach (var c in FindObjectsByType<MetaballReflectionLightRig>(FindObjectsInactive.Include))
            if (c != null && c.enabled) { c.enabled = false; n++; }
        foreach (var p in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude))
            if (p != null && p.gameObject.name == "Liquid Reflection Probe") { p.gameObject.SetActive(false); n++; }
        return n;
    }

    // ── 랜덤 배치 (기존 방식) ─────────────────────────────────────────────────

    private bool TryPickRandomPosition(List<Vector3> placedPositions, out Vector3 result)
    {
        result = Vector3.zero;

        float minX = roomCenter.x - roomSize.x * 0.5f + wallMargin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - wallMargin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + wallMargin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - wallMargin;

        for (int spacingPass = 0; spacingPass < (StrictPlacementSpacing ? 1 : 4); spacingPass++)
        {
            float requiredDist = minDistanceBetweenLiquids * (
                spacingPass == 0 ? 1.00f :
                spacingPass == 1 ? 0.65f :
                spacingPass == 2 ? 0.35f : 0f);

            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                float x = Random.Range(minX, maxX);
                float z = Random.Range(minZ, maxZ);
                Vector3 candidate = new Vector3(x, 0f, z);

                Vector3 position;
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                    position = new Vector3(hit.position.x, SurfaceY, hit.position.z);
                else
                    position = new Vector3(candidate.x, SurfaceY, candidate.z);

                if (IsTooClose(position, placedPositions, requiredDist) || NearPlacementFurniture(position)) continue;

                result = position;
                return true;
            }
        }
        return false;
    }

    // ── Nav Path 배치 ─────────────────────────────────────────────────────────

    /// <summary>
    /// Boustrophedon 경로 위 후보 위치 목록을 생성합니다.
    ///
    /// Navigator 초기화 여부에 따라 두 가지 전략:
    ///   A) 초기화됨: 웨이포인트 쌍(레인 시작↔끝)을 스윕 라인으로 보간 → 실제 경로 위 포인트
    ///   B) 미초기화 / 없음: 룸 내 균일 격자 생성
    ///
    /// 두 경우 모두 벽에서 Mathf.Max(navPathMargin, wallMargin) 이상 떨어진 포인트만 사용.
    /// </summary>
    private List<Vector3> BuildNavPathCandidates()
    {
        ResolveActiveNavPathBounds();

        var navigator = Object.FindAnyObjectByType<BoustrophedonNavigator>();
        if (navigator != null)
        {
            navPathRowSpacing = navigator.RowSpacing;
            navPathMargin     = navigator.MarginFromWall;
            _activeNavPathMargin = Mathf.Max(navPathMargin, wallMargin);
            navigator.Initialize(_activeNavPathCenter, _activeNavPathSize);

            var waypoints = navigator.GetWaypoints();
            if (waypoints != null && waypoints.Count >= 2)
            {
                // 웨이포인트는 각 레인의 [왼쪽 끝, 오른쪽 끝] 쌍으로 구성됨.
                // 끝점만 쓰면 전부 벽 근처에 스폰되므로, 선분을 보간해 경로 내부 포인트 생성.
                var candidates = BuildSweepLineCandidates(waypoints, navPathRowSpacing);
                if (candidates.Count > 0)
                {
                    Debug.Log($"[LiquidManager] NavPath sweep-line: {candidates.Count} candidates " +
                              $"(from {waypoints.Count} waypoints).");
                    return candidates;
                }
            }
        }

        // fallback: 균일 격자 생성 (wallMargin과 navPathMargin 중 더 큰 값 적용)
        return BuildGridCandidates(navPathRowSpacing, _activeNavPathMargin);
    }

    private List<List<Vector3>> BuildNavPathCandidateSegments(List<Vector3> candidates)
    {
        var segments = new List<List<Vector3>>();
        if (candidates == null || candidates.Count == 0)
            return segments;

        int segmentCount = Mathf.Clamp(navPathSegmentCount, 1, candidates.Count);
        int baseSize = candidates.Count / segmentCount;
        int remainder = candidates.Count % segmentCount;
        int start = 0;

        for (int i = 0; i < segmentCount; i++)
        {
            int size = baseSize + (i < remainder ? 1 : 0);
            if (size <= 0) continue;

            segments.Add(candidates.GetRange(start, size));
            start += size;
        }

        return segments;
    }

    /// <summary>
    /// 웨이포인트 쌍(레인 시작↔끝 선분)을 따라 일정 간격으로 보간 포인트를 생성합니다.
    /// 각 선분의 벽 근처 구간(wallBuf 이내)은 제외합니다.
    /// </summary>
    private List<Vector3> BuildSweepLineCandidates(IReadOnlyList<Vector3> waypoints, float spacing)
    {
        float step    = Mathf.Max(0.1f, spacing);
        // 벽 여백: navPathMargin과 wallMargin 중 더 큰 값 (사용자가 원하는 만큼 벽에서 떨어지게)
        float wallBuf = _activeNavPathMargin;
        float halfW   = _activeNavPathSize.x * 0.5f;
        float halfD   = _activeNavPathSize.y * 0.5f;
        var candidates = new List<Vector3>();

        // 인접한 웨이포인트 쌍 = 하나의 스윕 레인
        for (int i = 0; i + 1 < waypoints.Count; i += 2)
        {
            Vector3 from = waypoints[i];
            Vector3 to   = waypoints[i + 1];
            float lineLen = Vector3.Distance(from, to);
            if (lineLen < 0.05f) continue;

            // 선분을 step 간격으로 분할
            int steps = Mathf.Max(1, Mathf.FloorToInt(lineLen / step));
            for (int s = 0; s <= steps; s++)
            {
                float t  = (float)s / steps;
                Vector3 pt = Vector3.Lerp(from, to, t);

                // 방 경계에서 wallBuf 이내 포인트 제외 (벽 가까이 스폰 방지)
                if (Mathf.Abs(pt.x - _activeNavPathCenter.x) > halfW - wallBuf) continue;
                if (Mathf.Abs(pt.z - _activeNavPathCenter.z) > halfD - wallBuf) continue;

                candidates.Add(ProjectNavPathCenterPoint(pt));
            }
        }
        return candidates;
    }

    /// <summary>
    /// 룸 범위 안에서 rowSpacing 간격의 균일 격자 포인트를 생성합니다.
    /// (Navigator 미초기화 시 fallback으로 사용)
    /// </summary>
    private List<Vector3> BuildGridCandidates(float spacing, float margin)
    {
        float safeSpacing = Mathf.Max(0.1f, spacing);
        var candidates = new List<Vector3>();

        float minX = _activeNavPathCenter.x - _activeNavPathSize.x * 0.5f + margin;
        float maxX = _activeNavPathCenter.x + _activeNavPathSize.x * 0.5f - margin;
        float minZ = _activeNavPathCenter.z - _activeNavPathSize.y * 0.5f + margin;
        float maxZ = _activeNavPathCenter.z + _activeNavPathSize.y * 0.5f - margin;

        if (minX >= maxX || minZ >= maxZ) return candidates;

        for (float z = minZ; z <= maxZ + 0.001f; z += safeSpacing)
        {
            for (float x = minX; x <= maxX + 0.001f; x += safeSpacing)
            {
                Vector3 pt = new Vector3(x, 0f, z);
                if (NavMesh.SamplePosition(pt, out _, 1.5f, NavMesh.AllAreas))
                    candidates.Add(ProjectNavPathCenterPoint(pt));
            }
        }

        Debug.Log($"[LiquidManager] NavPath grid fallback: {candidates.Count} candidates " +
                  $"(spacing={safeSpacing:F2}, margin={margin:F2}).");
        return candidates;
    }

    private List<int> BuildSegmentVisitOrder(IReadOnlyList<int> segmentUseCounts)
    {
        var order = new List<int>();
        if (segmentUseCounts == null) return order;

        for (int i = 0; i < segmentUseCounts.Count; i++)
            order.Add(i);

        order.Sort((a, b) => {
            int usageCompare = segmentUseCounts[a].CompareTo(segmentUseCounts[b]);
            return usageCompare != 0 ? usageCompare : a.CompareTo(b);
        });

        return order;
    }

    private bool TryPickSegmentedNavPathPosition(
        List<List<Vector3>> candidateSegments,
        int[] segmentUsageCounts,
        List<Vector3> placedPositions,
        out Vector3 result)
    {
        result = Vector3.zero;
        if (candidateSegments == null || candidateSegments.Count == 0) return false;

        foreach (int segmentIndex in BuildSegmentVisitOrder(segmentUsageCounts))
        {
            if (TryPickNavPathPositionFromCandidates(
                candidateSegments[segmentIndex],
                placedPositions,
                minDistanceBetweenLiquids,
                true,
                out result))
            {
                segmentUsageCounts[segmentIndex]++;
                return true;
            }
        }

        if (StrictPlacementSpacing) return false;

        foreach (int segmentIndex in BuildSegmentVisitOrder(segmentUsageCounts))
        {
            if (TryPickNavPathPositionFromCandidates(
                candidateSegments[segmentIndex],
                placedPositions,
                minDistanceBetweenLiquids * 0.5f,
                false,
                out result))
            {
                segmentUsageCounts[segmentIndex]++;
                return true;
            }
        }

        return false;
    }

    private bool TryPickNavPathPositionFromCandidates(
        List<Vector3> candidates,
        List<Vector3> placedPositions,
        float requiredDistance,
        bool applyOffset,
        out Vector3 result)
    {
        result = Vector3.zero;
        if (candidates == null || candidates.Count == 0) return false;

        var shuffled = new List<Vector3>(candidates);
        ShuffleList(shuffled);

        foreach (var pt in shuffled)
        {
            Vector3 candidate = ProjectNavPathCenterPoint(pt);

            if (IsTooClose(candidate, placedPositions, requiredDistance) || NearPlacementFurniture(candidate)) continue;

            result = candidate;
            return true;
        }

        return false;
    }

    private Vector3 ProjectNavPathCenterPoint(Vector3 centerPoint)
    {
        return ClampToRoom(new Vector3(centerPoint.x, SurfaceY, centerPoint.z));
    }

    bool NearPlacementFurniture(Vector3 p)
    {
        const float clearance = 0.2f;
        foreach (var b in placementFurnitureBounds)
            if (p.x > b.min.x - clearance && p.x < b.max.x + clearance &&
                p.z > b.min.z - clearance && p.z < b.max.z + clearance) return true;
        return false;
    }

    List<Vector3> PlanStrictPositions(int count, List<List<Vector3>> segments, int[] usage)
    {
        var best = new List<Vector3>(count);
        while (best.Count < count)
        {
            bool found = spawnOnNavPath
                ? TryPickSegmentedNavPathPosition(segments, usage, best, out var position)
                : TryPickRandomPosition(best, out position);
            if (!found) break;
            best.Add(position);
        }
        if (best.Count == count) return best;

        // 좁은 방에서 순차 배치가 막히면 격자 전체를 다시 구성한다.
        // 주행 경로용 안쪽 사각형보다 넓은 액체 배치 범위를 사용한다.
        // 방 크기 관리자가 계산한 범위는 물리 벽에서 이미 0.5m 들어와 있다.
        const float margin = 0.1f;
        float gap = minDistanceBetweenLiquids + 0.001f;
        float minX = roomCenter.x - roomSize.x * 0.5f + margin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - margin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + margin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - margin;
        for (int i = 0; i < 32; i++)
        {
            var positions = new List<Vector3>();
            bool staggered = i >= 16;
            float rowStep = staggered ? gap * 0.8660254f : gap;
            int row = 0;
            for (float z = minZ + (i % 16 / 4) * rowStep / 4f; z <= maxZ; z += rowStep, row++)
                for (float x = minX + (i % 4) * gap / 4f + (staggered && row % 2 != 0 ? gap * 0.5f : 0f); x <= maxX; x += gap)
                {
                    var p = new Vector3(x, SurfaceY, z);
                    if (!NearPlacementFurniture(p) && NavMesh.SamplePosition(p, out _, 0.12f, NavMesh.AllAreas))
                        positions.Add(p);
                }
            if (positions.Count > best.Count) best = positions;
        }
        ShuffleList(best);
        if (best.Count > count) best.RemoveRange(count, best.Count - count);
        return best;
    }

    // ── 공통 헬퍼 ────────────────────────────────────────────────────────────

    private Vector3 ClampToRoom(Vector3 position)
    {
        float margin = _activeNavPathMargin;
        float minX = _activeNavPathCenter.x - _activeNavPathSize.x * 0.5f + margin;
        float maxX = _activeNavPathCenter.x + _activeNavPathSize.x * 0.5f - margin;
        float minZ = _activeNavPathCenter.z - _activeNavPathSize.y * 0.5f + margin;
        float maxZ = _activeNavPathCenter.z + _activeNavPathSize.y * 0.5f - margin;

        if (minX <= maxX)
            position.x = Mathf.Clamp(position.x, minX, maxX);
        if (minZ <= maxZ)
            position.z = Mathf.Clamp(position.z, minZ, maxZ);

        return position;
    }

    private void ResolveActiveNavPathBounds()
    {
        _activeNavPathCenter = roomCenter;
        _activeNavPathSize = roomSize;
        _activeNavPathMargin = Mathf.Max(navPathMargin, wallMargin);

        BasicRobotNavMovement robotMovement = Object.FindAnyObjectByType<BasicRobotNavMovement>();
        if (robotMovement == null)
            return;

        if (robotMovement.roomSizeOverride.x > 0f && robotMovement.roomSizeOverride.y > 0f)
            _activeNavPathSize = robotMovement.roomSizeOverride;
        else if (robotMovement.roomSize.x > 0f && robotMovement.roomSize.y > 0f)
            _activeNavPathSize = robotMovement.roomSize;

        _activeNavPathCenter = robotMovement.roomCenter;

        BoustrophedonNavigator robotNavigator = robotMovement.GetComponent<BoustrophedonNavigator>();
        if (robotNavigator != null)
        {
            navPathRowSpacing = robotNavigator.RowSpacing;
            navPathMargin = robotNavigator.MarginFromWall;
            _activeNavPathMargin = Mathf.Max(navPathMargin, wallMargin);
        }

        Debug.Log(
            $"[LiquidManager] NavPath synced to robot center={_activeNavPathCenter} size={_activeNavPathSize} " +
            $"rowSpacing={navPathRowSpacing:F2} margin={_activeNavPathMargin:F2}");
    }

    private bool IsTooClose(Vector3 pos, List<Vector3> others, float minDist)
    {
        foreach (var p in others)
            if (Vector3.Distance(pos, p) < minDist) return true;
        return false;
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ── LiquidStyle 필터 ──────────────────────────────────────────────────────

    /// <summary>liquidStyle에 따라 프리팹 배열을 필터링합니다.</summary>
    private static GameObject[] FilterPrefabsByStyle(GameObject[] prefabs, LiquidStyle style)
    {
        var result = new List<GameObject>();
        foreach (var p in prefabs)
        {
            if (p == null) continue;
            bool isFlat = p.GetComponent<FlatLiquidController>() != null;
            if (style == LiquidStyle.Flat    &&  isFlat) result.Add(p);
            if (style == LiquidStyle.Metaball && !isFlat) result.Add(p);
        }
        return result.ToArray();
    }

    /// <summary>코드/벤치마크/대시보드에서 스타일을 설정합니다.</summary>
    public void SetLiquidStyle(LiquidStyle style) => liquidStyle = style;

    /// <summary>지금 놓인 액체 면의 높이(월드 y). 마스크 바닥 평면 보정용</summary>
    public float SurfaceHeight
    {
        get
        {
            float sum = 0f; int n = 0;
            foreach (GameObject g in _spawned) if (g != null) { sum += g.transform.position.y; n++; }
            return n > 0 ? sum / n : SurfaceY;
        }
    }

    // ── FlatLiquid 헬퍼 ───────────────────────────────────────────────────────

    private FlatLiquidController.LiquidType PickFlatLiquidType()
    {
        var types = new System.Collections.Generic.List<FlatLiquidController.LiquidType>();
        if (allowWater) types.Add(FlatLiquidController.LiquidType.Water);
        if (allowCola)  types.Add(FlatLiquidController.LiquidType.Cola);
        if (types.Count == 0) return FlatLiquidController.LiquidType.Water;
        return types[Random.Range(0, types.Count)];
    }

    private static readonly int LiquidColorId   = Shader.PropertyToID("_LiquidColor");
    private static readonly int DarkenAmountId   = Shader.PropertyToID("_DarkenAmount");

    public static readonly Color ColaTint = new Color(0.80f, 0.58f, 0.32f, 1f);
    public const float ColaDarken = 0.45f;

    private void SetFlatLiquidColaTint(GameObject go)
    {
        var r = go.GetComponentInChildren<Renderer>();
        if (r == null) return;
        // 투명한 갈색 (실사 marble_coke_1, pvc_coke_16 기준, 11/24 룩뎁 2차) — 머티리얼 값과 동일
        r.material.SetColor(LiquidColorId,  ColaTint);
        r.material.SetFloat(DarkenAmountId, ColaDarken);
    }

    // ── Metaball 헬퍼 ─────────────────────────────────────────────────────────

    private void ApplyRandomPreset(
        GameObject spawned,
        MetaballLiquidVariant.LiquidMaterialPreset[] presets)
    {
        if (!spawned.TryGetComponent(out MetaballLiquidVariant variant)) return;
        var preset = presets[Random.Range(0, presets.Length)];
        variant.SetPreset(preset);
    }

    private void AlignLiquidVisualCenterToPath(GameObject spawned, Vector3 desiredCenter)
    {
        if (spawned == null) return;

        Renderer[] renderers = spawned.GetComponentsInChildren<Renderer>(false);
        if (renderers == null || renderers.Length == 0) return;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);

        Vector3 offset = desiredCenter - bounds.center;
        offset.y = 0f;
        spawned.transform.position += offset;
    }

    /// <summary>UI에서 직접 호출: allowWater / allowCola 값을 한 번에 설정합니다.</summary>
    public void SetAllowedTypes(bool water, bool cola)
    {
        allowWater = water;
        allowCola  = cola;
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();

    [ContextMenu("Clear All Liquids")]
    public void ClearAll()
    {
        GameObject[] existingLiquids = GameObject.FindGameObjectsWithTag("Liquid");
        foreach (GameObject liquid in existingLiquids)
        {
            if (Application.isPlaying) Destroy(liquid);
            else DestroyImmediate(liquid);
        }
        _spawned.Clear();
        Debug.Log("[LiquidManager] All liquids cleared.");
    }
}
