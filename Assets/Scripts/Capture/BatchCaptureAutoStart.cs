using UnityEngine;

/// <summary>
/// Play 모드 진입 시 자동으로 배치 캡처를 시작합니다.
/// 캡처 완료 후 자신을 비활성화합니다.
/// </summary>
public class BatchCaptureAutoStart : MonoBehaviour
{
    [Tooltip("몇 프레임 후 캡처 시작 (씬 초기화 대기)")]
    public int delayFrames = 5;

    int _frame = 0;
    bool _started = false;

    void Update()
    {
        if (_started) return;
        _frame++;
        if (_frame < delayFrames) return;

        var batch = Object.FindAnyObjectByType<PhotoBatchCapture>();
        if (batch == null) {
            Debug.LogError("[AutoStart] PhotoBatchCapture not found!");
            enabled = false;
            return;
        }

        _started = true;
        batch.StartBatchCapture();
        Debug.Log("[AutoStart] Batch capture started automatically.");
        enabled = false;
    }
}
