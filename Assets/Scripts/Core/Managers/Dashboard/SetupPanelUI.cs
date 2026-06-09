using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Setup 페이지 전용 UI 및 설정 로직.
/// SimulationDashboard(코디네이터)에서 호출되며, 씬 시스템에 설정을 적용합니다.
/// </summary>
[DisallowMultipleComponent]
public class SetupPanelUI : MonoBehaviour
{
    // ── 바닥 ───────────────────────────────────────────────────────────
    [Header("바닥")]
    [Range(0, 4)] public int selectedFloorIndex;

    // ── 액체 ───────────────────────────────────────────────────────────
    [Header("액체")]
    public string[] liquidLabels = { "물", "콜라" };
    [Range(0, 3)]  public int  selectedLiquidIndex;
    [SerializeField] bool[] selectedLiquidTypeFlags = { true, true };
    [Range(1, 20)] public int  configuredLiquidCount = 3;

    // ── 조명 ───────────────────────────────────────────────────────────
    [Header("조명")]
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

    // ── 가구 ───────────────────────────────────────────────────────────
    [Header("가구")]
    [Range(0, 20)] public int configuredFurnitureCount = 3;

    // ── 방 크기 ────────────────────────────────────────────────────────
    [Header("방 크기")]
    [Range(0, 2)] public int selectedRoomSizeIndex = 2;

    // ── 시뮬레이션 동작 ────────────────────────────────────────────────
    [Header("시뮬레이션 동작")]
    public bool disableSimulationSpeedControl          = true;
    public bool lockResultPageUntilSimulationComplete  = true;
    public bool requireManualContinueAfterDetection    = true;
    [Tooltip("OFF면 감지 상태를 잠깐 표시한 뒤 자동으로 다시 탐색을 진행합니다.")]
    public bool autoResumeAfterDetectionInSimulation   = false;
    [Min(0f), Tooltip("자동 재개가 켜져 있을 때 감지 표시를 유지하는 시간(초)")]
    public float autoResumeAfterDetectionDelay         = 1f;
    public bool stopRobotWhenOnnxDetectsLiquid         = true;
    public bool pauseSimulationWhenOpeningResult       = true;
    [Range(0, 4)] public int selectedSimulationSpeedIndex;
    [Range(0, 2)] public int selectedOverlayModeIndex = 0; // 기본값: Box 모드 (Mask는 ONNX 비교 시 명시적 선택)

    // ── 배치 시뮬레이션 ────────────────────────────────────────────────
    [Header("배치 시뮬레이션")]
    public bool batchModeEnabled = false;
    [Range(1, 200)] public int   configuredIterations     = 10;
    [Range(0f, 1f)] public float batchLightIntensityMin01 = 0.35f;
    [Range(0f, 1f)] public float batchLightIntensityMax01 = 0.75f;
    [Range(0, 20)]  public int   batchFurnitureCountMin   = 2;
    [Range(0, 20)]  public int   batchFurnitureCountMax   = 6;
    [Range(1, 5)]   public int   batchLiquidCountMin      = 1;
    [Range(1, 5)]   public int   batchLiquidCountMax      = 3;

    // ── 씬 레퍼런스 ────────────────────────────────────────────────────
    [Header("씬 레퍼런스")]
    public LightingManager                         lightingManager;
    public LiquidManager                        liquidRandomizer;
    public FurnitureManager                     furnitureRandomizer;
    public FloorManager                         floorRandomizer;
    public RoomSizeManager                         roomSizeManager;
    public RobotViewSegmentationSentisDetector     segmentationDetector;
    public SimulationManager                       simulationManager;

    // ── UI ── ONNX 모델 ────────────────────────────────────────────────
    [Header("UI ── ONNX 모델")]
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

    // ── UI ── 배치 슬라이더 (자동 탐색 — Inspector 미연결 시 런타임에 FindBatchSliders() 탐색) ──
    [Header("UI ── 배치 슬라이더")]
    [SerializeField] Slider batchLightMinSlider;
    [SerializeField] Slider batchLightMaxSlider;
    [SerializeField] Slider batchFurnitureMinSlider;
    [SerializeField] Slider batchFurnitureMaxSlider;
    [SerializeField] Slider batchLiquidMinSlider;
    [SerializeField] Slider batchLiquidMaxSlider;
    [SerializeField] Slider iterationCountSlider;

