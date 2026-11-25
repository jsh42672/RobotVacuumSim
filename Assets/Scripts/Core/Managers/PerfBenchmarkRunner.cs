using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// 성능 벤치마크 — before/after 비교용.
/// 60초 동안 FPS, GC, 최대 프레임 시간을 수집하고 JSON으로 저장합니다.
/// 마스크 회귀 검증을 위해 추론 입력 스냅샷 5장과 대응 마스크도 저장합니다.
/// </summary>
public class PerfBenchmarkRunner : MonoBehaviour
{
    [Header("Scenario")]
    public int seed = 42;
    public float warmupSeconds = 5f;
    public float durationSeconds = 60f;
    public string outputTag = "before";

    [Header("Scenario Modes")]
    [Tooltip("true: 로봇 카메라 아래 바닥에 액체 1개를 고정 배치합니다. " +
             "첫 추론 후 마스크 활성 픽셀이 liquidMaskMinPct 미만이면 측정을 중단합니다.")]
    public bool liquidFixedMode = false;
    [Tooltip("true: SimulationManager.StartSimulation()을 호출해 로봇을 정상 주행시킵니다. " +
             "현재 씬에 NavMesh가 사전 베이크돼 있을 때만 사용하세요.")]
    public bool simulationMode = false;

    [Header("Fixed Liquid Mode")]
    [Tooltip("LiquidManager 참조 — liquidPrefabs[0]을 고정 배치에 사용합니다.")]
    public LiquidManager liquidManager;
    [Tooltip("카메라 forward 방향(XZ 평면 투영) 오프셋 (m). 액체가 카메라 시야 중앙에 오도록 조정합니다.")]
    public float liquidForwardOffset = 0.05f;
    [Tooltip("마스크 활성 픽셀이 이 비율(%) 미만이면 측정을 중단합니다.")]
    public float liquidMaskMinPct = 0.1f;

    [Header("Simulation Mode")]
    public SimulationManager simulationManager;

    [Header("Spawn Position")]
    [Tooltip("재현성용 로봇 고정 스폰 위치. 지정 시 벤치마크 시작마다 로봇을 이 Transform으로 텔레포트합니다.")]
    public Transform robotSpawnTransform;

    [Header("References")]
    public RobotViewSegmentationSentisDetector detector;
    public RobotDownCameraController robotCamera;

    [Header("State (read-only)")]
    public bool isBenchmarkRunning;
    [Range(0f, 1f)] public float progress;

    [ContextMenu("Start Benchmark")]
    public void StartBenchmark()
    {
        if (isBenchmarkRunning)
        {
            Debug.LogWarning("[Bench] 이미 실행 중.");
            return;
        }
        StartCoroutine(RunBenchmarkCoroutine());
    }

