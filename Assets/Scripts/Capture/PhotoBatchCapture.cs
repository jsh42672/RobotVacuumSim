using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// 배치 자동 캡처 스크립트.
/// PlayMode에서 Inspector의 [Start Batch Capture] 버튼 또는 컨텍스트 메뉴로 실행.
/// 저장 경로: Assets/LiquidPhotos/
///
/// [씬 오브젝트 방식]
/// sceneLiquidVariants 배열에 씬에 배치된 액체 오브젝트를 넣으면
/// 캡처 시 해당 오브젝트만 활성화하고 나머지는 비활성화합니다.
/// 이 배열이 비어있으면 기존 RuntimeSpawn 방식을 사용합니다.
/// </summary>
[DisallowMultipleComponent]
public class PhotoBatchCapture : MonoBehaviour
{
    [Serializable]
    public struct LiquidShapeConfig
    {
        public string label;
        [Range(0.05f, 1f)]  public float scale;
        [Range(0.005f, 0.15f)] public float thickness;

        public LiquidShapeConfig(string label, float scale, float thickness)
        {
            this.label     = label;
            this.scale     = scale;
            this.thickness = thickness;
        }
    }

    [Serializable]
    public struct LightingConfig
    {
        public string label;
        [Range(0, 1)] public int angle;       // 0=Top, 1=SideLow
        [Range(0, 3)] public int brightness;  // 0=VeryDark, 1=Dark, 2=Normal, 3=Bright
        [Range(0, 2)] public int colorTemp;   // 0=Warm, 1=Neutral, 2=Cool

        public LightingConfig(string label, int angle, int brightness, int colorTemp)
        {
            this.label      = label;
            this.angle      = angle;
            this.brightness = brightness;
            this.colorTemp  = colorTemp;
        }
    }

    // ── References ──────────────────────────────────────────────────────────
    [Header("References")]
    public RobotViewOnnxTestBench testBench;
    public PhotoLightingPresetRig lightingRig;

    // ── Output ──────────────────────────────────────────────────────────────
    [Header("Output")]
    public string outputSubFolder = "LiquidPhotos";
    public bool createSubFolderPerFloor;

    // ── Floor ───────────────────────────────────────────────────────────────
    [Header("Floor Indices (TestBench floorMaterials 기준)")]
    public int[] floorIndices = { 0, 1, 2, 3, 4 };

    // ── Lighting ────────────────────────────────────────────────────────────
    [Header("Lighting Presets")]
    public LightingConfig[] lightingPresets = {
        new LightingConfig("VeryDark_Warm_Top",    0, 0, 0),
        new LightingConfig("VeryDark_Neutral_Top", 0, 0, 1),
        new LightingConfig("VeryDark_Cool_Top",    0, 0, 2),
        new LightingConfig("Bright_Warm_Top",      0, 3, 0),
        new LightingConfig("Bright_Neutral_Top",   0, 3, 1),
        new LightingConfig("Bright_Cool_Top",      0, 3, 2),
    };

    // ── [씬 오브젝트 방식] ───────────────────────────────────────────────────
    [Header("씬 배치 액체 오브젝트 (채우면 씬 오브젝트 방식 사용)")]
    [Tooltip("씬에 미리 배치된 액체 오브젝트. 캡처 시 하나씩 활성화하고 나머지는 비활성화합니다.")]
    public GameObject[] sceneLiquidVariants;

    // ── [런타임 생성 방식] ──────────────────────────────────────────────────
    [Header("Liquid Material Indices (sceneLiquidVariants 비어있을 때만 사용)")]
    public int[] liquidMaterialIndices = { 0 };

    [Header("Liquid Shapes (sceneLiquidVariants 비어있을 때만 사용)")]
    public LiquidShapeConfig[] liquidShapes = {
        new LiquidShapeConfig("S_Thin",   0.20f, 0.020f),
        new LiquidShapeConfig("M_Normal", 0.35f, 0.040f),
        new LiquidShapeConfig("L_Normal", 0.52f, 0.045f),
    };

    // ── Position ────────────────────────────────────────────────────────────
    [Header("Distances (m)")]
    public float[] captureDistances = { 0.75f };

    [Header("X Offsets")]
    public float[] captureXOffsets = { 0f };

    // ── Timing ──────────────────────────────────────────────────────────────
    [Header("Timing")]
    [Tooltip("각 캡처 전 렌더링 안정화 대기 프레임")]
    public int settleFrames = 3;

    // ── Runtime State ────────────────────────────────────────────────────────
    [Header("Runtime (읽기 전용)")]
    [SerializeField] bool  capturing;
    [SerializeField] int   capturedCount;
    [SerializeField] int   totalCount;
    [SerializeField] string currentStatus = "Idle";

    Coroutine captureRoutine;

    bool UseSceneVariants => sceneLiquidVariants != null && sceneLiquidVariants.Length > 0;

    // ──────────────────────────────────────────────────────────────────────

