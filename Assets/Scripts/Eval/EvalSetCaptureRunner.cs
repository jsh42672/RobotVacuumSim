using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 평가 세트 캡처 — RGB + GT PNG 저장 (모델 무관, 동기 캡처).
/// 뷰포트 좌표 기반 액체 배치, Metaball·Flat 동일 위치/크기/회전.
/// </summary>
[DisallowMultipleComponent]
public sealed class EvalSetCaptureRunner : MonoBehaviour
{
    [Header("Scene References")]
    public FloorManager floorManager;
    public LiquidManager liquidManager;
    public RobotStartRandomizer robotStart;
    public Transform robotTransform;
    public Camera robotCamera;
    public RobotViewSegmentationSentisDetector detector;

    [Header("Run Parameters")]
    [Tooltip("0 = 전체 실행. 양수 = check 모드 (해당 수만큼 캡처 후 종료).")]
    public int checkFrameLimit = 10;
    public bool autoStart = true;

    [Header("Capture Settings")]
    public int exportWidth  = 512;
    public int exportHeight = 512;

    // ── 내부 상수 ──────────────────────────────────────────────────────────────
    static readonly string[] FloorKeys = { "tile", "laminate", "plank", "basic" };
    const int FloorCount = 4;
    const int SeedCount  = 10;
    const int PoseCount  = 5;

    static readonly float[] PoseDeltaX   = {  0f,  0.10f, -0.10f,  0f,   0f   };
    static readonly float[] PoseDeltaYaw = {  0f,  0f,     0f,    +5f,  -5f   };

    const string OutRoot  = "outputs/eval_set";
    const string CheckDir = "outputs/eval_set/check";
    const string CsvPath  = "outputs/eval_set/metadata.csv";

    const string CsvHeader =
        "style,floor_idx,floor_key,floor_name,seed,pose,has_liquid," +
        "gt_ratio,gt_cx,gt_cy," +
        "light_dir,light_spot,light_area,light_point," +
        "robot_x,robot_y,robot_z,robot_yaw," +
        "liquid_x,liquid_y,liquid_z,skipped,rgb_path,gt_path";

    // GT 셰이더 프로퍼티 ID
    static readonly int s_GTUseMaskId = Shader.PropertyToID("_GTUseMask");
    static readonly int s_GTMaskTexId = Shader.PropertyToID("_GTMaskTex");
    static readonly int s_MaskTexId   = Shader.PropertyToID("_MaskTex");

    // ── 런타임 상태 ────────────────────────────────────────────────────────────
    Texture2D captureRgbTex;
    Material  gtMaskMaterial;
    int       totalCaptured;
    bool      running;

    readonly List<string>    checkRgbPaths  = new List<string>();
    readonly List<string>    checkGtPaths   = new List<string>();
    readonly List<Texture2D> checkPredMasks = new List<Texture2D>();

    // ──────────────────────────────────────────────────────────────────────────

    void Start()
    {
        if (autoStart) StartCapture();
    }

    [ContextMenu("Start Capture")]
    public void StartCapture()
    {
        if (running) return;
        running = true;
        StartCoroutine(RunCapture());
    }