    // ── UI ── 환경 ─────────────────────────────────────────────────────
    [Header("UI ── 환경")]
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

    // ── UI ── 액체 ─────────────────────────────────────────────────────
    [Header("UI ── 액체")]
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

    // ── 색상 상수 ──────────────────────────────────────────────────────
    static readonly Color Active        = new Color(0.38f, 0.38f, 0.38f, 1f);
    static readonly Color Surface       = Color.white;
    static readonly Color Chrome        = new Color(0.942f, 0.936f, 0.910f, 1f);
    static readonly Color TextSecondary = new Color(0.36f, 0.36f, 0.36f, 1f);

    // ── 내부 상태 ──────────────────────────────────────────────────────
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
    int selectedRobotLightIndex = 1; // 기본 OFF

    static readonly int[] ResolutionOptions  = { 256, 512, 1024 };
    int selectedResolutionIndex = 1; // 기본 512

    bool  fixedColorTemperatureEnabled;
    float fixedColorTemperatureK = 5000f;
    GameObject[] cachedLiquidPrefabs;

    // ── Unity 라이프사이클 ─────────────────────────────────────────────
    void Awake()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();
    }

    void Start()
    {
        ResolveBatchModeUiReferences();
        PopulateChipLists();
        WireChipButtonsAtRuntime();
        BindSceneReferences();
        InitSliders();
        InitResolutionDropdown();

        // 기본값 강제: 감지 시 정지 = ON
        // (씬 직렬화 오염으로 false가 저장되어 있어도 항상 ON으로 시작)
        stopRobotWhenOnnxDetectsLiquid = true;

        // 기본값 강제: 단일 실행 모드
        batchModeEnabled = false;

        Refresh();

        // 플레이 모드 시작 시 CeilLight 등 동적 조명의 base intensity를 재캡처.
        // LightingManager.Start()에서 RandomizeLighting()이 실행되지만, 씬에 저장된
        // 상태가 올바른지 확인하기 위해 방 크기를 재적용한 뒤 base 강도를 갱신한다.
        if (roomSizeManager != null) {
            int[] sizes = { 4, 8, 12 };
            roomSizeManager.ApplySize(sizes[Mathf.Clamp(selectedRoomSizeIndex, 0, 2)]);
        }
        if (lightingManager != null)
            lightingManager.RecaptureAndApply();
    }

    /// <summary>
    /// Inspector onClick이 삭제된 SimulationDashboardUI를 가리킬 경우를 대비해
    /// 모든 칩 버튼에 런타임 리스너를 추가합니다.
    /// UnityEvents는 중복 리스너를 누적하지 않으므로 매 Start마다 추가해도 안전합니다.
    /// </summary>
    void WireChipButtonsAtRuntime()
    {
        AddChipListeners(modelSlotChipsArray,       SwitchModelSlot);
        AddChipListeners(overlayModeChipsArray,     SelectOverlayMode);
        AddChipListeners(lightBrightnessChipsArray, SelectLightBrightnessPreset);
        AddChipListeners(roomSizeChipsArray,        SelectRoomSize);
        AddChipListeners(temperatureChipsArray,     SelectTemperatureMode);
        AddChipListeners(floorChipsArray,           SelectFloor);
        AddChipListeners(liquidChipsArray,          SelectLiquid);
        AddChipListeners(batchModeChipsArray,       SelectBatchMode);
        AddChipListeners(stopOnDetectChipsArray,    SelectStopOnDetect);
        AddChipListeners(robotLightChipsArray,      SelectRobotLight);
    }

    void AddChipListeners(Image[] chips, System.Action<int> action)
    {
        for (int i = 0; i < chips.Length; i++) {
            if (chips[i] == null) continue;
            var btn = chips[i].GetComponent<Button>();
            if (btn == null) continue;
            int idx = i; // 클로저 캡처
            btn.onClick.AddListener(() => action(idx));
        }
    }

    void InitResolutionDropdown()
    {
        if (resolutionDropdown == null) return;
        // 옵션은 에디터에서 직접 설정. 런타임에는 리스너 연결 + 기본값만 세팅.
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
            Image singleChip = FindButtonImageByText("단일");
            Image batchChip  = FindButtonImageByText("반복");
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

        // 슬라이더 자동 탐색 (Inspector 미연결 시)
        // Resources.FindObjectsOfTypeAll 사용 → 비활성 GameObject도 탐색 가능 (빌드 대응)
        if (minPixelRatioSlider == null)
            minPixelRatioSlider = FindSliderUnderAncestor("Label_탐지 민감도", "SliderRow/Slider");

        if (probabilityThresholdSlider == null)
            probabilityThresholdSlider = FindSliderUnderAncestor("Label_신뢰도 임계값", "SliderRow/Slider");

        // 슬라이더 범위·초기값 설정 + onValueChanged 런타임 연결
        // 순서: RemoveListener → 범위 설정 → SetValueWithoutNotify → AddListener
        // (범위 설정 시 기존 리스너가 의도치 않게 발화하는 것을 방지)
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

        // 슬라이더를 LightingManager globalBrightnessScale/globalColorTemperature로 초기화
        if (lightingManager != null) {
            // 직렬화 오염 방지: 0 또는 비정상 sentinel 값을 그대로 읽어 적용하면
            // ApplyGlobalBrightness(0) / ApplyGlobalColorTemperature(0) 가 호출되어
            // 재시작마다 값이 0으로 고착되는 버그가 발생함. 읽는 쪽에서 방어.
            float safeBrightness = lightingManager.globalBrightnessScale;
            if (safeBrightness < 0.01f) safeBrightness = 1f;
            float initBrightness01 = safeBrightness * 0.5f;
            if (lightIntensitySlider != null) {
                lightIntensitySlider.onValueChanged.RemoveListener(OnLightIntensityChanged);
                lightIntensitySlider.SetValueWithoutNotify(Mathf.Clamp01(initBrightness01));
                lightIntensitySlider.onValueChanged.AddListener(OnLightIntensityChanged);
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

            // 초기 밝기 + 색온도를 즉시 씬에 적용
            ApplyLightOverride(true);
        }

        if (cachedLiquidPrefabs == null && liquidRandomizer != null)
            cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;

        // 배치 슬라이더 자동 탐색 + 런타임 리스너 연결
        FindBatchSliders();
        WireBatchSliders();
    }

    // ── 갱신 ──────────────────────────────────────────────────────────
    public void Refresh()
    {
        // 슬라이더 실제 위치로 필드값 동기화 (직렬화 오염 방지)
        if (lightIntensitySlider != null) lightIntensity01 = lightIntensitySlider.value;
        if (colorTempSlider != null) fixedColorTemperatureK =
            Mathf.Round(Mathf.Lerp(1000f, 10000f, colorTempSlider.value) / 100f) * 100f;

        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();

        var config = segmentationDetector != null ? segmentationDetector.config : null;
        string modelLabel = config != null
            ? config.modelType + ": " + (config.modelAsset != null ? config.modelAsset.name + ".onnx" : "ONNX 미지정")
            : "ONNX 미지정";
        Vector2Int resolution = segmentationDetector != null && segmentationDetector.RuntimeInputResolution.x > 0
            ? segmentationDetector.RuntimeInputResolution
            : config != null ? config.inputResolution : new Vector2Int(512, 512);

        if (modelFileText        != null) modelFileText.text        = modelLabel;
        if (inputResolutionText  != null) inputResolutionText.text  = resolution.x + " x " + resolution.y;
        if (onnxSetupStatusText  != null) onnxSetupStatusText.text  = ResolveOnnxShortStatus();
        if (probabilityThresholdText != null) probabilityThresholdText.text = config != null ? config.probabilityThreshold.ToString("F2") : "0.50";
        if (minPixelRatioText        != null) minPixelRatioText.text        = config != null ? config.minLiquidPixelRatio.ToString("F4") : "0.0050";
        // 슬라이더 위치는 BindSceneReferences()에서 초기화하고 onValueChanged 리스너로 유지.
        // Refresh에서 매 프레임 SetValueWithoutNotify를 호출하면 드래그가 방해되므로 호출하지 않음.
        float curInterval = segmentationDetector != null ? segmentationDetector.inferenceInterval : 0.5f;
        float curRate     = 1f / Mathf.Max(0.01f, curInterval);
        if (inferenceIntervalText != null) inferenceIntervalText.text = Mathf.RoundToInt(curRate) + "/s";
        if (inferenceIntervalSlider != null)
            inferenceIntervalSlider.SetValueWithoutNotify(Mathf.Clamp01(Mathf.InverseLerp(1f, 10f, curRate)));
        if (lightIntensityText       != null) lightIntensityText.text       = ResolveLightBrightnessLabel(lightIntensity01);
        if (colorTempKelvinText      != null) colorTempKelvinText.text      = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        if (liquidCountText          != null) liquidCountText.text          = configuredLiquidCount.ToString();
        if (furnitureCountText       != null) furnitureCountText.text       = configuredFurnitureCount.ToString();
        if (batchIterationText       != null) batchIterationText.text       = configuredIterations.ToString();
        if (batchIterationRow        != null) batchIterationRow.SetActive(batchModeEnabled);
        if (batchSettingsRoot        != null) batchSettingsRoot.SetActive(batchModeEnabled);
        RefreshBatchSettingsTexts();

        RefreshChips(lightBrightnessChips, selectedLightBrightnessIndex);
        RefreshChips(roomSizeChips,        selectedRoomSizeIndex);
        RefreshChips(temperatureChips,     fixedColorTemperatureEnabled ? -1 : TemperatureModeToChipIndex(lightingTemperatureMode));
        if (colorTempSliderRow != null) colorTempSliderRow.SetActive(true); // 항상 표시
        RefreshChips(floorChips,       selectedFloorIndex);
        RefreshLiquidTypeChips();
        RefreshChips(speedChips,       selectedSimulationSpeedIndex);
        if (disableSimulationSpeedControl) RefreshDisabledChips(speedChips);

        int activeSlot = segmentationDetector != null ? segmentationDetector.activeSlotIndex : -1;
        RefreshChips(modelSlotChips,     activeSlot >= 0 ? activeSlot : 0);
        RefreshChips(overlayModeChips,   selectedOverlayModeIndex);
        RefreshChips(stopOnDetectChips,  stopRobotWhenOnnxDetectsLiquid ? 0 : 1);
        RefreshBatchModeChips();
        RefreshChips(robotLightChips,    selectedRobotLightIndex);
        if (resolutionDropdown != null) resolutionDropdown.SetValueWithoutNotify(selectedResolutionIndex);

        // 슬라이더 값을 씬 조명에 즉시 반영 — temperature는 사용자 조작 시에만 변경
        ApplyLightOverride(false);
    }

    // ── ONNX 해상도 선택 ──────────────────────────────────────────────
    public void SelectResolution256() => SelectResolution(0);
    public void SelectResolution512() => SelectResolution(1);
    public void SelectResolution1024() => SelectResolution(2);

    public void SelectResolution(int index)
    {
        if (index < 0 || index >= ResolutionOptions.Length) return;
        selectedResolutionIndex = index;

        int res = ResolutionOptions[index];
        var det = segmentationDetector;
        if (det == null && simulationManager != null) det = simulationManager.robotViewSegmentationDetector;
        if (det != null && det.config != null) {
            det.config.inputResolution           = new Vector2Int(res, res);
            det.config.fallbackInputResolution   = new Vector2Int(res, res);
            det.config.autoDetectInputResolution = false;
            det.Initialize();
            Debug.Log("[Setup] ONNX 해상도 변경: " + res + "x" + res);
        }
        Refresh();
    }

    // ── 바닥 선택 ──────────────────────────────────────────────────────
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

    // ── 방 크기 선택 ───────────────────────────────────────────────────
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
        // 방 크기 변경 시 CeilLight가 재생성되므로 base intensities 재캡처 후 재적용
        if (lightingManager != null)
            lightingManager.RecaptureAndApply();
    }

    // ── 감지 시 정지 ───────────────────────────────────────────────────
    public void SelectStopOnDetectOn()  => SelectStopOnDetect(0);
    public void SelectStopOnDetectOff() => SelectStopOnDetect(1);

    public void SelectStopOnDetect(int index)
    {
        stopRobotWhenOnnxDetectsLiquid = (index == 0);
        RefreshChips(stopOnDetectChips, index);
        // 로봇에 즉시 반영
        if (simulationManager != null && simulationManager.robotMovement != null)
            simulationManager.robotMovement.enableProximityLiquidStop = (index == 0);
    }

    // ── 로봇 라이트 ───────────────────────────────────────────────────
    public void SelectRobotLightOn()  => SelectRobotLight(0);
    public void SelectRobotLightOff() => SelectRobotLight(1);

    public void SelectRobotLight(int index)
    {
        selectedRobotLightIndex = index;
        RefreshChips(robotLightChips, index);
        if (lightingManager != null)
            lightingManager.SetRobotHeadLight(index == 0);
    }

    // ── 조명 선택 ──────────────────────────────────────────────────────
    public void SelectVeryDarkLight()   => SelectLightBrightnessPreset(0);
    public void SelectDarkLight()       => SelectLightBrightnessPreset(1);
    public void SelectBrightLight()     => SelectLightBrightnessPreset(2);
    public void SelectVeryBrightLight() => SelectLightBrightnessPreset(3);

    public void SelectLightBrightnessPreset(int index)
    {
        int maxIdx = lightBrightnessPresetValues != null ? lightBrightnessPresetValues.Length - 1 : 3;
        selectedLightBrightnessIndex = Mathf.Clamp(index, 0, maxIdx);
        lightIntensity01 = ResolveLightBrightnessPresetValue(selectedLightBrightnessIndex);
        RefreshChips(lightBrightnessChips, selectedLightBrightnessIndex);
        ApplyLightOverride(false);
    }

    public void OnLightIntensityChanged(float v)
    {
        lightIntensity01 = Mathf.Clamp01(v);
        if (lightIntensityText != null) lightIntensityText.text = ResolveLightBrightnessLabel(lightIntensity01);
        ApplyLightOverride(false);
    }

    public void ApplyLightOverride(bool refreshTemperature)
    {
        if (lightingManager == null) BindSceneReferences();
        if (lightingManager == null) return;

        // 슬라이더 0-1 → globalBrightnessScale 0-2 직접 연동
        lightingManager.ApplyGlobalBrightness(Mathf.Clamp01(lightIntensity01) * 2f);

        if (!refreshTemperature) return;
        // 색온도 슬라이더 → globalColorTemperature 직접 연동
        lightingManager.overrideColorTemperature = true;
        lightingManager.ApplyGlobalColorTemperature(fixedColorTemperatureK);
    }

    // ── 색온도 선택 ────────────────────────────────────────────────────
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
        fixedColorTemperatureEnabled = true; // 슬라이더 조작 시 Fixed 모드로 전환
        fixedColorTemperatureK = Mathf.Round(Mathf.Lerp(1000f, 10000f, v) / 100f) * 100f;
        if (colorTempKelvinText != null) colorTempKelvinText.text = Mathf.RoundToInt(fixedColorTemperatureK) + "K";
        ApplyLightOverride(true);
    }

    // ── 액체 선택 ──────────────────────────────────────────────────────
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

    // ── 배치 / 배속 / 모델 선택 ───────────────────────────────────────
    public void SelectSingleRunMode() => SelectBatchMode(0);
    public void SelectBatchRunMode()  => SelectBatchMode(1);

    public void SelectBatchMode(int index)
    {
        // 반복 실행은 현재 UI에서 제공하지 않으므로 클릭/직접 이벤트 모두 단일 모드로 고정합니다.
        batchModeEnabled = false;
        if (batchIterationRow != null) batchIterationRow.SetActive(batchModeEnabled);
        if (batchSettingsRoot != null) batchSettingsRoot.SetActive(batchModeEnabled);
        RefreshBatchModeChips();
    }

    /// <summary>
    /// 단일/반복 칩 전용 갱신.
    /// 단일(chip[0]) = 기본 선택, 반복(chip[1]) = 비선택 시 비활성처럼(흐리게) 표시.
    /// 반복 버튼은 실제 클릭도 차단합니다.
    /// </summary>
    void RefreshBatchModeChips()
    {
        if (batchModeChips.Count == 0) {
            ResolveBatchModeUiReferences();
            CopyToList(batchModeChipsArray, batchModeChips);
        }

        if (batchModeChips == null) return;
        for (int i = 0; i < batchModeChips.Count; i++)
        {
            var chip = batchModeChips[i];
            if (chip == null) continue;

            bool isActive = batchModeEnabled ? (i == 1) : (i == 0);

            if (isActive)
            {
                // 선택된 칩: 진한 배경
                chip.color = Active;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = Color.white;
            }
            else if (i == 1)
            {
                // 반복 칩 — 비선택 시 비활성 스타일 + 클릭 차단
                chip.color = Chrome;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.38f);
                var btn = chip.GetComponent<Button>();
                if (btn != null) btn.interactable = false;
            }
            else
            {
                // 단일 칩 — 비선택 시 일반 Surface 스타일
                chip.color = Surface;
                var txt = chip.GetComponentInChildren<Text>(true);
                if (txt != null) txt.color = TextSecondary;
                var btn = chip.GetComponent<Button>();
                if (btn != null) btn.interactable = true;
            }
        }
    }

    public void SelectSegFormerModel() => SwitchModelSlot(0);
    public void SelectDeepLabV3Model() => SwitchModelSlot(1);

    public void SwitchModelSlot(int index)
    {
        if (segmentationDetector == null) return;
        segmentationDetector.SwitchModelSlot(index);
        RefreshChips(modelSlotChips, index);
        // 모델 전환 시 슬라이더를 새 모델의 초기값으로 즉시 동기화
        // (Refresh는 드래그 방해 방지를 위해 슬라이더 위치를 갱신하지 않으므로 여기서 강제 동기화)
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

        if (inferenceIntervalSlider != null) {
            float rate = 1f / Mathf.Max(0.01f, segmentationDetector.inferenceInterval);
            inferenceIntervalSlider.SetValueWithoutNotify(Mathf.Clamp01(Mathf.InverseLerp(1f, 10f, rate)));
        }
    }

    public void SelectBoxOverlay()  => SelectOverlayMode(0);
    public void SelectMaskOverlay() => SelectOverlayMode(1);
    public void SelectNoOverlay()   => SelectOverlayMode(2);

    public void SelectOverlayMode(int index)
    {
        selectedOverlayModeIndex = Mathf.Clamp(index, 0, 2);
        RefreshChips(overlayModeChips, selectedOverlayModeIndex);
    }

    // ── 슬라이더 콜백 ─────────────────────────────────────────────────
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
        configuredIterations = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(1f, 200f, v)), 1, 200);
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
        // 슬라이더 maxValue=0.05 → v가 직접 minLiquidPixelRatio 값
        // 0.005(10%), 0.01(20%), 0.025(50%), 0.05(100%)
        float ratio = Mathf.Clamp(v, 0f, 0.05f);
        var config = segmentationDetector != null ? segmentationDetector.config : null;
        if (config != null) config.minLiquidPixelRatio = ratio;
        if (minPixelRatioText != null) minPixelRatioText.text = ratio.ToString("F4");
    }

    /// <summary>
    /// 슬라이더 0→1 을 추론 속도 1→10/s 선형 매핑.
    /// interval = 1/rate 로 역산하여 적용.
    /// </summary>
    public void OnInferenceIntervalChanged(float v)
    {
        float rate     = Mathf.Lerp(1f, 10f, Mathf.Clamp01(v));
        float interval = 1f / rate;
        if (segmentationDetector != null) segmentationDetector.inferenceInterval = interval;
        if (inferenceIntervalText != null)
            inferenceIntervalText.text = Mathf.RoundToInt(rate) + "/s";
    }

    // ── 시스템 적용 ────────────────────────────────────────────────────
    public void ApplySetupToSystems()
    {
        EnsureLiquidTypeSelectionInitialized();
        NormalizeBatchSettings();

        configuredLiquidCount    = Mathf.Clamp(configuredLiquidCount,    1, 20);
        configuredFurnitureCount = Mathf.Clamp(configuredFurnitureCount, 0, 20);

        if (liquidRandomizer != null) {
            if (cachedLiquidPrefabs == null || cachedLiquidPrefabs.Length == 0)
                cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
            liquidRandomizer.liquidCountMin = batchModeEnabled ? batchLiquidCountMin : configuredLiquidCount;
            liquidRandomizer.liquidCountMax = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
            liquidRandomizer.liquidPrefabs  = cachedLiquidPrefabs; // 외형 전체 사용, 타입은 preset으로 제어
            // UI 선택 → LiquidManager.allowWater / allowCola 동기화
            liquidRandomizer.SetAllowedTypes(
                water: IsLiquidTypeSelected(0),
                cola:  IsLiquidTypeSelected(1));
        }
        if (simulationManager != null && simulationManager.liquidRandomizer != null
            && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = batchModeEnabled ? batchLiquidCountMin : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidPrefabs  = cachedLiquidPrefabs;
            simulationManager.liquidRandomizer.SetAllowedTypes(
                water: IsLiquidTypeSelected(0),
                cola:  IsLiquidTypeSelected(1));
        }
        if (furnitureRandomizer != null) {
            furnitureRandomizer.furnitureCount    = configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMin = batchModeEnabled ? batchFurnitureCountMin : configuredFurnitureCount;
            furnitureRandomizer.furnitureCountMax = batchModeEnabled ? batchFurnitureCountMax : configuredFurnitureCount;
        }
        if (simulationManager != null && simulationManager.furnitureRandomizer != null) {
            simulationManager.furnitureRandomizer.furnitureCount    = configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMin = batchModeEnabled ? batchFurnitureCountMin : configuredFurnitureCount;
            simulationManager.furnitureRandomizer.furnitureCountMax = batchModeEnabled ? batchFurnitureCountMax : configuredFurnitureCount;
        }
        if (simulationManager != null) {
            simulationManager.spawnFurnitureOnStart  = configuredFurnitureCount > 0;
            // Setup에서 조명을 직접 설정하므로 시뮬레이션의 랜덤 조명 비활성화
            simulationManager.applyLightingOnStart = batchModeEnabled;
        }

        ApplyConfiguredFloor();
        ApplyLightOverride(true);

        // 해상도 적용 (시뮬레이션 시작 전 최종 반영)
        if (selectedResolutionIndex >= 0 && selectedResolutionIndex < ResolutionOptions.Length) {
            var det = segmentationDetector;
            if (det == null && simulationManager != null) det = simulationManager.robotViewSegmentationDetector;
            if (det != null && det.config != null) {
                int res = ResolutionOptions[selectedResolutionIndex];
                det.config.inputResolution         = new Vector2Int(res, res);
                det.config.fallbackInputResolution = new Vector2Int(res, res);
            }
        }

        if (simulationManager != null) {
            // ONNX → 로봇 직접 정지는 항상 꺼짐.
            // 감지 시 정지 버튼은 Proximity(카메라 뷰포트 기반)만 제어.
            simulationManager.notifyRobotControllerFromPredictions =
                simulationManager.debugLogSegmentationDetectionsWithoutStoppingRobot;
            simulationManager.notifyRobotControllerFromGroundTruth    = false;

            // robotMovement 참조가 없으면 씬에서 직접 탐색 (ApplySetupToSystems 타이밍 버그 방지)
            BasicRobotNavMovement rm = simulationManager.robotMovement
                ?? Object.FindAnyObjectByType<BasicRobotNavMovement>();
            if (rm != null) {
                rm.enableProximityLiquidStop = stopRobotWhenOnnxDetectsLiquid;
                rm.autoResumeAfterLiquidDetection = autoResumeAfterDetectionInSimulation;
                rm.autoResumeAfterLiquidDetectionDelay = Mathf.Max(0f, autoResumeAfterDetectionDelay);
            }
            simulationManager.useBatchLightIntensityOverride          = batchModeEnabled;
            simulationManager.batchLightPrimaryIntensityMin           = ResolvePrimaryLightIntensity(batchLightIntensityMin01);
            simulationManager.batchLightPrimaryIntensityMax           = ResolvePrimaryLightIntensity(batchLightIntensityMax01);
            simulationManager.randomizeFloorOnIterationStart          = false;
        }
    }

    // ── 헬퍼: 슬라이더 탐색 ─────────────────────────────────────────────
    /// <summary>
    /// 비활성 오브젝트 포함 특정 이름의 Transform을 탐색합니다.
    /// GameObject.Find()는 비활성 오브젝트를 탐색 못해 빌드에서 실패할 수 있습니다.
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

    /// <summary>조상 오브젝트 이름 → 상대 경로로 Slider 탐색 (비활성 포함).</summary>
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
    /// BatchSettingsRoot 하위 Left/RightBatchColumn에서 슬라이더를 sibling 인덱스로 탐색합니다.
    /// Inspector 미연결 시 호출됩니다.
    /// 구조: BatchSettingsRoot/LeftBatchColumn/[idx=1]SliderRow(조명min)/[idx=3]SliderRow(가구min)/[idx=5]SliderRow(액체min)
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

    /// <summary>배치 슬라이더에 런타임 onValueChanged 리스너를 연결합니다.</summary>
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

    // ── 헬퍼: 라벨 ────────────────────────────────────────────────────
    /// <summary>방 크기 선택 인덱스 기반 맵 라벨 (고정 프리셋 폐기 후 대체)</summary>
    public string ResolveMapLabel()
    {
        string[] labels = { "4×4", "8×8", "12×12" };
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
        int fallback = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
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
        if (det != null) {
            int rateHz = Mathf.RoundToInt(1f / Mathf.Max(0.01f, det.inferenceInterval));
            inferenceRate = rateHz + "/s";
        }
        if (config != null) {
            threshold = config.probabilityThreshold.ToString("F2");
            minPixel  = config.minLiquidPixelRatio.ToString("F4");
        }
        if (rm != null) proxStop = rm.enableProximityLiquidStop ? "ON" : "OFF";
        return "추론량 " + inferenceRate + "  |  임계값 " + threshold
             + "  |  민감도 " + minPixel + "  |  근접정지 " + proxStop;
    }

    public float ResolvePrimaryLightIntensity(float normalized)
    {
        float min = Mathf.Min(lightIntensityRange.x, lightIntensityRange.y);
        float max = Mathf.Max(lightIntensityRange.x, lightIntensityRange.y);
        return Mathf.Lerp(min, max, Mathf.Clamp01(normalized));
    }

    // ── 내부 헬퍼 ─────────────────────────────────────────────────────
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
        configuredLiquidCount    = Mathf.Clamp(configuredLiquidCount, 1, 20);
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
            // 비활성화 복원 (RefreshDisabledChips가 덮어쓰기 전 기본값 보장)
            var btn = chip.GetComponent<Button>();
            if (btn != null) btn.interactable = true;
        }
    }

    void RefreshDisabledChips(List<Image> chips)
    {
        if (chips == null) return;
        foreach (var chip in chips) {
            if (chip == null) continue;
            chip.color = Chrome;
            var text = chip.GetComponentInChildren<Text>(true);
            // 텍스트를 반투명하게 처리해 비활성 상태를 시각적으로 명확히 표현
            if (text != null) text.color = new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.38f);
            // 클릭 완전 차단 — hover 효과도 사라짐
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

        // 구간 레이블: nearest preset
        string zoneLabel = (Mathf.RoundToInt(clamped * 100f)) + "%";
        if (lightBrightnessPresetValues != null && lightBrightnessPresetValues.Length > 0) {
            int best = 0; float bestDist = float.MaxValue;
            for (int i = 0; i < lightBrightnessPresetValues.Length; i++) {
                float d = Mathf.Abs(lightBrightnessPresetValues[i] - clamped);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (lightBrightnessPresetLabels != null && best < lightBrightnessPresetLabels.Length
                && !string.IsNullOrEmpty(lightBrightnessPresetLabels[best]))
                zoneLabel = lightBrightnessPresetLabels[best];
        }

        // Unity 강도값
        float unityIntensity = clamped * lightIntensityRange.y;

        // 근사 lux (프리셋 앵커 사이 선형 보간)
        int approxLux = ResolveApproxLux(clamped);

        return string.Format("{0} ({1:F2} | ~{2} lx)", zoneLabel, unityIntensity, approxLux);
    }

    int ResolveApproxLux(float v)
    {
        if (lightBrightnessPresetValues == null || lightBrightnessPresetValues.Length < 2
            || lightBrightnessPresetLux == null || lightBrightnessPresetLux.Length < lightBrightnessPresetValues.Length)
            return 0;
        float clamped = Mathf.Clamp01(v);
        // 첫 앵커 이하: 0 lx ~ 첫 앵커 lx
        if (clamped <= lightBrightnessPresetValues[0]) {
            float t = lightBrightnessPresetValues[0] > 0f ? clamped / lightBrightnessPresetValues[0] : 0f;
            return Mathf.RoundToInt(Mathf.Lerp(0f, lightBrightnessPresetLux[0], t));
        }
        // 앵커 사이 보간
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

    // ── 색온도 모드 → 칩 인덱스 매핑 ─────────────────────────────────
    // 칩 배열 순서: [0]=Warm White, [1]=Cool White(Neutral), [2]=DayLight(Cool)
    // LightingTemperatureMode 열거형: Random=0, Warm=1, Neutral=2, Cool=3
    static int TemperatureModeToChipIndex(LightingTemperatureMode mode)
    {
        switch (mode)
        {
            case LightingTemperatureMode.Warm:    return 0;
            case LightingTemperatureMode.Neutral: return 1;
            case LightingTemperatureMode.Cool:    return 2;
            default: return -1; // Random → 칩 없음
        }
    }

    static float Lerp(Vector2 range, float t) =>
        Mathf.Lerp(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y), t);
}
