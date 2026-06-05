using System;
using System.Collections;
using System.IO;
using UnityEngine;

public class SimulationVideoRecorder : MonoBehaviour
{
    [Header("Recording")]
    public bool autoRecordOnSimulationStart = true;
    [Range(1f, 30f)] public float targetFps = 10f;
    public int captureWidth = 512;
    public int captureHeight = 512;
    public string recordingFolderName = "SimulationRecordings";

    [Header("Source")]
    public Camera sourceCamera;
    public RenderTexture sourceRenderTexture;

    public bool IsRecording { get; private set; }
    public int CapturedFrameCount { get; private set; }
    public string CurrentSessionPath { get; private set; }

    private Coroutine _coroutine;
    private RenderTexture _ownRt;

    public void StartRecording(string sessionId = null)
    {
        if (IsRecording) StopRecording();

        string id = sessionId ?? DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        CurrentSessionPath = Path.Combine(
            Application.dataPath, "StreamingAssets", "Logs", recordingFolderName, id);
        Directory.CreateDirectory(CurrentSessionPath);

        CapturedFrameCount = 0;
        IsRecording = true;
        _coroutine = StartCoroutine(RecordLoop());
        Debug.Log($"[VideoRecorder] 녹화 시작 → {CurrentSessionPath}");
    }

    public void StopRecording()
    {
        if (!IsRecording) return;
        IsRecording = false;
        if (_coroutine != null) { StopCoroutine(_coroutine); _coroutine = null; }
        if (_ownRt != null) { _ownRt.Release(); Destroy(_ownRt); _ownRt = null; }
        Debug.Log($"[VideoRecorder] 녹화 종료: {CapturedFrameCount}프레임 저장 → {CurrentSessionPath}");
        WriteFrameListFile();
    }

    void OnDestroy()
    {
        StopRecording();
    }

    IEnumerator RecordLoop()
    {
        float interval = 1f / Mathf.Max(1f, targetFps);
        float nextCapture = Time.unscaledTime;

        while (IsRecording) {
            yield return new WaitForEndOfFrame();
            if (Time.unscaledTime >= nextCapture) {
                CaptureFrame();
                nextCapture += interval;
            }
        }
    }

    void CaptureFrame()
    {
        RenderTexture src = ResolveSourceTexture();
        if (src == null) return;

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = src;

        Texture2D tex = new Texture2D(src.width, src.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
        tex.Apply();

        RenderTexture.active = prev;

        byte[] jpg = tex.EncodeToJPG(80);
        Destroy(tex);

        string path = Path.Combine(CurrentSessionPath, $"frame_{CapturedFrameCount:D6}.jpg");
        File.WriteAllBytes(path, jpg);
        CapturedFrameCount++;
    }

    RenderTexture ResolveSourceTexture()
    {
        if (sourceRenderTexture != null) return sourceRenderTexture;

        if (sourceCamera != null) {
            if (_ownRt == null || _ownRt.width != captureWidth || _ownRt.height != captureHeight) {
                if (_ownRt != null) { _ownRt.Release(); Destroy(_ownRt); }
                _ownRt = new RenderTexture(captureWidth, captureHeight, 24, RenderTextureFormat.ARGB32);
                _ownRt.Create();
            }
            sourceCamera.targetTexture = _ownRt;
            sourceCamera.Render();
            sourceCamera.targetTexture = null;
            return _ownRt;
        }

        return null;
    }

    void WriteFrameListFile()
    {
        if (string.IsNullOrEmpty(CurrentSessionPath) || CapturedFrameCount == 0) return;
        string txt = Path.Combine(CurrentSessionPath, "ffmpeg_command.txt");
        string cmd = $"ffmpeg -framerate {targetFps:F0} -i frame_%06d.jpg -c:v libx264 -pix_fmt yuv420p output.mp4";
        File.WriteAllText(txt, cmd);
        Debug.Log($"[VideoRecorder] FFmpeg 변환 명령어 저장: {txt}");
    }
}
