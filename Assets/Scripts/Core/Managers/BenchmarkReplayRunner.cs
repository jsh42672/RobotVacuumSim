using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// 저장된 입력 PNG를 디텍터에 직접 주입해 마스크를 출력합니다.
/// 로봇 카메라 RT와 동일한 descriptor(해상도·포맷·sRGB)로 리플레이 RT를 생성하므로
/// 모델 비교 평가에도 그대로 재사용할 수 있습니다.
/// </summary>
public class BenchmarkReplayRunner : MonoBehaviour
{
    [Header("References")]
    public RobotViewSegmentationSentisDetector detector;
    [Tooltip("리플레이 RT descriptor 소스. 로봇 카메라 RT와 같은 해상도·포맷·sRGB로 맞춥니다.")]
    public RobotDownCameraController robotCamera;

    [Header("Replay Config")]
    [Tooltip("재생할 PNG 파일 경로 목록 (절대 경로). 비어 있으면 inputDirectory에서 *.png를 읽습니다.")]
    public string[] inputPngPaths;
    [Tooltip("inputPngPaths가 비어 있을 때 사용할 디렉토리 경로.")]
    public string inputDirectory;
    [Tooltip("출력 파일 접두어. {outputTag}_{입력파일명}_mask.png 형식으로 저장됩니다.")]
    public string outputTag = "replay";
    [Tooltip("추론 완료 대기 최대 시간 (초).")]
    public float inferenceTimeoutSeconds = 10f;

    [Header("State (read-only)")]
    public bool isRunning;
    public int processedCount;
    public int totalCount;

    [ContextMenu("Run Replay")]
    public void RunReplay()
    {
        if (isRunning)
        {
            Debug.LogWarning("[Replay] 이미 실행 중.");
            return;
        }
        StartCoroutine(ReplayCoroutine());
    }

    IEnumerator ReplayCoroutine()
    {
        isRunning = true;
        processedCount = 0;

        if (detector == null)
        {
            Debug.LogError("[Replay] detector가 지정되지 않았습니다.");
            isRunning = false;
            yield break;
        }

        // 카메라 RT descriptor 복사
        RenderTexture cameraRT = robotCamera != null ? robotCamera.targetTexture : null;
        if (cameraRT == null)
        {
            Debug.LogError("[Replay] 로봇 카메라 RT가 없습니다. Play mode에서 실행하세요.");
            isRunning = false;
            yield break;
        }

        // 입력 PNG 목록 결정
        string[] paths = (inputPngPaths != null && inputPngPaths.Length > 0)
            ? inputPngPaths
            : (string.IsNullOrEmpty(inputDirectory)
               ? new string[0]
               : Directory.GetFiles(inputDirectory, "*.png"));
        totalCount = paths.Length;

        if (totalCount == 0)
        {
            Debug.LogError("[Replay] 입력 PNG가 없습니다. inputPngPaths 또는 inputDirectory를 지정하세요.");
            isRunning = false;
            yield break;
        }

        // 카메라 RT와 동일한 descriptor로 리플레이 RT 생성
        RenderTextureDescriptor desc = cameraRT.descriptor;
        desc.depthBufferBits = 0;      // depth 불필요
        desc.mipCount        = 1;
        desc.useMipMap       = false;
        RenderTexture replayRT = new RenderTexture(desc);
        replayRT.name = "BenchmarkReplayRT";
        replayRT.Create();

        Debug.Log($"[Replay] 리플레이 RT: {desc.width}x{desc.height} " +
                  $"fmt={desc.graphicsFormat} sRGB={replayRT.sRGB}  " +
                  $"(카메라: {cameraRT.width}x{cameraRT.height} sRGB={cameraRT.sRGB})");

        string outDir = GetOutputDir();
        bool prevRunContinuously = detector.runContinuously;
        detector.runContinuously = false; // 리플레이 중 자동 추론 억제

        for (int i = 0; i < paths.Length; i++)
        {
            string path = paths[i];
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[Replay] 파일 없음: {path}");
                processedCount++;
                continue;
            }

            // PNG → Texture2D (auto-resize 포함)
            byte[] bytes = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false, !replayRT.sRGB);
            tex.LoadImage(bytes);

            // Texture2D → 리플레이 RT (카메라 RT 포맷·해상도로 Blit)
            Graphics.Blit(tex, replayRT);
            Destroy(tex);

            // 추론 전 카운터 기록
            int beforeSucc = detector.SuccessfulInferenceCount;
            int beforeFail = detector.FailedInferenceCount;

            detector.SetExternalSourceTexture(replayRT);
            detector.SetInferenceEnabled(true);
            detector.RunInference(null);

            // 추론 완료 대기 (before 브랜치: 동기 → 즉시 완료 / after: 비동기 폴링)
            float deadline = Time.realtimeSinceStartup + inferenceTimeoutSeconds;
            yield return null;
            while (detector.SuccessfulInferenceCount <= beforeSucc
                   && detector.FailedInferenceCount  <= beforeFail
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            bool timedOut = Time.realtimeSinceStartup >= deadline
                            && detector.SuccessfulInferenceCount <= beforeSucc;
            if (timedOut)
            {
                Debug.LogWarning($"[Replay] 추론 타임아웃 ({inferenceTimeoutSeconds}s): {path}");
                processedCount++;
                continue;
            }

            // 마스크 PNG 저장
            string baseName  = Path.GetFileNameWithoutExtension(path);
            Texture2D mask   = detector.LatestResultMaskSnapshot;
            string outPath   = Path.Combine(outDir, $"{outputTag}_{baseName}_mask.png");
            if (mask != null)
            {
                File.WriteAllBytes(outPath, mask.EncodeToPNG());
                Debug.Log($"[Replay] [{i+1}/{totalCount}] 마스크 저장: {outPath}");
            }
            else
            {
                Debug.LogWarning($"[Replay] [{i+1}/{totalCount}] 마스크 없음: {path}");
            }

            processedCount++;
        }

        // 정리
        detector.ClearExternalSourceTexture();
        detector.runContinuously = prevRunContinuously;
        replayRT.Release();
        Destroy(replayRT);

        isRunning = false;
        Debug.Log($"[Replay] 완료: {processedCount}/{totalCount} 처리 → {outDir}");
    }

    string GetOutputDir()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "outputs", "perf"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
