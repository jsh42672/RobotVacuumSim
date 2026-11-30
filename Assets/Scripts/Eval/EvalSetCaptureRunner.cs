using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;

/// <summary>
/// 평가 세트 캡처 — RGB + GT PNG 저장 (모델 무관, 동기 캡처).
/// - 뷰포트 좌표 기반 액체 배치, Metaball·Flat 동일 위치/크기/회전
/// - RobotDownCameraController.RenderNow() 사용 → Opaque Texture 정상 캡처
/// - GT ReadPixels 후 FlipY → RGB 와 동일 top-origin 방향으로 저장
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

    [Header("Dataset")]
    [Tooltip("출력 폴더. 평가 세트 outputs/eval_set, 학습 세트는 다른 폴더 + seedStart 100 이상")]
    public string outputRoot = "outputs/eval_set";
    public int seedStart = 0;
    public int seedCount = 10;
    [Tooltip("false = Metaball 생략(Empty·Flat 만). 사실감 지표 세트 등")]
    public bool includeMetaball = true;
    [Tooltip("false = Flat 장면을 저장하지 않음(Empty·Metaball 만). 배치 보정과 조명 가시성 미리보기는 그대로 해 조명 분포를 맞춤. negMode 는 none 이어야 함")]
    public bool includeFlat = true;
    [Tooltip("true = Flat 액체를 물만 (콜라 제외)")]
    public bool flatWaterOnly = false;

    [Header("Furniture (시야·반사에 보이도록)")]
    public FurnitureManager furnitureManager;
    public int furnitureMin = 3;
    public int furnitureMax = 8;

    [Header("Exposure (밝기 다양성, 결정 1a)")]
    public float evMin = -2.0f;
    public float evMax = 0.5f;
    [Range(0f, 1f)] public float darkSceneProbability = 0.2f;
    public float darkSceneEv = -2.5f;

    [Header("Quality")]
    public RenderQualityPreset qualityPreset = RenderQualityPreset.Offline;

    [Header("Capture Settings")]
    [Tooltip("RGB PNG 를 sRGB 로 저장 (true, 11/24 a안). false = 예전 선형 값 저장")]
    public bool saveSrgbPng = true;
    public int exportWidth  = 512;
    public int exportHeight = 512;

    [Header("Fixed Conditions")]
    [Tooltip("캡처 시작 전 다른 컴포넌트(SetupPanelUI, LightingManager 등) 초기화 대기 시간")]
    public float initWaitSeconds = 0.5f;
    [Tooltip("모든 캡처에서 RobotHeadLight ON, 이 세기로 고정")]
    public float headLightIntensity = 0.4f;
    [Tooltip("Metaball _LiquidLightingOpacityMultiplier 고정값 (Flat 셰이더는 이 값을 쓰지 않으므로 1 = 동일 조건)")]
    public float metaballOpacityMult = 1.0f;

    [Header("M1 조명·카메라 모델 (룩뎁 → MainScene)")]
    [Tooltip("포즈마다 CaptureLightingModel.Draw 로 조명 표본(밝은 60% 1900~10000K / 어두운 40% 4000~6500K·주변 1/4~0·헤드라이트 강~매우 강)")]
    public bool useLightingModel = true;
    [Tooltip("자동 노출(올리는 건 +3 EV 까지) + 부분 자동 WB + 게인 노이즈. Empty 에서 정하고 같은 포즈의 Flat 에 그대로 사용")]
    public bool useCameraModel = true;
    [Tooltip("카메라 모델 V5(실시간 기본과 같음: HDR → 노출·ACES → 노이즈·블러 → sRGB 8bit, 어두운 단계 스팟 측광·노출 상한 +2·환경광 배율). 끄면 v4 경로")]
    public bool cameraModelV5 = true;
    [Tooltip("R2: 조명 표본이 어두운(dark) 포즈만 렌더(같은 시드·포즈, 밝은 포즈는 순서만 유지하고 건너뜀). 어두운 포즈는 로봇 라이트 켬(조도 센서 규칙)")]
    public bool darkOnly = false;
    int forcedHeadOn, skippedBright;
    [Tooltip("기준 노출 고정(오프셋 EV, 자동 노출 목표). 목표가 0 이면 첫 장면에서 잼")]
    public float fixedAcesEv = 0f, fixedMeterTarget = 0f;
    [Tooltip("조명·반사가 바뀐 뒤 버리는 예열 렌더 수 (같은 설정 = 픽셀 동일)")]
    public int warmupRenders = 2;
    [Tooltip("확인용: 포즈마다 밝은/어두운 장면을 번갈아 (5:5)")]
    public bool balanceBrightDark = false;
    [Tooltip("0 = 제한 없음. 이 포즈 수만큼 찍고 종료 (check 모드·추론 없이)")]
    public int maxPoses = 0;
    [Tooltip("시작 전 M1 확인(반사 프로브·ACES 밝기·결정성·헤드라이트 반응) → outputRoot/m1_checks.txt")]
    public bool runM1Checks = false;
    int posesDone;
    [Tooltip("조명 표본 적용 후 Empty·Flat 미리보기에서 GT 중 sRGB 평균차 > 6 인 비율이 이 값 미만이면 조명 다시 뽑기 (check_eval_set.py 와 같은 규칙)")]
    public float minPreviewVisibility = 0.25f;
    public int maxLightRedraws = 4;
    int curLightRedraws; float curPreviewVis = float.NaN, lastPreviewVis;
    public bool debugPreview = false; int previewCount;
    [Tooltip("디버그: 이 바닥·포즈만 찍음 (-1 = 전부)")]
    public int onlyFloorIdx = -1, onlyPoseIdx = -1;
    [Tooltip("디버그: Flat 캡처 뒤 '이름:속성=값,속성=값;이름:...' 마다 물 머티리얼을 바꿔 다시 렌더 → Flat/ablate_이름_rgb.png")]
    public string ablations = "";
    [Tooltip("디버그: 조명 종류 강제 0=분포 1=밝음 2=어두움 (balanceBrightDark 보다 우선)")]
    public int forceKind = 0;

    [Header("시연 캡처 (T2)")]
    [Tooltip("비우면 끔. 폴더를 주면 Empty·Flat 장면마다 로봇 카메라 실시간 추론을 돌려 대시보드 화면과 오버레이 이미지를 저장")]
    public string demoOut = "";
    public int demoInferences = 3;

    [Header("D1 데이터 생성 (DataGenBatch)")]
    [Tooltip("single = 기존(포즈당 액체 1종), eval_both = 스타일마다 물·콜라 둘 다(폴더 Flat_water 등), train_mix = 포즈마다 물/콜라 하나(콜라 비율 colaFraction)")]
    public string variantMode = "single";
    [Tooltip("잡동사니 장면: 포즈마다 잡동사니 1개(clutterKinds 중 하나)를 액체와 겹치지 않게 두고 Empty·액체 장면 모두에 남김. 물체 마스크는 Objects/")]
    public bool trainClutter;
    [Tooltip("trainClutter 종류(쉼표 구분, Resources/Clutter 의 Kind)")]
    public string clutterKinds = "food_apple_01,dirty_football,food_pears_asian_01,fishermans_hat,gamepad,can_rusted";
    ClutterObject[] trainingClutterPrefabs;
    ClutterObject currentClutter;
    [Range(0f, 1f)] public float colaFraction = 0.3f;
    [Tooltip("이어하기: 출력 폴더 유지, 파일이 다 있는 포즈는 건너뜀, CSV 이어쓰기")]
    public bool resume = false;
    [Tooltip("RGB 렌더 해상도(0 = exportWidth). 1024 → exportWidth(512) 로 박스 축소")]
    public int renderResolution = 0;
    [Tooltip("0 = 제한 없음. 이번 실행에서 이 장 수만큼 찍고 종료")]
    public int maxImages = 0;
    public string jobName = "";
    [Tooltip("진행률·예상 종료 계산용 전체 장 수")]
    public int expectedImages = 0;
    public string progressLogPath = "";
    [Header("N1 헷갈리는 물체·거리 (v3)")]
    [Tooltip("none = 없음, mix = 포즈의 negFraction 에서 Empty(물체 없음)·Flat(액체+물체)·Neg(물체만) 3장, eval = 포즈마다 Empty·Flat·NegFlat(액체+물체)·Neg(물체만) 4장(종류는 시드로 정함). 액체+물체는 화면에서 겹치지 않게, Neg 는 웅덩이와 무관하게 따로 배치")]
    public string negMode = "none";
    [Range(0f, 1f)] public float negFraction = 0.25f;
    public int negMin = 1, negMax = 3;
    [Tooltip("평가용 물체 변형(크기·색·구김을 학습이 쓰지 않는 구간에서)")]
    public bool negEvalVariant = false;
    [Tooltip("eval 모드: 0 이상이면 시드와 상관없이 이 종류만(미리보기용)")]
    public int negOnlyKind = -1;
    [Tooltip("eval 모드: 물체 종류 하나에 쓰는 시드 수")]
    public int negSeedsPerKind = 5;
    public float negDistMin = 0.15f, negDistMax = 1.5f;
    [Tooltip("웅덩이 중심과 카메라의 최소 수평 거리(m), 화면 세로 범위 하한")]
    public float liquidDistMin = 0.3f, liquidVyMin = 0.25f;
    readonly List<HardNegativeObject> curNegs = new List<HardNegativeObject>();
    readonly List<float> curNegDist = new List<float>();
    HardNegativeObject[] negPrefabs;
    int negFailed, floorIdxForNeg;
    bool negShown;

    public bool IsDone { get; private set; }
    public bool Faulted { get; private set; }
    public int ImagesThisRun => imagesThisRun;
    int imagesThisRun, preexistingImages;
    float runStartTime;
    string curLiquidType = "";

    // ── 내부 상수 ──────────────────────────────────────────────────────────────
    // 바닥 키는 실제 floorMaterials[] 머티리얼 이름에서 결정 (FloorKeyFromMaterial)
    const int FloorCount = 4;
    const int PoseCount  = 5;

    // 포즈 변형: 전후(로봇 forward) ±10cm, 회전 ±5°, 좌우(로봇 right) ±3cm 이내 (현재 0)
    static readonly float[] PoseDeltaFwd  = {  0f,  0.10f, -0.10f,  0f,   0f   };
    static readonly float[] PoseDeltaSide = {  0f,  0f,     0f,     0f,   0f   };
    static readonly float[] PoseDeltaYaw  = {  0f,  0f,     0f,    +5f,  -5f   };
    const float MaxSideOffset = 0.03f;

    // 액체 배치 화면 영역 (헤드라이트가 닿는 영역). viewport 좌표, y 는 아래에서부터
    const float LiquidVxMin = 0.35f, LiquidVxMax = 0.65f;
    const float LiquidVyMax = 0.55f;
    // 카메라(수평 거리) ↔ 액체 거리 범위 (m). 실사처럼 중간 거리
    const float LiquidDistMax = 1.5f;
    const int   LiquidPointSamples = 80;
    // 가구: 시야 안 배치 거리(액체보다 뒤), 로봇과 최소 거리, 시야 가림 판정
    const float FurnViewDistMin = 1.8f, FurnViewDistMax = 4.5f;
    const float FurnMinRobotDist = 2.0f, FurnMinSpacing = 0.9f, FurnWallMargin = 0.6f;
    const float BlockNearDist = 0.6f, BlockMaxFraction = 0.25f;
    const int   FurnitureRedraws = 5;

    // 크기 정규화: 목표 GT 면적(화면 비율) ±30%, 측정하며 최대 3회 스케일 보정
    const float TargetRatioMin = 0.02f, TargetRatioMax = 0.10f;
    const float TargetTolerance = 0.30f;
    const int   MaxScaleCorrections = 3;
    const int   MaxPlacementAttempts = 6;
    const float MinLiquidScale = 0.3f, MaxLiquidScale = 10f;
    const float DefaultLiquidScale = 3.0f;

    string OutRoot  => outputRoot;
    string CheckDir => outputRoot + "/check";
    string CsvPath  => outputRoot + "/metadata.csv";

    const string CsvHeader =
        "style,floor_idx,floor_key,floor_name,seed,pose,has_liquid," +
        "gt_ratio,gt_cx,gt_cy," +
        "light_dir,light_spot,light_area,light_point," +
        "head_on,head_intensity,ambient_intensity,floor_mat,metaball_opacity_mult,gt_center_err_px," +
        "robot_x,robot_y,robot_z,robot_yaw," +
        "liquid_x,liquid_y,liquid_z,liquid_scale," +
        "target_ratio,scale_iters,place_attempts,size_ok,gt_edge," +
        "exposure_ev,exposure_base,dark_scene,furniture_n,furniture_redraws,cam_height,cam_pitch,quality," +
        "skipped,rgb_path,gt_path,light_kelvin,light_ambient,head_level,awb_strength,ae_ev,wb_r,wb_g,wb_b,noise_sigma,light_redraws,preview_visibility,liquid_type,neg_n,neg_kinds,neg_dists,neg_seeds,neg_detail,neg_eval,liquid_dist";

    // GT 셰이더 프로퍼티 ID
    static readonly int s_GTUseMaskId       = Shader.PropertyToID("_GTUseMask");
    static readonly int s_GTMaskTexId       = Shader.PropertyToID("_GTMaskTex");
    static readonly int s_MaskTexId         = Shader.PropertyToID("_MaskTex");
    // Metaball 가시성 보정 (Metaball_CheapWater.mat 에서 _VisibilityBoost=0 으로 저장)
    static readonly int s_VisibilityBoostId = Shader.PropertyToID("_VisibilityBoost");
    static readonly int s_FresnelMinId      = Shader.PropertyToID("_FresnelMin");
    static readonly int s_FresnelMaxId      = Shader.PropertyToID("_FresnelMax");
    static readonly int s_BodyAlphaId       = Shader.PropertyToID("_BodyAlpha");
    static readonly int s_OpacityMultId     = Shader.PropertyToID("_LiquidLightingOpacityMultiplier");

    // ── 런타임 상태 ────────────────────────────────────────────────────────────
    Texture2D captureRgbTex;
    Material  gtMaskMaterial;
    int       totalCaptured;
    bool      running;
    RobotDownCameraController robotCameraCtrl;

    // 고정 조명 스냅샷 (초기화 대기 후 1회 저장, 매 캡처 직전 재적용)
    struct LightSnapshot
    {
        public Light light;
        public bool  goActive, enabled, useColorTemperature;
        public float intensity, colorTemperature;
        public Color color;
    }
    readonly List<LightSnapshot> lightSnapshots = new List<LightSnapshot>();
    Light headLight;
    AmbientMode ambientModeSnap;
    Color ambientLightSnap;
    float ambientIntensitySnap, reflectionIntensitySnap;

    // 현재 (floor, seed) 의 고정 바닥 상태 (머티리얼 + smoothness property block)
    Material floorMatFixed;
    MaterialPropertyBlock floorMpbFixed;
    string[] floorKeys;

    // 크기 보정 결과
    struct CalibResult { public float scale, ratio; public int iters; public bool edge, ok; }
    struct SizeInfo    { public float target; public int iters, attempts; public bool ok; }
    CalibResult lastCalib;
    float curEv; bool curDark; int curFurnN, curFurnRedraws;
    CaptureLightingModel.Sample curLight;
    float curAe, curSigma = 0f, meterTarget = -1f; Color curGains = Color.white; int curNoiseSeed;
    Material waterMaterial;
    readonly HashSet<Collider> furnitureColliders = new HashSet<Collider>();
    SizeInfo    curSize;
    // 스타일별 "GT 비율 / scale²" 추정치 (첫 스케일 추정용, 이전 포즈 결과로 갱신)
    float areaPerScale2Metaball = float.NaN, areaPerScale2Flat = float.NaN;

    readonly List<string>    checkRgbPaths  = new List<string>();
    readonly List<string>    checkGtPaths   = new List<string>();
    readonly List<float>     checkGtRatios  = new List<float>();
    readonly List<Texture2D> checkPredMasks = new List<Texture2D>();

    // ──────────────────────────────────────────────────────────────────────────

    void OnEnable() { Application.logMessageReceived += OnLog; }
    void OnDisable() { Application.logMessageReceived -= OnLog; }
    void OnLog(string msg, string stack, LogType type)
    {
        if (running && type == LogType.Exception) { Faulted = true; Debug.LogWarning("[EvalCapture] 예외 감지 → 실패 표시 (DataGenBatch 가 이어하기로 재시작)"); }
    }

    void Start()
    {
        CameraModelSettings.Current = cameraModelV5 ? CameraModelSettings.Version.V5 : CameraModelSettings.Version.V4;
        if (robotCamera != null)
            robotCameraCtrl = robotCamera.GetComponent<RobotDownCameraController>();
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
        if (resume)
        {
            Directory.CreateDirectory(OutRoot);
            if (!File.Exists(CsvPath)) File.WriteAllText(CsvPath, CsvHeader + Environment.NewLine);
            preexistingImages = Directory.Exists(OutRoot) ? Directory.GetFiles(OutRoot, "*_rgb.png", SearchOption.AllDirectories).Length : 0;
        }
        else
        {
            EnsureDirectories();
            // 매 실행마다 CSV 초기화
            File.WriteAllText(CsvPath, CsvHeader + Environment.NewLine);
        }
        runStartTime = Time.realtimeSinceStartup;
        var skipSet = new HashSet<string>();
        string skipPath = Path.Combine(OutRoot, "gen_skip.txt");
        if (File.Exists(skipPath)) foreach (var l in File.ReadAllLines(skipPath)) if (l.Trim().Length > 0) skipSet.Add(l.Trim());

        // 다른 컴포넌트 Start()(SetupPanelUI 바닥/방 크기 적용, LightingManager 조명 적용) 완료 대기.
        // 대기 없이 시작하면 첫 포즈가 이전 바닥 머티리얼로 캡처됨.
        yield return null;
        yield return null;
        yield return new WaitForSeconds(initWaitSeconds);

        if (!ResolveFloorKeys()) { running = false; yield break; }
        if ((flatWaterOnly || variantMode != "single") && liquidManager != null) { liquidManager.allowWater = true; liquidManager.allowCola = false; }
        SnapshotLighting();
        if (robotCameraCtrl != null) robotCameraCtrl.ApplyQualityPreset(qualityPreset);
        if (furnitureManager == null) furnitureManager = FindAnyObjectByType<FurnitureManager>();

        for (int floorIdx = 0; floorIdx < FloorCount && running; floorIdx++)
        {
            if (onlyFloorIdx >= 0 && floorIdx != onlyFloorIdx) continue;
            for (int seed = seedStart; seed < seedStart + seedCount && running; seed++)
            {
                // seed 기반 Random 초기화 → 로봇 초기 포즈
                UnityEngine.Random.InitState(seed * 1000 + floorIdx * 100);
                Vector3 seedPos; Quaternion seedRot;
                if (!TryGetSeedPose(out seedPos, out seedRot)) continue;

                // 바닥: (floor, seed) 당 1회 적용 후 머티리얼 + smoothness 고정
                // (ApplyMaterialIndex 는 호출마다 smoothness 를 새로 랜덤 → 매 캡처 호출 금지)
                floorManager.ApplyMaterialIndex(floorIdx);
                floorMatFixed = floorManager.floorRenderer.sharedMaterial;
                floorMpbFixed = new MaterialPropertyBlock();
                floorManager.floorRenderer.GetPropertyBlock(floorMpbFixed);

                string floorKey  = floorKeys[floorIdx];
                string floorName = floorManager.ResolveFloorLabel(floorIdx);

                // 가구 3~8개: 절반은 시야 안(액체보다 뒤), 나머지는 방 안 무작위. 시야를 가리면 다시 뽑기
                ClearLiquid();
                PlaceFurniture(seed, floorIdx, seedPos, seedRot);
                yield return null;

                if (runM1Checks) { runM1Checks = false; yield return M1Checks(seedPos, seedRot); }
                for (int poseIdx = 0; poseIdx < PoseCount && running; poseIdx++)
                {
                    if (onlyPoseIdx >= 0 && poseIdx != onlyPoseIdx) continue;
                    ClearTrainingClutter();
                    string baseName  = floorKey + "_s" + seed.ToString("D2") + "_p" + poseIdx;
                    int poseSeedV = seed * 1000 + floorIdx * 100 + 10 + poseIdx;
                    var variants = PoseVariants(poseSeedV);
                    if (trainClutter) SetLiquidType(variants[0]);
                    if (skipSet.Contains(baseName)) { Debug.LogWarning("[EvalCapture] 건너뜀(이전 실패 2회): " + baseName); continue; }
                    if (resume && PoseFilesExist(baseName, variants, IsNegPose(poseSeedV))) { posesDone++; continue; }
                    File.WriteAllText(Path.Combine(OutRoot, "gen_current.txt"), baseName);
                    ClearNegatives();
                    floorIdxForNeg = floorIdx;
                    Vector3 posePos = ApplyPoseOffset(seedPos, seedRot, poseIdx);
                    Quaternion poseRot = Quaternion.Euler(
                        seedRot.eulerAngles.x,
                        seedRot.eulerAngles.y + PoseDeltaYaw[poseIdx],
                        seedRot.eulerAngles.z);
                    SetRobotPose(posePos, poseRot);

                    // 목표 GT 면적: (floor, seed, pose) 마다 seed 로 결정 (화면의 5~20%)
                    int poseSeed = seed * 1000 + floorIdx * 100 + 10 + poseIdx;
                    UnityEngine.Random.InitState(poseSeed);
                    float targetRatio = UnityEngine.Random.Range(TargetRatioMin, TargetRatioMax);

                    // 노출: 포즈마다 seed 로 (Empty·Metaball·Flat 공통). 20% 어두운 장면(헤드라이트만 두드러짐)
                    UnityEngine.Random.InitState(poseSeed * 7 + 3);
                    if (useLightingModel)
                    {
                        // M1: 조명 표본(색온도·주변 밝기·헤드라이트). 노출은 카메라 모델(자동 노출)이 정함
                        curLight = CaptureLightingModel.Draw(new System.Random(unchecked(poseSeed * 73856093) ^ 19349663), forceKind > 0 ? forceKind : (balanceBrightDark ? (posesDone % 2 == 0 ? 1 : 2) : 0));
                        curDark = curLight.dark; curEv = 0f;
                        curNoiseSeed = poseSeed * 13 + 5;   // Empty·Flat 같은 노이즈
                    }
                    else
                    {
                        curDark = UnityEngine.Random.value < darkSceneProbability;
                        curEv = curDark ? darkSceneEv + UnityEngine.Random.Range(-0.2f, 0.2f)
                                        : UnityEngine.Random.Range(evMin, evMax);
                    }
                    if (darkOnly && useLightingModel)
                    {
                        if (!curLight.dark) { skippedBright++; posesDone++; continue; }   // 밝은 포즈: 순서(posesDone)만 유지
                        ForceHeadOnDark();
                    }

                    // 액체 배치: 포즈마다 화면 좌표(헤드라이트 영역)로 선택 → 현재 포즈 카메라로 바닥 교차.
                    // Metaball·Flat 은 같은 화면 점 / 회전·형상(liquidRandState) 공유, 스케일은 각자 목표 면적에 맞춤.
                    // GT 가 화면 가장자리에 닿거나 면적 보정 실패 시 위치를 다시 고른다.
                    Vector3 liquidWorldPos = Vector3.zero;
                    UnityEngine.Random.State liquidRandState = default;
                    CalibResult mbCal = default, flatCal = default;
                    int placeAttempts = 0;
                    for (int attempt = 0; attempt < MaxPlacementAttempts && running; attempt++)
                    {
                        placeAttempts = attempt + 1;
                        UnityEngine.Random.InitState(poseSeed * 31 + 7919 * attempt + 1);
                        // 화면 영역 + 거리 0.5~1.5m + 가구에 가리지 않음 조건을 만족하는 점을 표본 추출
                        bool pointOk = false;
                        for (int k = 0; k < LiquidPointSamples && !pointOk; k++)
                        {
                            float vx = UnityEngine.Random.Range(LiquidVxMin, LiquidVxMax);
                            float vy = UnityEngine.Random.Range(liquidVyMin, LiquidVyMax);
                            liquidWorldPos = ViewportToFloor(vx, vy);
                            pointOk = LiquidPointValid(liquidWorldPos);
                        }
                        liquidRandState = UnityEngine.Random.state;
                        if (!pointOk) continue;

                        if (includeMetaball)
                        {
                            yield return CalibrateScale(LiquidManager.LiquidStyle.Metaball,
                                liquidWorldPos, liquidRandState, targetRatio, posePos, poseRot);
                            mbCal = lastCalib;
                        }
                        else mbCal = new CalibResult { ok = true };
                        // 마지막 시도는 Metaball 이 실패해도 Flat 을 같은 위치로 보정
                        // (그렇지 않으면 Flat 이 scale 0 → 빈 GT 로 캡처됨)
                        if (!mbCal.ok && attempt < MaxPlacementAttempts - 1) continue;

                        yield return CalibrateScale(LiquidManager.LiquidStyle.Flat,
                            liquidWorldPos, liquidRandState, targetRatio, posePos, poseRot);
                        flatCal = lastCalib;
                        if (flatCal.ok) break;
                    }
                    if (!running) yield break;
                    if (!mbCal.ok || !flatCal.ok)
                        Debug.LogWarning("[EvalCapture] 크기/가장자리 보정 실패: floor=" + floorIdx + " seed=" + seed +
                                         " pose=" + poseIdx + " target=" + targetRatio.ToString("F3") +
                                         " mb=" + mbCal.ratio.ToString("F3") + (mbCal.edge ? "(edge)" : "") +
                                         " flat=" + flatCal.ratio.ToString("F3") + (flatCal.edge ? "(edge)" : ""));

                    // N1: 헷갈리는 물체 배치. 액체 GT 와 화면에서 겹치지 않게(물체가 액체를 가리거나 덮지 않도록)
                    bool negPose = IsNegPose(poseSeed);
                    if (negPose)
                    {
                        UnityEngine.Random.state = liquidRandState;
                        PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Flat, flatCal.scale);
                        yield return null;
                        SetRobotPose(posePos, poseRot);
                        bool[] liquidMask = MaskFrom(CaptureGtSync(true));
                        ClearLiquid();
                        yield return null;
                        SetRobotPose(posePos, poseRot);
                        PlaceNegatives(poseSeed, seed, liquidMask);
                        ShowNegatives(false);
                        if (curNegs.Count == 0) { negFailed++; Debug.LogWarning("[EvalCapture] 물체 배치 실패 " + baseName + " (누적 " + negFailed + ")"); }
                    }

                    // M1: 조명 가시성 미리보기 → 안 보이면 같은 종류(밝음/어두움)로 조명만 다시 뽑기
                    curLightRedraws = 0; curPreviewVis = float.NaN;
                    if (useLightingModel && useCameraModel && minPreviewVisibility > 0f)
                    {
                        int kind = curLight.dark ? 2 : 1;
                        for (int lr = 0; lr <= maxLightRedraws && running; lr++)
                        {
                            yield return PreviewVisibility(liquidWorldPos, liquidRandState, flatCal.scale);
                            curPreviewVis = lastPreviewVis;
                            if (lastPreviewVis >= minPreviewVisibility || lr == maxLightRedraws) break;
                            curLight = CaptureLightingModel.Draw(new System.Random(unchecked(poseSeed * 73856093 + 7919 * (lr + 1)) ^ 19349663), kind);
                            curDark = curLight.dark;
                            if (darkOnly) ForceHeadOnDark();
                            curLightRedraws = lr + 1;
                        }
                    }

                    // 순서: Empty → Metaball → Flat
                    // (check 모드에서 어느 지점에서 끊겨도 모든 액체 샘플에 같은 자세의 빈 장면이 존재)

                    // ── Empty ─────────────────────────────────────────────
                    ClearLiquid();
                    yield return null;
                    if (trainClutter)
                    {
                        if (!flatCal.ok) continue;
                        UnityEngine.Random.state = liquidRandState;
                        PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Flat, flatCal.scale);
                        yield return null;
                        SetRobotPose(posePos, poseRot);
                        var clutterLiquidMask = MaskFrom(CaptureGtSync(true));
                        ClearLiquid();
                        if (clutterLiquidMask == null || !PlaceTrainingClutter(poseSeed, clutterLiquidMask, baseName))
                        {
                            Debug.LogWarning("[EvalCapture] 잡동사니 배치 실패 " + baseName);
                            continue;
                        }
                        yield return null;
                    }
                    curSize = new SizeInfo { target = targetRatio, iters = 0, attempts = placeAttempts, ok = mbCal.ok && flatCal.ok };
                    yield return CaptureAndRecord(
                        "Empty", floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, float.NaN, hasLiquid: false,
                        baseName + "_empty_rgb.png", baseName + "_empty_gt.png");

                    // ── Metaball ──────────────────────────────────────────
                    foreach (var vt in variants)
                    {
                    SetLiquidType(vt);
                    if (!running) yield break;
                    if (includeMetaball) {
                    ClearLiquid();
                    yield return null;
                    UnityEngine.Random.state = liquidRandState;
                    PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Metaball, mbCal.scale);
                    BoostMetaballVisibility();
                    yield return WaitForLiquidMesh(30);
                    curSize = new SizeInfo { target = targetRatio, iters = mbCal.iters, attempts = placeAttempts, ok = mbCal.ok };
                    yield return CaptureAndRecord(
                        StyleDir("Metaball", vt), floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, mbCal.scale, hasLiquid: true,
                        baseName + "_rgb.png", baseName + "_gt.png");
                    }

                    // ── Flat ──────────────────────────────────────────────
                    if (!running) yield break;
                    if (!includeFlat) continue;
                    ClearLiquid();
                    yield return null;
                    UnityEngine.Random.state = liquidRandState;
                    PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Flat, flatCal.scale);
                    if (negPose && negMode == "mix") ShowNegatives(true);
                    yield return null;
                    curSize = new SizeInfo { target = targetRatio, iters = flatCal.iters, attempts = placeAttempts, ok = flatCal.ok };
                    yield return CaptureAndRecord(
                        StyleDir("Flat", vt), floorIdx, floorKey, floorName,
                        seed, poseIdx, posePos, poseRot,
                        liquidWorldPos, flatCal.scale, hasLiquid: true,
                        baseName + "_rgb.png", baseName + "_gt.png");
                    if (!running) yield break;
                    if (negMode == "eval" && curNegs.Count > 0)
                    {
                        // 액체 + 물체 (노출은 Empty 에서 정한 값 그대로)
                        ShowNegatives(true);
                        yield return null;
                        yield return CaptureAndRecord(StyleDir("NegFlat", vt), floorIdx, floorKey, floorName, seed, poseIdx, posePos, poseRot,
                            liquidWorldPos, flatCal.scale, hasLiquid: true, baseName + "_rgb.png", baseName + "_gt.png");
                        SaveNegMask(Path.Combine(OutRoot, StyleDir("NegFlat", vt), baseName + "_neg.png"));
                        if (!running) yield break;
                    }
                    if (negPose)
                    {
                        // 물체만: 웅덩이와 무관하게 새로 배치(가까운 거리까지 고르게)
                        ClearLiquid(); ClearNegatives();
                        yield return null;
                        SetRobotPose(posePos, poseRot);
                        PlaceNegatives(poseSeed, seed, null);
                        if (curNegs.Count > 0)
                        {
                            ShowNegatives(true);
                            yield return null;
                            yield return CaptureAndRecord("Neg", floorIdx, floorKey, floorName, seed, poseIdx, posePos, poseRot,
                                liquidWorldPos, float.NaN, hasLiquid: false, baseName + "_rgb.png", baseName + "_gt.png");
                            SaveNegMask(Path.Combine(OutRoot, "Neg", baseName + "_neg.png"));
                        }
                        else { negFailed++; Debug.LogWarning("[EvalCapture] 물체만 배치 실패 " + baseName + " (누적 " + negFailed + ")"); }
                        ClearNegatives();
                        if (!running) yield break;
                    }
                    }
                    SetLiquidType("");
                    ClearNegatives();
                    if (!string.IsNullOrEmpty(ablations)) RunAblations(baseName);
                    posesDone++;
                    if (maxPoses > 0 && posesDone >= maxPoses)
                    {
                        Debug.Log("[EvalCapture] maxPoses " + maxPoses + " 도달 → 종료 (총 " + totalCaptured + "장)");
                        if (useLightingModel) { CaptureLightingModel.Restore(); CaptureExposure.AcesEvOffset = 0f; CaptureExposure.Set(0f); }
                        running = false; IsDone = true; yield break;
                    }
                }
                ClearLiquid();
            }
        }

        if (running)
        {
            Debug.Log("[EvalCapture] 완료: 총 " + totalCaptured + "장 캡처");
            if (darkOnly) File.AppendAllText(Path.Combine(OutRoot, "darkonly_info.txt"), System.DateTime.Now.ToString("s") + " 건너뛴 밝은 포즈 " + skippedBright + ", 라이트를 켬으로 바꾼 어두운 표본 " + forcedHeadOn + ", 카메라 모델 " + (cameraModelV5 ? "V5" : "V4") + System.Environment.NewLine);
            IsDone = true;
            if (useLightingModel) { CaptureLightingModel.Restore(); CaptureExposure.AcesEvOffset = 0f; CaptureExposure.Set(0f); }
            running = false;
        }
    }

    // 1 조건 동기 캡처 + 검증 + CSV 기록
    IEnumerator CaptureAndRecord(
        string styleName, int floorIdx, string floorKey, string floorName,
        int seed, int poseIdx,
        Vector3 posePos, Quaternion poseRot,
        Vector3 liquidWorldPos, float liquidScale,
        bool hasLiquid,
        string rgbFilename, string gtFilename)
    {
        string styleDir = Path.Combine(OutRoot, styleName);
        Directory.CreateDirectory(styleDir);

        string rgbPath = Path.Combine(styleDir, rgbFilename);
        string gtPath  = Path.Combine(styleDir, gtFilename);

        // ── 캡처 직전 조건 재적용 (이후 RGB·GT 렌더까지 동기 → 프레임 사이 변경 없음) ──
        // 대기 프레임 동안 로봇 이동·바닥 변경·LightingManager 의 조명/액체 property 갱신이 일어날 수 있음
        SetRobotPose(posePos, poseRot);
        EnforceFloor();
        ApplyFixedLighting();
        if (useLightingModel)
        {
            if (waterMaterial == null) waterMaterial = FindWaterMaterial();
            CaptureLightingModel.Apply(curLight, headLight, robotCamera, waterMaterial);
            ApplyV5Ambient();
            CaptureLightingModel.RenderReflection(robotCamera);
        }
        if (useCameraModel && useLightingModel)
        {
            if (styleName == "Empty" || meterTarget < 0f) ComputeCameraModel();   // 같은 포즈의 액체 샘플은 Empty 의 노출·WB 그대로
            CaptureExposure.SetWhiteBalanceGains(curGains);
            CaptureExposure.Set(curAe);
            curEv = curAe;
        }
        else CaptureExposure.Set(curEv);
        WarmupRenders();
        float mbOpacity = hasLiquid && styleName.StartsWith("Metaball") ? ApplyMetaballOpacity() : float.NaN;

        // ── 동기 RGB 캡처 (RenderNow → Opaque Texture 정상 작동) ──────────
        CaptureRgbSync(rgbPath);

        // ── 동기 GT 캡처 (FlipY 적용 → top-origin 방향) ──────────────────
        float gtRatio = 0f; int gtCx = -1, gtCy = -1;
        bool  skipped = false, gtEdge = false;
        Texture2D gtTex = CaptureGtSync(hasLiquid);
        if (gtTex != null)
        {
            ComputeGtStats(gtTex, out gtRatio, out gtCx, out gtCy);
            gtEdge = GtTouchesEdge(gtTex);
            File.WriteAllBytes(gtPath, gtTex.EncodeToPNG());
            Destroy(gtTex);
        }
        else
        {
            SaveBlackPng(gtPath);
        }

        // ── skipped: 액체 샘플인데 GT 가 비었을 때만 ─────────────────────────
        if (hasLiquid && gtRatio <= 0f) skipped = true;

        // ── 참고값: 액체 배치점(화면) ↔ GT 중심 거리 (판정에 사용하지 않음) ──
        // 액체 형상이 배치점 기준 비대칭이므로 거리가 커도 GT 자체는 정상일 수 있음
        float gtCenterErr = float.NaN;
        if (hasLiquid && gtRatio > 0f && gtCx >= 0 && gtCy >= 0)
        {
            Vector3 vp = robotCamera.WorldToViewportPoint(liquidWorldPos);
            if (vp.z > 0f)
            {
                float sx      = vp.x * exportWidth;
                float sy_top  = (1f - vp.y) * exportHeight; // viewport y=0 at bottom → top-origin
                gtCenterErr   = Mathf.Sqrt((gtCx - sx) * (gtCx - sx) + (gtCy - sy_top) * (gtCy - sy_top));
            }
        }

        // ── 조명 세기 ─────────────────────────────────────────────────────
        GetLightIntensities(out float lDir, out float lSpot, out float lArea, out float lPoint);
        bool  headOn  = headLight != null && headLight.isActiveAndEnabled;
        float headI   = headLight != null ? headLight.intensity : 0f;
        string floorMat = floorManager.floorRenderer.sharedMaterial != null
            ? floorManager.floorRenderer.sharedMaterial.name : "";

        // ── CSV ───────────────────────────────────────────────────────────
        AppendCsvRow(styleName, floorIdx, floorKey, floorName, seed, poseIdx, hasLiquid,
                     gtRatio, gtCx, gtCy, lDir, lSpot, lArea, lPoint,
                     headOn, headI, RenderSettings.ambientIntensity, floorMat, mbOpacity,
                     gtCenterErr,
                     posePos, poseRot.eulerAngles.y, liquidWorldPos, liquidScale,
                     curSize, gtEdge,
                     curEv, curDark, curFurnN, curFurnRedraws,
                     robotCamera != null ? robotCamera.transform.position.y - posePos.y + 0.03f : 0f,
                     robotCamera != null ? robotCamera.transform.localEulerAngles.x : 0f,
                     qualityPreset.ToString(),
                     skipped,
                     rgbPath, gtPath);
        if (!string.IsNullOrEmpty(demoOut) && (!hasLiquid || styleName.StartsWith("Flat")))
            yield return DemoCapture(styleName + "_" + Path.GetFileNameWithoutExtension(rgbFilename).Replace("_rgb", ""), posePos, poseRot);
        totalCaptured++;
        imagesThisRun++;
        if (!string.IsNullOrEmpty(progressLogPath) && imagesThisRun % 100 == 0) WriteProgress();
        if (maxImages > 0 && imagesThisRun >= maxImages)
        {
            Debug.Log("[EvalCapture] maxImages " + maxImages + " 도달 → 종료");
            if (!string.IsNullOrEmpty(progressLogPath)) WriteProgress();
            if (useLightingModel) { CaptureLightingModel.Restore(); CaptureExposure.AcesEvOffset = 0f; CaptureExposure.Set(0f); }
            running = false; IsDone = true;
            yield break;
        }

        // ── check 버퍼 ───────────────────────────────────────────────────
        if (checkFrameLimit > 0 && checkRgbPaths.Count < checkFrameLimit)
        {
            checkRgbPaths.Add(rgbPath);
            checkGtPaths.Add(gtPath);
            checkGtRatios.Add(gtRatio);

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

    // ── 시연 캡처: 로봇 카메라 → 디텍터(실시간 경로, 실제 설정) → 대시보드 로봇 카메라 화면 + 마스크 오버레이 ──
    void DemoReapply(Vector3 pos, Quaternion rot)
    {
        SetRobotPose(pos, rot);
        EnforceFloor();
        ApplyFixedLighting();
        if (useLightingModel) CaptureLightingModel.Apply(curLight, headLight, robotCamera, waterMaterial);
        if (useLightingModel && useCameraModel) CaptureExposure.SetWhiteBalanceGains(curGains);
        CaptureExposure.Set(curEv);
    }

    IEnumerator DemoCapture(string label, Vector3 pos, Quaternion rot)
    {
        if (detector == null || robotCameraCtrl == null) yield break;
        Directory.CreateDirectory(demoOut);
        var dash = FindAnyObjectByType<SimulationDashboard>();
        if (dash != null) { dash.GoToSimulationPage(); dash.SetRobotView(); dash.SelectMaskOverlay(); }
        robotCameraCtrl.ApplyDisplayTextureResolution(CaptureRes);
        bool wasCont = detector.runContinuously;
        detector.ClearExternalSourceTexture();
        detector.runContinuously = false;
        detector.SetInferenceEnabled(true);
        for (int k = 0; k < Mathf.Max(1, demoInferences); k++)
        {
            int before = detector.SuccessfulInferenceCount, failBefore = detector.FailedInferenceCount;
            DemoReapply(pos, rot);
            detector.RunInference();   // 같은 프레임에 RenderNow → 전처리
            float deadline = Time.realtimeSinceStartup + 10f;
            while (detector.SuccessfulInferenceCount <= before && detector.FailedInferenceCount <= failBefore && Time.realtimeSinceStartup < deadline)
            { SetRobotPose(pos, rot); yield return null; }
            if (detector.SuccessfulInferenceCount <= before) Debug.LogWarning("[Demo] 추론 실패/시간 초과: " + label);
        }
        yield return null;   // 대시보드가 새 결과를 읽을 프레임
        DemoReapply(pos, rot);
        robotCameraCtrl.RenderNow();
        yield return new WaitForEndOfFrame();
        var screen = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(demoOut, label + "_screen.png"), screen.EncodeToPNG());
        Destroy(screen);

        // 로봇 카메라 원본(sRGB)과 예측 마스크 오버레이
        ReadRtToCapture();
        EncodeLinearToSrgbInPlace(captureRgbTex);
        File.WriteAllBytes(Path.Combine(demoOut, label + "_robot.png"), captureRgbTex.EncodeToPNG());
        var mask = detector.LatestResultMaskSnapshot;
        if (mask != null)
        {
            var px = captureRgbTex.GetPixels32(); var mp = mask.GetPixels32();
            int W = captureRgbTex.width, H = captureRgbTex.height;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var m = mp[Mathf.Min(mask.height - 1, y * mask.height / H) * mask.width + Mathf.Min(mask.width - 1, x * mask.width / W)];
                    if (m.a == 0) continue;
                    float a = m.a / 255f; int i = y * W + x; var c = px[i];
                    px[i] = new Color32((byte)(c.r * (1f - a) + m.r * a), (byte)(c.g * (1f - a) + m.g * a), (byte)(c.b * (1f - a) + m.b * a), 255);
                }
            captureRgbTex.SetPixels32(px); captureRgbTex.Apply(false, false);
            File.WriteAllBytes(Path.Combine(demoOut, label + "_overlay.png"), captureRgbTex.EncodeToPNG());
        }

        // 화면의 오버레이가 예측(디텍터 마스크)인지 확인해 기록
        string shown = "none";
        foreach (var img in FindObjectsByType<UnityEngine.UI.RawImage>(FindObjectsSortMode.None))
            if (img.name == "MaskOverlay" && img.isActiveAndEnabled && img.texture != null)
                shown = detector.LatestResult != null && img.texture == detector.LatestResult.maskTexture ? "prediction" : "other:" + img.texture.name;
        var r = detector.LatestResult;
        var met = r != null ? r.metrics : null;
        var ci = CultureInfo.InvariantCulture;
        string log = Path.Combine(demoOut, "demo_log.csv");
        if (!File.Exists(log)) File.WriteAllText(log, "label,model,threshold,dark,kelvin,ambient,head_level,ae_ev,detected,confidence,iou,gt_ratio,pred_ratio,infer_ms,overlay_texture" + Environment.NewLine);
        File.AppendAllText(log, string.Join(",", label, detector.config.modelAsset.name, detector.config.probabilityThreshold.ToString("F2", ci),
            curLight.dark.ToString(), curLight.kelvin.ToString("F0", ci), curLight.ambient.ToString("F4", ci), (curLight.headOn ? curLight.headLevel : 0f).ToString("F3", ci), curEv.ToString("F2", ci),
            (r != null && r.isDetected).ToString(), (r != null ? r.confidence : 0f).ToString("F3", ci),
            (met != null ? met.meanIou : -1f).ToString("F3", ci), (met != null ? met.groundTruthLiquidPixelRatio : -1f).ToString("F4", ci), (met != null ? met.predictedLiquidPixelRatio : -1f).ToString("F4", ci),
            detector.LastInferenceDurationMs.ToString("F0", ci), shown) + Environment.NewLine);
        detector.SetInferenceEnabled(false);
        detector.runContinuously = wasCont;
    }

    // ── RGB 캡처: RobotDownCameraController.RenderNow() 사용 ─────────────────
    // → disabled 카메라에서도 _CameraOpaqueTexture 정상 캡처됨 (Flat 검은 구멍 방지)
    void CaptureRgbSync(string path)
    {
        if (robotCamera == null) return;

        if (robotCameraCtrl != null)
        {
            robotCameraCtrl.ApplyDisplayTextureResolution(CaptureRes);
            robotCameraCtrl.RenderNow();
            if (robotCameraCtrl.targetTexture == null) return;
            ReadRtToCapture();
        }
        else
        {
            // fallback: direct camera.Render (Flat 액체 opaque texture 미보장)
            EnsureRgbTex(exportWidth, exportHeight);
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
        }

        // 색공간(a안, 11/24): 로봇 카메라 RT 는 선형 값 → PNG 는 sRGB 로 인코딩해 저장 (모델 입력·실사 사진과 같은 공간)
        if (!cameraModelV5)
        {
            if (saveSrgbPng) EncodeLinearToSrgbInPlace(captureRgbTex);
            if (useCameraModel && useLightingModel && curSigma > 0f) CaptureLightingModel.ApplySensorNoise(captureRgbTex, curSigma, curNoiseSeed);
        }
        File.WriteAllBytes(path, captureRgbTex.EncodeToPNG());
    }

    // 선형 8bit → sRGB 8bit (디텍터 convertLinearToSrgb 와 같은 변환, 룩업 테이블)
    static byte[] s_LinToSrgb;
    static void EncodeLinearToSrgbInPlace(Texture2D tex)
    {
        if (s_LinToSrgb == null)
        {
            s_LinToSrgb = new byte[256];
            for (int i = 0; i < 256; i++)
                s_LinToSrgb[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / 255f) * 255f), 0, 255);
        }
        var data = tex.GetRawTextureData<byte>();   // RGB24
        for (int i = 0; i < data.Length; i++) data[i] = s_LinToSrgb[data[i]];
        tex.Apply(false, false);
    }

    // ── GT 캡처: CommandBuffer 동기 렌더 + FlipY ─────────────────────────────
    // ReadPixels on D3D11 RT: 이미지가 뒤집혀 있으므로 FlipY 필수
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
                                // instance material (_MaskTex 가 설정돼 있음)
                                Texture mask = null;
                                if (r.sharedMaterial != null)
                                    mask = r.sharedMaterial.GetTexture(s_MaskTexId);
                                // instance material 에서도 시도
                                if (mask == null && r.HasPropertyBlock() == false)
                                {
                                    var instMat = r.material;
                                    if (instMat != null) mask = instMat.GetTexture(s_MaskTexId);
                                    // instance 생성 방지: material 프로퍼티는 이미 접근함
                                }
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

        // D3D11 CommandBuffer RT: y=0 at visual TOP after ReadPixels — flip to match RGB top-origin
        FlipTextureY(gtTex);

        return gtTex;
    }

    // ── 크기 보정: GT 비율을 측정하며 목표 ±30% 로 스케일 조정 (최대 3회 보정) ──
    // 면적 ∝ scale² 가정으로 scale *= sqrt(target / measured). 결과는 lastCalib 에 저장.
    IEnumerator CalibrateScale(LiquidManager.LiquidStyle style, Vector3 worldPos,
                               UnityEngine.Random.State randState, float target,
                               Vector3 posePos, Quaternion poseRot)
    {
        bool isMb = style == LiquidManager.LiquidStyle.Metaball;
        float k = isMb ? areaPerScale2Metaball : areaPerScale2Flat;
        float s = float.IsNaN(k) || k <= 0f ? DefaultLiquidScale : Mathf.Sqrt(target / k);
        s = Mathf.Clamp(s, MinLiquidScale, MaxLiquidScale);

        var res = new CalibResult { scale = s, ratio = 0f, iters = 0, edge = false, ok = false };
        for (int iter = 0; iter <= MaxScaleCorrections && running; iter++)
        {
            ClearLiquid();
            yield return null;
            UnityEngine.Random.state = randState;
            PlaceLiquidAt(worldPos, style, s);
            if (isMb) { BoostMetaballVisibility(); yield return WaitForLiquidMesh(30); }
            else yield return null;

            SetRobotPose(posePos, poseRot);
            float ratio = 0f; bool edge = false;
            Texture2D gt = CaptureGtSync(true);
            if (gt != null)
            {
                ComputeGtStats(gt, out ratio, out _, out _);
                edge = GtTouchesEdge(gt);
                Destroy(gt);
            }

            res.scale = s; res.ratio = ratio; res.iters = iter; res.edge = edge;
            if (ratio <= 0f)
            {
                // 화면에 안 잡힘 → 위치 문제. 다시 고르도록 실패 처리
                break;
            }
            float kNew = ratio / (s * s);
            if (isMb) areaPerScale2Metaball = kNew; else areaPerScale2Flat = kNew;

            bool inTol = Mathf.Abs(ratio - target) <= target * TargetTolerance;
            if (inTol) { res.ok = !edge; break; }
            if (iter == MaxScaleCorrections) break;

            float sNext = Mathf.Clamp(s * Mathf.Sqrt(target / ratio), MinLiquidScale, MaxLiquidScale);
            if (Mathf.Approximately(sNext, s)) break; // 스케일 한계 도달
            s = sNext;
        }
        ClearLiquid();
        yield return null;
        lastCalib = res;
    }

    /// <summary>현재 장면 액체의 GT 비율(화면 대비) 측정 — 룩뎁·진단용</summary>
    public float MeasureLiquidGtRatio()
    {
        var gt = CaptureGtSync(true);
        if (gt == null) return 0f;
        ComputeGtStats(gt, out float ratio, out _, out _);
        Destroy(gt);
        return ratio;
    }

    // GT 가 화면 가장자리(1px 테두리)에 닿는지
    static bool GtTouchesEdge(Texture2D tex)
    {
        int W = tex.width, H = tex.height;
        Color32[] pix = tex.GetPixels32();
        for (int x = 0; x < W; x++)
            if (pix[x].r > 127 || pix[(H - 1) * W + x].r > 127) return true;
        for (int y = 0; y < H; y++)
            if (pix[y * W].r > 127 || pix[y * W + W - 1].r > 127) return true;
        return false;
    }

    // ── Metaball 메시 생성 대기 ───────────────────────────────────────────────
    IEnumerator WaitForLiquidMesh(int maxFrames = 30)
    {
        for (int f = 0; f < maxFrames; f++)
        {
            bool ready = false;
            foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
            {
                if (go == null || !go.activeInHierarchy) continue;
                var r  = go.GetComponentInChildren<Renderer>(false);
                var mf = go.GetComponentInChildren<MeshFilter>(false);
                if (r  != null && r.bounds.size.sqrMagnitude > 0.001f &&
                    mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0)
                { ready = true; break; }
            }
            if (ready) yield break;
            yield return null;
        }
    }

    // ── Metaball 가시성 보정 ──────────────────────────────────────────────────
    // Metaball_CheapWater.mat 에서 _VisibilityBoost=0 으로 저장돼 있어
    // PropertyBlock 덮어쓰기로 렌더러마다 보정한다
    // MetaballLiquidVariant.SetWaterProperties 가 _VisibilityBoost 를 PropertyBlock 에 설정하지 않아
    // 기본 mat 의 0 값이 사용됨. FresnelMin=0.012(ClearWater) 에 VisibilityBoost=0 → 거의 불투명도 0.
    void BoostMetaballVisibility()
    {
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
        {
            if (go == null || !go.activeInHierarchy) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                if (r.sharedMaterial == null ||
                    !r.sharedMaterial.shader.name.Contains("Cheap Water")) continue;
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(s_VisibilityBoostId, 1.45f);
                // FresnelMin/Max/BodyAlpha 도 명시적으로 설정해 eval 이미지에서 보이도록 함
                mpb.SetFloat(s_FresnelMinId, 0.42f);
                mpb.SetFloat(s_FresnelMaxId, 0.72f);
                mpb.SetFloat(s_BodyAlphaId,  0.45f);
                r.SetPropertyBlock(mpb);
            }
        }
    }

    // ── Metaball 불투명도 배율 고정 ──────────────────────────────────────────
    // LightingManager.ApplyCurrentLiquidLighting 이 프로파일 값(예: 0.55)을 매번 덮어쓰므로 캡처 직전 재적용.
    // 반환값: 실제 렌더러에 적용된 값 (CSV 기록용)
    float ApplyMetaballOpacity()
    {
        float applied = float.NaN;
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
        {
            if (go == null || !go.activeInHierarchy) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || r.sharedMaterial == null ||
                    !r.sharedMaterial.shader.name.Contains("Cheap Water")) continue;
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(s_OpacityMultId, metaballOpacityMult);
                r.SetPropertyBlock(mpb);
                r.GetPropertyBlock(mpb);
                applied = mpb.GetFloat(s_OpacityMultId);
            }
        }
        return applied;
    }

    // ── 바닥 키: 실제 머티리얼 이름 기준 + 4종 서로 다른지 검증 ──────────────
    bool ResolveFloorKeys()
    {
        var mats = floorManager != null ? floorManager.floorMaterials : null;
        if (mats == null || mats.Length < FloorCount)
        {
            Debug.LogError("[EvalCapture] floorMaterials 가 " + FloorCount + "개 미만");
            return false;
        }
        floorKeys = new string[FloorCount];
        var sb = new StringBuilder("[EvalCapture] 바닥 키:");
        for (int i = 0; i < FloorCount; i++)
        {
            if (mats[i] == null) { Debug.LogError("[EvalCapture] floorMaterials[" + i + "] null"); return false; }
            floorKeys[i] = FloorKeyFromMaterial(mats[i].name);
            sb.Append(" [" + i + "]=" + mats[i].name + "→" + floorKeys[i]);
        }
        for (int i = 0; i < FloorCount; i++)
        for (int j = i + 1; j < FloorCount; j++)
        {
            if (mats[i] == mats[j] || floorKeys[i] == floorKeys[j])
            {
                Debug.LogError("[EvalCapture] 바닥 [" + i + "] 와 [" + j + "] 가 같은 머티리얼/키: " + floorKeys[i]);
                return false;
            }
        }
        Debug.Log(sb.ToString());
        return true;
    }

    static string FloorKeyFromMaterial(string matName)
    {
        string n = matName.ToLowerInvariant();
        if (n.Contains("plank"))    return "plank";
        if (n.Contains("granite"))  return "granite";   // "FineGraniteThinTile" — tile 보다 먼저 검사
        if (n.Contains("laminate")) return "laminate";
        if (n.Contains("tile"))     return "tile";
        return "basic";
    }

    void EnforceFloor()
    {
        var fr = floorManager != null ? floorManager.floorRenderer : null;
        if (fr == null || floorMatFixed == null) return;
        fr.sharedMaterial = floorMatFixed;
        if (floorMpbFixed != null) fr.SetPropertyBlock(floorMpbFixed);
    }

    // ── 조명 고정 ─────────────────────────────────────────────────────────────
    void SnapshotLighting()
    {
        var lm = FindAnyObjectByType<LightingManager>();
        headLight = lm != null ? lm.robotHeadLight : null;
        if (headLight == null && robotTransform != null)
        {
            var t = robotTransform.Find("RobotHeadLight");
            if (t != null) headLight = t.GetComponent<Light>();
        }
        if (headLight == null) Debug.LogWarning("[EvalCapture] RobotHeadLight 를 찾지 못함");

        lightSnapshots.Clear();
        foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (l == null || l == headLight) continue;
            lightSnapshots.Add(new LightSnapshot
            {
                light = l,
                goActive = l.gameObject.activeSelf,
                enabled = l.enabled,
                useColorTemperature = l.useColorTemperature,
                intensity = l.intensity,
                colorTemperature = l.colorTemperature,
                color = l.color
            });
        }
        ambientModeSnap         = RenderSettings.ambientMode;
        ambientLightSnap        = RenderSettings.ambientLight;
        ambientIntensitySnap    = RenderSettings.ambientIntensity;
        reflectionIntensitySnap = RenderSettings.reflectionIntensity;
        Debug.Log("[EvalCapture] 조명 스냅샷: " + lightSnapshots.Count + "개 + RobotHeadLight ON " +
                  headLightIntensity.ToString("F2", CultureInfo.InvariantCulture));
    }

    void ApplyFixedLighting()
    {
        var known = new HashSet<Light>();
        foreach (var s in lightSnapshots)
        {
            if (s.light == null) continue;
            known.Add(s.light);
            if (s.light.gameObject.activeSelf != s.goActive) s.light.gameObject.SetActive(s.goActive);
            s.light.enabled             = s.enabled;
            s.light.useColorTemperature = s.useColorTemperature;
            s.light.colorTemperature    = s.colorTemperature;
            s.light.color               = s.color;
            s.light.intensity           = s.intensity;
        }
        // 스냅샷 이후 새로 생긴 조명(재생성된 CeilLight 등)은 꺼서 조건 고정
        foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            if (l != null && l != headLight && !known.Contains(l) && l.enabled && l.GetComponentInParent<HardNegativeObject>() == null)
            {
                l.enabled = false;
                Debug.LogWarning("[EvalCapture] 스냅샷에 없는 조명 비활성화: " + l.name);
            }

        if (headLight != null)
        {
            if (!headLight.gameObject.activeSelf) headLight.gameObject.SetActive(true);
            headLight.enabled   = true;
            // 어두운 장면: 노출로 어두워진 만큼 헤드라이트를 보정 → 헤드라이트가 비춘 곳만 두드러짐
            headLight.intensity = curDark ? headLightIntensity * Mathf.Pow(2f, -curEv) : headLightIntensity;
        }

        foreach (var hn in curNegs) if (hn != null) hn.ApplySceneLight(curDark, useLightingModel ? curLight.ambient : 1f);

        bool ambientChanged =
            RenderSettings.ambientMode != ambientModeSnap ||
            RenderSettings.ambientLight != ambientLightSnap ||
            !Mathf.Approximately(RenderSettings.ambientIntensity, ambientIntensitySnap) ||
            !Mathf.Approximately(RenderSettings.reflectionIntensity, reflectionIntensitySnap);
        RenderSettings.ambientMode         = ambientModeSnap;
        RenderSettings.ambientLight        = ambientLightSnap;
        RenderSettings.ambientIntensity    = ambientIntensitySnap;
        RenderSettings.reflectionIntensity = reflectionIntensitySnap;
        if (ambientChanged)
        {
            DynamicGI.UpdateEnvironment();
            Debug.LogWarning("[EvalCapture] ambient 가 스냅샷과 달라 재적용");
        }
    }

    // ── D1 데이터 생성 헬퍼 ─────────────────────────────────────────────────────
    List<string> PoseVariants(int poseSeed)
    {
        if (variantMode == "eval_both") return new List<string> { "water", "cola" };
        if (variantMode == "train_mix")
        {
            var r = new System.Random(unchecked(poseSeed * 19349663) ^ 83492791);
            return new List<string> { r.NextDouble() < colaFraction ? "cola" : "water" };
        }
        return new List<string> { "" };
    }

    string StyleDir(string style, string vt) => string.IsNullOrEmpty(vt) ? style : style + "_" + vt;

    void SetLiquidType(string vt)
    {
        curLiquidType = vt;
        if (liquidManager == null || string.IsNullOrEmpty(vt)) return;
        liquidManager.allowWater = vt == "water";
        liquidManager.allowCola = vt == "cola";
    }

    bool IsNegPose(int poseSeed) => negMode == "eval" || (negMode == "mix" && new System.Random(unchecked(poseSeed * 92821) ^ 0x2545F491).NextDouble() < negFraction);

    bool PoseFilesExist(string baseName, List<string> variants, bool negPose)
    {
        if (!File.Exists(Path.Combine(OutRoot, "Empty", baseName + "_empty_rgb.png"))) return false;
        if (trainClutter && !File.Exists(TrainingClutterMaskPath(baseName))) return false;
        if (negPose && !File.Exists(Path.Combine(OutRoot, "Neg", baseName + "_rgb.png"))) return false;
        foreach (var vt in variants)
        {
            if (includeMetaball && !File.Exists(Path.Combine(OutRoot, StyleDir("Metaball", vt), baseName + "_rgb.png"))) return false;
            if (includeFlat && !File.Exists(Path.Combine(OutRoot, StyleDir("Flat", vt), baseName + "_rgb.png"))) return false;
        }
        return true;
    }

    void WriteProgress()
    {
        float el = Time.realtimeSinceStartup - runStartTime;
        int done = preexistingImages + imagesThisRun;
        float rate = imagesThisRun / Mathf.Max(el, 1f);   // 장/초 (이번 실행)
        int remain = Mathf.Max(expectedImages - done, 0);
        var eta = DateTime.Now.AddSeconds(remain / Mathf.Max(rate, 1e-4f));
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + jobName +
                      "  " + done + "/" + expectedImages + " 장  이번 실행 " + imagesThisRun + "장 " + (el / 60f).ToString("F1", CultureInfo.InvariantCulture) + "분" +
                      "  " + (rate * 60f).ToString("F1", CultureInfo.InvariantCulture) + "장/분  예상 종료 " + eta.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(progressLogPath)));
        File.AppendAllText(progressLogPath, line + Environment.NewLine);
    }

    /// <summary>로봇 카메라 RT 를 읽어 exportWidth 로 박스 축소(선형 값 평균) → captureRgbTex (RGB24, 선형)</summary>
    void ReadRtToCapture()
    {
        var rt = robotCameraCtrl.targetTexture;
        int w = rt.width, h = rt.height;
        var full = new Texture2D(w, h, TextureFormat.RGB24, false, !cameraModelV5);   // V5: sRGB RT 의 8bit sRGB 값을 그대로
        RenderTexture.active = rt; full.ReadPixels(new Rect(0, 0, w, h), 0, 0); full.Apply(false, false); RenderTexture.active = null;
        int ow = exportWidth, oh = exportHeight;
        EnsureRgbTex(ow, oh);
        if (w == ow && h == oh)
        {
            captureRgbTex.LoadRawTextureData(full.GetRawTextureData<byte>()); captureRgbTex.Apply(false, false);
        }
        else
        {
            int fx = w / ow, fy = h / oh;
            var src = full.GetRawTextureData<byte>(); var dst = captureRgbTex.GetRawTextureData<byte>();
            int n = fx * fy;
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                    for (int c = 0; c < 3; c++)
                    {
                        int sum = 0;
                        for (int j = 0; j < fy; j++) for (int i = 0; i < fx; i++) sum += src[((y * fy + j) * w + (x * fx + i)) * 3 + c];
                        dst[(y * ow + x) * 3 + c] = (byte)((sum + n / 2) / n);
                    }
            captureRgbTex.Apply(false, false);
        }
        Destroy(full);
    }

    int RenderRes => renderResolution > 0 ? renderResolution : exportWidth;
    // V5 는 실시간과 같이 내보내기 해상도로 바로 렌더(노이즈·양자화가 렌더 단계에 있으므로 축소하지 않음)
    int CaptureRes => cameraModelV5 ? exportWidth : RenderRes;

    // ── V5 도우미 ──
    void ForceHeadOnDark()
    {
        if (!curLight.dark || curLight.headOn) return;
        curLight.headOn = true; curLight.headLevel = 1f; forcedHeadOn++;
    }

    /// <summary>V5 어두운 단계: 평면 환경광 색에 주변 배율(실시간 LiveLightingModel 과 같음, 스냅샷 기준이라 여러 번 불러도 한 번만)</summary>
    void ApplyV5Ambient()
    {
        if (!cameraModelV5 || !useLightingModel || curLight.ambient >= 1f) return;
        RenderSettings.ambientLight = ambientLightSnap * curLight.ambient;
        DynamicGI.UpdateEnvironment();
    }

    static float[] s_SrgbToLin;
    static float SrgbToLin(byte v)
    {
        if (s_SrgbToLin == null) { s_SrgbToLin = new float[256]; for (int i = 0; i < 256; i++) s_SrgbToLin[i] = Mathf.GammaToLinearSpace(i / 255f); }
        return s_SrgbToLin[v];
    }

    // ── M2 원인 찾기: 물 머티리얼 항목 끄기 ─────────────────────────────────────
    void RunAblations(string baseName)
    {
        if (waterMaterial == null) waterMaterial = FindWaterMaterial();
        // 실제 렌더에 쓰인 머티리얼 (인스턴스일 수 있음)
        var mats = GameObject.FindGameObjectsWithTag("Liquid").SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).Select(r => r.material).Distinct().ToList();
        Directory.CreateDirectory(Path.Combine(OutRoot, "Flat"));
        foreach (var entry in ablations.Split(';'))
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            var parts = entry.Split(':');
            string name = parts[0].Trim();
            var saved = new List<(Material m, string prop, float v)>();
            if (parts.Length > 1)
                foreach (var kv in parts[1].Split(','))
                {
                    var p = kv.Split('=');
                    if (p.Length != 2) continue;
                    float val = float.Parse(p[1], CultureInfo.InvariantCulture);
                    foreach (var m in mats)
                        if (m.HasProperty(p[0].Trim())) { saved.Add((m, p[0].Trim(), m.GetFloat(p[0].Trim()))); m.SetFloat(p[0].Trim(), val); }
                }
            if (name == "noLightingCube") RenderSettings.reflectionIntensity = 0f;
            WarmupRenders();
            CaptureRgbSync(Path.Combine(OutRoot, "Flat", baseName + "_ablate_" + name + "_rgb.png"));
            if (name == "noLightingCube") RenderSettings.reflectionIntensity = 1f;
            foreach (var (m, prop, v) in saved) m.SetFloat(prop, v);
        }
        var sb = new StringBuilder();
        foreach (var m in mats)
            foreach (var prop in new[] { "_RimPx", "_RimBrightness", "_RimMaxAdd", "_RimSmooth", "_GlintStrength", "_GlintThreshold", "_RingPx", "_RingDark", "_CausticPx", "_Caustic", "_ThickPx", "_ThickBright", "_ThickDark", "_MeniscusMM", "_CausticBand", "_SpecLightStrength", "_EdgeHighlight", "_EdgeFade", "_EdgePx" })
                if (m.HasProperty(prop)) sb.Append(prop + "=" + m.GetFloat(prop).ToString(CultureInfo.InvariantCulture) + " ");
        var lossy = GameObject.FindGameObjectsWithTag("Liquid").SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).Select(r => r.transform.lossyScale.ToString("F3"));
        File.WriteAllText(Path.Combine(OutRoot, "ablate_info.txt"), "mats=" + string.Join(",", mats.Select(m => m.name + "/" + m.shader.name)) + "\nscale=" + string.Join(",", lossy) + "\n" + sb + "\nspecCount=" + Shader.GetGlobalFloat("_SpecLightCount"));
    }

    // ── M1 가시성 미리보기 ────────────────────────────────────────────────────
    static byte[] s_LinToSrgbB;
    static byte LinToSrgb(byte v)
    {
        if (s_LinToSrgbB == null)
        {
            s_LinToSrgbB = new byte[256];
            for (int i = 0; i < 256; i++) s_LinToSrgbB[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / 255f) * 255f), 0, 255);
        }
        return s_LinToSrgbB[v];
    }

    byte ToSrgb(byte v) => cameraModelV5 ? v : LinToSrgb(v);

    IEnumerator PreviewVisibility(Vector3 liquidWorldPos, UnityEngine.Random.State randState, float flatScale)
    {
        CameraModelSettings.SuppressNoise = true;
        try { yield return PreviewVisibilityInner(liquidWorldPos, randState, flatScale); }
        finally { CameraModelSettings.SuppressNoise = false; }
    }

    IEnumerator PreviewVisibilityInner(Vector3 liquidWorldPos, UnityEngine.Random.State randState, float flatScale)
    {
        ClearLiquid(); yield return null;
        robotCameraCtrl.ApplyDisplayTextureResolution(CaptureRes);   // 읽을 때 exportWidth 로 축소 (GT 와 같은 크기)
        ApplyFixedLighting();
        CaptureLightingModel.Apply(curLight, headLight, robotCamera, waterMaterial);
        ApplyV5Ambient();
        CaptureLightingModel.RenderReflection(robotCamera);
        ComputeCameraModel();
        CaptureExposure.SetWhiteBalanceGains(curGains); CaptureExposure.Set(curAe);
        WarmupRenders(); var empty = GrabRaw();
        UnityEngine.Random.state = randState;
        PlaceLiquidAt(liquidWorldPos, LiquidManager.LiquidStyle.Flat, flatScale);
        yield return null;
        CaptureLightingModel.Apply(curLight, headLight, robotCamera, waterMaterial);
        ApplyV5Ambient();
        CaptureExposure.SetWhiteBalanceGains(curGains); CaptureExposure.Set(curAe);
        WarmupRenders(); var flat = GrabRaw();
        var gt = CaptureGtSync(true);
        int w = exportWidth, h = empty.Length / 3 / w;
        int nGt = 0, nVis = 0;
        if (gt != null)
        {
            var g = gt.GetPixels32();   // 캡처 원본(ReadPixels)과 같은 행 순서 (M1 확인: 뒤집으면 GT 위치가 어긋남)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (g[y * w + x].r <= 127) continue;
                    nGt++;
                    int i = (y * w + x) * 3;
                    float d = (Mathf.Abs(ToSrgb(flat[i]) - ToSrgb(empty[i])) + Mathf.Abs(ToSrgb(flat[i + 1]) - ToSrgb(empty[i + 1])) + Mathf.Abs(ToSrgb(flat[i + 2]) - ToSrgb(empty[i + 2]))) / 3f;
                    if (d > 6f) nVis++;
                }
            Destroy(gt);
        }
        lastPreviewVis = nGt > 0 ? nVis / (float)nGt : 0f;
        Debug.Log("[EvalCapture] 미리보기 " + curLight + " gt=" + nGt + " vis=" + nVis + " rt=" + w + "x" + h + " gtTex=" + (gt != null));
        if (debugPreview)
        {
            var t = new Texture2D(w, h, TextureFormat.RGB24, false, true);
            t.LoadRawTextureData(empty); t.Apply(); File.WriteAllBytes(Path.Combine(OutRoot, "preview_empty_" + previewCount + ".png"), t.EncodeToPNG());
            t.LoadRawTextureData(flat); t.Apply(); File.WriteAllBytes(Path.Combine(OutRoot, "preview_flat_" + previewCount + ".png"), t.EncodeToPNG());
            Destroy(t);
            var liq = GameObject.FindGameObjectsWithTag("Liquid").SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                .Select(r => r.name + "(en=" + r.enabled + ",off=" + r.forceRenderingOff + ",act=" + r.gameObject.activeInHierarchy + ",layer=" + r.gameObject.layer + ")");
            Debug.Log("[EvalCapture] 미리보기 액체 " + string.Join(", ", liq) + " camMask=" + robotCamera.cullingMask);
            previewCount++;
        }
        ClearLiquid(); yield return null;
    }

    // ── M1 확인 ───────────────────────────────────────────────────────────────
    static float MaxDiff(byte[] a, byte[] b) { int m = 0; for (int i = 0; i < a.Length; i++) m = Mathf.Max(m, Mathf.Abs(a[i] - b[i])); return m; }

    byte[] GrabRaw()
    {
        robotCameraCtrl.ApplyDisplayTextureResolution(CaptureRes);
        robotCameraCtrl.RenderNow();
        ReadRtToCapture();
        return captureRgbTex.GetRawTextureData<byte>().ToArray();
    }

    static float MeanSel(byte[] d, int w, Texture2D gt, bool inside, bool ring)
    {
        // gt·d 모두 같은 행 순서 (뒤집지 않음)
        var g = gt.GetPixels32(); int h = d.Length / 3 / w; double s = 0; int n = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool m = g[y * w + x].r > 127;
                bool sel = inside ? m : false;
                if (ring && !m)
                {
                    for (int k = 3; k <= 9 && !sel; k += 3)
                        foreach (var (dx, dy) in new[] { (k, 0), (-k, 0), (0, k), (0, -k) })
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx >= 0 && yy >= 0 && xx < w && yy < h && g[yy * w + xx].r > 127) { sel = true; break; }
                        }
                }
                if (!sel) continue;
                int i = (y * w + x) * 3; s += (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255.0; n++;
            }
        return n > 0 ? (float)(s / n) : -1f;
    }

    IEnumerator M1Checks(Vector3 pos, Quaternion rot)
    {
        var sb = new System.Text.StringBuilder();
        SetRobotPose(pos, rot); EnforceFloor(); ApplyFixedLighting();
        if (waterMaterial == null) waterMaterial = FindWaterMaterial();
        var cam = robotCamera; var urp = cam.GetUniversalAdditionalCameraData();
        sb.AppendLine("renderer=" + (urp.scriptableRenderer != null ? urp.scriptableRenderer.GetType().Name : "?") + " (PC_Renderer m_RenderingMode=2 ForwardPlus)");
        EnsureBaseExposure(); CaptureLightingModel.Restore();
        CaptureExposure.Set(0f); CaptureExposure.SetWhiteBalanceGains(Color.white);
        sb.AppendLine("capture base offset=" + CaptureExposure.AcesEvOffset.ToString("F2") + " EV, meterTarget=" + meterTarget.ToString("F4"));

        // (1) 반사 프로브: 모델 적용 전(베이크 방 프로브 그대로) 스카이박스 반사 0/1 비교 → 바닥이 거의 안 바뀌면 방 프로브가 쓰이는 것
        WarmupRenders(); var r1 = GrabRaw();
        float ri = RenderSettings.reflectionIntensity; RenderSettings.reflectionIntensity = 0f;
        WarmupRenders(); var r0 = GrabRaw(); RenderSettings.reflectionIntensity = ri;
        double mean1 = r1.Average(b => (double)b), mean0 = r0.Average(b => (double)b);
        var probes = FindObjectsByType<ReflectionProbe>().Select(p => p.name + "(" + p.mode + "," + (p.bakedTexture != null) + ")");
        sb.AppendLine("probe: skyboxRefl 1 vs 0 → mean " + mean1.ToString("F2") + " vs " + mean0.ToString("F2") + ", maxDiff " + MaxDiff(r1, r0) + " | probes=" + string.Join(",", probes) + " defaultRefl=" + RenderSettings.defaultReflectionMode);

        // (2) ACES 밝기: 기준 장면에서 톤매핑 켬/끔 화면 평균(선형) → 실시간 화면용 AcesEvOffset
        CaptureLightingModel.Apply(CaptureLightingModel.Reference, headLight, cam, waterMaterial);
        CaptureLightingModel.RenderReflection(cam);
        WarmupRenders(); float mAces = MeterLinear();
        CaptureExposure.SetTonemapping(false); WarmupRenders();
        float mNo = MeterLinear();
        CaptureExposure.SetTonemapping(true);
        float off = Mathf.Log(Mathf.Max(mNo, 1e-6f) / Mathf.Max(mAces, 1e-6f), 2f);
        sb.AppendLine("ACES: 기준 장면 평균(선형) ACES " + mAces.ToString("F4") + " / 없음 " + mNo.ToString("F4") + " → ACES 로 " + off.ToString("F2") + " EV 만큼 어두워짐 (캡처는 기준 노출 오프셋이 흡수)");

        // (3) 결정성: 같은 설정 3회 (예열 2회 후)
        WarmupRenders(); var d1 = GrabRaw(); var d2 = GrabRaw(); var d3 = GrabRaw();
        sb.AppendLine("determinism: maxDiff d12=" + MaxDiff(d1, d2) + " d23=" + MaxDiff(d2, d3) + " (8bit)");

        // (4) 헤드라이트 반응: Flat 웅덩이를 0.6m 앞에, 주변 1/16 에서 헤드라이트 끔/매우 강 → 웅덩이 안 / 바로 바깥 고리 밝기 비
        ClearLiquid(); yield return null;
        Vector3 lp = ViewportToFloor(0.5f, 0.38f);
        PlaceLiquidAt(lp, LiquidManager.LiquidStyle.Flat, DefaultLiquidScale * 0.5f);
        yield return null;
        var gt = CaptureGtSync(true);
        foreach (var head in new[] { false, true })
        {
            var smp = new CaptureLightingModel.Sample { kelvin = 5000f, ambient = 1f / 16f, headOn = head, headLevel = 1f };
            CaptureLightingModel.Apply(smp, headLight, cam, waterMaterial);
            CaptureLightingModel.RenderReflection(cam);
            CaptureExposure.Set(3f);
            WarmupRenders(); var d = GrabRaw();
            int w = exportWidth;
            float inside = MeanSel(d, w, gt, true, false), ring = MeanSel(d, w, gt, false, true);
            sb.AppendLine("headlight " + (head ? "매우 강" : "끔") + ": 웅덩이 안 " + inside.ToString("F4") + " / 바깥 고리 " + ring.ToString("F4") + " → 비 " + (inside / Mathf.Max(ring, 1e-6f)).ToString("F3"));
        }
        if (gt != null) Destroy(gt);
        ClearLiquid(); yield return null;
        CaptureExposure.Set(0f);
        Directory.CreateDirectory(OutRoot);
        File.WriteAllText(Path.Combine(OutRoot, "m1_checks.txt"), sb.ToString());
        Debug.Log("[EvalCapture] M1 확인\n" + sb);
    }

    // ── M1 카메라 모델 ────────────────────────────────────────────────────────
    const float LookdevMeterTarget = 0.1933f;   // 룩뎁 기준 장면 화면 평균(선형)

    void WarmupRenders()
    {
        if (robotCameraCtrl == null) return;
        for (int i = 0; i < warmupRenders; i++) robotCameraCtrl.RenderNow();
    }

    void EnsureBaseExposure()
    {
        // T5: 기준 노출은 첫 장면 하나로 재므로 장면에 따라 달라진다(3.9~6.0, 어두운 첫 장면에서는 발산해 10.45). 이어하기 때 바뀌지 않게
        // 작업이 정한 값 > 이 출력 폴더에 저장된 값 > 측정(범위를 벗어나면 train_set_v3 값) 순으로 쓴다
        string expoPath = Path.Combine(OutRoot, "base_exposure.txt");
        float savedEv = fixedAcesEv, savedMeter = fixedMeterTarget;
        if (savedMeter <= 0f && File.Exists(expoPath))
        {
            var sp = File.ReadAllText(expoPath).Trim().Split(' ');
            if (sp.Length == 2) { savedEv = float.Parse(sp[0], CultureInfo.InvariantCulture); savedMeter = float.Parse(sp[1], CultureInfo.InvariantCulture); }
        }
        if (savedMeter > 0f) { UseBaseExposure(savedEv, savedMeter, expoPath, "고정"); return; }
        // 기준 노출: 기준 장면(4000K, 주변 1, 헤드라이트 끔)의 화면 평균이 룩뎁 보정 목표(0.1933, wood 실사 바닥에 맞춘 값)가 되도록
        // 노출 오프셋을 정함. 기존 BaseEv -5 는 옛 헤드라이트(0.4, 바닥 바로 위)가 화면 대부분을 밝히던 때의 값이라
        // 헤드라이트 없는 방은 약 -6.5 EV 수준으로 거의 검게 나옴(M1 첫 확인 캡처 1/10 통과 원인)
        CaptureLightingModel.Apply(CaptureLightingModel.Reference, headLight, robotCamera, waterMaterial);
        CaptureLightingModel.RenderReflection(robotCamera);
        CaptureExposure.SetWhiteBalanceGains(Color.white);
        CaptureExposure.AcesEvOffset = 0f;
        for (int it = 0; it < 3; it++)
        {
            CaptureExposure.Set(0f);
            WarmupRenders();
            float mRef = MeterLinear();
            CaptureExposure.AcesEvOffset += Mathf.Log(LookdevMeterTarget / Mathf.Max(mRef, 1e-6f), 2f);
        }
        CaptureExposure.Set(0f);
        WarmupRenders();
        meterTarget = MeterLinear();
        bool bad = meterTarget < 0.17f || meterTarget > 0.25f;
        if (bad) Debug.LogWarning("[EvalCapture] 기준 노출 측정이 범위를 벗어남(오프셋 " + CaptureExposure.AcesEvOffset.ToString("F2", CultureInfo.InvariantCulture) + ", 평균 " + meterTarget.ToString("F4", CultureInfo.InvariantCulture) + ") → 기본값 사용");
        UseBaseExposure(bad ? DefaultAcesEv : CaptureExposure.AcesEvOffset, bad ? DefaultMeterTarget : meterTarget, expoPath, bad ? "기본값" : "측정");
    }

    const float DefaultAcesEv = 5.75f, DefaultMeterTarget = 0.2074f;   // train_set·train_set_v3 생성 때 측정값
    void UseBaseExposure(float ev, float meter, string path, string how)
    {
        CaptureExposure.AcesEvOffset = ev; meterTarget = meter;
        CaptureExposure.Set(0f);
        File.WriteAllText(path, ev.ToString("R", CultureInfo.InvariantCulture) + " " + meter.ToString("R", CultureInfo.InvariantCulture));
        Debug.Log("[EvalCapture] 캡처 기준 노출 오프셋 = " + ev.ToString("F2", CultureInfo.InvariantCulture) + " EV (" + how + ")");
        Debug.Log("[EvalCapture] 자동 노출 목표(기준 장면 화면 평균, 선형) = " + meterTarget.ToString("F4", CultureInfo.InvariantCulture));
        CaptureLightingModel.Apply(curLight, headLight, robotCamera, waterMaterial);
        CaptureLightingModel.RenderReflection(robotCamera);
    }

    float MeterLinear(bool spot = false)
    {
        robotCameraCtrl.ApplyDisplayTextureResolution(CaptureRes);
        robotCameraCtrl.RenderNow();
        ReadRtToCapture();
        var d = captureRgbTex.GetRawTextureData<byte>();   // RGB24: V4 선형 값, V5 sRGB 값
        int w = captureRgbTex.width, h = captureRgbTex.height;
        double sum = 0, ss = 0, sw = 0; int n = d.Length / 3;
        for (int i = 0, px = 0; i < d.Length; i += 3, px++)
        {
            double l = cameraModelV5 ? 0.2126 * SrgbToLin(d[i]) + 0.7152 * SrgbToLin(d[i + 1]) + 0.0722 * SrgbToLin(d[i + 2])
                                     : (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255.0;
            sum += l;
            if (spot)
            {
                // 실시간 LiveExposureCalibrator.SpotMeter 와 같은 가중(행 0 = 아래, 중심 u 0.5·v 0.25, σ 0.2)
                float u = ((px % w) + 0.5f) / w - 0.5f, v = ((px / w) + 0.5f) / h - 0.25f;
                double wt = System.Math.Exp(-(u * u + v * v) / (2.0 * 0.2 * 0.2));
                ss += wt * l; sw += wt;
            }
        }
        float full = (float)(sum / Mathf.Max(n, 1));
        if (!spot) return full;
        return CameraModelSettings.V5SpotWeight * (float)(ss / System.Math.Max(sw, 1e-9)) + (1f - CameraModelSettings.V5SpotWeight) * full;
    }

    /// <summary>자동 노출 목표 = 밝은 기준 장면(4000K, 주변 1, 헤드라이트 끔) 화면 평균. 이후 포즈마다 ≤+3 EV 자동 노출 + 부분 WB</summary>
    void ComputeCameraModel()
    {
        if (robotCameraCtrl == null) return;
        if (meterTarget < 0f) EnsureBaseExposure();
        curGains = CaptureLightingModel.WhiteBalanceGains(curLight);
        CaptureExposure.SetWhiteBalanceGains(curGains);
        float c = 0f;
        CaptureExposure.Set(c);
        WarmupRenders();
        bool v5dark = cameraModelV5 && useLightingModel && curLight.ambient < 1f;
        float aeMax = v5dark ? CameraModelSettings.V5AeMax : 3f;
        for (int it = 0; it < 3; it++)
        {
            CaptureExposure.Set(c);
            float m = MeterLinear(v5dark);
            c = Mathf.Clamp(c + Mathf.Log(Mathf.Max(meterTarget, 1e-6f) / Mathf.Max(m, 1e-6f), 2f), -8f, aeMax);
        }
        curAe = c;
        curSigma = 0.9f / 255f * Mathf.Pow(2f, Mathf.Max(curAe, 0f) * 0.5f);   // +3 EV 에서 2.5/255 ≈ 실사 marble_water_77
    }

    Material FindWaterMaterial()
    {
        if (liquidManager != null)
            foreach (var p in liquidManager.liquidPrefabs)
                if (p != null && p.name == "FlatLiquid_Water")
                {
                    var r = p.GetComponentInChildren<Renderer>();
                    if (r != null) return r.sharedMaterial;
                }
        return null;
    }

    // ── 액체 배치 ─────────────────────────────────────────────────────────────
    void PlaceLiquidAt(Vector3 worldPos, LiquidManager.LiquidStyle style, float scale)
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
        // 생성된 액체(루트) 위치 보정 + 스케일 적용
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
        {
            if (go != null && go.transform.parent == null)
            {
                go.transform.position   = new Vector3(worldPos.x, worldPos.y, worldPos.z);
                go.transform.localScale = go.transform.localScale * scale;
            }
        }
    }

    void ClearLiquid()
    {
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
            if (go != null) Destroy(go);
    }

    // ── N1 헷갈리는 물체 ──────────────────────────────────────────────────────
    void ClearNegatives()
    {
        foreach (var h in curNegs) if (h != null) { h.gameObject.SetActive(false); Destroy(h.gameObject); }
        curNegs.Clear(); curNegDist.Clear(); negShown = false;
    }

    void ShowNegatives(bool on)
    {
        foreach (var h in curNegs) if (h != null) h.gameObject.SetActive(on);
        negShown = on && curNegs.Count > 0;
    }

    static bool[] MaskFrom(Texture2D t)
    {
        if (t == null) return null;
        var m = t.GetPixels32().Select(p => p.r > 127).ToArray();
        Destroy(t); return m;
    }

    static bool[] Dilate(bool[] m, int w, int r)
    {
        int h = m.Length / w; var a = new bool[m.Length]; var o = new bool[m.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (m[y * w + x]) for (int k = Mathf.Max(0, x - r); k <= Mathf.Min(w - 1, x + r); k++) a[y * w + k] = true;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (a[y * w + x]) for (int k = Mathf.Max(0, y - r); k <= Mathf.Min(h - 1, y + r); k++) o[k * w + x] = true;
        return o;
    }

    /// <summary>물체 렌더러의 화면 영역(가림 검사 없음, GT 와 같은 행 순서)</summary>
    Texture2D CaptureNegMask(IEnumerable<HardNegativeObject> objs)
        => CaptureObjectMask(objs.SelectMany(h => h.GetComponentsInChildren<Renderer>(true))
            .Where(r => r.name != HardNegativeObject.ShadowName));

    Texture2D CaptureObjectMask(IEnumerable<Renderer> renderers)
    {
        EnsureGtMaskMaterial();
        var rt = new RenderTexture(exportWidth, exportHeight, 0, RenderTextureFormat.ARGB32); rt.Create();
        var cmd = new CommandBuffer { name = "EvalNegMask" };
        cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetViewProjectionMatrices(robotCamera.worldToCameraMatrix, GL.GetGPUProjectionMatrix(robotCamera.projectionMatrix, true));
        cmd.SetGlobalFloat(s_GTUseMaskId, 0f);
        foreach (var r in renderers)
            for (int sm = 0; sm < GetSubMeshCount(r); sm++) cmd.DrawRenderer(r, gtMaskMaterial, sm, 0);
        Graphics.ExecuteCommandBuffer(cmd); cmd.Dispose();
        var t = new Texture2D(exportWidth, exportHeight, TextureFormat.RGBA32, false, false);
        RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, exportWidth, exportHeight), 0, 0); t.Apply(false, false); RenderTexture.active = null;
        rt.Release(); Destroy(rt);
        FlipTextureY(t);
        return t;
    }

    string TrainingClutterMaskPath(string baseName) => Path.Combine(OutRoot, "Objects", baseName + "_obj.png");

    void ClearTrainingClutter()
    {
        if (currentClutter == null) return;
        currentClutter.gameObject.SetActive(false);
        Destroy(currentClutter.gameObject);
        currentClutter = null;
    }

    /// <summary>잡동사니 1개를 로봇 앞 0.25~0.7m 에 액체와 화면에서 겹치지 않게 둔다(exp/c4-headlight 의 train_clutter_v5 생성 코드와 같음, 종류만 clutterKinds)</summary>
    bool PlaceTrainingClutter(int poseSeed, bool[] liquidMask, string baseName)
    {
        if (trainingClutterPrefabs == null)
        {
            var prefabs = Resources.LoadAll<ClutterObject>("Clutter").ToDictionary(p => p.Kind);
            trainingClutterPrefabs = clutterKinds.Split(',').Select(k => k.Trim()).Where(k => k.Length > 0).Select(k => prefabs[k]).ToArray();
        }
        var rng = new System.Random(unchecked(poseSeed * 69069) ^ 0x1F83D9AB);
        var prefab = trainingClutterPrefabs[rng.Next(trainingClutterPrefabs.Length)];
        var blocked = Dilate(liquidMask, exportWidth, 5);
        var cam = robotCamera.transform;
        var floorBounds = floorManager.floorRenderer.bounds;
        var ground = new Vector3(cam.position.x, floorBounds.max.y, cam.position.z);
        var forward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        currentClutter = Instantiate(prefab);
        var renderers = currentClutter.GetComponentsInChildren<Renderer>();
        for (int attempt = 0; attempt < 120; attempt++)
        {
            float distance = 0.25f + 0.45f * (float)rng.NextDouble();
            float angle = -28f + 56f * (float)rng.NextDouble();
            var position = ground + Quaternion.AngleAxis(angle, Vector3.up) * forward * distance;
            float margin = prefab.Radius + 0.03f;
            if (position.x < floorBounds.min.x + margin || position.x > floorBounds.max.x - margin ||
                position.z < floorBounds.min.z + margin || position.z > floorBounds.max.z - margin ||
                distance - prefab.Radius < 0.05f || !ClearOfFurniture(position, prefab.Radius)) continue;
            var rotation = Quaternion.Euler(0f, 360f * (float)rng.NextDouble(), 0f);
            currentClutter.transform.SetPositionAndRotation(position, rotation);
            var mask = CaptureObjectMask(renderers);
            var pixels = mask.GetPixels32();
            int area = 0;
            bool overlap = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r <= 127) continue;
                area++;
                overlap |= blocked[i];
            }
            if (!overlap && area >= 150 && area <= pixels.Length * 0.3f)
            {
                var path = TrainingClutterMaskPath(baseName);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, mask.EncodeToPNG());
                Destroy(mask);
                return true;
            }
            Destroy(mask);
        }
        ClearTrainingClutter();
        return false;
    }

    void SaveNegMask(string path)
    {
        var t = CaptureNegMask(curNegs);
        File.WriteAllBytes(path, t.EncodeToPNG()); Destroy(t);
    }

    void PlaceNegatives(int poseSeed, int seed, bool[] liquidMask)
    {
        if (negPrefabs == null || negPrefabs.Length == 0)
        {
            negPrefabs = Resources.LoadAll<HardNegativeObject>("HardNegatives").OrderBy(p => (int)p.kind).ToArray();
            if (negPrefabs.Length == 0) { Debug.LogError("[EvalCapture] Resources/HardNegatives 프리팹 없음"); return; }
        }
        bool alone = liquidMask == null;   // 물체만 있는 장면
        var rng = new System.Random(unchecked(poseSeed * 69069) ^ (alone ? 0x1F83D9AB : 0x3C6EF372));
        float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        int count = negMode == "eval" ? 1 : rng.Next(negMin, negMax + 1);
        var blocked = liquidMask != null ? Dilate(liquidMask, exportWidth, 5) : new bool[exportWidth * exportHeight];
        var rsm = FindAnyObjectByType<RoomSizeManager>();
        float half = (rsm != null ? rsm.CurrentSizeValue : 12f) * 0.5f;
        float floorY = floorManager != null && floorManager.floorRenderer != null ? floorManager.floorRenderer.bounds.max.y : 0f;
        Transform cam = robotCamera.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized, ground = new Vector3(cam.position.x, floorY, cam.position.z);
        for (int i = 0; i < count; i++)
        {
            int kind = negMode == "eval" && negOnlyKind >= 0 ? negOnlyKind : negMode == "eval" ? Mathf.Clamp((seed - seedStart) / Mathf.Max(1, negSeedsPerKind), 0, negPrefabs.Length - 1) : rng.Next(negPrefabs.Length);
            // 거리를 먼저 정하고(로그 균등) 그 거리에서 방향·형상을 바꿔 가며 시도 → 액체를 피하느라 먼 쪽으로만 몰리지 않게.
            // 평가 모드는 시드마다 거리 구간을 나눠 0.15~1.5m 를 고르게 채움(안 되면 아무 거리)
            float lo = Mathf.Log(negDistMin), hi = Mathf.Log(negDistMax), d = 0f;
            int stratum = negMode == "eval" && alone ? (seed - seedStart + floorIdxForNeg) % Mathf.Max(1, negSeedsPerKind) : -1;
            for (int tries = 0; tries < 240; tries++)
            {
                if (tries % 30 == 0)
                    d = stratum >= 0 && tries < 120 ? Mathf.Exp(lo + (hi - lo) * (stratum + R(0f, 1f)) / negSeedsPerKind) : Mathf.Exp(R(lo, hi));
                int objSeed = rng.Next(1, 1000000);
                Vector3 p = ground + Quaternion.AngleAxis(R(-28f, 28f), Vector3.up) * fwd * d;
                var obj = Instantiate(negPrefabs[kind], p, Quaternion.Euler(0f, R(0f, 360f), 0f));
                obj.floorLuma = FloorLuma();
                obj.Build(objSeed, negEvalVariant);
                bool ok = Mathf.Abs(p.x) < half - obj.Radius - 0.03f && Mathf.Abs(p.z) < half - obj.Radius - 0.03f
                          && (obj.Height < 0.02f || d - obj.Radius > 0.05f) && ClearOfFurniture(p, obj.Radius);
                if (ok && obj.kind != HardNegativeKind.LightPatch)
                {
                    var m = MaskFrom(CaptureNegMask(new[] { obj }));
                    int n = 0, hit = 0;
                    for (int k = 0; k < m.Length; k++) if (m[k]) { n++; if (blocked[k]) hit++; }
                    ok = n >= (obj.kind == HardNegativeKind.DryStain ? 2500 : 150) && n <= m.Length * (alone ? 0.45f : 0.3f) && hit == 0;
                    if (ok) for (int k = 0; k < m.Length; k++) if (m[k]) blocked[k] = true;   // 물체끼리도 겹치지 않게
                }
                if (ok) { curNegs.Add(obj); curNegDist.Add(d); break; }
                // 가까운 구간은 물체가 커서 안 들어가는 경우가 많다 → 다음 시도
                obj.gameObject.SetActive(false); Destroy(obj.gameObject);
            }
        }
    }

    Material floorLumaMat; float floorLumaVal = -1f;
    /// <summary>현재 바닥 머티리얼 기본 색의 평균 휘도(선형)</summary>
    float FloorLuma()
    {
        var m = floorMatFixed;
        if (m == null) return -1f;
        if (m == floorLumaMat) return floorLumaVal;
        floorLumaMat = m;
        Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
        Color bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").linear : Color.white;
        var rt = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        Graphics.Blit(tex != null ? tex : Texture2D.whiteTexture, rt);
        var t = new Texture2D(16, 16, TextureFormat.RGBAHalf, false, true);
        var act = RenderTexture.active; RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 16, 16), 0, 0); RenderTexture.active = act; RenderTexture.ReleaseTemporary(rt);
        float l = 0f; foreach (var c in t.GetPixels()) l += 0.2126f * c.r * bc.r + 0.7152f * c.g * bc.g + 0.0722f * c.b * bc.b;
        Destroy(t); floorLumaVal = l / 256f;
        Debug.Log("[EvalCapture] 바닥 평균 휘도 " + m.name + " = " + floorLumaVal.ToString("F3", CultureInfo.InvariantCulture));
        return floorLumaVal;
    }

    bool ClearOfFurniture(Vector3 p, float radius)
    {
        if (furnitureColliders.Count == 0) return true;
        Vector3 cam = robotCamera.transform.position, target = p + Vector3.up * 0.02f;
        foreach (var hit in Physics.RaycastAll(cam, (target - cam).normalized, Vector3.Distance(cam, target)))
            if (furnitureColliders.Contains(hit.collider)) return false;
        foreach (var c in Physics.OverlapSphere(p, radius + 0.05f))
            if (furnitureColliders.Contains(c)) return false;
        return true;
    }

    // ── 가구 배치 ─────────────────────────────────────────────────────────────
    // (floor, seed) 당 1회. 절반(올림)은 로봇 시야 안 1.8~4.5m(액체 최대 1.5m 보다 뒤 → 액체를 가리지 않음),
    // 나머지는 방 안 무작위(로봇과 2m 이상). 시야의 25% 이상을 0.6m 안에서 가리면 다시 뽑기(최대 5회).
    void PlaceFurniture(int seed, int floorIdx, Vector3 robotPos, Quaternion robotRot)
    {
        curFurnN = 0; curFurnRedraws = 0;
        furnitureColliders.Clear();
        if (furnitureManager == null || furnitureManager.furniturePrefabs == null || furnitureManager.furniturePrefabs.Length == 0) return;
        var rsm = FindAnyObjectByType<RoomSizeManager>();
        float half = (rsm != null ? rsm.CurrentSizeValue : 12f) * 0.5f - FurnWallMargin;
        Vector3 fwd = Vector3.ProjectOnPlane(robotRot * Vector3.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);

        for (int redraw = 0; redraw <= FurnitureRedraws; redraw++)
        {
            furnitureManager.ClearAll();
            furnitureColliders.Clear();
            UnityEngine.Random.InitState(seed * 1000 + floorIdx * 100 + 5 + redraw * 7777);
            int n = UnityEngine.Random.Range(furnitureMin, furnitureMax + 1);
            int inView = (n + 1) / 2;
            var placed = new List<Vector3>();
            for (int i = 0; i < n; i++)
            {
                for (int tries = 0; tries < 30; tries++)
                {
                    Vector3 p;
                    if (i < inView)
                    {
                        float d = UnityEngine.Random.Range(FurnViewDistMin, FurnViewDistMax);
                        p = robotPos + fwd * d + right * UnityEngine.Random.Range(-0.45f, 0.45f) * d;
                    }
                    else
                    {
                        p = new Vector3(UnityEngine.Random.Range(-half, half), 0f, UnityEngine.Random.Range(-half, half));
                        if (Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(robotPos.x, 0, robotPos.z)) < FurnMinRobotDist) continue;
                    }
                    if (Mathf.Abs(p.x) > half || Mathf.Abs(p.z) > half) continue;
                    bool close = false;
                    foreach (var q in placed) if (Vector3.Distance(p, q) < FurnMinSpacing) { close = true; break; }
                    if (close) continue;
                    var prefab = furnitureManager.furniturePrefabs[UnityEngine.Random.Range(0, furnitureManager.furniturePrefabs.Length)];
                    var go = furnitureManager.SpawnAt(prefab, p, UnityEngine.Random.Range(0f, 360f));
                    if (go != null) foreach (var c in go.GetComponentsInChildren<Collider>()) furnitureColliders.Add(c);
                    placed.Add(p);
                    break;
                }
            }
            Physics.SyncTransforms();
            curFurnN = placed.Count;
            curFurnRedraws = redraw;
            SetRobotPose(robotPos, robotRot);
            if (ViewBlockedFraction() < BlockMaxFraction) return;
        }
        Debug.LogWarning("[EvalCapture] 가구가 시야를 가림 → 재배치 한도 초과 (seed " + seed + ")");
    }

    // 로봇 카메라 시야 격자 광선 중 가구에 0.6m 안에서 맞는 비율
    float ViewBlockedFraction()
    {
        if (robotCamera == null || furnitureColliders.Count == 0) return 0f;
        int blocked = 0, total = 0;
        for (int iy = 0; iy < 8; iy++)
        for (int ix = 0; ix < 12; ix++)
        {
            total++;
            var ray = robotCamera.ViewportPointToRay(new Vector3((ix + 0.5f) / 12f, (iy + 0.5f) / 8f, 0f));
            foreach (var hit in Physics.RaycastAll(ray, BlockNearDist))
                if (furnitureColliders.Contains(hit.collider)) { blocked++; break; }
        }
        return (float)blocked / total;
    }

    // 액체 후보점: 카메라와 수평 거리 0.5~1.5m, 카메라→점 사이에 가구 없음, 가구 발치(0.5m) 밖
    bool LiquidPointValid(Vector3 p)
    {
        if (robotCamera == null) return true;
        Vector3 cam = robotCamera.transform.position;
        float d = Vector2.Distance(new Vector2(cam.x, cam.z), new Vector2(p.x, p.z));
        if (d < liquidDistMin || d > LiquidDistMax) return false;
        if (furnitureColliders.Count == 0) return true;
        Vector3 target = p + Vector3.up * 0.02f;
        foreach (var hit in Physics.RaycastAll(cam, (target - cam).normalized, Vector3.Distance(cam, target)))
            if (furnitureColliders.Contains(hit.collider)) return false;
        foreach (var c in Physics.OverlapSphere(p, 0.5f))
            if (furnitureColliders.Contains(c)) return false;
        return true;
    }

    // ── 뷰포트 좌표 → 바닥 평면 교차 ─────────────────────────────────────────
    Vector3 ViewportToFloor(float vx, float vy)
    {
        if (robotCamera == null) return new Vector3(0f, 0.005f, 0f);
        Ray ray = robotCamera.ViewportPointToRay(new Vector3(vx, vy, 0f));
        var plane = new Plane(Vector3.up, new Vector3(0f, 0.005f, 0f));
        float enter;
        if (plane.Raycast(ray, out enter) && enter > 0.01f)
            return ray.GetPoint(enter);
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
        float side = Mathf.Clamp(PoseDeltaSide[poseIdx], -MaxSideOffset, MaxSideOffset);
        return basePos
             + (baseRot * Vector3.forward) * PoseDeltaFwd[poseIdx]
             + (baseRot * Vector3.right)   * side;
    }

    void SetRobotPose(Vector3 pos, Quaternion rot)
    {
        if (robotTransform == null) return;
        robotTransform.position = pos;
        robotTransform.rotation = rot;
    }

    // ── GT 통계 (top-origin 텍스처, r > 127 = 액체 픽셀) ────────────────────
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
        if (white > 0) { cx = (int)(sumX / white); cy = H - 1 - (int)(sumY / white); } // top-origin
    }

    // ── Y 반전 (D3D11 RT ReadPixels 보정) ────────────────────────────────────
    static void FlipTextureY(Texture2D tex)
    {
        int W = tex.width, H = tex.height;
        var pix = tex.GetRawTextureData<Color32>(); // RGBA32 전용
        for (int y = 0; y < H / 2; y++)
        {
            int rowA = y * W;
            int rowB = (H - 1 - y) * W;
            for (int x = 0; x < W; x++)
            {
                Color32 tmp = pix[rowA + x];
                pix[rowA + x] = pix[rowB + x];
                pix[rowB + x] = tmp;
            }
        }
        tex.Apply(false, false);
    }

    // ── check 이미지 저장 ─────────────────────────────────────────────────────
    IEnumerator SaveCheckImages()
    {
        Directory.CreateDirectory(CheckDir);
        yield return RunReplayInference(checkRgbPaths, checkPredMasks);

        for (int i = 0; i < checkRgbPaths.Count; i++)
        {
            string outPath = Path.Combine(CheckDir, "check_" + i.ToString("D3") + ".png");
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
            Debug.Log("[EvalCapture] Replay " + (i + 1) + "/" + rgbPaths.Count + ": pred=" + (cloned != null ? "ok" : "null"));
        }

        detector.inferenceEnabled = wasEnabled;
        detector.ClearExternalSourceTexture();
    }

    // check 이미지 합성: RGB + GT 초록 외곽선 + pred 빨강 외곽선
    // GT PNG 는 이미 top-origin 방향으로 저장돼 있으므로 변환 없이 그대로 사용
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

        // GT 외곽선 (초록) — top-origin 좌표 그대로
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
        sb.AppendLine("[EvalCapture] check 이미지 " + checkRgbPaths.Count + "장 저장:");
        for (int i = 0; i < checkRgbPaths.Count; i++)
            sb.AppendLine("  " + Path.Combine(CheckDir, "check_" + i.ToString("D3") + ".png"));
        sb.AppendLine("[EvalCapture] metadata.csv: " + CsvPath);

        // GT 비율 분포 (liquid 샘플만)
        var liquidRatios = checkGtRatios.Where(r => r > 0f).OrderBy(r => r).ToList();
        if (liquidRatios.Count > 0)
        {
            float med = liquidRatios[liquidRatios.Count / 2];
            sb.AppendLine(
                "[EvalCapture] gt_ratio 분포 (n=" + liquidRatios.Count + "): " +
                "min=" + (liquidRatios[0] * 100f).ToString("F2") + "% " +
                "mid=" + (med * 100f).ToString("F2") + "% " +
                "max=" + (liquidRatios[liquidRatios.Count - 1] * 100f).ToString("F2") + "%");
        }
        else
        {
            sb.AppendLine("[EvalCapture] gt_ratio 분포: 액체 샘플 없음");
        }

        Debug.Log(sb.ToString());
    }

    // ── CSV ───────────────────────────────────────────────────────────────────
    void AppendCsvRow(
        string style, int floorIdx, string floorKey, string floorName,
        int seed, int pose, bool hasLiquid,
        float gtRatio, int gtCx, int gtCy,
        float lDir, float lSpot, float lArea, float lPoint,
        bool headOn, float headIntensity, float ambientIntensity, string floorMat, float mbOpacity,
        float gtCenterErr,
        Vector3 robotPos, float robotYaw,
        Vector3 liquidPos, float liquidScale,
        SizeInfo size, bool gtEdge,
        float ev, bool dark, int furnN, int furnRedraws, float camHeight, float camPitch, string quality,
        bool skipped, string rgbPath, string gtPath)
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
            headOn.ToString(CultureInfo.InvariantCulture),
            Fmt(headIntensity),
            Fmt(ambientIntensity),
            EscCsv(floorMat),
            float.IsNaN(mbOpacity) ? "" : Fmt(mbOpacity),
            float.IsNaN(gtCenterErr) ? "" : gtCenterErr.ToString("0.#", CultureInfo.InvariantCulture),
            Fmt(robotPos.x), Fmt(robotPos.y), Fmt(robotPos.z), Fmt(robotYaw),
            Fmt(liquidPos.x), Fmt(liquidPos.y), Fmt(liquidPos.z),
            float.IsNaN(liquidScale) ? "" : Fmt(liquidScale),
            Fmt(size.target),
            hasLiquid ? size.iters.ToString(CultureInfo.InvariantCulture) : "",
            size.attempts.ToString(CultureInfo.InvariantCulture),
            size.ok.ToString(CultureInfo.InvariantCulture),
            gtEdge.ToString(CultureInfo.InvariantCulture),
            Fmt(ev), Fmt(CaptureExposure.BaseEv), dark.ToString(CultureInfo.InvariantCulture),
            furnN.ToString(CultureInfo.InvariantCulture), furnRedraws.ToString(CultureInfo.InvariantCulture),
            Fmt(camHeight), Fmt(camPitch), quality,
            skipped.ToString(CultureInfo.InvariantCulture),
            EscCsv(rgbPath), EscCsv(gtPath),
            useLightingModel ? Fmt(curLight.kelvin) : "", useLightingModel ? Fmt(curLight.ambient) : "",
            useLightingModel && curLight.headOn ? Fmt(curLight.headLevel) : "0",
            useLightingModel ? Fmt(curLight.awbStrength) : "",
            Fmt(curAe), Fmt(curGains.r), Fmt(curGains.g), Fmt(curGains.b), Fmt(curSigma * 255f),
            curLightRedraws.ToString(CultureInfo.InvariantCulture), float.IsNaN(curPreviewVis) ? "" : Fmt(curPreviewVis),
            hasLiquid ? (string.IsNullOrEmpty(curLiquidType) ? "water" : curLiquidType) : "",
            (negShown ? curNegs.Count : 0).ToString(CultureInfo.InvariantCulture),
            string.Join(";", curNegs.Select(h => h.kind.ToString())), string.Join(";", curNegDist.Select(Fmt)),
            string.Join(";", curNegs.Select(h => h.Seed.ToString(CultureInfo.InvariantCulture))), EscCsv(string.Join(";", curNegs.Select(h => h.Detail))),
            negEvalVariant.ToString(),
            robotCamera != null ? Fmt(Vector2.Distance(new Vector2(robotCamera.transform.position.x, robotCamera.transform.position.z), new Vector2(liquidPos.x, liquidPos.z))) : ""
        );
        File.AppendAllText(CsvPath, line + Environment.NewLine);
    }

    // ── 유틸 ──────────────────────────────────────────────────────────────────
    void EnsureDirectories()
    {
        // 매 실행마다 새 출력 폴더. 기존 출력은 삭제하지 않고 타임스탬프 폴더로 이름 변경
        // (Play 재진입 시 의도치 않게 이전 결과를 지우는 것 방지)
        if (Directory.Exists(OutRoot))
        {
            string backup = OutRoot + "_prev_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            Directory.Move(OutRoot, backup);
            Debug.Log("[EvalCapture] 기존 출력 이동: " + backup);
        }
        Directory.CreateDirectory(Path.Combine(OutRoot, "Metaball"));
        Directory.CreateDirectory(Path.Combine(OutRoot, "Flat"));
        Directory.CreateDirectory(Path.Combine(OutRoot, "Empty"));
        Directory.CreateDirectory(CheckDir);
    }

    void EnsureRgbTex(int w, int h)
    {
        if (captureRgbTex != null && captureRgbTex.width == w && captureRgbTex.height == h) return;
        if (captureRgbTex != null) Destroy(captureRgbTex);
        captureRgbTex = new Texture2D(w, h, TextureFormat.RGB24, false, false);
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
                case LightType.Rectangle:   area  += lt.intensity; break;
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
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    void OnDestroy()
    {
        if (useLightingModel) { CaptureLightingModel.Restore(); CaptureExposure.ResetIfAlive(); }
        if (captureRgbTex  != null) Destroy(captureRgbTex);
        if (gtMaskMaterial != null) Destroy(gtMaskMaterial);
        foreach (var t in checkPredMasks)
            if (t != null) Destroy(t);
    }
}
