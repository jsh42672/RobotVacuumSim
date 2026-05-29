using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

public class RealImageOnnxTest : MonoBehaviour
{
    [Header("이미지 (비워두면 Resources/TestImages/ 전체 자동 로드)")]
    public string startImageName = "";

    [Header("단축키")]
    public KeyCode nextImageKey = KeyCode.N;
    public KeyCode prevImageKey = KeyCode.B;
    public KeyCode toggleModeKey = KeyCode.T;

    bool realImageMode = true; // true=실사이미지, false=가상씬

    RobotViewSegmentationSentisDetector detector;
    RobotDownCameraController robotDownCamera;
    Camera captureCamera;
    RenderTexture dummyRT;
    bool ready;

    List<Texture2D> images = new List<Texture2D>();
    List<string> imageNames = new List<string>();
    int currentIndex;

    Text labelText;
    RawImage maskOverlayImage;

    void Start()
    {
        LoadAllImages();
        if (images.Count == 0) { Debug.LogError("[RealImageOnnxTest] 이미지 없음"); enabled = false; return; }

        if (!string.IsNullOrEmpty(startImageName)) {
            int idx = imageNames.IndexOf(startImageName);
            if (idx >= 0) currentIndex = idx;
        }

        StartCoroutine(SetupAfterBench());
    }

    void LoadAllImages()
    {
        var all = Resources.LoadAll<Texture2D>("TestImages");
        foreach (var tex in all) {
            images.Add(tex);
            imageNames.Add(tex.name);
        }
        images.Sort((a, b) => a.name.CompareTo(b.name));
        imageNames.Sort();
        Debug.Log($"[RealImageOnnxTest] 이미지 {images.Count}개 로드");
    }

    IEnumerator SetupAfterBench()
    {
        int waited = 0;
        while (waited < 120) {
            yield return null;
            waited++;

            if (robotDownCamera == null)
                robotDownCamera = FindFirstObjectByType<RobotDownCameraController>();

            if (robotDownCamera != null && robotDownCamera.targetTexture != null) {
                captureCamera = robotDownCamera.CaptureCamera;
                detector = robotDownCamera.GetComponent<RobotViewSegmentationSentisDetector>();
                if (detector != null && detector.config != null)
                    break;
            }
        }

        if (robotDownCamera == null || detector == null) {
            Debug.LogError("[RealImageOnnxTest] 설정 실패");
            yield break;
        }

        // 카메라 격리
        var sharedRT = robotDownCamera.targetTexture;
        dummyRT = new RenderTexture(sharedRT.width, sharedRT.height, 24, sharedRT.format);
        dummyRT.name = "DummyRT";
        dummyRT.Create();
        captureCamera.targetTexture = dummyRT;

        // 마스크 생성 활성화
        detector.config.generateSourceResolutionMaskTexture = true;
        detector.SegmentationUpdated += OnResult;

        // 마스크 오버레이 찾기
        var maskGo = GameObject.Find("RawMaskOverlay");
        if (maskGo != null) maskOverlayImage = maskGo.GetComponent<RawImage>();

        // 이미지 라벨 UI 생성
        CreateLabel();

        ready = true;
        ApplyImage(currentIndex);
        Debug.Log($"[RealImageOnnxTest] 준비 완료 | 총 {images.Count}개 | 현재: {imageNames[currentIndex]} | maskGen=True");
    }

    void Update()
    {
        if (!ready) return;

        if (Input.GetKeyDown(toggleModeKey)) ToggleMode();
        if (Input.GetKeyDown(nextImageKey)) NavigateImage(1);
        if (Input.GetKeyDown(prevImageKey)) NavigateImage(-1);

        // 실사 이미지 모드일 때만 RT 덮어쓰기
        if (realImageMode && robotDownCamera != null && robotDownCamera.targetTexture != null)
            Graphics.Blit(images[currentIndex], robotDownCamera.targetTexture);
    }

    void NavigateImage(int direction)
    {
        currentIndex = (currentIndex + direction + images.Count) % images.Count;
        ApplyImage(currentIndex);

        // 이전 마스크 숨기기
        if (maskOverlayImage != null) maskOverlayImage.enabled = false;
    }

    void ApplyImage(int index)
    {
        UpdateLabel();
        Debug.Log($"[RealImageOnnxTest] 이미지 변경: [{index + 1}/{images.Count}] {imageNames[index]}");
    }

    void OnResult(RobotViewSegmentationResult result)
    {
        var mask = result.maskTexture != null ? result.maskTexture : detector.LatestResultMaskSnapshot;
        Debug.Log($"[RealImageOnnxTest] [{currentIndex + 1}/{images.Count}] {imageNames[currentIndex]} | {(result.HasLiquid ? "✓ LIQUID" : "✗ 없음")} | conf={result.confidence:0.###} | mask={mask != null}");

        if (maskOverlayImage != null && mask != null) {
            maskOverlayImage.texture = mask;
            maskOverlayImage.enabled = true;
        }
    }

    void CreateLabel()
    {
        var canvasGo = new GameObject("RealImageLabelCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        canvasGo.AddComponent<CanvasScaler>();

        var labelGo = new GameObject("ImageLabel");
        labelGo.transform.SetParent(canvasGo.transform, false);
        labelText = labelGo.AddComponent<Text>();
        labelText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        labelText.fontSize = 20;
        labelText.color = Color.yellow;
        labelText.alignment = TextAnchor.UpperLeft;

        var rt = labelText.rectTransform;
        rt.anchorMin = new Vector2(0, 0.9f);
        rt.anchorMax = new Vector2(0.7f, 1f);
        rt.offsetMin = new Vector2(10, 0);
        rt.offsetMax = new Vector2(0, 0);
    }

    void UpdateLabel()
    {
        if (labelText == null) return;
        string name = imageNames[currentIndex];
        labelText.text = $"[{currentIndex + 1}/{images.Count}] {name}\n← B  |  N →";
    }

    void OnDestroy()
    {
        if (detector != null) detector.SegmentationUpdated -= OnResult;
        if (captureCamera != null && robotDownCamera != null)
            captureCamera.targetTexture = robotDownCamera.targetTexture;
        if (dummyRT != null) { dummyRT.Release(); Destroy(dummyRT); }
    }
}