    // ── 메인 루프 ─────────────────────────────────────────────────────────────
    IEnumerator RunCapture()
    {
        EnsureDirectories();
        EnsureCsvHeader();

        for (int floorIdx = 0; floorIdx < FloorCount && running; floorIdx++)
        {
            for (int seed = 0; seed < SeedCount && running; seed++)
            {
                // seed 기반 Random 초기화 → 로봇 초기 포즈
                UnityEngine.Random.InitState(seed * 1000 + floorIdx * 100);
                Vector3 seedPos; Quaternion seedRot;
                if (!TryGetSeedPose(out seedPos, out seedRot)) continue;

                // 뷰포트 좌표 → 액체 월드 위치 (seed별 고정, 모든 pose 공유)
                float vx = UnityEngine.Random.Range(0.3f, 0.7f);
                float vy = UnityEngine.Random.Range(0.15f, 0.45f);
                Vector3 liquidWorldPos = ViewportToFloor(vx, vy);

                // 액체 Random 상태 저장 (Metaball·Flat 동일 rotation/size 보장)
                UnityEngine.Random.State liquidRandState = UnityEngine.Random.state;

                for (int poseIdx = 0; poseIdx < PoseCount && running; poseIdx++)
                {
                    Vector3 posePos = ApplyPoseOffset(seedPos, seedRot, poseIdx);
                    Quaternion poseRot = Quaternion.Euler(
                        seedRot.eulerAngles.x,
                        seedRot.eulerAngles.y + PoseDeltaYaw[poseIdx],
                        seedRot.eulerAngles.z);
                    SetRobotPose(posePos, poseRot);
                    floorManager.ApplyMaterialIndex(floorIdx);

                    string floorKey  = FloorKeys[floorIdx];
                    string floorName = floorManager.ResolveFloorLabel(floorIdx);
                    string baseName  = $"{floorKey}_s{seed:D2}_p{poseIdx}";

                    // ── Metaball ──────────────────────────────────────────
                    UnityEngine.Random.state = liquidRandState;
                    PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Metaball);
                    yield return null; // Start() 실행 대기
                    yield return CaptureAndRecord(
                        "Metaball", floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, hasLiquid: true,
                        baseName + "_rgb.png", baseName + "_gt.png");

                    // ── Flat ──────────────────────────────────────────────
                    if (!running) yield break;
                    UnityEngine.Random.state = liquidRandState;
                    PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Flat);
                    yield return null;
                    yield return CaptureAndRecord(
                        "Flat", floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, hasLiquid: true,
                        baseName + "_rgb.png", baseName + "_gt.png");

                    // ── Empty ─────────────────────────────────────────────
                    if (!running) yield break;
                    ClearLiquid();
                    yield return null;
                    yield return CaptureAndRecord(
                        "Empty", floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, hasLiquid: false,
                        baseName + "_empty_rgb.png", baseName + "_empty_gt.png");
                }
                ClearLiquid();
            }
        }

        if (running)
        {
            Debug.Log($"[EvalCapture] 완료: 총 {totalCaptured}장 캡처");
            running = false;
        }
    }

    // 1 조건 동기 캡처 + CSV 기록
    IEnumerator CaptureAndRecord(
        string styleName, int floorIdx, string floorKey, string floorName,
        int seed, int poseIdx,
        Vector3 posePos, Quaternion poseRot,
        Vector3 liquidWorldPos, bool hasLiquid,
        string rgbFilename, string gtFilename)
    {
        string styleDir = Path.Combine(OutRoot, styleName);
        Directory.CreateDirectory(styleDir);

        string rgbPath = Path.Combine(styleDir, rgbFilename);
        string gtPath  = Path.Combine(styleDir, gtFilename);

        // 동기 RGB 캡처
        CaptureRgbSync(rgbPath);

        // 동기 GT 캡처
        float gtRatio = 0f; int gtCx = -1, gtCy = -1;
        Texture2D gtTex = CaptureGtSync(hasLiquid);
        if (gtTex != null)
        {
            ComputeGtStats(gtTex, out gtRatio, out gtCx, out gtCy);
            File.WriteAllBytes(gtPath, gtTex.EncodeToPNG());
            Destroy(gtTex);
        }
        else
        {
            SaveBlackPng(gtPath);
        }

        // 조명 세기 (타입별)
        GetLightIntensities(out float lDir, out float lSpot, out float lArea, out float lPoint);

        // CSV 기록
        AppendCsvRow(styleName, floorIdx, floorKey, floorName, seed, poseIdx, hasLiquid,
                     gtRatio, gtCx, gtCy, lDir, lSpot, lArea, lPoint,
                     posePos, poseRot.eulerAngles.y, liquidWorldPos, false,
                     rgbPath, gtPath);
        totalCaptured++;

        // check 버퍼 채우기
        if (checkFrameLimit > 0 && checkRgbPaths.Count < checkFrameLimit)
        {
            checkRgbPaths.Add(rgbPath);
            checkGtPaths.Add(gtPath);

            if (checkRgbPaths.Count == checkFrameLimit)
            {
                yield return SaveCheckImages();
                ReportCheckPaths();
                running = false;
                Debug.Log("[EvalCapture] check 모드 완료. checkFrameLimit=0 으로 바꾸고 재시작.");
                yield break;
            }
        }

        yield return null;
    }

    // ── 동기 RGB 캡처 ─────────────────────────────────────────────────────────
    void CaptureRgbSync(string path)
    {
        if (robotCamera == null) return;
        EnsureRgbTex();

        var rt   = new RenderTexture(exportWidth, exportHeight, 24, RenderTextureFormat.ARGB32);
        var prev = robotCamera.targetTexture;
        robotCamera.targetTexture = rt;
        robotCamera.Render();

        RenderTexture.active = rt;
        captureRgbTex.ReadPixels(new Rect(0, 0, exportWidth, exportHeight), 0, 0);
        captureRgbTex.Apply(false, false);
        RenderTexture.active = null;

        robotCamera.targetTexture = prev;
        rt.Release();
        Destroy(rt);

        File.WriteAllBytes(path, captureRgbTex.EncodeToPNG());
    }

    // ── 동기 GT 캡처 ─────────────────────────────────────────────────────────
    // ReadPixels 는 D3D11 에서 Y-flip 을 자동으로 처리함 → 수동 Flip 불필요
    Texture2D CaptureGtSync(bool hasLiquid)
    {
        if (robotCamera == null) return null;
        EnsureGtMaskMaterial();
        if (gtMaskMaterial == null) return null;

        var rt = new RenderTexture(exportWidth, exportHeight, 0, RenderTextureFormat.ARGB32);
        rt.Create();

        var cmd = new CommandBuffer { name = "EvalGT" };
        try
        {
            cmd.SetRenderTarget(rt);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(
                robotCamera.worldToCameraMatrix,
                GL.GetGPUProjectionMatrix(robotCamera.projectionMatrix, true));

            if (hasLiquid)
            {
                try
                {
                    var liquidObjects = GameObject.FindGameObjectsWithTag("Liquid");
                    foreach (var go in liquidObjects)
                    {
                        if (go == null || !go.activeInHierarchy) continue;
                        foreach (var r in go.GetComponentsInChildren<Renderer>(false))
                        {
                            if (r == null || !r.enabled) continue;
                            var flat = r.GetComponentInParent<FlatLiquidController>();
                            if (flat != null)
                            {
                                Texture mask = r.sharedMaterial != null
                                    ? r.sharedMaterial.GetTexture(s_MaskTexId) : null;
                                if (mask != null)
                                {
                                    cmd.SetGlobalTexture(s_GTMaskTexId, mask);
                                    cmd.SetGlobalFloat(s_GTUseMaskId, 1f);
                                }
                                else
                                {
                                    cmd.SetGlobalFloat(s_GTUseMaskId, 0f);
                                }
                            }
                            else
                            {
                                cmd.SetGlobalFloat(s_GTUseMaskId, 0f);
                            }
                            int subCount = GetSubMeshCount(r);
                            for (int sm = 0; sm < subCount; sm++)
                                cmd.DrawRenderer(r, gtMaskMaterial, sm, 0);
                        }
                    }
                }
                catch (UnityException) { }
                cmd.SetGlobalFloat(s_GTUseMaskId, 0f);
            }

            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally { cmd.Dispose(); }

        var gtTex = new Texture2D(exportWidth, exportHeight, TextureFormat.RGBA32, false, false);
        RenderTexture.active = rt;
        gtTex.ReadPixels(new Rect(0, 0, exportWidth, exportHeight), 0, 0);
        gtTex.Apply(false, false);
        RenderTexture.active = null;
        rt.Release();
        Destroy(rt);
        return gtTex;
    }

    // ── 액체 배치 ─────────────────────────────────────────────────────────────
    void PlaceLiquidAt(Vector3 worldPos, LiquidManager.LiquidStyle style)
    {
        ClearLiquid();
        liquidManager.SetLiquidStyle(style);
        int prevMin = liquidManager.liquidCountMin;
        int prevMax = liquidManager.liquidCountMax;
        liquidManager.liquidCountMin = 1;
        liquidManager.liquidCountMax = 1;
        liquidManager.Randomize();
        liquidManager.liquidCountMin = prevMin;
        liquidManager.liquidCountMax = prevMax;
        // 생성된 액체(루트 오브젝트)를 worldPos 로 이동
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
        {
            if (go != null && go.transform.parent == null)
                go.transform.position = new Vector3(worldPos.x, worldPos.y, worldPos.z);
        }
    }

    void ClearLiquid()
    {
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
            if (go != null) Destroy(go);
    }

    // ── 뷰포트 좌표 → 바닥 평면 교차 ─────────────────────────────────────────
    // vx: 0.3~0.7 (화면 가로), vy: 0.15~0.45 (화면 아래 기준 위쪽)
    Vector3 ViewportToFloor(float vx, float vy)
    {
        if (robotCamera == null) return new Vector3(0f, 0.005f, 0f);
        Ray ray = robotCamera.ViewportPointToRay(new Vector3(vx, vy, 0f));
        var plane = new Plane(Vector3.up, new Vector3(0f, 0.005f, 0f));
        float enter;
        if (plane.Raycast(ray, out enter) && enter > 0.01f)
            return ray.GetPoint(enter);
        // fallback: 카메라 직하방
        Vector3 pos = robotCamera.transform.position;
        return new Vector3(pos.x, 0.005f, pos.z);
    }

    // ── 로봇 포즈 ─────────────────────────────────────────────────────────────
    bool TryGetSeedPose(out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (robotStart == null || robotTransform == null) return false;
        robotStart.Randomize();
        pos = robotTransform.position;
        rot = robotTransform.rotation;
        return true;
    }

    Vector3 ApplyPoseOffset(Vector3 basePos, Quaternion baseRot, int poseIdx)
    {
        return basePos + (baseRot * Vector3.right) * PoseDeltaX[poseIdx];
    }

    void SetRobotPose(Vector3 pos, Quaternion rot)
    {
        if (robotTransform == null) return;
        robotTransform.position = pos;
        robotTransform.rotation = rot;
    }

    // ── GT 통계 (r > 127 = 액체 픽셀) ────────────────────────────────────────
    static void ComputeGtStats(Texture2D tex, out float ratio, out int cx, out int cy)
    {
        ratio = 0f; cx = -1; cy = -1;
        if (tex == null) return;
        int W = tex.width, H = tex.height;
        Color32[] pix = tex.GetPixels32();
        long sumX = 0, sumY = 0; int white = 0;
        for (int i = 0; i < pix.Length; i++)
        {
            if (pix[i].r > 127) { sumX += i % W; sumY += i / W; white++; }
        }
        ratio = (float)white / (W * H);
        if (white > 0) { cx = (int)(sumX / white); cy = (int)(sumY / white); }
    }

    // ── check 이미지 저장 ─────────────────────────────────────────────────────
    IEnumerator SaveCheckImages()
    {
        Directory.CreateDirectory(CheckDir);
        yield return RunReplayInference(checkRgbPaths, checkPredMasks);

        for (int i = 0; i < checkRgbPaths.Count; i++)
        {
            string outPath = Path.Combine(CheckDir, $"check_{i:D3}.png");
            Texture2D pred = i < checkPredMasks.Count ? checkPredMasks[i] : null;
            yield return BuildCheckImage(checkRgbPaths[i], checkGtPaths[i], pred, outPath);
        }

        foreach (var t in checkPredMasks)
            if (t != null) Destroy(t);
        checkPredMasks.Clear();
    }

    IEnumerator RunReplayInference(List<string> rgbPaths, List<Texture2D> outPredMasks)
    {
        outPredMasks.Clear();
        if (detector == null)
        {
            for (int i = 0; i < rgbPaths.Count; i++) outPredMasks.Add(null);
            Debug.LogWarning("[EvalCapture] Replay: detector 없음 — 예측 마스크 생략");
            yield break;
        }

        bool wasEnabled = detector.inferenceEnabled;
        detector.inferenceEnabled = true;

        for (int i = 0; i < rgbPaths.Count; i++)
        {
            Texture2D cloned = null;
            string path = rgbPaths[i];
            if (File.Exists(path))
            {
                byte[] bytes = File.ReadAllBytes(path);
                var loadTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (loadTex.LoadImage(bytes))
                {
                    var rt = new RenderTexture(loadTex.width, loadTex.height, 0, RenderTextureFormat.ARGB32);
                    rt.Create();
                    Graphics.Blit(loadTex, rt);
                    Destroy(loadTex);

                    detector.SetExternalSourceTexture(rt);
                    int prevCount = detector.SuccessfulInferenceCount;
                    detector.RunInference();

                    int waited = 0;
                    while (detector.SuccessfulInferenceCount <= prevCount && waited < 300)
                    { yield return null; waited++; }

                    var snap = detector.LatestResultMaskSnapshot;
                    if (snap != null)
                    {
                        cloned = new Texture2D(snap.width, snap.height, TextureFormat.RGBA32, false);
                        cloned.SetPixels32(snap.GetPixels32());
                        cloned.Apply(false, false);
                    }
                    rt.Release();
                    Destroy(rt);
                }
                else Destroy(loadTex);
            }
            outPredMasks.Add(cloned);
            Debug.Log($"[EvalCapture] Replay {i + 1}/{rgbPaths.Count}: pred={(cloned != null ? "ok" : "null")}");
        }

        detector.inferenceEnabled = wasEnabled;
        detector.ClearExternalSourceTexture();
    }

    IEnumerator BuildCheckImage(string rgbPath, string gtPath, Texture2D predMaskTex, string outPath)
    {
        byte[] rgbBytes = File.Exists(rgbPath) ? File.ReadAllBytes(rgbPath) : null;
        byte[] gtBytes  = File.Exists(gtPath)  ? File.ReadAllBytes(gtPath)  : null;

        var rgbTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
        var gtTex  = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (rgbBytes != null) rgbTex.LoadImage(rgbBytes);
        if (gtBytes  != null) gtTex.LoadImage(gtBytes);

        int W = rgbTex.width, H = rgbTex.height;
        Color32[] rgbPix = rgbTex.GetPixels32();
        Color32[] gtPix  = gtTex.GetPixels32();
        Destroy(rgbTex); Destroy(gtTex);

        var outPix = (Color32[])rgbPix.Clone();

        // GT 외곽선 (초록)
        bool[] gtMask = new bool[W * H];
        for (int j = 0; j < gtPix.Length && j < gtMask.Length; j++)
            gtMask[j] = gtPix[j].r > 127;
        for (int y = 1; y < H - 1; y++)
        for (int x = 1; x < W - 1; x++)
        {
            int idx = y * W + x;
            if (!gtMask[idx]) continue;
            bool edge = !gtMask[(y-1)*W+x] || !gtMask[(y+1)*W+x]
                     || !gtMask[y*W+(x-1)] || !gtMask[y*W+(x+1)];
            if (edge) outPix[idx] = new Color32(0, 255, 64, 255);
        }

        // 예측 외곽선 (빨강)
        if (predMaskTex != null)
        {
            int PW = predMaskTex.width, PH = predMaskTex.height;
            Color32[] predPix = predMaskTex.GetPixels32();
            bool[] predMask = new bool[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int px = Mathf.Clamp(x * PW / W, 0, PW - 1);
                int py = Mathf.Clamp(y * PH / H, 0, PH - 1);
                predMask[y * W + x] = predPix[py * PW + px].a > 0;
            }
            for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < W - 1; x++)
            {
                int idx = y * W + x;
                if (!predMask[idx]) continue;
                bool edge = !predMask[(y-1)*W+x] || !predMask[(y+1)*W+x]
                         || !predMask[y*W+(x-1)] || !predMask[y*W+(x+1)];
                if (edge) outPix[idx] = new Color32(255, 32, 0, 255);
            }
        }

        var outTex = new Texture2D(W, H, TextureFormat.RGB24, false);
        outTex.SetPixels32(outPix);
        outTex.Apply(false, false);
        File.WriteAllBytes(outPath, outTex.EncodeToPNG());
        Destroy(outTex);
        yield return null;
    }

    void ReportCheckPaths()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[EvalCapture] check 이미지 {checkRgbPaths.Count}장 저장:");
        for (int i = 0; i < checkRgbPaths.Count; i++)
            sb.AppendLine($"  {Path.Combine(CheckDir, $"check_{i:D3}.png")}");
        sb.AppendLine($"[EvalCapture] metadata.csv: {CsvPath}");
        Debug.Log(sb.ToString());
    }

    // ── CSV ───────────────────────────────────────────────────────────────────
    void EnsureCsvHeader()
    {
        if (!File.Exists(CsvPath))
            File.WriteAllText(CsvPath, CsvHeader + Environment.NewLine);
    }

    void AppendCsvRow(
        string style, int floorIdx, string floorKey, string floorName,
        int seed, int pose, bool hasLiquid,
        float gtRatio, int gtCx, int gtCy,
        float lDir, float lSpot, float lArea, float lPoint,
        Vector3 robotPos, float robotYaw,
        Vector3 liquidPos, bool skipped,
        string rgbPath, string gtPath)
    {
        string line = string.Join(",",
            style,
            floorIdx.ToString(CultureInfo.InvariantCulture),
            floorKey,
            EscCsv(floorName),
            seed.ToString(CultureInfo.InvariantCulture),
            pose.ToString(CultureInfo.InvariantCulture),
            hasLiquid.ToString(CultureInfo.InvariantCulture),
            gtRatio.ToString("0.####", CultureInfo.InvariantCulture),
            gtCx.ToString(CultureInfo.InvariantCulture),
            gtCy.ToString(CultureInfo.InvariantCulture),
            Fmt(lDir), Fmt(lSpot), Fmt(lArea), Fmt(lPoint),
            Fmt(robotPos.x), Fmt(robotPos.y), Fmt(robotPos.z), Fmt(robotYaw),
            Fmt(liquidPos.x), Fmt(liquidPos.y), Fmt(liquidPos.z),
            skipped.ToString(CultureInfo.InvariantCulture),
            EscCsv(rgbPath), EscCsv(gtPath)
        );
        File.AppendAllText(CsvPath, line + Environment.NewLine);
    }

    // ── 유틸 ──────────────────────────────────────────────────────────────────
    void EnsureDirectories()
    {
        Directory.CreateDirectory(Path.Combine(OutRoot, "Metaball"));
        Directory.CreateDirectory(Path.Combine(OutRoot, "Flat"));
        Directory.CreateDirectory(Path.Combine(OutRoot, "Empty"));
        Directory.CreateDirectory(CheckDir);
    }

    void EnsureRgbTex()
    {
        if (captureRgbTex != null
            && captureRgbTex.width  == exportWidth
            && captureRgbTex.height == exportHeight) return;
        if (captureRgbTex != null) Destroy(captureRgbTex);
        captureRgbTex = new Texture2D(exportWidth, exportHeight, TextureFormat.RGB24, false, false);
    }

    void EnsureGtMaskMaterial()
    {
        if (gtMaskMaterial != null) return;
        var shader = Shader.Find("Hidden/LiquidGroundTruthMask");
        if (shader != null)
            gtMaskMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        else
            Debug.LogWarning("[EvalCapture] Shader 'Hidden/LiquidGroundTruthMask' not found.");
    }

    void SaveBlackPng(string path)
    {
        var tex = new Texture2D(exportWidth, exportHeight, TextureFormat.RGBA32, false);
        var pix = new Color32[exportWidth * exportHeight];
        for (int i = 0; i < pix.Length; i++) pix[i] = new Color32(0, 0, 0, 255);
        tex.SetPixels32(pix);
        tex.Apply(false, false);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Destroy(tex);
    }

    void GetLightIntensities(out float dir, out float spot, out float area, out float point)
    {
        dir = 0f; spot = 0f; area = 0f; point = 0f;
        var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        foreach (var lt in lights)
        {
            if (lt == null || !lt.enabled) continue;
            switch (lt.type)
            {
                case LightType.Directional: dir   += lt.intensity; break;
                case LightType.Spot:        spot  += lt.intensity; break;
                case LightType.Rectangle:        area  += lt.intensity; break;
                case LightType.Point:       point += lt.intensity; break;
            }
        }
    }

    static int GetSubMeshCount(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer smr)
            return smr.sharedMesh != null ? Mathf.Max(1, smr.sharedMesh.subMeshCount) : 1;
        var mf = renderer.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return 1;
        return Mathf.Max(1, mf.sharedMesh.subMeshCount);
    }

    static string Fmt(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    static string EscCsv(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        if (s.Contains(",") || s.Contains("\""))
            return $"\"{s.Replace("\"", "\"\"")}\"";
        return s;
    }

    void OnDestroy()
    {
        if (captureRgbTex  != null) Destroy(captureRgbTex);
        if (gtMaskMaterial != null) Destroy(gtMaskMaterial);
        foreach (var t in checkPredMasks)
            if (t != null) Destroy(t);
    }
}
