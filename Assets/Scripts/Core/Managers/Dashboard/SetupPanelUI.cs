using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Setup page UI and configuration bridge.
/// SimulationDashboard calls this to apply UI settings to the runtime systems.
/// </summary>
[DisallowMultipleComponent]
public partial class SetupPanelUI : MonoBehaviour
{
    // ?? 諛붾떏 ???????????????????????????????????????????????????????????
    [Header("Floor")]
    [Range(0, 4)] public int selectedFloorIndex;

    // ?? ?≪껜 ???????????????????????????????????????????????????????????
    [Header("Liquid")]
    public string[] liquidLabels = { "물", "콜라" };
    [Range(0, 3)]  public int  selectedLiquidIndex;
    [SerializeField] bool[] selectedLiquidTypeFlags = { true, true };
    [Range(1, 20)] public int  configuredLiquidCount = 3;

    // ?? 議곕챸 ???????????????????????????????????????????????????????????
    [Header("Lighting")]
    [Range(0f, 1f)] public float   lightIntensity01 = 0.5f;
    [Range(0, 3)]   public int     selectedLightBrightnessIndex = 2;
    public float[]  lightBrightnessPresetValues  = { 0.15f, 0.35f, 0.7f, 1f };
    public string[] lightBrightnessPresetLabels  = { "매우 어두움", "어두움", "밝음", "매우 밝음" };
    public int[]    lightBrightnessPresetLux     = { 30, 100, 300, 500 };
    public Vector2  lightIntensityRange      = new Vector2(0f, 3.2f);
    public Vector2  ambientIntensityRange    = new Vector2(0f, 1.35f);
    public Vector2  reflectionIntensityRange = new Vector2(0f, 0.75f);
    public Color    darkAmbientColor   = new Color(0.003f, 0.004f, 0.006f, 1f);
    public Color    brightAmbientColor = Color.white;
    public Vector2  liquidExposureRange = new Vector2(0.32f, 1f);
    public LightingTemperatureMode lightingTemperatureMode = LightingTemperatureMode.Neutral;

    // ?? 媛援????????????????????????????????????????????????????????????
    [Header("Furniture")]
    [Range(0, 20)] public int configuredFurnitureCount = 3;

    // ?? 諛??ш린 ????????????????????????????????????????????????????????
    [Header("Room Size")]
    [Range(0, 2)] public int selectedRoomSizeIndex = 2;

    // ?? ?쒕??덉씠???숈옉 ????????????????????????????????????????????????
    [Header("Simulation Flow")]
    public bool disableSimulationSpeedControl          = true;
    public bool lockResultPageUntilSimulationComplete  = true;
    public bool requireManualContinueAfterDetection    = true;
    [Tooltip("If enabled, the simulation resumes automatically after the detection hold state.")]
    public bool autoResumeAfterDetectionInSimulation   = true;
    [Min(0f), Tooltip("Detection hold time in seconds before automatic resume.")]
    public float autoResumeAfterDetectionDelay         = 1f;
    public bool stopRobotWhenOnnxDetectsLiquid         = true;
    public bool pauseSimulationWhenOpeningResult       = true;
    [Range(0, 4)] public int selectedSimulationSpeedIndex;
    [Range(0, 2)] public int selectedOverlayModeIndex = 0; // 湲곕낯媛? Box 紐⑤뱶 (Mask??ONNX 鍮꾧탳 ??紐낆떆???좏깮)

    // ?? 諛곗튂 ?쒕??덉씠??????????????????????????????????????????????????
    [Header("Batch Simulation")]
    public bool batchModeEnabled = false;
    [Range(1, 100)] public int   configuredIterations     = 5;
    [Tooltip("반복 테스트: 회차 i 의 시드 = 시작 시드 + i")]
    public int   repeatBaseSeed       = 1000;
    public bool  repeatRandomRoom     = false;
    public bool  repeatRandomNegatives = true;
    [Range(0, 3)] public int repeatMaxNegatives = 3;
    [Min(10f)] public float repeatTimeLimitSeconds = 300f;
    [Tooltip("켜면 회차 시간 제한을 방 크기에 비례(4x4 150s · 8x8 300s · 12x12 600s, 시뮬레이션 시간)")]
    public bool  repeatTimeLimitByRoom = true;
    public bool  repeatRandomFurniture = false;
    [Tooltip("시간 일관성 필터: 최근 3회 추론 중 2회 이상 같은 바닥 위치(15cm)에서 감지될 때만 감지 확정·마스크 표시")]
    // 11/26 N=10 비교(같은 추론): 오탐률 0.23%→0.11%, 오탐 사건률 0.30%→0.10%, 첫 감지 지연 +0.07s → 기본 켬
    public bool  temporalFilterEnabled = true;
    [Tooltip("반복 테스트 빠른 모드: 탑뷰 렌더 끔·화면 글자 1초 간격·프레임 상한 120(로봇 카메라·추론·채점만 유지)")]
    public bool  repeatFastMode = false;
    [Tooltip("이번 실행에 백그라운드 부하(게임 등)가 있음을 config.json·요약에 표시(FPS·지연은 참고용)")]
    public bool  repeatBackgroundLoad = false;
    [Tooltip("켜면 같은 설정으로 필터 끔 → 필터 켬 두 세트를 연달아 실행")]
    public bool  repeatFilterBoth = false;
    [Tooltip("켜면 액체를 예전처럼 로봇 시작 기준 경로 앞쪽 35% 에 우선 배치(끄면 경로 전체에 고르게)")]
    public bool  liquidOnEarlyPathOnly = false;
    [Tooltip("로봇 판단 방식: 켜면 모델 예측(필터 확정 감지)으로 접근·정지·확정, 끄면 정답 위치 기반 근접(이전 방식)")]
    public bool  decisionByPrediction = true;
    [Tooltip("반복 테스트 바닥 잡동사니 최대 수(회차마다 0~N 랜덤, Poly Haven 실물 11종 중 중복 없이)")]
    [Range(0, 11)] public int repeatMaxClutter = 0;
    [Tooltip("켜면 잡동사니를 0~N 랜덤이 아니라 항상 N개")]
    public bool  repeatClutterFixed = false;
    public bool  repeatUseRoomDensity = true;
    [Range(0.5f, 2f)] public float repeatDensity = 1f;
    [Range(0, 20)] public int repeatMaxFurniture = 3;
    [Tooltip("회차마다 frame_log.csv·infer_log.csv 저장(outputs/runs/<날짜시각>/iter_XX/)")]
    public bool  repeatWriteFrameLogs = false;
    [Tooltip("반복 배속(Time.timeScale, 로봇 속도는 그대로). 추론 목표는 시뮬레이션 초당 30회 = 실제 30·배속 회/s")]
    [Range(1, 4)] public int repeatTimeScale = 1;
    [Tooltip("초당 추론 목표(1~30). SimulationManager.segmentationTargetHz 로 적용")]
    [Range(1f, 30f)] public float configuredInferenceRate = 30f;
    [Range(0f, 1f)] public float batchLightIntensityMin01 = 0.35f;
    [Range(0f, 1f)] public float batchLightIntensityMax01 = 0.75f;
    [Range(0, 20)]  public int   batchFurnitureCountMin   = 2;
    [Range(0, 20)]  public int   batchFurnitureCountMax   = 6;
    [Range(1, 5)]   public int   batchLiquidCountMin      = 1;
    [Range(1, 5)]   public int   batchLiquidCountMax      = 3;

    // ?? ???덊띁?곗뒪 ????????????????????????????????????????????????????
    [Header("References")]
    public LightingManager                         lightingManager;
    public LiquidManager                        liquidRandomizer;
    public FurnitureManager                     furnitureRandomizer;
    public FloorManager                         floorRandomizer;
    public RoomSizeManager                         roomSizeManager;
    public RobotViewSegmentationSentisDetector     segmentationDetector;
    public SimulationManager                       simulationManager;

    // ?? UI ?? ONNX 紐⑤뜽 ????????????????????????????????????????????????
    [Header("UI - ONNX Model")]
    [SerializeField] Text    modelFileText;
    [SerializeField] Text             inputResolutionText;
    [SerializeField] TMPro.TMP_Dropdown resolutionDropdown;
    [SerializeField] Text             onnxSetupStatusText;
    [SerializeField] Text    probabilityThresholdText;
    [SerializeField] Image[] stopOnDetectChipsArray = new Image[0];
    [SerializeField] Image[] robotLightChipsArray   = new Image[0];
    [SerializeField] Text    minPixelRatioText;
    [SerializeField] Slider  minPixelRatioSlider;
    [SerializeField] Slider  probabilityThresholdSlider;
    [SerializeField] Slider  inferenceIntervalSlider;
    [SerializeField] Text    inferenceIntervalText;
    [SerializeField] Image[] modelSlotChipsArray   = new Image[0];
    [SerializeField] Image[] overlayModeChipsArray = new Image[0];

    // ?? UI ?? 諛곗튂 ?щ씪?대뜑 (?먮룞 ?먯깋 ??Inspector 誘몄뿰寃????고??꾩뿉 FindBatchSliders() ?먯깋) ??
    [Header("UI - Batch Sliders")]
    [SerializeField] Slider batchLightMinSlider;
    [SerializeField] Slider batchLightMaxSlider;
    [SerializeField] Slider batchFurnitureMinSlider;
    [SerializeField] Slider batchFurnitureMaxSlider;
    [SerializeField] Slider batchLiquidMinSlider;
    [SerializeField] Slider batchLiquidMaxSlider;
    [SerializeField] Slider iterationCountSlider;

    // ?? UI ?? ?섍꼍 ?????????????????????????????????????????????????????
    [Header("UI - Environment")]
    [SerializeField] Image[]     lightBrightnessChipsArray = new Image[0];
    [SerializeField] Image[]     roomSizeChipsArray        = new Image[0];
    [SerializeField] Text        lightIntensityText;
    [SerializeField] Slider      lightIntensitySlider;
    [SerializeField] Text        furnitureCountText;
    [SerializeField] Slider      furnitureCountSlider;
    [SerializeField] GameObject  colorTempSliderRow;
    [SerializeField] Slider      colorTempSlider;
    [SerializeField] Text        colorTempKelvinText;
    [SerializeField] Image[]     temperatureChipsArray = new Image[0];
    [SerializeField] Image[]     floorChipsArray       = new Image[0];

    // ?? UI ?? ?≪껜 ?????????????????????????????????????????????????????
    [Header("UI - Liquid")]
    [SerializeField] Slider      liquidCountSlider;
    [SerializeField] Text        liquidCountText;
    [SerializeField] Image[]     liquidChipsArray    = new Image[0];
    [SerializeField] Image[]     batchModeChipsArray = new Image[0];
    [SerializeField] GameObject  batchIterationRow;
    [SerializeField] Text        batchIterationText;
    [SerializeField] GameObject  batchSettingsRoot;
    [SerializeField] Text        batchLightMinText;
    [SerializeField] Text        batchLightMaxText;
    [SerializeField] Text        batchFurnitureMinText;
    [SerializeField] Text        batchFurnitureMaxText;
    [SerializeField] Text        batchLiquidMinText;
    [SerializeField] Text        batchLiquidMaxText;
    [SerializeField] public Image[] speedChipsArray = new Image[0];

