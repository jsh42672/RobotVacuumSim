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
    public bool stopRobotWhenOnnxDetectsLiquid         = true;
    public bool pauseSimulationWhenOpeningResult       = true;
    [Range(0, 4)] public int selectedSimulationSpeedIndex;
    [Range(0, 2)] public int selectedOverlayModeIndex = 1; // 기본값: Mask 모드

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
    public LiquidRandomizer                        liquidRandomizer;
    public FurnitureRandomizer                     furnitureRandomizer;
    public FloorRandomizer                         floorRandomizer;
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
    [SerializeField] Slider  inferenceIntervalSlider;
    [SerializeField] Text    inferenceIntervalText;
    [SerializeField] Image[] modelSlotChipsArray   = new Image[0];
    [SerializeField] Image[] overlayModeChipsArray = new Image[0];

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
    [SerializeField] Image[]     speedChipsArray = new Image[0];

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
        PopulateChipLists();
        BindSceneReferences();
        InitSliders();
        InitResolutionDropdown();
        Refresh();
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

    public void BindSceneReferences()
    {
        if (simulationManager    == null) simulationManager    = FindAnyObjectByType<SimulationManager>();
        if (lightingManager      == null) lightingManager      = FindAnyObjectByType<LightingManager>();
        if (liquidRandomizer     == null) liquidRandomizer     = FindAnyObjectByType<LiquidRandomizer>();
        if (furnitureRandomizer  == null) furnitureRandomizer  = FindAnyObjectByType<FurnitureRandomizer>();
        if (floorRandomizer      == null) floorRandomizer      = FindAnyObjectByType<FloorRandomizer>();
        if (roomSizeManager      == null) roomSizeManager      = FindAnyObjectByType<RoomSizeManager>();
        if (segmentationDetector == null) segmentationDetector = FindAnyObjectByType<RobotViewSegmentationSentisDetector>();

        if (simulationManager != null) {
            lightingManager      ??= simulationManager.lightingManager;
            liquidRandomizer     ??= simulationManager.liquidRandomizer;
            furnitureRandomizer  ??= simulationManager.furnitureRandomizer;
            floorRandomizer      ??= simulationManager.floorRandomizer;
            segmentationDetector ??= simulationManager.robotViewSegmentationDetector;
        }

        if (cachedLiquidPrefabs == null && liquidRandomizer != null)
            cachedLiquidPrefabs = liquidRandomizer.liquidPrefabs;
    }

    // ── 갱신 ──────────────────────────────────────────────────────────
    public void Refresh()
    {
        // 슬라이더 실제 위치로 필드값 동기화 (직렬화 오염 방지)
        if (lightIntensitySlider != null) lightIntensity01 = lightIntensitySlider.value;
        if (colorTempSlider != null) fixedColorTemperatureK =
            Mathf.Round(Mathf.Lerp(2700f, 6500f, colorTempSlider.value) / 100f) * 100f;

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
        if (minPixelRatioText        != null) minPixelRatioText.text        = config != null ? config.minLiquidPixelRatio.ToString("F4") : "0.0025";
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
        RefreshChips(batchModeChips,     batchModeEnabled ? 1 : 0);
        RefreshChips(robotLightChips,    selectedRobotLightIndex);
        if (resolutionDropdown != null) resolutionDropdown.SetValueWithoutNotify(selectedResolutionIndex);

        // 슬라이더 값을 씬 조명에 즉시 반영
        ApplyLightOverride(true);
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
    public void SelectRandomFloor()      => SelectFloor(0); // 랜덤
    public void SelectIndoorTileFloor()  => SelectFloor(1); // 실내 타일
    public void SelectFineGraniteFloor() => SelectFloor(2); // Fine Granite Tile
    public void SelectLaminateFloor()    => SelectFloor(3); // Laminate Wood

    public void SelectFloor(int index)
    {
        selectedFloorIndex = index;
        RefreshChips(floorChips, index);
        ApplyConfiguredFloor();
    }

    public void ApplyConfiguredFloor()
    {
        if (floorRandomizer == null) return;
        if (selectedFloorIndex <= 0) floorRandomizer.Randomize();
        else floorRandomizer.ApplyMaterialIndex(selectedFloorIndex - 1);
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

        float b            = Mathf.Clamp01(lightIntensity01);
        float intensity    = Lerp(lightIntensityRange,      b);
        float ambient      = Lerp(ambientIntensityRange,    b);
        float reflection   = Lerp(reflectionIntensityRange, b);
        Color ambColor     = Color.Lerp(darkAmbientColor, brightAmbientColor, b);
        float liquidExposure = Lerp(liquidExposureRange, b);

        lightingManager.ApplyManualBrightness(intensity, ambient, reflection, ambColor, liquidExposure, false);
        // CeilLights: capturedBaseIntensities가 0으로 캡처되므로 ScaleAllSecondary 대신 직접 설정
        var sceneLights = UnityEngine.Object.FindObjectsByType<UnityEngine.Light>(UnityEngine.FindObjectsSortMode.None);
        foreach (var lt in sceneLights) {
            if (lt != null && lt.name.StartsWith("CeilLight"))
                lt.intensity = intensity;
        }
        if (!refreshTemperature) return;
        if (fixedColorTemperatureEnabled) lightingManager.ApplyFixedColorTemperature(fixedColorTemperatureK);
        else lightingManager.ApplyTemperatureMode(lightingTemperatureMode);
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
        fixedColorTemperatureK = Mathf.Round(Mathf.Lerp(2700f, 6500f, v) / 100f) * 100f;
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
        batchModeEnabled = (index == 1);
        if (batchIterationRow != null) batchIterationRow.SetActive(batchModeEnabled);
        if (batchSettingsRoot != null) batchSettingsRoot.SetActive(batchModeEnabled);
        RefreshChips(batchModeChips, index);
    }

    public void SelectSegFormerModel() => SwitchModelSlot(0);
    public void SelectDeepLabV3Model() => SwitchModelSlot(1);

    public void SwitchModelSlot(int index)
    {
        if (segmentationDetector == null) return;
        segmentationDetector.SwitchModelSlot(index);
        RefreshChips(modelSlotChips, index);
        Refresh();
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
        if (v <= 0f) return;
        float ratio = Mathf.Lerp(0f, 0.25f, v);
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
            liquidRandomizer.liquidPrefabs  = ResolveSelectedLiquidPrefabs();
        }
        if (simulationManager != null && simulationManager.liquidRandomizer != null
            && simulationManager.liquidRandomizer != liquidRandomizer) {
            simulationManager.liquidRandomizer.liquidCountMin = batchModeEnabled ? batchLiquidCountMin : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidCountMax = batchModeEnabled ? batchLiquidCountMax : configuredLiquidCount;
            simulationManager.liquidRandomizer.liquidPrefabs  = ResolveSelectedLiquidPrefabs();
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
            simulationManager.applyLightingOnStart = false;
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
            if (simulationManager.robotMovement != null)
                simulationManager.robotMovement.enableProximityLiquidStop = stopRobotWhenOnnxDetectsLiquid;
            simulationManager.useBatchLightIntensityOverride          = batchModeEnabled;
            simulationManager.batchLightPrimaryIntensityMin           = ResolvePrimaryLightIntensity(batchLightIntensityMin01);
            simulationManager.batchLightPrimaryIntensityMax           = ResolvePrimaryLightIntensity(batchLightIntensityMax01);
            simulationManager.randomizeFloorOnIterationStart          = selectedFloorIndex <= 0;
        }
    }

    // ── 헬퍼: 라벨 ────────────────────────────────────────────────────
    public string ResolveCurrentFloorLabel()
    {
        if (floorRandomizer != null && floorRandomizer.LastAppliedIndex >= 0) return floorRandomizer.CurrentFloorLabel;
        return selectedFloorIndex <= 0 ? "랜덤" : "바닥 " + selectedFloorIndex;
    }

    public string ResolveLightingLabel()
    {
        string tempLabel = fixedColorTemperatureEnabled
            ? Mathf.RoundToInt(fixedColorTemperatureK) + "K"
            : LightingManager.TemperatureModeToLabel(lightingTemperatureMode);
        if (lightingManager != null) tempLabel = Mathf.RoundToInt(lightingManager.AppliedColorTemperature) + "K";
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
        }
    }

    void RefreshDisabledChips(List<Image> chips)
    {
        if (chips == null) return;
        foreach (var chip in chips) {
            if (chip == null) continue;
            chip.color = Chrome;
            var text = chip.GetComponentInChildren<Text>(true);
            if (text != null) text.color = TextSecondary;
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
