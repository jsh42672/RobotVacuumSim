using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 시간 일관성 필터: 예측 마스크 중심을 바닥 평면에 투영(캡처 시점 카메라 행렬)해,
/// 최근 3회 추론 중 2회 이상이 같은 위치(바닥 기준 15cm 이내)에서 감지될 때만 감지로 확정한다.
/// - 같은 추론(captureId)은 한 번만 평가하고 결과를 나눠 씀(SimulationManager·LiveGtScorer·화면이 같은 판정을 봄)
/// - active = 로봇 정지·화면 마스크를 확정 감지로만 제한. 꺼져 있어도 채점용 판정(필터 지표)은 계속 계산
/// </summary>
[DisallowMultipleComponent]
public sealed class TemporalLiquidFilter : MonoBehaviour
{
    public static TemporalLiquidFilter Instance { get; private set; }
    /// <summary>켜면 확정된 감지로만 로봇이 멈추고 화면에 마스크를 보임</summary>
    public static bool Active => Instance != null && Instance.active;

    public bool active;
    public float radius = 0.15f;
    public int window = 3, need = 2;

    RobotViewSegmentationSentisDetector det;
    Camera cam;
    LiquidManager liquidManager;
    readonly Dictionary<int, Matrix4x4> invVp = new Dictionary<int, Matrix4x4>();
    readonly Queue<int> invVpOrder = new Queue<int>();
    readonly List<(bool has, Vector3 p)> hist = new List<(bool, Vector3)>();
    int lastId = int.MinValue;
    public bool LastConfirmed { get; private set; }
    public bool LastHasPoint { get; private set; }
    public Vector3 LastPoint { get; private set; }

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; Unbind(); }

    public void Bind(RobotViewSegmentationSentisDetector detector, Camera captureCamera)
    {
        if (det != detector) { Unbind(); det = detector; if (det != null) det.InferenceInputCaptured += OnCaptured; }
        cam = captureCamera;
    }

    void Unbind() { if (det != null) det.InferenceInputCaptured -= OnCaptured; det = null; }

    /// <summary>회차 시작마다 이력 비움</summary>
    public void ResetHistory() { hist.Clear(); lastId = int.MinValue; LastConfirmed = false; LastHasPoint = false; }

    void OnCaptured()
    {
        if (det == null || cam == null) return;
        int id = det.LastCaptureId;
        invVp[id] = (cam.projectionMatrix * cam.worldToCameraMatrix).inverse;
        invVpOrder.Enqueue(id);
        while (invVpOrder.Count > 16) invVp.Remove(invVpOrder.Dequeue());
    }

    /// <summary>가장 최근 결과(det.LatestResultCaptureId)를 평가. 같은 추론이면 처음 판정을 그대로 돌려 줌</summary>
    public bool Evaluate(RobotViewSegmentationResult res)
    {
        if (det == null) return res != null && res.HasLiquid;
        int id = det.LatestResultCaptureId;
        if (id == lastId) return LastConfirmed;
        lastId = id;
        bool has = res != null && res.HasLiquid;
        // 바닥 위치는 마스크가 있으면 항상 계산(오탐 기록용), 이력에는 감지(HasLiquid)일 때만 감지로 넣음
        Vector3 p = default; bool hp = res != null && TryFloorPoint(res, id, out p);
        bool hit = has && hp;
        hist.Add((hit, p));
        while (hist.Count > Mathf.Max(1, window)) hist.RemoveAt(0);
        int n = 0;
        if (hit) foreach (var h in hist) if (h.has && new Vector2(h.p.x - p.x, h.p.z - p.z).sqrMagnitude <= radius * radius) n++;
        LastConfirmed = hit && n >= need;
        LastHasPoint = hp; LastPoint = p;
        return LastConfirmed;
    }

    bool TryFloorPoint(RobotViewSegmentationResult res, int id, out Vector3 point)
    {
        point = default;
        float u, v;
        if (!MaskCentroid(res, out u, out v)) { var b = res.normalizedBounds; if (b.width <= 0f) return false; u = b.center.x; v = b.center.y; }
        Matrix4x4 m;
        if (!invVp.TryGetValue(id, out m)) { if (cam == null) return false; m = (cam.projectionMatrix * cam.worldToCameraMatrix).inverse; }
        float x = u * 2f - 1f, y = v * 2f - 1f;
        Vector3 a = m.MultiplyPoint(new Vector3(x, y, -1f)), c = m.MultiplyPoint(new Vector3(x, y, 1f));
        Vector3 d = c - a;
        if (liquidManager == null) liquidManager = FindAnyObjectByType<LiquidManager>();
        float floorY = liquidManager != null ? liquidManager.SurfaceHeight : 0f;
        if (d.y > -1e-5f) return false;
        float t = (floorY - a.y) / d.y;
        if (t < 0f) return false;
        point = a + d * t;
        return true;
    }

    // 예측 마스크(아래부터 행) 중심, 4픽셀 간격
    static bool MaskCentroid(RobotViewSegmentationResult res, out float u, out float v)
    {
        u = v = 0f;
        var tex = res.maskTexture;
        if (tex == null) return false;
        var px = tex.GetRawTextureData<Color32>();
        int w = tex.width, h = tex.height;
        if (px.Length < w * h) return false;
        double sx = 0, sy = 0; int n = 0;
        for (int y = 0; y < h; y += 4) { int row = y * w; for (int x = 0; x < w; x += 4) if (px[row + x].a > 0) { sx += x; sy += y; n++; } }
        if (n == 0) return false;
        u = (float)((sx / n + 0.5) / w); v = (float)((sy / n + 0.5) / h);
        return true;
    }
}