    // ?? ?됱긽 ?곸닔 ??????????????????????????????????????????????????????
    static readonly Color Active        = new Color(0.10f, 0.10f, 0.10f, 1f);
    static readonly Color Surface       = Color.white;
    static readonly Color Chrome        = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color TextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);

    // ?? ?대? ?곹깭 ??????????????????????????????????????????????????????
    readonly List<Image> modelSlotChips      = new List<Image>();
    readonly List<Image> overlayModeChips    = new List<Image>();
    readonly List<Image> lightBrightnessChips = new List<Image>();
    readonly List<Image> roomSizeChips       = new List<Image>();
    readonly List<Image> temperatureChips    = new List<Image>();
    readonly List<Image> floorChips          = new List<Image>();
    readonly List<Image> liquidChips         = new List<Image>();
    readonly List<Image> speedChips          = new List<Image>();
    readonly List<Image> batchModeChips      = new List<Image>();
    readonly List<Image> stopOnDetectChips   = new List<Image>();
    readonly List<Image> robotLightChips     = new List<Image>();
    int selectedRobotLightIndex = 1; // 湲곕낯 OFF

    static readonly int[] ResolutionOptions  = { 256, 512, 1024 };
    int selectedResolutionIndex = 1; // 湲곕낯 512

    bool  fixedColorTemperatureEnabled;
    float fixedColorTemperatureK = 5000f;
    GameObject[] cachedLiquidPrefabs;
    public LiquidManager.LiquidStyle configuredLiquidStyle = LiquidManager.LiquidStyle.Flat;

    // ?? Unity ?쇱씠?꾩궗?댄겢 ?????????????????????????????????????????????
    void Awake()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();
    }

    void Start()
    {
        BindSceneReferences();
        AddMissingModelChips();
        ResolveBatchModeUiReferences();
        PopulateChipLists();
        WireChipButtonsAtRuntime();
        InitSliders();
        InitResolutionDropdown();

        // 湲곕낯媛?媛뺤젣: 媛먯? ???뺤? = ON
        // (??吏곷젹???ㅼ뿼?쇰줈 false媛 ??λ릺???덉뼱????긽 ON?쇰줈 ?쒖옉)
        stopRobotWhenOnnxDetectsLiquid = true;

        // 湲곕낯媛?媛뺤젣: ?⑥씪 ?ㅽ뻾 紐⑤뱶
        batchModeEnabled = false;

        setupViewInitialized = true;
        BuildSetupView();
        Refresh();

        // ?뚮젅??紐⑤뱶 ?쒖옉 ??CeilLight ???숈쟻 議곕챸??base intensity瑜??ъ벙泥?
        // LightingManager.Start()?먯꽌 RandomizeLighting()???ㅽ뻾?섏?留? ?ъ뿉 ??λ맂
        // ?곹깭媛 ?щ컮瑜몄? ?뺤씤?섍린 ?꾪빐 諛??ш린瑜??ъ쟻?⑺븳 ??base 媛뺣룄瑜?媛깆떊?쒕떎.
        if (roomSizeManager != null) {
            int[] sizes = { 4, 8, 12 };
            roomSizeManager.ApplySize(sizes[Mathf.Clamp(selectedRoomSizeIndex, 0, 2)]);
        }
        if (lightingManager != null)
            lightingManager.RecaptureAndApply(); LiveLightingModel.MarkDirty();
    }

    /// <summary>
    /// Inspector onClick????젣??SimulationDashboardUI瑜?媛由ы궗 寃쎌슦瑜??鍮꾪빐
    /// 紐⑤뱺 移?踰꾪듉???고???由ъ뒪?덈? 異붽??⑸땲??
    /// UnityEvents??以묐났 由ъ뒪?덈? ?꾩쟻?섏? ?딆쑝誘濡?留?Start留덈떎 異붽??대룄 ?덉쟾?⑸땲??
    /// </summary>
    void WireChipButtonsAtRuntime()
    {
        AddChipListeners(modelSlotChipsArray,       SwitchModelSlot);
        AddChipListeners(overlayModeChipsArray,     SelectOverlayMode);
        AddChipListeners(lightBrightnessChipsArray, SelectLightBrightnessPreset);
        AddChipListeners(roomSizeChipsArray,        SelectRoomSize);
        AddChipListeners(temperatureChipsArray,     SelectTemperatureMode);
        AddChipListeners(floorChipsArray,           SelectFloor);
        AddChipListeners(liquidChipsArray,          index => SelectLiquid(index + 1));
        AddChipListeners(batchModeChipsArray,       SelectBatchMode);
        AddChipListeners(stopOnDetectChipsArray,    SelectStopOnDetect);
        AddChipListeners(robotLightChipsArray,      SelectRobotLight);
    }

    void AddMissingModelChips()
    {
        var labels = setupModelLabels = segmentationDetector?.GetModelSlotLabels();
        if (labels == null || labels.Length == 0 || modelSlotChipsArray.Length == 0)
            return;

        Image template = modelSlotChipsArray[0];
        var chips = new Image[labels.Length];
        for (int i = 0; i < chips.Length; i++)
        {
            var chip = i < modelSlotChipsArray.Length
                ? modelSlotChipsArray[i]
                : Instantiate(template, template.transform.parent);
            chips[i] = chip;
            chip.name = "ModelSlot_" + i;
            SetSetupButtonLabel(chip, labels[i] == DefaultModelLabel ? labels[i] + " (기본)" : labels[i]);
        }
        modelSlotChipsArray = chips;
    }

    /// <summary>기본 모델 슬롯 라벨(칩에 "(기본)" 표시). R5 에서 C3 → C5c</summary>
    public const string DefaultModelLabel = "C5c";

    void AddChipListeners(Image[] chips, System.Action<int> action)
    {
        for (int i = 0; i < chips.Length; i++) {
            if (chips[i] == null) continue;
            var btn = chips[i].GetComponent<Button>();
            // Scene buttons can already invoke the dashboard delegates. In particular,
            // calling a liquid toggle twice would undo the user's selection.
            if (btn == null || HasPersistentClick(btn)) continue;
            int idx = i; // ?대줈? 罹≪쿂
            btn.onClick.AddListener(() => action(idx));
        }
    }

    void InitResolutionDropdown()
    {
        if (resolutionDropdown == null) return;
        // ?듭뀡? ?먮뵒?곗뿉??吏곸젒 ?ㅼ젙. ?고??꾩뿉??由ъ뒪???곌껐 + 湲곕낯媛믩쭔 ?명똿.
        resolutionDropdown.onValueChanged.RemoveAllListeners();
        resolutionDropdown.onValueChanged.AddListener(SelectResolution);
        resolutionDropdown.SetValueWithoutNotify(selectedResolutionIndex);
    }

    void InitSliders()
    {
        configuredFurnitureCount = Mathf.Clamp(configuredFurnitureCount, 0, 20);
        configuredLiquidCount    = Mathf.Clamp(configuredLiquidCount,    1, 20);

        if (furnitureCountSlider != null) {
            furnitureCountSlider.onValueChanged.RemoveListener(OnFurnitureCountChangedInternal);
            furnitureCountSlider.value = configuredFurnitureCount / 20f;
            furnitureCountSlider.onValueChanged.AddListener(OnFurnitureCountChangedInternal);
        }
        if (liquidCountSlider != null) {
            liquidCountSlider.onValueChanged.RemoveListener(OnLiquidCountChangedInternal);
            liquidCountSlider.value = (configuredLiquidCount - 1) / 19f;
            liquidCountSlider.onValueChanged.AddListener(OnLiquidCountChangedInternal);
        }
        if (furnitureCountText != null) furnitureCountText.text = configuredFurnitureCount.ToString();
        if (liquidCountText    != null) liquidCountText.text    = configuredLiquidCount.ToString();
    }

    void OnFurnitureCountChangedInternal(float v) => OnFurnitureCountChanged(v);
    void OnLiquidCountChangedInternal(float v)    => OnLiquidCountChanged(v);

    void PopulateChipLists()
    {
        ResolveBatchModeUiReferences();
        CopyToList(modelSlotChipsArray,        modelSlotChips);
        CopyToList(overlayModeChipsArray,      overlayModeChips);
        CopyToList(lightBrightnessChipsArray,  lightBrightnessChips);
        CopyToList(roomSizeChipsArray,         roomSizeChips);
        CopyToList(temperatureChipsArray,      temperatureChips);
        CopyToList(floorChipsArray,            floorChips);
        CopyToList(liquidChipsArray,           liquidChips);
        CopyToList(speedChipsArray,            speedChips);
        CopyToList(batchModeChipsArray,        batchModeChips);
        CopyToList(stopOnDetectChipsArray,     stopOnDetectChips);
        CopyToList(robotLightChipsArray,       robotLightChips);
    }

    static void CopyToList(Image[] src, List<Image> dst)
    {
        dst.Clear();
        if (src == null) return;
        foreach (var img in src) { if (img != null) dst.Add(img); }
    }

    void ResolveBatchModeUiReferences()
    {
        if (NeedsChipResolve(batchModeChipsArray, 2)) {
            // 오브젝트 이름으로 먼저(아래 글자 비교는 소스 인코딩이 깨져 있어 맞지 않음)
            var sChip = FindChildTransformIncludingInactive(transform, "Chip_단일");
            var bChip = FindChildTransformIncludingInactive(transform, "Chip_반복");
            if (sChip != null && bChip != null) batchModeChipsArray = new[] { sChip.GetComponent<Image>(), bChip.GetComponent<Image>() };
        }
        if (NeedsChipResolve(batchModeChipsArray, 2)) {
            Image singleChip = FindButtonImageByText("?⑥씪");
            Image batchChip  = FindButtonImageByText("諛섎났");
            if (singleChip != null || batchChip != null)
                batchModeChipsArray = new[] { singleChip, batchChip };
        }

        if (batchIterationRow == null) {
            var iterRow = FindChildTransformIncludingInactive(transform, "BatchIterRow");
            if (iterRow != null) batchIterationRow = iterRow.gameObject;
        }

        if (batchSettingsRoot == null) {
            var batchRoot = FindChildTransformIncludingInactive(transform, "BatchSettingsRoot");
            if (batchRoot != null) batchSettingsRoot = batchRoot.gameObject;
        }
    }

    static bool NeedsChipResolve(Image[] chips, int minCount)
    {
        if (chips == null || chips.Length < minCount) return true;
        for (int i = 0; i < minCount; i++)
            if (chips[i] == null) return true;
        return false;
    }

    Image FindButtonImageByText(string label)
    {
        var buttons = GetComponentsInChildren<Button>(true);
        foreach (var btn in buttons) {
            if (btn == null) continue;
            if (!ButtonHasLabel(btn, label)) continue;

            var targetImage = btn.targetGraphic as Image;
            if (targetImage != null) return targetImage;

            var image = btn.GetComponent<Image>();
            if (image != null) return image;
        }
        return null;
    }

    static bool ButtonHasLabel(Button button, string label)
    {
        var text = button.GetComponentInChildren<Text>(true);
        if (text != null && text.text.Trim() == label) return true;

        var tmpText = button.GetComponentInChildren<TMPro.TMP_Text>(true);
        return tmpText != null && tmpText.text.Trim() == label;
    }

    public void BindSceneReferences()
    {
        if (simulationManager    == null) simulationManager    = FindAnyObjectByType<SimulationManager>();
        if (lightingManager      == null) lightingManager      = FindAnyObjectByType<LightingManager>();
        if (liquidRandomizer     == null) liquidRandomizer     = FindAnyObjectByType<LiquidManager>();
        if (furnitureRandomizer  == null) furnitureRandomizer  = FindAnyObjectByType<FurnitureManager>();
        if (floorRandomizer      == null) floorRandomizer      = FindAnyObjectByType<FloorManager>();
        if (roomSizeManager      == null) roomSizeManager      = FindAnyObjectByType<RoomSizeManager>();
        if (segmentationDetector == null) segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();

        if (simulationManager != null) {
            lightingManager      ??= simulationManager.lightingManager;
            liquidRandomizer     ??= simulationManager.liquidRandomizer;
            furnitureRandomizer  ??= simulationManager.furnitureRandomizer;
            floorRandomizer      ??= simulationManager.floorRandomizer;
            segmentationDetector ??= simulationManager.robotViewSegmentationDetector;
        }

        // ?щ씪?대뜑 ?먮룞 ?먯깋 (Inspector 誘몄뿰寃???
        // Resources.FindObjectsOfTypeAll ?ъ슜 ??鍮꾪솢??GameObject???먯깋 媛??(鍮뚮뱶 ???
        if (minPixelRatioSlider == null)
            minPixelRatioSlider = FindSliderUnderAncestor("Label_Min Pixel Ratio", "SliderRow/Slider");

        if (probabilityThresholdSlider == null)
            probabilityThresholdSlider = FindSliderUnderAncestor("Label_Probability Threshold", "SliderRow/Slider");

        // ?щ씪?대뜑 踰붿쐞쨌珥덇린媛??ㅼ젙 + onValueChanged ?고????곌껐
        // ?쒖꽌: RemoveListener ??踰붿쐞 ?ㅼ젙 ??SetValueWithoutNotify ??AddListener
        // (踰붿쐞 ?ㅼ젙 ??湲곗〈 由ъ뒪?덇? ?섎룄移??딄쾶 諛쒗솕?섎뒗 寃껋쓣 諛⑹?)
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        if (minPixelRatioSlider != null) {
            minPixelRatioSlider.onValueChanged.RemoveListener(OnMinPixelRatioChanged);
            minPixelRatioSlider.minValue = 0f;
            minPixelRatioSlider.maxValue = 0.05f;
            minPixelRatioSlider.SetValueWithoutNotify(config != null ? Mathf.Clamp(config.minLiquidPixelRatio, 0f, 0.05f) : 0.005f);
            minPixelRatioSlider.onValueChanged.AddListener(OnMinPixelRatioChanged);
        }
        if (probabilityThresholdSlider != null) {
            probabilityThresholdSlider.onValueChanged.RemoveListener(OnProbabilityThresholdChanged);
            probabilityThresholdSlider.minValue = 0.1f;
            probabilityThresholdSlider.maxValue = 1f;
            probabilityThresholdSlider.SetValueWithoutNotify(config != null ? config.probabilityThreshold : 0.55f);
            probabilityThresholdSlider.onValueChanged.AddListener(OnProbabilityThresholdChanged);
        }

        // ?щ씪?대뜑瑜?LightingManager globalBrightnessScale/globalColorTemperature濡?珥덇린??
        if (lightingManager != null) {
            // 吏곷젹???ㅼ뿼 諛⑹?: 0 ?먮뒗 鍮꾩젙??sentinel 媛믪쓣 洹몃?濡??쎌뼱 ?곸슜?섎㈃
            // ApplyGlobalBrightness(0) / ApplyGlobalColorTemperature(0) 媛 ?몄텧?섏뼱
            // ?ъ떆?묐쭏??媛믪씠 0?쇰줈 怨좎갑?섎뒗 踰꾧렇媛 諛쒖깮?? ?쎈뒗 履쎌뿉??諛⑹뼱.
            float safeBrightness = lightingManager.globalBrightnessScale;
            if (safeBrightness < 0.01f) safeBrightness = 1f;
            float initBrightness01 = ResolveLightBrightnessPresetValue(selectedLightBrightnessIndex);   // 내부 밝기 단계(기본 '밝음')와 슬라이더·라벨을 일치시킴 (예전: 장면 밝기 배율 × 0.5 → 라벨 '어두움'과 단계 '밝음'이 엇갈림)
            if (lightIntensitySlider != null) {
                lightIntensitySlider.onValueChanged.RemoveListener(OnLightIntensityChanged);
                lightIntensitySlider.SetValueWithoutNotify(Mathf.Clamp01(initBrightness01));
                lightIntensitySlider.onValueChanged.AddListener(OnLightIntensityChanged);
                // 밝기 조명 모델은 슬라이더를 놓을 때만 적용(끌 때마다 라이트맵을 다시 계산하지 않게)
                var hook = lightIntensitySlider.GetComponent<SliderReleaseNotifier>();
                if (hook == null) hook = lightIntensitySlider.gameObject.AddComponent<SliderReleaseNotifier>();
                hook.onPress = () => brightnessDragging = true;
                hook.onRelease = () => { brightnessDragging = false; ApplyLightOverride(false); };
            }
            lightIntensity01 = Mathf.Clamp01(initBrightness01);

            float safeTemp = lightingManager.globalColorTemperature;
            if (safeTemp <= 1000f) safeTemp = 4500f;
            fixedColorTemperatureK = safeTemp;
            fixedColorTemperatureEnabled = true;
            if (colorTempSlider != null) {
                colorTempSlider.onValueChanged.RemoveListener(OnColorTempChanged);
                colorTempSlider.SetValueWithoutNotify(
                    Mathf.InverseLerp(1000f, 10000f, safeTemp));
                colorTempSlider.onValueChanged.AddListener(OnColorTempChanged);
            }

            // 珥덇린 諛앷린 + ?됱삩?꾨? 利됱떆 ?ъ뿉 ?곸슜
            ApplyLightOverride(true);
        }

        if (cachedLiquidPrefabs == null && liquidRandomizer != null)
            cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;

        // 諛곗튂 ?щ씪?대뜑 ?먮룞 ?먯깋 + ?고???由ъ뒪???곌껐
        FindBatchSliders();
        WireBatchSliders();
    }

    // ?? 媛깆떊 ??????????????????????????????????????????????????????????
    public void Refresh()
    {
        // ?щ씪?대뜑 ?ㅼ젣 ?꾩튂濡??꾨뱶媛??숆린??(吏곷젹???ㅼ뿼 諛⑹?)
        if (lightIntensitySlider != null) { lightIntensity01 = lightIntensitySlider.value; SyncBrightnessIndexToSlider(); }
        if (colorTempSlider != null) fixedColorTemperatureK =
            Mathf.Round(Mathf.Lerp(1000f, 10000f, colorTempSlider.value) / 100f) * 100f;

        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();

        var config = segmentationDetector != null ? segmentationDetector.config : null;
        string modelLabel = config != null
            ? config.modelType + ": " + (config.modelAsset != null ? config.modelAsset.name + ".onnx" : "ONNX not assigned")
            : "ONNX not assigned";
        int displayResolution = ResolveSelectedDisplayResolution();

        if (modelFileText        != null) modelFileText.text        = modelLabel;
        if (inputResolutionText  != null) inputResolutionText.text  = displayResolution + " x " + displayResolution + " (ONNX 512 x 512)";
        if (onnxSetupStatusText  != null) onnxSetupStatusText.text  = ResolveOnnxShortStatus();
        if (probabilityThresholdText != null) probabilityThresholdText.text = config != null ? config.probabilityThreshold.ToString("F2") : "0.50";
        if (minPixelRatioText        != null) minPixelRatioText.text        = config != null ? config.minLiquidPixelRatio.ToString("F4") : "0.0050";
        // ?щ씪?대뜑 ?꾩튂??BindSceneReferences()?먯꽌 珥덇린?뷀븯怨?onValueChanged 由ъ뒪?덈줈 ?좎?.
        // Refresh?먯꽌 留??꾨젅??SetValueWithoutNotify瑜??몄텧?섎㈃ ?쒕옒洹멸? 諛⑺빐?섎?濡??몄텧?섏? ?딆쓬.
        float curRate     = Mathf.Clamp(configuredInferenceRate, 1f, 30f);
        if (inferenceIntervalText != null) inferenceIntervalText.text = Mathf.RoundToInt(curRate) + "/s";
        if (inferenceIntervalSlider != null)
            inferenceIntervalSlider.SetValueWithoutNotify(Mathf.Clamp01(Mathf.InverseLerp(1f, 30f, curRate)));
        RefreshRepeatOptions();
        if (lightIntensityText       != null) lightIntensityText.text       = ResolveLightBrightnessLabel(lightIntensity01);
        if (colorTempKelvinText      != null) colorTempKelvinText.text      = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        if (liquidCountText          != null) liquidCountText.text          = configuredLiquidCount.ToString();
        if (furnitureCountText       != null) furnitureCountText.text       = configuredFurnitureCount.ToString();
        if (batchIterationText       != null) batchIterationText.text       = configuredIterations.ToString();
        if (batchIterationRow        != null) batchIterationRow.SetActive(false);   // 예전 반복 줄 — 코드로 만든 RepeatOptions 로 대체
        if (batchSettingsRoot        != null) batchSettingsRoot.SetActive(false);
        RefreshBatchSettingsTexts();

        RefreshChips(lightBrightnessChips, selectedLightBrightnessIndex);
        RefreshChips(roomSizeChips,        selectedRoomSizeIndex);
        RefreshChips(temperatureChips,     fixedColorTemperatureEnabled ? -1 : TemperatureModeToChipIndex(lightingTemperatureMode));
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(true); // ??긽 ?쒖떆
        RefreshChips(floorChips,       selectedFloorIndex);
        RefreshLiquidTypeChips();
        RefreshChips(speedChips,       selectedSimulationSpeedIndex);
        if (disableSimulationSpeedControl) RefreshDisabledChips(speedChips);

        int activeSlot = segmentationDetector != null ? segmentationDetector.activeSlotIndex : -1;
        RefreshChips(modelSlotChips,     activeSlot >= 0 ? activeSlot : 0);
        RefreshChips(overlayModeChips,   selectedOverlayModeIndex);
        RefreshChips(stopOnDetectChips,  stopRobotWhenOnnxDetectsLiquid ? 0 : 1);
        RefreshBatchModeChips();
        RefreshChips(robotLightChips,    RobotLightOn ? 0 : 1);
        if (resolutionDropdown != null) resolutionDropdown.SetValueWithoutNotify(selectedResolutionIndex);
        RefreshSetupView();

        // ?щ씪?대뜑 媛믪쓣 ??議곕챸??利됱떆 諛섏쁺 ??temperature???ъ슜??議곗옉 ?쒖뿉留?蹂寃?
        ApplyLightOverride(false);
    }

    // ?? ONNX ?댁긽???좏깮 ??????????????????????????????????????????????
    public void SelectResolution256() => SelectResolution(0);
    public void SelectResolution512() => SelectResolution(1);
    public void SelectResolution1024() => SelectResolution(2);

    public void SelectResolution(int index)
    {
        if (index < 0 || index >= ResolutionOptions.Length) return;
        selectedResolutionIndex = index;

        int res = ResolutionOptions[index];
        ApplyRobotViewDisplayResolution(res);
        ForceOnnxInputResolution512(reinitialize: true);
        Debug.Log("[Setup] Robot View display resolution changed: " + res + "x" + res + " / ONNX input fixed at 512x512");
        Refresh();
    }

    int ResolveSelectedDisplayResolution()
    {
        int index = Mathf.Clamp(selectedResolutionIndex, 0, ResolutionOptions.Length - 1);
        return ResolutionOptions[index];
    }

    void ApplyRobotViewDisplayResolution(int resolution)
    {
        RobotDownCameraController controller = simulationManager != null
            ? simulationManager.robotDownCamera
            : Object.FindAnyObjectByType<RobotDownCameraController>();
        if (controller != null) {
            controller.ApplyDisplayTextureResolution(resolution);
        }

        if (simulationManager != null) {
            simulationManager.datasetExportResolution = new Vector2Int(resolution, resolution);
        }
    }

    void ForceOnnxInputResolution512(bool reinitialize)
    {
        var det = segmentationDetector;
        if (det == null && simulationManager != null) det = simulationManager.robotViewSegmentationDetector;
        if (det == null || det.config == null) {
            return;
        }

        det.config.inputResolution = new Vector2Int(512, 512);
        det.config.fallbackInputResolution = new Vector2Int(512, 512);
        det.config.autoDetectInputResolution = false;
        if (reinitialize) {
            det.Initialize();
        }
    }

    // ?? 諛붾떏 ?좏깮 ??????????????????????????????????????????????????????
    public void SelectRandomFloor()      => SelectFloor(0); // Plank04
    public void SelectIndoorTileFloor()  => SelectFloor(1); // Interior Tile
    public void SelectFineGraniteFloor() => SelectFloor(2); // Fine Granite Tile
    public void SelectLaminateFloor()    => SelectFloor(3); // Laminate03

    public void SelectFloor(int index)
    {
        selectedFloorIndex = index;
        RefreshChips(floorChips, index);
        ApplyConfiguredFloor();
    }

    public void ApplyConfiguredFloor()
    {
        if (floorRandomizer == null) return;
        floorRandomizer.ApplyMaterialIndex(selectedFloorIndex);
    }

    // ?? 諛??ш린 ?좏깮 ???????????????????????????????????????????????????
    public void SelectRoom4x4()   => SelectRoomSize(0);
    public void SelectRoom8x8()   => SelectRoomSize(1);
    public void SelectRoom12x12() => SelectRoomSize(2);

    public void SelectRoomSize(int index)
    {
        selectedRoomSizeIndex = Mathf.Clamp(index, 0, 2);
        RefreshChips(roomSizeChips, selectedRoomSizeIndex);
        if (roomSizeManager != null) {
            int[] sizes = { 4, 8, 12 };
            roomSizeManager.ApplySize(sizes[selectedRoomSizeIndex]);
        }
        // 諛??ш린 蹂寃???CeilLight媛 ?ъ깮?깅릺誘濡?base intensities ?ъ벙泥????ъ쟻??
        if (lightingManager != null)
            { lightingManager.RecaptureAndApply(); LiveLightingModel.MarkDirty(); ApplyLightOverride(false); }   // 조명 모델(어두움·로봇 라이트) 다시 적용
    }

    // ?? 媛먯? ???뺤? ???????????????????????????????????????????????????
    public void SelectStopOnDetectOn()  => SelectStopOnDetect(0);
    public void SelectStopOnDetectOff() => SelectStopOnDetect(1);

    public void SelectStopOnDetect(int index)
    {
        stopRobotWhenOnnxDetectsLiquid = (index == 0);
        RefreshChips(stopOnDetectChips, index);
        // 濡쒕큸??利됱떆 諛섏쁺
        if (simulationManager != null && simulationManager.robotMovement != null)
            simulationManager.robotMovement.enableProximityLiquidStop = (index == 0);
    }

    // ?? 濡쒕큸 ?쇱씠?????????????????????????????????????????????????????
    public void SelectRobotLightOn()  => SelectRobotLight(0);
    public void SelectRobotLightOff() => SelectRobotLight(1);

    public void SelectRobotLight(int index)
    {
        selectedRobotLightIndex = index;
        RefreshChips(robotLightChips, RobotLightOn ? 0 : 1);
        if (lightingManager != null) {
            lightingManager.SetRobotHeadLight(RobotLightOn);
            ApplyLightOverride(false);   // 로봇 라이트 세기·위치는 조명 모델(데이터 생성 헤드라이트)로
        }
    }

    // ?? 議곕챸 ?좏깮 ??????????????????????????????????????????????????????
    public void SelectVeryDarkLight()   => SelectLightBrightnessPreset(0);
    public void SelectDarkLight()       => SelectLightBrightnessPreset(1);
    public void SelectBrightLight()     => SelectLightBrightnessPreset(2);
    public void SelectVeryBrightLight() => SelectLightBrightnessPreset(3);

    public void SelectLightBrightnessPreset(int index)
    {
        int maxIdx = lightBrightnessPresetValues != null ? lightBrightnessPresetValues.Length - 1 : 3;
        selectedLightBrightnessIndex = Mathf.Clamp(index, 0, maxIdx);
        lightIntensity01 = ResolveLightBrightnessPresetValue(selectedLightBrightnessIndex);
        // 슬라이더도 같이 옮김(Refresh 가 슬라이더 값을 다시 읽으므로 안 옮기면 프리셋이 되돌아감)
        if (lightIntensitySlider != null) lightIntensitySlider.SetValueWithoutNotify(lightIntensity01);
        RefreshChips(lightBrightnessChips, selectedLightBrightnessIndex);
        if (lightIntensityText != null) lightIntensityText.text = ResolveLightBrightnessLabel(lightIntensity01);
        ApplyLightOverride(false);
    }

    public void OnLightIntensityChanged(float v)
    {
        lightIntensity01 = Mathf.Clamp01(v);
        SyncBrightnessIndexToSlider();
        if (lightIntensityText != null) lightIntensityText.text = ResolveLightBrightnessLabel(lightIntensity01);
        ApplyLightOverride(false);
    }

    /// <summary>밝기 단계(내부 선택 값)를 슬라이더 값에 가장 가까운 프리셋으로 맞춤 — 라벨과 같은 규칙</summary>
    void SyncBrightnessIndexToSlider()
    {
        int idx = NearestBrightnessPresetIndex(lightIntensity01);
        if (idx < 0 || idx == selectedLightBrightnessIndex) return;
        selectedLightBrightnessIndex = idx;
        RefreshChips(lightBrightnessChips, idx);
    }

    int NearestBrightnessPresetIndex(float v)
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return -1;
        float clamped = Mathf.Clamp01(v);
        int best = 0; float bestDist = float.MaxValue;
        for (int i = 0; i < lightBrightnessPresetValues.Length; i++) {
            float d = Mathf.Abs(lightBrightnessPresetValues[i] - clamped);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    /// <summary>밝기 단계 라벨(내부 선택 값 기준) — 반복 테스트 조명 단계 요약에 씀</summary>
    public string LightBrightnessStepLabel =>
        lightBrightnessPresetLabels != null && selectedLightBrightnessIndex >= 0 && selectedLightBrightnessIndex < lightBrightnessPresetLabels.Length
            ? lightBrightnessPresetLabels[selectedLightBrightnessIndex] : "";

    /// <summary>로봇 라이트는 조도 센서로 자동(로봇 위치 바닥 조도 50 lx 미만 켬, 80 lx 초과 끔). 칩 선택과 무관, 반복·수동 공통</summary>
    public bool RobotLightOn => LiveLightingModel.AutoHeadLight ? LiveLightingModel.CurrentHeadOn : selectedRobotLightIndex == 0;

    bool brightnessDragging;

    public void ApplyLightOverride(bool refreshTemperature)
    {
        if (lightingManager == null) BindSceneReferences();
        if (lightingManager == null) return;

        if (refreshTemperature) {
            lightingManager.overrideColorTemperature = true;
            lightingManager.ApplyGlobalColorTemperature(fixedColorTemperatureK);
        }
        // 밝기 슬라이더 → 데이터 생성과 같은 조명 모델(구운 조명·프로브·천장 발광·Key 스팟 배율 + 로봇 라이트)
        if (brightnessDragging) return;   // 놓을 때 적용
        LiveLightingModel.Apply(lightingManager, lightIntensity01, RobotLightOn);
    }

    // ?? ?됱삩???좏깮 ????????????????????????????????????????????????????
    public void SelectRandomColorTemperature() => SelectTemperatureMode(0);
    public void SelectManualColorTemperature() => SelectTemperatureMode(1);

    public void SelectTemperatureMode(int index)
    {
        fixedColorTemperatureEnabled = (index == 1);
        if (!fixedColorTemperatureEnabled) lightingTemperatureMode = LightingTemperatureMode.Random;
        RefreshChips(temperatureChips, index);
        ApplyLightOverride(true);
    }

    public void SelectLightingTemperature(LightingTemperatureMode mode)
    {
        fixedColorTemperatureEnabled = false;
        lightingTemperatureMode = mode;
        RefreshChips(temperatureChips, TemperatureModeToChipIndex(mode));
        ApplyLightOverride(true);
    }

    public void SelectWarmColorTemperature()    => SelectLightingTemperature(LightingTemperatureMode.Warm);
    public void SelectNeutralColorTemperature() => SelectLightingTemperature(LightingTemperatureMode.Neutral);
    public void SelectCoolColorTemperature()    => SelectLightingTemperature(LightingTemperatureMode.Cool);

    public void OnColorTempChanged(float v)
    {
        fixedColorTemperatureEnabled = true; // ?щ씪?대뜑 議곗옉 ??Fixed 紐⑤뱶濡??꾪솚
        fixedColorTemperatureK = Mathf.Round(Mathf.Lerp(1000f, 10000f, v) / 100f) * 100f;
        if (colorTempKelvinText != null) colorTempKelvinText.text = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        ApplyLightOverride(true);
    }

    // ?? ?≪껜 ?좏깮 ??????????????????????????????????????????????????????
    public void SelectAllLiquids()  => SelectLiquid(0);
    public void ToggleLiquidType1() => SelectLiquid(1);
    public void ToggleLiquidType2() => SelectLiquid(2);

    public void SelectLiquid(int index)
    {
        EnsureLiquidTypeSelectionInitialized();
        if (index <= 0) {
            for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) selectedLiquidTypeFlags[i] = true;
        } else {
            int t = Mathf.Clamp(index - 1, 0, selectedLiquidTypeFlags.Length - 1);
            selectedLiquidTypeFlags[t] = !selectedLiquidTypeFlags[t];
            if (!HasAnySelectedLiquidType()) selectedLiquidTypeFlags[t] = true;
        }
        SyncSelectedLiquidIndexFromFlags();
        RefreshLiquidTypeChips();
    }

    // ?? 諛곗튂 / 諛곗냽 / 紐⑤뜽 ?좏깮 ???????????????????????????????????????
    public void SelectSingleRunMode() => SelectBatchMode(0);
    public void SelectBatchRunMode()  => SelectBatchMode(1);

    public void SelectBatchMode(int index)
    {
        // 諛섎났 ?ㅽ뻾? ?꾩옱 UI?먯꽌 ?쒓났?섏? ?딆쑝誘濡??대┃/吏곸젒 ?대깽??紐⑤몢 ?⑥씪 紐⑤뱶濡?怨좎젙?⑸땲??
        // 0 = 단일, 1 = 반복(RepeatTestRunner). 예전 반복 범위 슬라이더(BatchIterRow·BatchSettingsRoot)는 쓰지 않고 코드로 만든 반복 설정 줄을 씀
        batchModeEnabled = index == 1;
        if (batchIterationRow != null) batchIterationRow.SetActive(false);
        if (batchSettingsRoot != null) batchSettingsRoot.SetActive(false);
        RefreshBatchModeChips();
        RefreshRepeatOptions();
        RefreshSetupView();
    }

    // ── 반복 설정 줄(실행 방식 패널 안, 코드로 배치) ─────────────────────
    RectTransform repeatRoot;
    InputField repeatCountField, repeatSeedField, repeatLimitField, repeatClutterField, repeatDensityField;
    Image repeatLimitRoomChip, repeatLimitFixedChip;
    Image repeatRoomFixedChip, repeatRoomRandomChip, repeatNegOnChip, repeatNegOffChip, repeatFurnFixedChip, repeatFurnRandomChip, repeatFilterOffChip, repeatFilterOnChip;
    Text repeatEstimateText;
    readonly Image[] repeatSpeedChips = new Image[4];
    Image repeatFastChip, decisionPredChip, decisionGtChip;

    void EnsureRepeatOptions()
    {
        if (repeatRoot != null) return;
        // The redesigned setup builds its containers in Start. Refresh can run earlier
        // from the dashboard while setup references are still being initialized.
        if (!setupViewInitialized) return;
        Transform panel = null;
        if (setupRight != null) panel = setupRight;
        else if (batchModeChipsArray != null && batchModeChipsArray.Length > 0 && batchModeChipsArray[0] != null)
            panel = batchModeChipsArray[0].transform.parent != null ? batchModeChipsArray[0].transform.parent.parent : null;
        if (panel == null) return;
        repeatRoot = DashUi.Rect(panel, "RepeatOptions", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 12f), new Vector2(-12f, -150f));
        bool redesigned = setupRight != null;
        const int fs = 23;
        int firstRow = redesigned ? 2 : 0;
        float rowH = 1f / (12 - firstRow);
        Vector2 A(float x, int row) => new Vector2(x, 1f - (row - firstRow + 1) * rowH);
        Vector2 B(float x, int row) => new Vector2(x, 1f - (row - firstRow) * rowH);
        void CountChanged(string input) {
            if (int.TryParse(input, out int count)) configuredIterations = Mathf.Clamp(count, 1, 100);
            RefreshRepeatOptions();
        }
        void SeedChanged(string input) {
            if (int.TryParse(input, out int seed)) repeatBaseSeed = Mathf.Max(0, seed);
            RefreshRepeatOptions();
        }
        if (redesigned) {
            repeatCountField = SetupRepeatInput("In_count", "회차 수", configuredIterations, 0f, 0.5f, CountChanged);
            repeatSeedField = SetupRepeatInput("In_seed", "시작 시드", repeatBaseSeed, 0.5f, 1f, SeedChanged);
        } else {
            DashUi.Label(repeatRoot, "L_count", "회차 수 (1~100)", fs, A(0f, 0), B(0.48f, 0), TextAnchor.MiddleLeft, DashUi.Sub);
            repeatCountField = DashUi.Input(repeatRoot, "In_count", configuredIterations.ToString(), fs, A(0.5f, 0), B(0.8f, 0), CountChanged);
            DashUi.Label(repeatRoot, "L_seed", "시작 시드", fs, A(0f, 1), B(0.48f, 1), TextAnchor.MiddleLeft, DashUi.Sub);
            repeatSeedField = DashUi.Input(repeatRoot, "In_seed", repeatBaseSeed.ToString(), fs, A(0.5f, 1), B(0.8f, 1), SeedChanged);
        }
        DashUi.Label(repeatRoot, "L_room", "방 크기", fs, A(0f, 2), B(0.3f, 2), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatRoomFixedChip = DashUi.Button(repeatRoot, "Chip_roomFixed", "선택 크기", fs - 2, A(0.3f, 2), B(0.64f, 2), () => { repeatRandomRoom = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatRoomRandomChip = DashUi.Button(repeatRoot, "Chip_roomRandom", "랜덤", fs - 2, A(0.66f, 2), B(1f, 2), () => { repeatRandomRoom = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_neg", "헷갈리는 물체", fs, A(0f, 3), B(0.3f, 3), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatNegOnChip = DashUi.Button(repeatRoot, "Chip_negOn", "0~3개 랜덤", fs - 2, A(0.3f, 3), B(0.64f, 3), () => { repeatRandomNegatives = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatNegOffChip = DashUi.Button(repeatRoot, "Chip_negOff", "없음", fs - 2, A(0.66f, 3), B(1f, 3), () => { repeatRandomNegatives = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_furn", "가구", fs, A(0f, 4), B(0.3f, 4), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatFurnFixedChip = DashUi.Button(repeatRoot, "Chip_furnFixed", "설정값", fs - 2, A(0.3f, 4), B(0.64f, 4), () => { repeatRandomFurniture = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatFurnRandomChip = DashUi.Button(repeatRoot, "Chip_furnRandom", "0~" + repeatMaxFurniture + "개 랜덤", fs - 2, A(0.66f, 4), B(1f, 4), () => { repeatRandomFurniture = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_limit", "회차 제한", fs, A(0f, 5), B(0.3f, 5), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatLimitRoomChip = DashUi.Button(repeatRoot, "Chip_limitRoom", "방 비례", fs - 2, A(0.3f, 5), B(0.56f, 5), () => { repeatTimeLimitByRoom = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatLimitFixedChip = DashUi.Button(repeatRoot, "Chip_limitFixed", "고정(초)", fs - 2, A(0.58f, 5), B(0.8f, 5), () => { repeatTimeLimitByRoom = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatLimitField = DashUi.Input(repeatRoot, "In_limit", Mathf.RoundToInt(repeatTimeLimitSeconds).ToString(), fs, A(0.82f, 5), B(1f, 5), s => { if (int.TryParse(s, out int v)) repeatTimeLimitSeconds = Mathf.Clamp(v, 10, 3600); RefreshRepeatOptions(); }, new Vector2(0, 6), new Vector2(0, -6));
        DashUi.Label(repeatRoot, "L_speed", "배속", fs, A(0f, 6), B(0.3f, 6), TextAnchor.MiddleLeft, DashUi.Sub);
        for (int i = 0; i < 4; i++)
        {
            int ts = i + 1;
            repeatSpeedChips[i] = DashUi.Button(repeatRoot, "Chip_speed" + ts, ts + "x", fs - 2, A(0.3f + i * 0.12f, 6), B(0.3f + (i + 1) * 0.12f, 6), () => { repeatTimeScale = ts; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        }
        repeatFastChip = DashUi.Button(repeatRoot, "Chip_fast", "빠른 모드", fs - 2, A(0.8f, 6), B(1f, 6), () => { repeatFastMode = !repeatFastMode; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_filter", "시간 필터", fs, A(0f, 7), B(0.3f, 7), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatFilterOffChip = DashUi.Button(repeatRoot, "Chip_filterOff", "끔", fs - 2, A(0.3f, 7), B(0.64f, 7), () => { temporalFilterEnabled = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        repeatFilterOnChip = DashUi.Button(repeatRoot, "Chip_filterOn", "켬 (3회 중 2회·15cm)", fs - 2, A(0.66f, 7), B(1f, 7), () => { temporalFilterEnabled = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_decision", "로봇 판단", fs, A(0f, 8), B(0.3f, 8), TextAnchor.MiddleLeft, DashUi.Sub);
        decisionPredChip = DashUi.Button(repeatRoot, "Chip_decPred", "모델 예측", fs - 2, A(0.3f, 8), B(0.64f, 8), () => { decisionByPrediction = true; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        decisionGtChip = DashUi.Button(repeatRoot, "Chip_decGt", "정답 위치(이전)", fs - 2, A(0.66f, 8), B(1f, 8), () => { decisionByPrediction = false; RefreshRepeatOptions(); }, new Vector2(2, 6), new Vector2(-2, -6)).GetComponent<Image>();
        DashUi.Label(repeatRoot, "L_clutter", "바닥 잡동사니 최대(0~11)", fs, A(0f, 9), B(0.48f, 9), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatClutterField = DashUi.Input(repeatRoot, "In_clutter", repeatMaxClutter.ToString(), fs, A(0.5f, 9), B(0.8f, 9), s => { if (int.TryParse(s, out int v)) repeatMaxClutter = Mathf.Clamp(v, 0, 11); RefreshRepeatOptions(); }, new Vector2(0, 6), new Vector2(0, -6));
        DashUi.Label(repeatRoot, "L_density", "밀도 배율 (0.5~2)", fs, A(0f, 10), B(0.48f, 10), TextAnchor.MiddleLeft, DashUi.Sub);
        repeatDensityField = DashUi.Input(repeatRoot, "In_density", "1.0", fs, A(0.5f, 10), B(0.8f, 10), s =>
        {
            if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value) &&
                !float.IsNaN(value) && !float.IsInfinity(value))
                repeatDensity = Mathf.Clamp(value, 0.5f, 2f);
            RefreshRepeatOptions();
        }, new Vector2(0, 6), new Vector2(0, -6));
        repeatDensityField.contentType = InputField.ContentType.DecimalNumber;
        repeatEstimateText = DashUi.Label(repeatRoot, "Estimate", "", 20, A(0f, 11), B(1f, 11), TextAnchor.MiddleLeft, DashUi.Sub);
        if (redesigned) StyleSetupRepeatDetails();
    }

    void RefreshRepeatOptions()
    {
        if (!Application.isPlaying) return;
        EnsureRepeatOptions();
        if (repeatRoot == null) return;
        repeatRoot.gameObject.SetActive(batchModeEnabled && (setupView == null || setupRepeatExpanded));
        if (!batchModeEnabled) return;
        DashUi.SetChip(repeatRoomFixedChip, !repeatRandomRoom);
        DashUi.SetChip(repeatRoomRandomChip, repeatRandomRoom);
        DashUi.SetChip(repeatNegOnChip, repeatRandomNegatives);
        DashUi.SetChip(repeatNegOffChip, !repeatRandomNegatives);
        DashUi.SetChip(repeatFurnFixedChip, !repeatRandomFurniture);
        DashUi.SetChip(repeatFurnRandomChip, repeatRandomFurniture);
        for (int i = 0; i < repeatSpeedChips.Length; i++) DashUi.SetChip(repeatSpeedChips[i], repeatTimeScale == i + 1);
        DashUi.SetChip(repeatLimitRoomChip, repeatTimeLimitByRoom);
        DashUi.SetChip(repeatLimitFixedChip, !repeatTimeLimitByRoom);
        DashUi.SetChip(repeatFastChip, repeatFastMode);
        DashUi.SetChip(decisionPredChip, decisionByPrediction);
        DashUi.SetChip(decisionGtChip, !decisionByPrediction);
        DashUi.SetChip(repeatFilterOffChip, !temporalFilterEnabled);
        DashUi.SetChip(repeatFilterOnChip, temporalFilterEnabled);
        if (repeatCountField != null && !repeatCountField.isFocused) repeatCountField.SetTextWithoutNotify(configuredIterations.ToString());
        if (repeatSeedField != null && !repeatSeedField.isFocused) repeatSeedField.SetTextWithoutNotify(repeatBaseSeed.ToString());
        if (repeatClutterField != null && !repeatClutterField.isFocused) repeatClutterField.SetTextWithoutNotify(repeatMaxClutter.ToString());
        if (repeatClutterField != null) repeatClutterField.interactable = !repeatUseRoomDensity;
        if (repeatFurnFixedChip != null) repeatFurnFixedChip.GetComponent<Button>().interactable = !repeatUseRoomDensity;
        if (repeatFurnRandomChip != null) repeatFurnRandomChip.GetComponent<Button>().interactable = !repeatUseRoomDensity;
        if (repeatDensityField != null && !repeatDensityField.isFocused)
            repeatDensityField.SetTextWithoutNotify(repeatDensity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        if (repeatLimitField != null && !repeatLimitField.isFocused) repeatLimitField.SetTextWithoutNotify(Mathf.RoundToInt(repeatTimeLimitSeconds).ToString());
        if (repeatEstimateText != null) {
            long lastSeed = (long)repeatBaseSeed + configuredIterations - 1;
            string limit = repeatTimeLimitByRoom ? "방 크기별 시간 제한" : $"회차당 {Mathf.RoundToInt(repeatTimeLimitSeconds)}초";
            int wallRate = Mathf.RoundToInt(configuredInferenceRate * repeatTimeScale);
            repeatEstimateText.text = $"시드 {repeatBaseSeed}–{lastSeed} · {limit}\n추론 목표 환산 {wallRate}/s (실제 시간)";
        }
    }

    /// <summary>
    /// ?⑥씪/諛섎났 移??꾩슜 媛깆떊.
    /// ?⑥씪(chip[0]) = 湲곕낯 ?좏깮, 諛섎났(chip[1]) = 鍮꾩꽑????鍮꾪솢?깆쿂???먮━寃? ?쒖떆.
    /// 諛섎났 踰꾪듉? ?ㅼ젣 ?대┃??李⑤떒?⑸땲??
    /// </summary>
    void RefreshBatchModeChips()
    {
        if (batchModeChips.Count == 0) {
            ResolveBatchModeUiReferences();
            CopyToList(batchModeChipsArray, batchModeChips);
        }

        if (batchModeChips == null) return;
        if (setupView != null) {
            RefreshChips(batchModeChips, batchModeEnabled ? 1 : 0);
            return;
        }
        for (int i = 0; i < batchModeChips.Count; i++)
        {
            var chip = batchModeChips[i];
            if (chip == null) continue;

            bool isActive = batchModeEnabled ? (i == 1) : (i == 0);

            if (isActive)
            {
                // ?좏깮??移? 吏꾪븳 諛곌꼍
                chip.color = Active;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = Color.white;
            }
            else if (i == 1 && !Application.isPlaying)   // 예전: 반복 칩 잠금(지금은 실행 중 선택 가능)
            {
                // 諛섎났 移???鍮꾩꽑????鍮꾪솢???ㅽ???+ ?대┃ 李⑤떒
                chip.color = Chrome;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.38f);
                var btn = chip.GetComponent<Button>();
                if (btn != null) btn.interactable = false;
            }
            else
            {
                // ?⑥씪 移???鍮꾩꽑?????쇰컲 Surface ?ㅽ???
                chip.color = Surface;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = TextSecondary;
                var btn = chip.GetComponent<Button>();
                if (btn != null) btn.interactable = true;
            }
        }
    }

    public void SelectSegFormerModel() => SwitchModelSlot(0);
    public void SelectDeepLabV3Model() => SwitchModelSlot(FindSlot("DeepLab", 1));

    int FindSlot(string labelPart, int fallback)
    {
        var slots = segmentationDetector != null ? segmentationDetector.modelSlots : null;
        if (slots != null) for (int i = 0; i < slots.Length; i++) if (slots[i].label != null && slots[i].label.Contains(labelPart)) return i;
        return fallback;
    }

    public void SwitchModelSlot(int index)
    {
        if (segmentationDetector == null) return;
        segmentationDetector.SwitchModelSlot(index);
        RefreshChips(modelSlotChips, index);
        // 紐⑤뜽 ?꾪솚 ???щ씪?대뜑瑜???紐⑤뜽??珥덇린媛믪쑝濡?利됱떆 ?숆린??
        // (Refresh???쒕옒洹?諛⑺빐 諛⑹?瑜??꾪빐 ?щ씪?대뜑 ?꾩튂瑜?媛깆떊?섏? ?딆쑝誘濡??ш린??媛뺤젣 ?숆린??
        SyncDetectorSlidersToConfig();
        Refresh();
    }

    void SyncDetectorSlidersToConfig()
    {
        var cfg = segmentationDetector != null ? segmentationDetector.config : null;
        if (cfg == null) return;

        if (probabilityThresholdSlider != null)
            probabilityThresholdSlider.SetValueWithoutNotify(
                Mathf.Clamp(cfg.probabilityThreshold,
                    probabilityThresholdSlider.minValue,
                    probabilityThresholdSlider.maxValue));

        if (minPixelRatioSlider != null)
            minPixelRatioSlider.SetValueWithoutNotify(
                Mathf.Clamp(cfg.minLiquidPixelRatio, 0f, 0.05f));

        if (inferenceIntervalSlider != null)
            inferenceIntervalSlider.SetValueWithoutNotify(Mathf.Clamp01(Mathf.InverseLerp(1f, 30f, configuredInferenceRate)));
    }

    public void SelectBoxOverlay()  => SelectOverlayMode(0);
    public void SelectMaskOverlay() => SelectOverlayMode(1);
    public void SelectNoOverlay()   => SelectOverlayMode(2);

    public void SelectOverlayMode(int index)
    {
        selectedOverlayModeIndex = Mathf.Clamp(index, 0, 2);
        RefreshChips(overlayModeChips, selectedOverlayModeIndex);
    }

    // ?? ?щ씪?대뜑 肄쒕갚 ?????????????????????????????????????????????????
    public void OnLiquidCountChanged(float v)
    {
        configuredLiquidCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 20f, v)), 1, 20);
        if (liquidCountText != null) liquidCountText.text = configuredLiquidCount.ToString();
    }

    public void OnFurnitureCountChanged(float v)
    {
        configuredFurnitureCount = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (furnitureCountText != null) furnitureCountText.text = configuredFurnitureCount.ToString();
    }

    public void OnIterationCountChanged(float v)
    {
        configuredIterations = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 100f, v)), 1, 100);
        if (batchIterationText != null) batchIterationText.text = configuredIterations.ToString();
    }

    public void OnBatchLightMinChanged(float v)
    {
        batchLightIntensityMin01 = Mathf.Clamp01(v);
        if (batchLightIntensityMin01 > batchLightIntensityMax01) batchLightIntensityMax01 = batchLightIntensityMin01;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLightMaxChanged(float v)
    {
        batchLightIntensityMax01 = Mathf.Clamp01(v);
        if (batchLightIntensityMax01 < batchLightIntensityMin01) batchLightIntensityMin01 = batchLightIntensityMax01;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchFurnitureMinChanged(float v)
    {
        batchFurnitureCountMin = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (batchFurnitureCountMin > batchFurnitureCountMax) batchFurnitureCountMax = batchFurnitureCountMin;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchFurnitureMaxChanged(float v)
    {
        batchFurnitureCountMax = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(0f, 20f, v)), 0, 20);
        if (batchFurnitureCountMax < batchFurnitureCountMin) batchFurnitureCountMin = batchFurnitureCountMax;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLiquidMinChanged(float v)
    {
        batchLiquidCountMin = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v)), 1, 5);
        if (batchLiquidCountMin > batchLiquidCountMax) batchLiquidCountMax = batchLiquidCountMin;
        RefreshBatchSettingsTexts();
    }

    public void OnBatchLiquidMaxChanged(float v)
    {
        batchLiquidCountMax = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 5f, v)), 1, 5);
        if (batchLiquidCountMax < batchLiquidCountMin) batchLiquidCountMin = batchLiquidCountMax;
        RefreshBatchSettingsTexts();
    }

    public void OnProbabilityThresholdChanged(float v)
    {
        if (v <= 0f) return;
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config != null) config.probabilityThreshold = v;
        if (probabilityThresholdText != null) probabilityThresholdText.text = v.ToString("F2");
    }

    public void OnMinPixelRatioChanged(float v)
    {
        // ?щ씪?대뜑 maxValue=0.05 ??v媛 吏곸젒 minLiquidPixelRatio 媛?
        // 0.005(10%), 0.01(20%), 0.025(50%), 0.05(100%)
        float ratio = Mathf.Clamp(v, 0f, 0.05f);
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config != null) config.minLiquidPixelRatio = ratio;
        if (minPixelRatioText != null) minPixelRatioText.text = ratio.ToString("F4");
    }

    /// <summary>
    /// ?щ씪?대뜑 0?? ??異붾줎 ?띾룄 1??0/s ?좏삎 留ㅽ븨.
    /// interval = 1/rate 濡???궛?섏뿬 ?곸슜.
    /// </summary>
    public void OnInferenceIntervalChanged(float v)
    {
        configuredInferenceRate = Mathf.Round(Mathf.Lerp(1f, 30f, Mathf.Clamp01(v)));
        ApplyInferenceRate();
        if (inferenceIntervalText != null)
            inferenceIntervalText.text = Mathf.RoundToInt(configuredInferenceRate) + "/s";
    }

    /// <summary>
    /// 실제 추론은 SimulationManager 가 로봇 시점 분석 주기로 구동(driveSegmentationInferenceFromRobotViewAnalysis) —
    /// 목표 횟수 = segmentationTargetHz, 분석 주기도 같이 맞춤. 추론이 끝나기 전에는 다음을 시작하지 않으므로 상한이다.
    /// </summary>
    public void ApplyInferenceRate()
    {
        float rate = Mathf.Clamp(configuredInferenceRate, 1f, 30f);
        if (simulationManager != null) {
            simulationManager.segmentationTargetHz = rate;
            simulationManager.robotViewAnalysisInterval = 1f / rate;
        }
        if (segmentationDetector != null) segmentationDetector.inferenceInterval = 1f / rate;
    }

    // ?? ?쒖뒪???곸슜 ????????????????????????????????????????????????????
    public void ApplySetupToSystems()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();

        configuredLiquidCount    = Mathf.Clamp(configuredLiquidCount,    1, batchModeEnabled && repeatUseRoomDensity ? 30 : 20);
        configuredFurnitureCount = Mathf.Clamp(configuredFurnitureCount, 0, 20);

        if (liquidRandomizer != null) {
            if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0)
                cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
            liquidRandomizer.liquidCountMin = configuredLiquidCount;
            liquidRandomizer.liquidCountMax = configuredLiquidCount;
            liquidRandomizer.liquidPrefabs  = cachedLiquidPrefabs; // ?명삎 ?꾩껜 ?ъ슜, ??낆? preset?쇰줈 ?쒖뼱
            // UI ?좏깮 ??LiquidManager.allowWater / allowCola ?숆린??
            liquidRandomizer.SetAllowedTypes(
                water: IsLiquidTypeSelected(0),
                cola:  IsLiquidTypeSelected(1));
            liquidRandomizer.SetLiquidStyle(configuredLiquidStyle);
        }
        if (simulationManager != null && simulationManager.liquidRandomizer != null
            && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidPrefabs  = cachedLiquidPrefabs;
            simulationManager.liquidRandomizer.SetAllowedTypes(
                water: IsLiquidTypeSelected(0),
                cola:  IsLiquidTypeSelected(1));
            simulationManager.liquidRandomizer.SetLiquidStyle(configuredLiquidStyle);
        }
        if (furnitureRandomizer != null) {
            furnitureRandomizer.furnitureCount    = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMin = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMax = configuredFurnitureCount;
        }
        if (simulationManager != null && simulationManager.furnitureRandomizer != null) {
            simulationManager.furnitureRandomizer.furnitureCount    = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMin = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMax = configuredFurnitureCount;
        }
        if (simulationManager != null) {
            simulationManager.spawnFurnitureOnStart  = configuredFurnitureCount > 0;
            // Setup?먯꽌 議곕챸??吏곸젒 ?ㅼ젙?섎?濡??쒕??덉씠?섏쓽 ?쒕뜡 議곕챸 鍮꾪솢?깊솕
            simulationManager.applyLightingOnStart = false;   // 반복 테스트도 조명은 시작 화면 값 그대로(회차 랜덤 아님)
        }

        ApplyConfiguredFloor();
        ApplyLightOverride(true);

        ApplyRobotViewDisplayResolution(ResolveSelectedDisplayResolution());
        ForceOnnxInputResolution512(reinitialize: false);

        if (simulationManager != null) {
            // ONNX ??濡쒕큸 吏곸젒 ?뺤?????긽 爰쇱쭚.
            // 媛먯? ???뺤? 踰꾪듉? Proximity(移대찓??酉고룷??湲곕컲)留??쒖뼱.
            simulationManager.notifyRobotControllerFromPredictions =
                simulationManager.debugLogSegmentationDetectionsWithoutStoppingRobot;
            simulationManager.notifyRobotControllerFromGroundTruth    = false;

            // robotMovement 李몄“媛 ?놁쑝硫??ъ뿉??吏곸젒 ?먯깋 (ApplySetupToSystems ??대컢 踰꾧렇 諛⑹?)
            BasicRobotNavMovement rm = simulationManager.robotMovement
                ?? Object.FindAnyObjectByType<BasicRobotNavMovement>();
            if (rm != null) {
                rm.enableProximityLiquidStop = stopRobotWhenOnnxDetectsLiquid;
                rm.autoResumeAfterLiquidDetection = autoResumeAfterDetectionInSimulation;
                rm.autoResumeAfterLiquidDetectionDelay = Mathf.Max(0f, autoResumeAfterDetectionDelay);
            }
            simulationManager.useBatchLightIntensityOverride          = false;
            ApplyInferenceRate();
            simulationManager.batchLightPrimaryIntensityMin           = ResolvePrimaryLightIntensity(batchLightIntensityMin01);
            simulationManager.batchLightPrimaryIntensityMax           = ResolvePrimaryLightIntensity(batchLightIntensityMax01);
            simulationManager.randomizeFloorOnIterationStart          = false;
        }
    }

    // ?? ?ы띁: ?щ씪?대뜑 ?먯깋 ?????????????????????????????????????????????
    /// <summary>
    /// 鍮꾪솢???ㅻ툕?앺듃 ?ы븿 ?뱀젙 ?대쫫??Transform???먯깋?⑸땲??
    /// GameObject.Find()??鍮꾪솢???ㅻ툕?앺듃瑜??먯깋 紐삵빐 鍮뚮뱶?먯꽌 ?ㅽ뙣?????덉뒿?덈떎.
    /// </summary>
    static Transform FindTransformIncludingInactive(string name)
    {
        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            if (t.name == name && t.hideFlags == HideFlags.None) return t;
        return null;
    }

    static Transform FindChildTransformIncludingInactive(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;

        for (int i = 0; i < root.childCount; i++) {
            var found = FindChildTransformIncludingInactive(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>議곗긽 ?ㅻ툕?앺듃 ?대쫫 ???곷? 寃쎈줈濡?Slider ?먯깋 (鍮꾪솢???ы븿).</summary>
    static Slider FindSliderUnderAncestor(string ancestorName, string relativePath)
    {
        foreach (var t in Resources.FindObjectsOfTypeAll<Transform>()) {
            if (t.name == ancestorName && t.hideFlags == HideFlags.None) {
                var child = t.Find(relativePath);
                if (child != null) return child.GetComponent<Slider>();
            }
        }
        return null;
    }

    /// <summary>
    /// BatchSettingsRoot ?섏쐞 Left/RightBatchColumn?먯꽌 ?щ씪?대뜑瑜?sibling ?몃뜳?ㅻ줈 ?먯깋?⑸땲??
    /// Inspector 誘몄뿰寃????몄텧?⑸땲??
    /// 援ъ“: BatchSettingsRoot/LeftBatchColumn/[idx=1]SliderRow(議곕챸min)/[idx=3]SliderRow(媛援촰in)/[idx=5]SliderRow(?≪껜min)
    /// </summary>
    void FindBatchSliders()
    {
        var batchRoot = FindTransformIncludingInactive("BatchSettingsRoot");
        if (batchRoot != null)
        {
            var left  = batchRoot.Find("LeftBatchColumn");
            var right = batchRoot.Find("RightBatchColumn");
            if (left != null)
            {
                if (batchLightMinSlider     == null) batchLightMinSlider     = GetSliderAtSibling(left,  1);
                if (batchFurnitureMinSlider == null) batchFurnitureMinSlider = GetSliderAtSibling(left,  3);
                if (batchLiquidMinSlider    == null) batchLiquidMinSlider    = GetSliderAtSibling(left,  5);
            }
            if (right != null)
            {
                if (batchLightMaxSlider     == null) batchLightMaxSlider     = GetSliderAtSibling(right, 1);
                if (batchFurnitureMaxSlider == null) batchFurnitureMaxSlider = GetSliderAtSibling(right, 3);
                if (batchLiquidMaxSlider    == null) batchLiquidMaxSlider    = GetSliderAtSibling(right, 5);
            }
        }
        if (iterationCountSlider == null)
        {
            var iterRow = FindTransformIncludingInactive("BatchIterRow");
            if (iterRow != null) iterationCountSlider = iterRow.GetComponentInChildren<Slider>(true);
        }
    }

    static Slider GetSliderAtSibling(Transform parent, int siblingIndex)
    {
        if (parent != null && siblingIndex < parent.childCount)
            return parent.GetChild(siblingIndex).GetComponentInChildren<Slider>(true);
        return null;
    }

    /// <summary>諛곗튂 ?щ씪?대뜑???고???onValueChanged 由ъ뒪?덈? ?곌껐?⑸땲??</summary>
    void WireBatchSliders()
    {
        WireSlider(batchLightMinSlider,     OnBatchLightMinChanged);
        WireSlider(batchLightMaxSlider,     OnBatchLightMaxChanged);
        WireSlider(batchFurnitureMinSlider, OnBatchFurnitureMinChanged);
        WireSlider(batchFurnitureMaxSlider, OnBatchFurnitureMaxChanged);
        WireSlider(batchLiquidMinSlider,    OnBatchLiquidMinChanged);
        WireSlider(batchLiquidMaxSlider,    OnBatchLiquidMaxChanged);
        WireSlider(iterationCountSlider,    OnIterationCountChanged);
    }

    static void WireSlider(Slider slider, UnityEngine.Events.UnityAction<float> callback)
    {
        if (slider == null) return;
        slider.onValueChanged.RemoveListener(callback);
        slider.onValueChanged.AddListener(callback);
    }

    // ?? ?ы띁: ?쇰꺼 ????????????????????????????????????????????????????
    /// <summary>諛??ш린 ?좏깮 ?몃뜳??湲곕컲 留??쇰꺼 (怨좎젙 ?꾨━???먭린 ???泥?</summary>
    public string ResolveMapLabel()
    {
        string[] labels = { "4x4", "8x8", "12x12" };
        int idx = Mathf.Clamp(selectedRoomSizeIndex, 0, labels.Length - 1);
        return labels[idx];
    }

    public string ResolveCurrentFloorLabel()
    {
        if (floorRandomizer != null && floorRandomizer.LastAppliedIndex >= 0) return floorRandomizer.CurrentFloorLabel;
        return "바닥 " + (selectedFloorIndex + 1);
    }

    public string ResolveLightingLabel()
    {
        string tempLabel = fixedColorTemperatureEnabled
            ? Mathf.RoundToInt(fixedColorTemperatureK) + "K"
            : LightingManager.TemperatureModeToLabel(lightingTemperatureMode);
        if (lightingManager != null)
            tempLabel = lightingManager.overrideColorTemperature
                ? Mathf.RoundToInt(lightingManager.globalColorTemperature) + "K"
                : Mathf.RoundToInt(lightingManager.AppliedColorTemperature) + "K";
        return ResolveLightBrightnessLabel(lightIntensity01) + " / " + tempLabel;
    }

    public string SelectedLiquidSummaryLabel()
    {
        EnsureLiquidTypeSelectionInitialized();
        if (AreAllLiquidTypesSelected()) return "전체";
        var selected = new List<string>();
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (selectedLiquidTypeFlags[i])
                selected.Add(liquidLabels != null && i < liquidLabels.Length ? liquidLabels[i] : $"Type {i}");
        }
        return selected.Count > 0 ? string.Join(" / ", selected) : "없음";
    }

    public int ResolveActiveLiquidCount()
    {
        int fallback = configuredLiquidCount;
        try { int c = GameObject.FindGameObjectsWithTag("Liquid").Length; return c > 0 ? c : fallback; }
        catch (UnityException) { return fallback; }
    }

    public string ResolveOnnxShortStatus()
    {
        var det = segmentationDetector;
        if (det == null && simulationManager != null) det = simulationManager.robotViewSegmentationDetector;
        if (det == null) return "No detector";
        var config = det.config;
        if (config == null) return "No config";
        if (config.modelAsset == null) return "No model";
        if (!det.IsInferenceEnabled) {
            if (det.TotalInferenceCount <= 0) return det.IsInitialized ? "Ready" : "Not Ready";
            string pFps = det.LastInferenceFps > 0f ? " " + det.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
            return "Paused OK " + det.SuccessfulInferenceCount + "/" + det.TotalInferenceCount + pFps;
        }
        if (det.TotalInferenceCount <= 0) return det.IsInitialized ? "Ready" : "Not Ready";
        string fps  = det.LastInferenceFps > 0f ? " " + det.LastInferenceFps.ToString("0") + "FPS" : string.Empty;
        string fail = det.FailedInferenceCount > 0 ? " F" + det.FailedInferenceCount : string.Empty;
        return "OK " + det.SuccessfulInferenceCount + "/" + det.TotalInferenceCount + fail + fps;
    }

    public string BuildOnnxConditionLine()
    {
        var det    = segmentationDetector;
        if (det == null && simulationManager != null) det = simulationManager.robotViewSegmentationDetector;
        var config = det != null ? det.config : null;
        var rm     = simulationManager != null ? simulationManager.robotMovement : null;

        string inferenceRate = "-", threshold = "-", minPixel = "-", proxStop = "-";
        if (det != null) inferenceRate = "최대 " + Mathf.RoundToInt(configuredInferenceRate) + "/s";
        if (config != null) {
            threshold = config.probabilityThreshold.ToString("F2");
            minPixel  = config.minLiquidPixelRatio.ToString("F4");
        }
        if (rm != null) proxStop = rm.enableProximityLiquidStop ? "ON" : "OFF";
        return "추론 " + inferenceRate + "  |  임계값 " + threshold
             + "  |  최소 픽셀 " + minPixel + "  |  근접 정지 " + proxStop;
    }

    public float ResolvePrimaryLightIntensity(float normalized)
    {
        float min = Mathf.Min(lightIntensityRange.x, lightIntensityRange.y);
        float max = Mathf.Max(lightIntensityRange.x, lightIntensityRange.y);
        return Mathf.Lerp(min, max, Mathf.Clamp01(normalized));
    }

    // ?? ?대? ?ы띁 ?????????????????????????????????????????????????????
    GameObject[] ResolveSelectedLiquidPrefabs()
    {
        if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0) return new GameObject[0];
        EnsureLiquidTypeSelectionInitialized();
        if (AreAllLiquidTypesSelected()) return cachedLiquidPrefabs;
        var keywords = new List<string>();
        if (IsLiquidTypeSelected(0)) keywords.Add("Water");
        if (IsLiquidTypeSelected(1)) keywords.Add("Cola");
        if (keywords.Count == 0) return cachedLiquidPrefabs;
        var filtered = new List<GameObject>();
        foreach (var prefab in cachedLiquidPrefabs) {
            if (prefab == null) continue;
            foreach (var kw in keywords) {
                if (prefab.name.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0) {
                    filtered.Add(prefab); break;
                }
            }
        }
        return filtered.Count > 0 ? filtered.ToArray() : new GameObject[0];
    }

    void EnsureLiquidTypeSelectionInitialized()
    {
        if (selectedLiquidTypeFlags == null || selectedLiquidTypeFlags.Length != 2)
            selectedLiquidTypeFlags = new[] { true, true };
        if (!HasAnySelectedLiquidType())
            for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) selectedLiquidTypeFlags[i] = true;
        SyncSelectedLiquidIndexFromFlags();
    }

    void NormalizeBatchSettings()
    {
        configuredLiquidCount    = Mathf.Clamp(configuredLiquidCount, 1, batchModeEnabled && repeatUseRoomDensity ? 30 : 20);
        batchLightIntensityMin01 = Mathf.Clamp01(batchLightIntensityMin01);
        batchLightIntensityMax01 = Mathf.Clamp01(batchLightIntensityMax01);
        if (batchLightIntensityMin01 > batchLightIntensityMax01) batchLightIntensityMax01 = batchLightIntensityMin01;
        batchFurnitureCountMin = Mathf.Clamp(batchFurnitureCountMin, 0, 20);
        batchFurnitureCountMax = Mathf.Clamp(batchFurnitureCountMax, batchFurnitureCountMin, 20);
        batchLiquidCountMin    = Mathf.Clamp(batchLiquidCountMin, 1, 5);
        batchLiquidCountMax    = Mathf.Clamp(batchLiquidCountMax, batchLiquidCountMin, 5);
    }

    void RefreshBatchSettingsTexts()
    {
        if (batchLightMinText     != null) batchLightMinText.text     = Mathf.RoundToInt(batchLightIntensityMin01 * 100f) + "%";
        if (batchLightMaxText     != null) batchLightMaxText.text     = Mathf.RoundToInt(batchLightIntensityMax01 * 100f) + "%";
        if (batchFurnitureMinText != null) batchFurnitureMinText.text = batchFurnitureCountMin.ToString();
        if (batchFurnitureMaxText != null) batchFurnitureMaxText.text = batchFurnitureCountMax.ToString();
        if (batchLiquidMinText    != null) batchLiquidMinText.text    = batchLiquidCountMin.ToString();
        if (batchLiquidMaxText    != null) batchLiquidMaxText.text    = batchLiquidCountMax.ToString();
    }

    bool HasAnySelectedLiquidType()
    {
        if (selectedLiquidTypeFlags == null) return false;
        foreach (var f in selectedLiquidTypeFlags) if (f) return true;
        return false;
    }

    bool AreAllLiquidTypesSelected()
    {
        if (selectedLiquidTypeFlags == null || selectedLiquidTypeFlags.Length == 0) return true;
        foreach (var f in selectedLiquidTypeFlags) if (!f) return false;
        return true;
    }

    bool IsLiquidTypeSelected(int index) =>
        selectedLiquidTypeFlags != null && index >= 0 && index < selectedLiquidTypeFlags.Length && selectedLiquidTypeFlags[index];

    void SyncSelectedLiquidIndexFromFlags()
    {
        if (AreAllLiquidTypesSelected()) { selectedLiquidIndex = 0; return; }
        for (int i = 0; i < selectedLiquidTypeFlags.Length; i++) {
            if (selectedLiquidTypeFlags[i]) { selectedLiquidIndex = i + 1; return; }
        }
    }

    void RefreshLiquidTypeChips()
    {
        if (liquidChips == null) return;
        for (int i = 0; i < liquidChips.Count; i++) {
            var chip = liquidChips[i];
            if (chip == null) continue;
            bool active = IsLiquidTypeSelected(i);
            chip.color = active ? Active : Surface;
            var text = chip.GetComponentInChildren<Text>(true);
            if (text != null) {
                text.text  = liquidLabels != null && i < liquidLabels.Length ? liquidLabels[i] : $"Type {i}";
                text.color = active ? Color.white : TextSecondary;
            }
            if (setupView != null) DashUi.SetChip(chip, active);
        }
    }

    void RefreshChips(List<Image> chips, int activeIndex)
    {
        if (chips == null) return;
        for (int i = 0; i < chips.Count; i++) {
            var chip = chips[i];
            if (chip == null) continue;
            bool active = i == activeIndex;
            chip.color = active ? Active : Surface;
            var text = chip.GetComponentInChildren<Text>(true);
            if (text != null) text.color = active ? Color.white : TextSecondary;
            // 일부 칩(바닥·방 크기·ON/OFF)은 TMP 글자 — 선택 시 흰 글자로(예전에는 회색으로 남아 거의 안 보였음)
            var tmp = chip.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (tmp != null) tmp.color = active ? Color.white : new Color(0.196f, 0.196f, 0.196f, 1f);
            // 鍮꾪솢?깊솕 蹂듭썝 (RefreshDisabledChips媛 ??뼱?곌린 ??湲곕낯媛?蹂댁옣)
            var btn = chip.GetComponent<Button>();
            if (btn != null) btn.interactable = true;
            if (setupView != null && chip.transform.IsChildOf(setupView)) DashUi.SetChip(chip, active);
        }
    }

    void RefreshDisabledChips(List<Image> chips)
    {
        if (chips == null) return;
        foreach (var chip in chips) {
            if (chip == null) continue;
            chip.color = Chrome;
            var text = chip.GetComponentInChildren<Text>(true);
            // ?띿뒪?몃? 諛섑닾紐낇븯寃?泥섎━??鍮꾪솢???곹깭瑜??쒓컖?곸쑝濡?紐낇솗???쒗쁽
            if (text != null) text.color = new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.38f);
            // ?대┃ ?꾩쟾 李⑤떒 ??hover ?④낵???щ씪吏?
            var btn = chip.GetComponent<Button>();
            if (btn != null) btn.interactable = false;
        }
    }

    float ResolveLightBrightnessPresetValue(int index)
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return Mathf.Clamp01(lightIntensity01);
        return Mathf.Clamp01(lightBrightnessPresetValues[Mathf.Clamp(index, 0, lightBrightnessPresetValues.Length - 1)]);
    }

    float ResolveNearestLightBrightnessPresetValue(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length == 0) return clamped;
        int best = 0; float bestDist = float.MaxValue;
        for (int i = 0; i < lightBrightnessPresetValues.Length; i++) {
            float d = Mathf.Abs(Mathf.Clamp01(lightBrightnessPresetValues[i]) - clamped);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return Mathf.Clamp01(lightBrightnessPresetValues[best]);
    }

    string ResolveLightBrightnessLabel(float v)
    {
        float clamped = Mathf.Clamp01(v);
        int idx = NearestBrightnessPresetIndex(clamped);
        string zoneLabel = idx >= 0 && lightBrightnessPresetLabels != null && idx < lightBrightnessPresetLabels.Length
            && !string.IsNullOrEmpty(lightBrightnessPresetLabels[idx])
            ? lightBrightnessPresetLabels[idx] : Mathf.RoundToInt(clamped * 100f) + "%";
        // 조명 모델의 천장(주변) 배율과 그 추정 조도(밝은 기준 300 lx × 배율, 로봇 라이트 제외)
        float amb = LiveLightingModel.AmbientFromSlider(clamped);
        return string.Format("{0} (주변광 ×{1} | ~{2} lx)", zoneLabel, amb >= 0.1f ? amb.ToString("0.##") : amb.ToString("0.####"), LiveLightingModel.ApproxLux(amb));
    }

    int ResolveApproxLux(float v)
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length < 2
            || lightBrightnessPresetLux == null || lightBrightnessPresetLux.Length < lightBrightnessPresetValues.Length)
            return 0;
        float clamped = Mathf.Clamp01(v);
        // 泥??듭빱 ?댄븯: 0 lx ~ 泥??듭빱 lx
        if (clamped <= lightBrightnessPresetValues[0]) {
            float t = lightBrightnessPresetValues[0] > 0f ? clamped / lightBrightnessPresetValues[0] : 0f;
            return Mathf.RoundToInt(Mathf.Lerp(0f, lightBrightnessPresetLux[0], t));
        }
        // ?듭빱 ?ъ씠 蹂닿컙
        for (int i = 0; i < lightBrightnessPresetValues.Length - 1; i++) {
            float lo = lightBrightnessPresetValues[i];
            float hi = lightBrightnessPresetValues[i + 1];
            if (clamped <= hi) {
                float t = (clamped - lo) / (hi - lo);
                return Mathf.RoundToInt(Mathf.Lerp(lightBrightnessPresetLux[i], lightBrightnessPresetLux[i + 1], t));
            }
        }
        return lightBrightnessPresetLux[lightBrightnessPresetLux.Length - 1];
    }

    // ?? ?됱삩??紐⑤뱶 ??移??몃뜳??留ㅽ븨 ?????????????????????????????????
    // 移?諛곗뿴 ?쒖꽌: [0]=Warm White, [1]=Cool White(Neutral), [2]=DayLight(Cool)
    // LightingTemperatureMode ?닿굅?? Random=0, Warm=1, Neutral=2, Cool=3
    static int TemperatureModeToChipIndex(LightingTemperatureMode mode)
    {
        switch (mode)
        {
            case LightingTemperatureMode.Warm:    return 0;
            case LightingTemperatureMode.Neutral: return 1;
            case LightingTemperatureMode.Cool:    return 2;
            default: return -1; // Random ??移??놁쓬
        }
    }

    static float Lerp(Vector2 range, float t) =>
        Mathf.Lerp(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y), t);
}
