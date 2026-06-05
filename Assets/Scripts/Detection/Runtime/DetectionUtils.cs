using UnityEngine;

/// <summary>
/// 감지 결과 처리에 공통으로 사용되는 수학 유틸리티.
/// </summary>
public static class DetectionUtils
{
    /// <summary>
    /// 두 정규화 사각형의 Intersection over Union (IoU)을 계산합니다.
    /// </summary>
    public static float ComputeIou(Rect a, Rect b)
    {
        float x1 = Mathf.Max(a.xMin, b.xMin);
        float y1 = Mathf.Max(a.yMin, b.yMin);
        float x2 = Mathf.Min(a.xMax, b.xMax);
        float y2 = Mathf.Min(a.yMax, b.yMax);
        float intersection = Mathf.Max(0f, x2 - x1) * Mathf.Max(0f, y2 - y1);
        float union = a.width * a.height + b.width * b.height - intersection;
        return union <= 0f ? 0f : intersection / union;
    }
}