    IEnumerator RunBenchmarkCoroutine()
    {
        isBenchmarkRunning = true;
        progress = 0f;
        Debug.Log($"[Bench] 시작: tag={outputTag} seed={seed} warmup={warmupSeconds}s duration={durationSeconds}s " +
                  $"liquidFixed={liquidFixedMode} simMode={simulationMode}");

        // 재현성: seed 고정 + 로봇 스폰 위치 초기화
        UnityEngine.Random.InitState(seed);
        if (robotSpawnTransform != null)
        {
            var robotBody = UnityEngine.Object.FindAnyObjectByType<BasicRobotNavMovement>();
            if (robotBody != null)
                robotBody.transform.SetPositionAndRotation(
                    robotSpawnTransform.position, robotSpawnTransform.rotation);
        }

        // 씬 안정화 대기 (2프레임)
        yield return null;
        yield return null;

        // 고정 액체 배치 (레이캐스트로 카메라 아래 바닥 위치 결정)
        GameObject spawnedLiquid = null;
        if (liquidFixedMode)
        {
            spawnedLiquid = SpawnFixedLiquid();
            if (spawnedLiquid == null)
                Debug.LogWarning("[Bench] 고정 액체 배치 실패 — 측정은 계속합니다.");
            // 액체가 씬에 로드될 시간 확보 (1프레임)
            yield return null;
        }

        // 시뮬레이션 모드: 로봇 주행 시작
        if (simulationMode && simulationManager != null)
            simulationManager.StartSimulation();

        if (detector != null)
        {
            detector.runContinuously = true;
            detector.SetInferenceEnabled(true);
        }

        // 추론 카운터 기준점 — 벤치마크 창 내 추론만 집계하기 위해 시작 시점 값 저장
        int inferCountBaseline  = detector != null ? detector.SuccessfulInferenceCount : 0;
        int failCountBaseline   = detector != null ? detector.FailedInferenceCount     : 0;

        // GC 측정 시작 (warmup 전부터 — warmup 중 측정은 수집 제외)
        var gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

        float benchStart    = Time.realtimeSinceStartup;
        float warmupEnd     = benchStart + warmupSeconds;
        float collectEnd    = warmupEnd + durationSeconds;
        float totalDuration = warmupSeconds + durationSeconds;

        var frameMs  = new List<float>(4096);
        var gcKbList = new List<float>(4096);
        // GPU 프레임 시간 (FrameTimingManager) — 로봇 카메라 렌더 프레임 / 아닌 프레임 분리
        var gpuRobot = new List<float>(1024);
        var gpuOther = new List<float>(4096);
        var frameTimings = new FrameTiming[1];
        bool statsReset = false;

        bool screenshotDone   = false;
        bool maskCheckDone    = !liquidFixedMode; // liquidFixedMode일 때만 체크
        int lastSnapshotCount = 0;
        var inferMs = new List<float>(512);   // 측정 구간 안에서 끝난 추론의 소요 시간(프레임 분할·readback 포함)
        int lastInferCount = -1;
        const int snapshotTarget = 5;
        var inputSnaps = new List<Texture2D>(snapshotTarget);
        var maskSnaps  = new List<Texture2D>(snapshotTarget);

        while (Time.realtimeSinceStartup < collectEnd)
        {
            float now = Time.realtimeSinceStartup;
            progress = Mathf.Clamp01((now - benchStart) / totalDuration);
            bool inWarmup = now < warmupEnd;

            yield return null; // end-of-frame

            FrameTimingManager.CaptureFrameTimings();
            if (inWarmup) continue;
            if (!statsReset) { RobotDownCameraController.ResetRenderStats(); statsReset = true; }

            // 직전 완료 프레임의 GPU 시간 (1~2 프레임 지연 → 로봇 렌더 프레임 판정은 근사)
            if (FrameTimingManager.GetLatestTimings(1, frameTimings) > 0 && frameTimings[0].gpuFrameTime > 0)
            {
                bool robotFrame = RobotDownCameraController.LastRenderFrame >= Time.frameCount - 2;
                (robotFrame ? gpuRobot : gpuOther).Add((float)frameTimings[0].gpuFrameTime);
            }

            float ms = Time.deltaTime * 1000f;
            frameMs.Add(ms);
            gcKbList.Add(gcRecorder.LastValue / 1024f); // bytes → KB

            if (detector == null) continue;

            int curInferCount = detector.SuccessfulInferenceCount;
            if (lastInferCount >= 0 && curInferCount > lastInferCount) inferMs.Add(detector.LastInferenceDurationMs);
            lastInferCount = curInferCount;

            // 첫 추론 완료 시 로봇 카메라 스크린샷
            if (!screenshotDone && detector.HasCompletedInference)
            {
                SaveRobotCameraScreenshot();
                screenshotDone = true;
            }

            // 고정 액체 모드: 첫 추론 완료 후 마스크 활성 픽셀 비율 확인
            if (!maskCheckDone && detector.HasCompletedInference)
            {
                float activePct = CalcMaskActivePct(detector.LatestResultMaskSnapshot);
                Debug.Log($"[Bench] 마스크 활성률: {activePct:F2}%");
                if (activePct < liquidMaskMinPct)
                {
                    Debug.LogError($"[Bench] 마스크 활성률 {activePct:F2}% < {liquidMaskMinPct}% — 액체가 카메라 시야에 없음. 측정 중단.");
                    gcRecorder.Dispose();
                    if (spawnedLiquid != null) Destroy(spawnedLiquid);
                    isBenchmarkRunning = false;
                    yield break;
                }
                maskCheckDone = true;
            }

            // 추론 완료마다 입력+마스크 스냅샷 수집 (최대 5장)
            int inferCount = detector.SuccessfulInferenceCount;
            if (inputSnaps.Count < snapshotTarget && inferCount > lastSnapshotCount)
            {
                lastSnapshotCount = inferCount;
                CaptureSnapshot(inputSnaps, maskSnaps);
            }
        }

        gcRecorder.Dispose();

        // 고정 액체 정리
        if (spawnedLiquid != null) Destroy(spawnedLiquid);

        // 스냅샷 PNG 저장
        SaveSnapshots(inputSnaps, maskSnaps);

        // 메트릭 집계
        int n = frameMs.Count;
        frameMs.Sort(); // 오름차순 → p1 계산용

        float sumMs = 0f;
        float maxMs = 0f;
        int hiccups = 0;
        for (int i = 0; i < n; i++)
        {
            sumMs += frameMs[i];
            if (frameMs[i] > maxMs) maxMs = frameMs[i];
            if (frameMs[i] > 100f)  hiccups++;
        }

        float avgMs  = n > 0 ? sumMs / n : 0f;
        float avgFps = avgMs > 0f ? 1000f / avgMs : 0f;
        // p1 low fps: 하위 1% 프레임 속도 (99번째 백분위 프레임 시간)
        float p1Ms   = n > 0 ? frameMs[Mathf.Min(n - 1, Mathf.FloorToInt(n * 0.99f))] : 0f;
        float p1Fps  = p1Ms > 0f ? 1000f / p1Ms : 0f;

        float gcSum = 0f;
        for (int i = 0; i < gcKbList.Count; i++) gcSum += gcKbList[i];
        float avgGcKb = gcKbList.Count > 0 ? gcSum / gcKbList.Count : 0f;

        extraJson = BuildExtraJson(frameMs, gpuRobot, gpuOther) + BuildInferJson(inferMs);
        SaveResults(avgFps, p1Fps, hiccups, maxMs, avgGcKb, n, inferCountBaseline, failCountBaseline);

        progress = 1f;
        isBenchmarkRunning = false;
        Debug.Log($"[Bench] 완료: avgFps={avgFps:F1} p1Fps={p1Fps:F1} hiccups={hiccups} maxMs={maxMs:F1}ms avgGcKb={avgGcKb:F1}KB/fr");
    }