    [ContextMenu("Calculate Total Count")]
    public void CalculateTotalCount()
    {
        int liquidCount = UseSceneVariants
            ? sceneLiquidVariants.Length
            : liquidMaterialIndices.Length * liquidShapes.Length;

        int n = floorIndices.Length
              * lightingPresets.Length
              * liquidCount
              * captureDistances.Length
              * captureXOffsets.Length;
        Debug.Log($"[PhotoBatch] 예상 캡처 수: {n}장 (씬오브젝트방식={UseSceneVariants})");
    }

    [ContextMenu("Start Batch Capture")]
    public void StartBatchCapture()
    {
        if (!Application.isPlaying) {
            Debug.LogWarning("[PhotoBatch] Play Mode에서 실행해야 합니다.");
            return;
        }

        if (capturing) {
            Debug.LogWarning("[PhotoBatch] 이미 캡처 중입니다.");
            return;
        }

        if (testBench == null || lightingRig == null) {
            Debug.LogError("[PhotoBatch] TestBench 또는 LightingRig가 연결되지 않았습니다.");
            return;
        }

        captureRoutine = StartCoroutine(RunCapture());
    }

    [ContextMenu("Stop Capture")]
    public void StopCapture()
    {
        if (captureRoutine != null) {
            StopCoroutine(captureRoutine);
            captureRoutine = null;
        }

        capturing     = false;
        currentStatus = "Stopped";
        testBench.BatchResetDistance();
        Debug.Log($"[PhotoBatch] 캡처 중단. 완료: {capturedCount}/{totalCount}");
    }

    IEnumerator RunCapture()
    {
        capturing     = true;
        capturedCount = 0;

        string outputPath = Path.Combine(Application.dataPath, outputSubFolder);
        Directory.CreateDirectory(outputPath);

        // ── UI Canvas 비활성화 ────────────────────────────────────────────
        var canvasObjects = new System.Collections.Generic.List<GameObject>();
        foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
        {
            if (canvas.gameObject.activeSelf && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                canvas.gameObject.SetActive(false);
                canvasObjects.Add(canvas.gameObject);
            }
        }

        // ── ONNX 추론 비활성화 ────────────────────────────────────────────
        var detector = UnityEngine.Object.FindAnyObjectByType<RobotViewSegmentationSentisDetector>();
        bool wasInferenceEnabled = false;
        if (detector != null) {
            wasInferenceEnabled = detector.IsInferenceEnabled;
            detector.SetInferenceEnabled(false);
        }

        if (UseSceneVariants)
        {
            yield return RunCapture_SceneVariants(outputPath);
        }
        else
        {
            yield return RunCapture_RuntimeSpawn(outputPath);
        }

        testBench.BatchResetDistance();
        capturing     = false;
        currentStatus = $"완료. {capturedCount}/{totalCount}장 저장됨";
        Debug.Log($"[PhotoBatch] 캡처 완료: {capturedCount}/{totalCount}장 → {outputPath}");

        // ── Canvas 복원 ──────────────────────────────────────────────────
        foreach (var go in canvasObjects)
            if (go != null) go.SetActive(true);

        // ── ONNX 추론 복원 ───────────────────────────────────────────────
        if (detector != null)
            detector.SetInferenceEnabled(wasInferenceEnabled);
    }

    /// <summary>씬에 배치된 오브젝트를 하나씩 활성화하며 캡처</summary>
    IEnumerator RunCapture_SceneVariants(string outputPath)
    {
        // 모든 variant 비활성화
        foreach (var v in sceneLiquidVariants)
            if (v != null) v.SetActive(false);

        totalCount = floorIndices.Length
                   * lightingPresets.Length
                   * sceneLiquidVariants.Length
                   * captureDistances.Length
                   * captureXOffsets.Length;

        yield return null;
        Debug.Log($"[PhotoBatch] 씬오브젝트 방식 시작. 총 {totalCount}장 → {outputPath}");

        foreach (int floorIdx in floorIndices)
        foreach (LightingConfig light in lightingPresets)
        for (int varIdx = 0; varIdx < sceneLiquidVariants.Length; varIdx++)
        foreach (float dist in captureDistances)
        foreach (float xOff in captureXOffsets)
        {
            var variant = sceneLiquidVariants[varIdx];
            if (variant == null) continue;

            // 현재 variant만 활성화, 나머지 비활성화
            for (int i = 0; i < sceneLiquidVariants.Length; i++)
                if (sceneLiquidVariants[i] != null)
                    sceneLiquidVariants[i].SetActive(i == varIdx);

            // 바닥·조명 적용
            testBench.BatchSetFloor(floorIdx);
            lightingRig.ApplyPreset(light.angle, light.brightness, light.colorTemp);
            testBench.BatchSetLightIndex(light.brightness);
            Debug.Log($"[Capture] {light.label} → brightness={light.brightness} | CeilingFill={lightingRig.ceilingFills[0]?.intensity:F4} | ambientIntensity={RenderSettings.ambientIntensity:F4} | extraLights active: {string.Join(",", System.Array.ConvertAll(lightingRig.extraLightsToDisableInVeryDark ?? new Light[0], l => l != null ? l.gameObject.activeSelf.ToString() : "null"))}");

            string varLabel = variant.name;
            currentStatus = $"[{capturedCount+1}/{totalCount}] fl={floorIdx} {light.label} {varLabel} d={dist:0.00} x={xOff:0.00}";

            // ── 렌더링 안정화 대기 ────────────────────────────────────
            for (int f = 0; f < Mathf.Max(1, settleFrames); f++)
                yield return null;
            yield return new WaitForEndOfFrame();

            // ── PNG 저장 ──────────────────────────────────────────────
            string floorSubDir = createSubFolderPerFloor
                ? Path.Combine(outputPath, $"floor_{floorIdx}")
                : outputPath;
            Directory.CreateDirectory(floorSubDir);

            string xLabel   = xOff < -0.01f ? "L" : xOff > 0.01f ? "R" : "C";
            string fileName = $"fl{floorIdx}_{light.label}_{varLabel}_d{dist:0.00}_{xLabel}.png";
            string filePath = Path.Combine(floorSubDir, fileName);

            bool saved = SaveCapture(filePath);
            if (saved) capturedCount++;
        }

        // 완료 후 모든 variant 다시 활성화 (씬 원상복구)
        foreach (var v in sceneLiquidVariants)
            if (v != null) v.SetActive(true);
    }

