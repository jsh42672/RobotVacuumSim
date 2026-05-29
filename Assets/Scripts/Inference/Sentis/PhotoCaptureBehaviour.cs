using System;
using System.IO;
using UnityEngine;

/// <summary>
/// 액체 촬영용 고해상도 이미지 캡처.
/// Play Mode에서 captureKey(기본 F12) 또는 인스펙터 버튼으로 촬영.
/// 파일명: {prefix}_{날짜}_{4자리번호}.png
/// </summary>
public sealed class PhotoCaptureBehaviour : MonoBehaviour
{
    [Header("Camera")]
    [Tooltip("촬영 카메라. 비워두면 씬의 메인 카메라 사용.")]
    public Camera captureCamera;

    [Header("Resolution")]
    public int captureWidth  = 2048;
    public int captureHeight = 2048;

    [Header("Save Path")]
    [Tooltip("절대 경로 또는 프로젝트 상대 경로. 예: C:/LiquidPhotos 또는 Assets/LiquidPhotos")]
    public string saveFolder = "Assets/LiquidPhotos";
    public string filePrefix = "liquid";

    [Header("Controls")]
    public KeyCode captureKey = KeyCode.F12;

    // ── 읽기 전용 상태 표시 ──────────────────────────────────
    [Space]
    [SerializeField, HideInInspector] string _lastSavedPath = "";
    [SerializeField, HideInInspector] int _captureCount = 0;

    public string LastSavedPath => _lastSavedPath;
    public int CaptureCount => _captureCount;

    void Update()
    {
        if (Input.GetKeyDown(captureKey))
            CaptureNow();
    }

    /// <summary>지금 바로 촬영하여 PNG로 저장.</summary>
    public string CaptureNow()
    {
        Camera cam = captureCamera != null ? captureCamera : Camera.main;
        if (cam == null)
        {
            Debug.LogError("[PhotoCapture] 캡처 카메라를 찾을 수 없습니다.");
            return null;
        }

        // 저장 폴더 확인/생성
        string folder = ResolveSaveFolder();
        if (!Directory.Exists(folder))
            Directory.CreateDirectory(folder);

        // 파일 경로 결정
        string date  = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string file  = Path.Combine(folder, $"{filePrefix}_{date}_{_captureCount:D4}.png");

        // 카메라 렌더 → RenderTexture → Texture2D → PNG
        var rt = RenderTexture.GetTemporary(captureWidth, captureHeight, 24,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.antiAliasing = 4;

        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(captureWidth, captureHeight, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
        tex.Apply();

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
        RenderTexture.ReleaseTemporary(rt);

        byte[] bytes = tex.EncodeToPNG();
        Destroy(tex);

        File.WriteAllBytes(file, bytes);
        _lastSavedPath = file;
        _captureCount++;

        Debug.Log($"[PhotoCapture] Saved ({captureWidth}×{captureHeight}): {file}");
        return file;
    }

    string ResolveSaveFolder()
    {
        if (Path.IsPathRooted(saveFolder))
            return saveFolder;

        // 상대 경로면 프로젝트 루트 기준으로 변환
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", saveFolder));
    }
}