    // ── 고정 액체 배치 ───────────────────────────────────────────────────

    GameObject SpawnFixedLiquid()
    {
        if (liquidManager == null || liquidManager.liquidPrefabs == null
            || liquidManager.liquidPrefabs.Length == 0)
        {
            Debug.LogWarning("[Bench] liquidManager 또는 prefabs 없음 — 액체 배치 생략.");
            return null;
        }

        Camera cam = robotCamera != null ? robotCamera.CaptureCamera : null;
        if (cam == null)
        {
            Debug.LogWarning("[Bench] 로봇 카메라 없음 — 액체 배치 생략.");
            return null;
        }

        // 카메라 정방향으로 레이캐스트 → 카메라 뷰 중앙 바닥 위치
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, 5f))
        {
            Debug.LogWarning("[Bench] 바닥 레이캐스트 실패 — 카메라 정방향 5m 이내 충돌 없음.");
            return null;
        }

        // 카메라 forward XZ 방향으로 liquidForwardOffset 만큼 이동 (카메라가 보는 쪽으로 약간 보정)
        Vector3 camXZ = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (camXZ.sqrMagnitude > 0.001f) camXZ.Normalize();
        Vector3 spawnPos = hit.point + Vector3.up * liquidManager.spawnHeightOffset
                                     + camXZ * liquidForwardOffset;

        // 이전 시뮬레이션에서 남은 액체 오브젝트 제거 — MetaballPlanarReflection 중복 렌더 방지
        foreach (var existing in GameObject.FindGameObjectsWithTag("Liquid"))
            Destroy(existing);

        GameObject prefab = liquidManager.liquidPrefabs[0];
        GameObject spawned = Instantiate(prefab, spawnPos, prefab.transform.rotation);
        // 카메라에서 충분히 보이도록 스케일 3배 (Y는 MetaballLiquidFloorContact가 조정)
        var origScale = spawned.transform.localScale;
        spawned.transform.localScale = new Vector3(origScale.x * 3f, origScale.y, origScale.z * 3f);
        spawned.tag = "Liquid";

        Debug.Log($"[Bench] 고정 액체 배치: {spawnPos} (hit={hit.point} camFwd={cam.transform.forward})");
        return spawned;
    }

    // ── 마스크 활성 픽셀 비율 ────────────────────────────────────────────

    static float CalcMaskActivePct(Texture2D mask)
    {
        if (mask == null) return 0f;
        int total = mask.width * mask.height;
        if (total == 0) return 0f;

        int active = 0;
        if (mask.format == TextureFormat.RGBA32)
        {
            var data = mask.GetRawTextureData<Color32>();
            for (int i = 0; i < data.Length; i++)
                if (data[i].a > 0) active++;
        }
        else
        {
            var pixels = mask.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a > 0) active++;
        }
        return active * 100f / total;
    }

    // ── 스냅샷 ──────────────────────────────────────────────────────────

    void CaptureSnapshot(List<Texture2D> inputs, List<Texture2D> masks)
    {
        // 추론 입력 텍스처 (ONNX에 들어간 크기)
        RenderTexture srcRT = detector != null ? detector.DebugInputTexture : null;
        if (srcRT != null)
        {
            int w = srcRT.width, h = srcRT.height;
            var snap = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = srcRT;
            snap.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            snap.Apply(false, false);
            RenderTexture.active = prev;
            inputs.Add(snap);
        }
        else
        {
            inputs.Add(null);
        }

        // 최신 마스크 스냅샷 복사
        Texture2D maskSrc = detector != null ? detector.LatestResultMaskSnapshot : null;
        if (maskSrc != null)
        {
            var snap = new Texture2D(maskSrc.width, maskSrc.height, maskSrc.format, false);
            snap.LoadRawTextureData(maskSrc.GetRawTextureData<byte>());
            snap.Apply(false, false);
            masks.Add(snap);
        }
        else
        {
            masks.Add(null);
        }
    }

    void SaveSnapshots(List<Texture2D> inputs, List<Texture2D> masks)
    {
        string dir = GetOutputDir();
        for (int i = 0; i < inputs.Count; i++)
        {
            if (inputs[i] != null)
            {
                File.WriteAllBytes(Path.Combine(dir, $"{outputTag}_input_{i}.png"), inputs[i].EncodeToPNG());
                Destroy(inputs[i]);
            }
            if (masks[i] != null)
            {
                File.WriteAllBytes(Path.Combine(dir, $"{outputTag}_mask_{i}.png"), masks[i].EncodeToPNG());
                Destroy(masks[i]);
            }
        }
        if (inputs.Count > 0)
            Debug.Log($"[Bench] 스냅샷 {inputs.Count}장 저장: {dir}");
    }

    // ── 로봇 카메라 스크린샷 ─────────────────────────────────────────────

    void SaveRobotCameraScreenshot()
    {
        // 1순위: 로봇 카메라 직접 참조
        RenderTexture rt = robotCamera != null ? robotCamera.targetTexture : null;
        // 2순위: 디텍터의 디버그 입력 텍스처
        if (rt == null && detector != null)
            rt = detector.DebugInputTexture;

        if (rt == null)
        {
            Debug.LogWarning("[Bench] 로봇 카메라 텍스처 없음 — 스크린샷 생략");
            return;
        }

        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = prev;

        string path = Path.Combine(GetOutputDir(), $"{outputTag}_robot_camera.png");
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Destroy(tex);
        Debug.Log($"[Bench] 로봇 카메라 스크린샷 저장: {path}");
    }

    // ── 결과 JSON 저장 ───────────────────────────────────────────────────

    void SaveResults(float avgFps, float p1Fps, int hiccups, float maxMs, float avgGcKb, int frameCount,
                     int inferCountBaseline, int failCountBaseline)
    {
        int inferCount     = detector != null ? (detector.SuccessfulInferenceCount - inferCountBaseline) : -1;
        int failCount      = detector != null ? (detector.FailedInferenceCount     - failCountBaseline)  : -1;
        float lastInferMs  = detector != null ? detector.LastInferenceDurationMs  : -1f;

        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine($"  \"tag\": \"{EscapeJson(outputTag)}\",");
        sb.AppendLine($"  \"seed\": {seed},");
        sb.AppendLine($"  \"warmupSeconds\": {warmupSeconds},");
        sb.AppendLine($"  \"durationSeconds\": {durationSeconds},");
        sb.AppendLine($"  \"liquidFixedMode\": {liquidFixedMode.ToString().ToLower()},");
        sb.AppendLine($"  \"simulationMode\": {simulationMode.ToString().ToLower()},");
        sb.AppendLine($"  \"frameCount\": {frameCount},");
        sb.AppendLine($"  \"avgFps\": {avgFps:F2},");
        sb.AppendLine($"  \"p1LowFps\": {p1Fps:F2},");
        sb.AppendLine($"  \"hiccupCount\": {hiccups},");
        sb.AppendLine($"  \"maxFrameMs\": {maxMs:F2},");
        sb.AppendLine($"  \"avgGcKbPerFrame\": {avgGcKb:F2},");
        sb.AppendLine($"  \"inferenceCount\": {inferCount},");
        sb.AppendLine($"  \"inferenceFailCount\": {failCount},");
        sb.AppendLine($"  \"lastInferenceDurationMs\": {lastInferMs:F2},");
        if (!string.IsNullOrEmpty(extraJson)) sb.Append(extraJson);
        sb.AppendLine($"  \"capturedAt\": \"{DateTime.UtcNow:o}\"");
        sb.Append("}");

        string dir  = GetOutputDir();
        string path = Path.Combine(dir, $"{outputTag}.json");
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        Debug.Log($"[Bench] 결과 저장: {path}");
    }

    string extraJson;

    // 프레임 시간 분포, GPU 시간, 로봇 카메라 렌더 비용
    static string BuildExtraJson(List<float> sortedFrameMs, List<float> gpuRobot, List<float> gpuOther)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        int n = sortedFrameMs.Count;
        float P(List<float> l, float q) => l.Count > 0 ? l[Mathf.Min(l.Count - 1, Mathf.FloorToInt(l.Count * q))] : -1f;
        float Avg(List<float> l) { if (l.Count == 0) return -1f; double s = 0; foreach (var v in l) s += v; return (float)(s / l.Count); }
        gpuRobot.Sort(); gpuOther.Sort();
        int rc = RobotDownCameraController.RenderCount;
        double cpu = RobotDownCameraController.TotalRenderCpuMs;
        var sb = new StringBuilder();
        sb.AppendLine("  \"frameMsAvg\": " + Avg(sortedFrameMs).ToString("F3", ci) + ",");
        sb.AppendLine("  \"frameMsP50\": " + P(sortedFrameMs, 0.5f).ToString("F3", ci) + ",");
        sb.AppendLine("  \"frameMsP99\": " + P(sortedFrameMs, 0.99f).ToString("F3", ci) + ",");
        sb.AppendLine("  \"gpuMsAvgAll\": " + Avg(Concat(gpuRobot, gpuOther)).ToString("F3", ci) + ",");
        sb.AppendLine("  \"gpuMsAvgRobotRenderFrames\": " + Avg(gpuRobot).ToString("F3", ci) + ",");
        sb.AppendLine("  \"gpuMsAvgOtherFrames\": " + Avg(gpuOther).ToString("F3", ci) + ",");
        sb.AppendLine("  \"gpuSamples\": " + (gpuRobot.Count + gpuOther.Count) + ",");
        sb.AppendLine("  \"robotCamRenderCount\": " + rc + ",");
        sb.AppendLine("  \"robotCamRenderHz\": " + (n > 0 ? rc / (Avg(sortedFrameMs) * n / 1000f) : 0f).ToString("F2", ci) + ",");
        sb.AppendLine("  \"robotCamRenderCpuMsAvg\": " + (rc > 0 ? cpu / rc : -1).ToString("F3", ci) + ",");
        return sb.ToString();
    }

    static string BuildInferJson(List<float> ms)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        ms.Sort();
        double sum = 0; foreach (var v in ms) sum += v;
        int n = ms.Count;
        var sb = new StringBuilder();
        sb.AppendLine("  \"inferMeasured\": " + n + ",");
        sb.AppendLine("  \"inferMsAvg\": " + (n > 0 ? sum / n : -1).ToString("F3", ci) + ",");
        sb.AppendLine("  \"inferMsP50\": " + (n > 0 ? ms[n / 2] : -1f).ToString("F3", ci) + ",");
        sb.AppendLine("  \"inferMsP99\": " + (n > 0 ? ms[Mathf.Min(n - 1, Mathf.FloorToInt(n * 0.99f))] : -1f).ToString("F3", ci) + ",");
        return sb.ToString();
    }

    static List<float> Concat(List<float> a, List<float> b) { var r = new List<float>(a); r.AddRange(b); return r; }

    // ── 유틸리티 ─────────────────────────────────────────────────────────

    string GetOutputDir()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "outputs", "perf"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string EscapeJson(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