    /// <summary>런타임으로 액체를 스폰하며 캡처 (기존 방식)</summary>
    IEnumerator RunCapture_RuntimeSpawn(string outputPath)
    {
        // 씬에 이미 배치된 Liquid 태그 오브젝트 비활성화 (충돌 방지)
        var sceneLiquids = new System.Collections.Generic.List<GameObject>();
        foreach (var go in GameObject.FindGameObjectsWithTag("Liquid"))
            if (go.activeSelf) { go.SetActive(false); sceneLiquids.Add(go); }

        totalCount = floorIndices.Length
                   * lightingPresets.Length
                   * liquidMaterialIndices.Length
                   * liquidShapes.Length
                   * captureDistances.Length
                   * captureXOffsets.Length;

        yield return null;
        Debug.Log($"[PhotoBatch] 런타임스폰 방식 시작. 총 {totalCount}장 → {outputPath}");

        foreach (int floorIdx in floorIndices)
        foreach (LightingConfig light in lightingPresets)
        foreach (int matIdx in liquidMaterialIndices)
        foreach (LiquidShapeConfig shape in liquidShapes)
        foreach (float dist in captureDistances)
        foreach (float xOff in captureXOffsets)
        {
            testBench.BatchSetFloor(floorIdx);
            lightingRig.ApplyPreset(light.angle, light.brightness, light.colorTemp);
            testBench.BatchSetLightIndex(light.brightness);
            testBench.BatchSpawnLiquid(matIdx, shape.scale, shape.thickness, dist, xOff);

            currentStatus = $"[{capturedCount+1}/{totalCount}] fl={floorIdx} {light.label} mat={matIdx} {shape.label} d={dist:0.00} x={xOff:0.00}";

            for (int f = 0; f < Mathf.Max(1, settleFrames); f++)
                yield return null;
            yield return new WaitForEndOfFrame();

            string floorSubDir = createSubFolderPerFloor
                ? Path.Combine(outputPath, $"floor_{floorIdx}")
                : outputPath;
            Directory.CreateDirectory(floorSubDir);

            string xLabel   = xOff < -0.01f ? "L" : xOff > 0.01f ? "R" : "C";
            string fileName = $"fl{floorIdx}_{light.label}_mat{matIdx}_{shape.label}_d{dist:0.00}_{xLabel}.png";
            string filePath = Path.Combine(floorSubDir, fileName);

            bool saved = SaveCapture(filePath);
            if (saved) capturedCount++;
        }

        // 씬 Liquid 복원
        foreach (var go in sceneLiquids)
            if (go != null) go.SetActive(true);
    }

    bool SaveCapture(string filePath)
    {
        RenderTexture rt = testBench != null ? testBench.GetCaptureTexture() : null;
        if (rt == null) {
            Debug.LogWarning("[PhotoBatch] RenderTexture를 찾을 수 없습니다.");
            return false;
        }

        int w = rt.width;
        int h = rt.height;
        Texture2D snap = new Texture2D(w, h, TextureFormat.RGB24, false);

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        snap.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        snap.Apply();
        RenderTexture.active = prev;

        try {
            byte[] png = snap.EncodeToPNG();
            File.WriteAllBytes(filePath, png);
            return true;
        }
        catch (Exception e) {
            Debug.LogError($"[PhotoBatch] 저장 실패: {filePath}\n{e.Message}");
            return false;
        }
        finally {
            Destroy(snap);
        }
    }

    void OnGUI()
    {
        if (!capturing) return;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, 40), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(10, 8, Screen.width - 20, 24), currentStatus);
        float progress = totalCount > 0 ? capturedCount / (float)totalCount : 0f;
        GUI.color = new Color(0.2f, 0.8f, 0.3f, 0.9f);
        GUI.DrawTexture(new Rect(0, 36, Screen.width * progress, 4), Texture2D.whiteTexture);
    }
}
