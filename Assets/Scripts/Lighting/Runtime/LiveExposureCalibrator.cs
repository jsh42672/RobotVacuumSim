using UnityEngine;

/// <summary>
/// 실시간 로봇 카메라 노출을 캡처(학습 데이터)와 맞춘다. 주행 시작 때 1회.
/// 캡처(EvalSetCaptureRunner)와 같은 목표: 화면 평균(선형) 0.1933, 같은 ACES·블룸 볼륨(CaptureExposure).
/// 한 자세의 화면은 벽·바닥 비율에 좌우되므로 제자리에서 8방향을 재어 평균으로 맞춘다.
/// 에셋·씬은 바꾸지 않고 CaptureExposure.AcesEvOffset(런타임 값)만 정한다. Play 종료 때 PlayModeLightingGuard 가 해제.
/// </summary>
public static class LiveExposureCalibrator
{
    public const float MeterTarget = 0.1933f;
    const int Directions = 8, MaxIterations = 7;

    public static float LastMean { get; private set; } = -1f;

    // ── 자동 노출(캡처의 자세별 자동 노출과 같은 목표·범위). 캡처는 정지 자세에서 즉시 수렴, 실시간은 비동기 측정 + 되먹임 ──
    const float AeMin = -8f, AeMax = 3f, AeGain = 0.6f, AeInterval = 0.05f;
    static RenderTexture[] chain;
    static bool aePending;
    static float nextAe;
    static int aeEpoch;
    /// <summary>가장 최근에 잰 로봇 화면 평균(선형)</summary>
    public static float LiveMean { get; private set; } = -1f;

    public static void ResetAuto() { aeEpoch++; aePending = false; nextAe = 0f; LiveMean = -1f; }

    /// <summary>로봇 카메라 렌더 뒤에 호출. 512→8 로 줄여 비동기로 읽고 다음 렌더의 노출을 조정(대기 없음)</summary>
    public static void AutoStep(RenderTexture rt)
    {
        if (rt == null || aePending || Time.unscaledTime < nextAe) return;
        nextAe = Time.unscaledTime + AeInterval;
        if (chain == null || chain[0] == null || chain[0].width != Mathf.Max(8, rt.width / 2))
        {
            ReleaseAuto();
            var list = new System.Collections.Generic.List<RenderTexture>();
            for (int s = Mathf.Max(8, rt.width / 2); s >= 8; s /= 2)
            {
                var r = new RenderTexture(s, s, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear };
                r.Create(); list.Add(r);
            }
            chain = list.ToArray();
        }
        Texture src = rt;
        foreach (RenderTexture r in chain) { Graphics.Blit(src, r); src = r; }   // 2×2 평균 축소
        aePending = true;
        int epoch = aeEpoch;
        UnityEngine.Rendering.AsyncGPUReadback.Request(chain[chain.Length - 1], 0, TextureFormat.RGBAFloat, q =>
        {
            if (epoch != aeEpoch) return;
            aePending = false;
            if (q.hasError) return;
            var d = q.GetData<Color>();
            double s = 0;
            for (int i = 0; i < d.Length; i++) s += 0.2126 * d[i].r + 0.7152 * d[i].g + 0.0722 * d[i].b;
            LiveMean = (float)(s / Mathf.Max(1, d.Length));
            float meter = LiveMean, aeMax = AeMax;
            if (CameraModelSettings.IsV5 && LiveLightingModel.CurrentAmbient < 1f)
            {
                // 어두운 단계만: 노출 상한을 낮추고(어두우면 어둡게), 휴대폰 손전등 사진처럼 아래쪽 가운데(라이트가 비추는 바닥)를 가중 측광.
                // 밝은 단계는 V4 와 같은 상한·화면 평균(밝은 화면은 바뀌지 않게)
                aeMax = CameraModelSettings.V5AeMax;
                meter = SpotMeter(d, q.width, q.height, LiveMean);
            }
            float step = Mathf.Clamp(Mathf.Log(MeterTarget / Mathf.Max(meter, 1e-4f), 2f), -2f, 2f) * AeGain;
            CaptureExposure.Set(Mathf.Clamp(CaptureExposure.CurrentEv + step, AeMin, aeMax));
        });
    }

    /// <summary>V5 측광: 아래쪽 가운데 가우시안 가중(중심 u 0.5·v 0.25, σ 0.2; 읽은 데이터 0행 = 아래) × V5SpotWeight + 화면 평균 × (1 − V5SpotWeight)</summary>
    public static float SpotMeter(Unity.Collections.NativeArray<Color> d, int w, int h, float fullMean)
    {
        double s = 0, ws = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w - 0.5f, v = (y + 0.5f) / h - 0.25f;
                float wt = Mathf.Exp(-(u * u + v * v) / (2f * 0.2f * 0.2f));
                var c = d[y * w + x];
                s += wt * (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b); ws += wt;
            }
        float spot = (float)(s / System.Math.Max(ws, 1e-6));
        return CameraModelSettings.V5SpotWeight * spot + (1f - CameraModelSettings.V5SpotWeight) * fullMean;
    }

    public static void ReleaseAuto()
    {
        if (chain != null) foreach (RenderTexture r in chain) if (r != null) { r.Release(); Object.DestroyImmediate(r); }
        chain = null;
    }

    public static float Calibrate(RobotDownCameraController ctrl)
    {
        Camera cam = ctrl != null ? ctrl.CaptureCamera : null;
        if (cam == null || ctrl.targetTexture == null) return CaptureExposure.AcesEvOffset;
        Transform t = cam.transform;
        Quaternion rot = t.rotation;
        try
        {
            CaptureExposure.SetWhiteBalanceGains(Color.white);
            for (int i = 0; i < MaxIterations; i++)
            {
                CaptureExposure.Set(0f);
                float m = 0f;
                for (int d = 0; d < Directions; d++)
                {
                    t.rotation = Quaternion.Euler(0f, 360f / Directions * d, 0f) * rot;
                    ctrl.RenderNow();
                    m += Meter(ctrl.targetTexture);
                }
                LastMean = m / Directions;
                float step = LastMean < 0.004f ? 2f : Mathf.Log(MeterTarget / LastMean, 2f);
                if (Mathf.Abs(step) < 0.02f) break;
                CaptureExposure.AcesEvOffset += step;
            }
            CaptureExposure.Set(0f);
        }
        finally
        {
            t.rotation = rot;
            ctrl.RenderNow();
        }
        Debug.Log("[LiveExposure] 주행 시작 노출 보정 " + CaptureExposure.AcesEvOffset.ToString("F2") + " EV (8방향 평균 " + LastMean.ToString("F4") + ", 목표 " + MeterTarget + ")");
        return CaptureExposure.AcesEvOffset;
    }

    /// <summary>로봇 카메라 RT(선형 8bit) 평균 휘도</summary>
    public static float Meter(RenderTexture rt)
    {
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false, true);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = prev;
        var d = tex.GetRawTextureData<byte>();
        double s = 0; int n = d.Length / 3;
        for (int i = 0; i < n * 3; i += 3) s += (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255.0;
        Object.Destroy(tex);
        return (float)(s / Mathf.Max(1, n));
    }
}
