using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class LiquidManager : MonoBehaviour
{
    [Header("Liquid Prefabs")]
    [Tooltip("각 프리팹이 하나의 형태 변형입니다. 스폰 시 랜덤 선택됩니다.\n" +
             "새 형태 추가 = 프리팹 하나 더 만들어서 배열에 추가.")]
    public GameObject[] liquidPrefabs;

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
    [Range(-0.02f, 0.02f)] public float spawnHeightOffset = 0.006f;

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

    [Tooltip("Nav Path 모드에서 경로 격자 행 간격 (BoustrophedonNavigator의 rowSpacing과 맞춤).\n" +
             "Navigator가 이미 초기화된 경우 자동으로 그 값을 사용합니다.")]
    public float navPathRowSpacing = 0.35f;

    [Tooltip("Nav Path 모드에서 벽 여백 (BoustrophedonNavigator의 marginFromWall과 맞춤).")]
    public float navPathMargin = 0.3f;

    private readonly List<GameObject> _spawned = new List<GameObject>();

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

        if (liquidPrefabs == null || liquidPrefabs.Length == 0)
        {
            Debug.LogWarning("[LiquidManager] No prefabs assigned.");
            return;
        }

        var allowedPresets = BuildAllowedPresets();

        liquidCountMin = Mathf.Clamp(liquidCountMin, 1, 30);
        liquidCountMax = Mathf.Clamp(liquidCountMax, liquidCountMin, 30);
        int count = Random.Range(liquidCountMin, liquidCountMax + 1);

        List<Vector3> placedPositions = new List<Vector3>();
        List<Vector3> candidates = spawnOnNavPath
            ? BuildPreferredNavPathCandidatePool(BuildNavPathCandidates())
            : null;

        for (int i = 0; i < count; i++)
        {
            Vector3 spawnPosition = Vector3.zero;
            bool found = spawnOnNavPath
                ? TryPickNavPathPosition(candidates, placedPositions, out spawnPosition)
                : TryPickRandomPosition(placedPositions, out spawnPosition);

            if (!found)
            {
                Debug.LogWarning($"[LiquidManager] Could not place liquid {i}.");
                continue;
            }

            GameObject prefab = liquidPrefabs[Random.Range(0, liquidPrefabs.Length)];
            float yaw = Random.Range(0f, 360f);
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;

            GameObject spawned = Instantiate(prefab, spawnPosition, rotation, liquidParent);

            float scl = Random.Range(Mathf.Min(scaleMin, scaleMax), Mathf.Max(scaleMin, scaleMax));
            Vector3 origScale = spawned.transform.localScale;
            spawned.transform.localScale = new Vector3(origScale.x * scl, origScale.y, origScale.z * scl);

            spawned.tag = "Liquid";

            ApplyRandomPreset(spawned, allowedPresets);

            if (spawned.TryGetComponent(out MetaballLiquidFloorContact floorContact))
                floorContact.ContactOffset = floorSinkOffset;

            _spawned.Add(spawned);
            placedPositions.Add(spawnPosition);
        }

        string mode = spawnOnNavPath ? "NavPath" : "Random";
        Debug.Log($"[LiquidManager] Spawned {_spawned.Count}/{count} liquids. " +
                  $"Mode: {mode} | Presets: {string.Join(", ", allowedPresets)}");
    }

    // ── 랜덤 배치 (기존 방식) ─────────────────────────────────────────────────

    private bool TryPickRandomPosition(List<Vector3> placedPositions, out Vector3 result)
    {
        result = Vector3.zero;

        float minX = roomCenter.x - roomSize.x * 0.5f + wallMargin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - wallMargin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + wallMargin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - wallMargin;

        for (int spacingPass = 0; spacingPass < 4; spacingPass++)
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
                    position = new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z);
                else
                    position = new Vector3(candidate.x, roomCenter.y + spawnHeightOffset, candidate.z);

                if (IsTooClose(position, placedPositions, requiredDist)) continue;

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
        var navigator = Object.FindAnyObjectByType<BoustrophedonNavigator>();
        if (navigator != null)
        {
            navPathRowSpacing = navigator.RowSpacing;
            navPathMargin     = navigator.MarginFromWall;
            navigator.Initialize(roomCenter, roomSize);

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
        float safeMargin = Mathf.Max(navPathMargin, wallMargin);
        return BuildGridCandidates(navPathRowSpacing, safeMargin);
    }

    private List<Vector3> BuildPreferredNavPathCandidatePool(List<Vector3> candidates)
    {
        if (!preferEarlyNavPathCandidates || candidates == null || candidates.Count == 0)
            return candidates;

        int minimum = Mathf.Clamp(navPathMinimumCandidateCount, 1, candidates.Count);
        int byRatio = Mathf.CeilToInt(candidates.Count * Mathf.Clamp01(navPathEarlyCandidateFraction));
        int keep = Mathf.Clamp(Mathf.Max(minimum, byRatio), 1, candidates.Count);

        if (keep >= candidates.Count)
            return candidates;

        return candidates.GetRange(0, keep);
    }

    /// <summary>
    /// 웨이포인트 쌍(레인 시작↔끝 선분)을 따라 일정 간격으로 보간 포인트를 생성합니다.
    /// 각 선분의 벽 근처 구간(wallBuf 이내)은 제외합니다.
    /// </summary>
    private List<Vector3> BuildSweepLineCandidates(IReadOnlyList<Vector3> waypoints, float spacing)
    {
        float step    = Mathf.Max(0.1f, spacing);
        // 벽 여백: navPathMargin과 wallMargin 중 더 큰 값 (사용자가 원하는 만큼 벽에서 떨어지게)
        float wallBuf = Mathf.Max(navPathMargin, wallMargin);
        float halfW   = roomSize.x * 0.5f;
        float halfD   = roomSize.y * 0.5f;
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
                if (Mathf.Abs(pt.x - roomCenter.x) > halfW - wallBuf) continue;
                if (Mathf.Abs(pt.z - roomCenter.z) > halfD - wallBuf) continue;

                Vector3 snapped;
                if (NavMesh.SamplePosition(pt, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                    snapped = new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z);
                else
                    snapped = new Vector3(pt.x, roomCenter.y + spawnHeightOffset, pt.z);

                candidates.Add(snapped);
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

        float minX = roomCenter.x - roomSize.x * 0.5f + margin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - margin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + margin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - margin;

        if (minX >= maxX || minZ >= maxZ) return candidates;

        for (float z = minZ; z <= maxZ + 0.001f; z += safeSpacing)
        {
            for (float x = minX; x <= maxX + 0.001f; x += safeSpacing)
            {
                Vector3 pt = new Vector3(x, 0f, z);
                if (NavMesh.SamplePosition(pt, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                    candidates.Add(new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z));
            }
        }

        Debug.Log($"[LiquidManager] NavPath grid fallback: {candidates.Count} candidates " +
                  $"(spacing={safeSpacing:F2}, margin={margin:F2}).");
        return candidates;
    }

    private bool TryPickNavPathPosition(
        List<Vector3> candidates,
        List<Vector3> placedPositions,
        out Vector3 result)
    {
        result = Vector3.zero;
        if (candidates == null || candidates.Count == 0) return false;

        // 후보를 섞어서 순서 의존 없이 선택
        var shuffled = new List<Vector3>(candidates);
        ShuffleList(shuffled);

        foreach (var pt in shuffled)
        {
            // 웨이포인트 주변 랜덤 오프셋 적용
            Vector3 offset = navPathPointRadius > 0f
                ? new Vector3(
                    Random.Range(-navPathPointRadius, navPathPointRadius),
                    0f,
                    Random.Range(-navPathPointRadius, navPathPointRadius))
                : Vector3.zero;

            Vector3 candidate = pt + offset;

            // NavMesh 위로 스냅
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                candidate = new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z);
            candidate = ClampToRoom(candidate);

            if (IsTooClose(candidate, placedPositions, minDistanceBetweenLiquids)) continue;

            result = candidate;
            return true;
        }

        // 간격 완화 후 재시도
        foreach (var pt in shuffled)
        {
            Vector3 candidate = pt;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                candidate = new Vector3(hit.position.x, hit.position.y + spawnHeightOffset, hit.position.z);
            candidate = ClampToRoom(candidate);

            if (IsTooClose(candidate, placedPositions, minDistanceBetweenLiquids * 0.5f)) continue;

            result = candidate;
            return true;
        }

        return false;
    }

    // ── 공통 헬퍼 ────────────────────────────────────────────────────────────

    private Vector3 ClampToRoom(Vector3 position)
    {
        float margin = Mathf.Max(navPathMargin, wallMargin);
        float minX = roomCenter.x - roomSize.x * 0.5f + margin;
        float maxX = roomCenter.x + roomSize.x * 0.5f - margin;
        float minZ = roomCenter.z - roomSize.y * 0.5f + margin;
        float maxZ = roomCenter.z + roomSize.y * 0.5f - margin;

        if (minX <= maxX)
            position.x = Mathf.Clamp(position.x, minX, maxX);
        if (minZ <= maxZ)
            position.z = Mathf.Clamp(position.z, minZ, maxZ);

        return position;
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

    private void ApplyRandomPreset(
        GameObject spawned,
        MetaballLiquidVariant.LiquidMaterialPreset[] presets)
    {
        if (!spawned.TryGetComponent(out MetaballLiquidVariant variant)) return;
        var preset = presets[Random.Range(0, presets.Length)];
        variant.SetPreset(preset);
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
