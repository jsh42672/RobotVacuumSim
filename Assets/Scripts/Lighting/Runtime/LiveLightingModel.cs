using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 실시간 주행 조명: 시작 화면 밝기 슬라이더를 데이터 생성과 같은 CaptureLightingModel 의 '주변(천장) 배율'로 바꿔 적용한다.
/// - 구운 라이트맵·Light Probe·천장 발광·Key 스팟을 같은 배율로 낮춘다(예전에는 실시간 조명만 낮춰 구운 조명이 그대로 남았음).
/// - 로봇 라이트는 데이터 생성의 헤드라이트(휴대폰 라이트형, '매우 강')와 같은 세기·위치.
/// - 평면 환경광·반사 세기는 데이터 생성처럼 기준값(DataGenBrightness) 그대로 두고 배율로 낮추지 않는다.
///   반사는 데이터 생성처럼 적용 직후 로봇 카메라 위치에서 큐브맵을 다시 렌더(RenderReflection)한다.
/// - 노출: 주행 시작 보정은 데이터 생성처럼 밝은 기준 조명에서 재고(CalibrateUnderReference), 주행 중 자동 노출은 그대로.
/// Play 종료 때 PlayModeLightingGuard 가 Restore.
/// </summary>
public static class LiveLightingModel
{
    /// <summary>밝은 기준(주변 배율 1)일 때의 바닥 조도 가정값. 라벨의 lx 는 이 값 × 배율(헤드라이트 제외)</summary>
    public const float ReferenceLux = 300f;
    /// <summary>로봇 라이트 세기: CaptureLightingModel 헤드라이트 배율('매우 강' = 1)</summary>
    public const float HeadLevel = 1f;
    /// <summary>데이터 생성(v4) 때 LightingManager 기준 밝기(씬 저장값, metadata ambient_intensity 0.895)</summary>
    public const float DataGenBrightness = 0.895f;

    // 슬라이더 프리셋(매우 어두움 0.15, 어두움 0.35, 밝음 0.7, 매우 밝음 1.0) ↔ 주변 배율.
    // 데이터 생성의 어두운 배율(1/4·1/16·1/64·1/256·0)과 밝은 배율 1 에 맞춤. 사이는 로그 보간, 0.15 아래는 0 까지 선형.
    static readonly float[] SliderKeys = { 0.15f, 0.35f, 0.7f, 1f };
    static readonly float[] AmbientKeys = { 1f / 256f, 1f / 16f, 1f, 2f };

    public static float AmbientFromSlider(float v)
    {
        v = Mathf.Clamp01(v);
        if (v <= SliderKeys[0]) return SliderKeys[0] > 0f ? AmbientKeys[0] * v / SliderKeys[0] : 0f;
        for (int i = 0; i < SliderKeys.Length - 1; i++)
            if (v <= SliderKeys[i + 1])
            {
                float t = (v - SliderKeys[i]) / (SliderKeys[i + 1] - SliderKeys[i]);
                return Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(AmbientKeys[i], 2f), Mathf.Log(AmbientKeys[i + 1], 2f), t));
            }
        return AmbientKeys[AmbientKeys.Length - 1];
    }

    /// <summary>
    /// 라벨용 추정 조도. 배율 1 이하는 300 lx × 배율. 1 초과는 실측(F2, 배율 2 에서 바닥 457 lx — Key 스팟·톤 차이로 비례보다 작음)에 맞춰
    /// 배율 1→300, 2→450 lx 선형
    /// </summary>
    public static int ApproxLux(float ambient) =>
        Mathf.RoundToInt(ambient <= 1f ? ReferenceLux * ambient : ReferenceLux + (ambient - 1f) * 150f);

    public static bool HasState { get; private set; }
    public static float CurrentAmbient { get; private set; } = 1f;
    public static bool CurrentHeadOn { get; private set; }
    public static float CurrentKelvin { get; private set; } = 5000f;

    static LightingManager s_lm;
    static float s_slider = 0.7f;
    static bool s_suspended;
    // 마지막으로 적용한 값. 같으면 다시 적용하지 않음(시작 화면 Refresh 가 매 프레임 부르므로)
    static bool s_dirty = true;
    static float s_appliedAmb = -1f, s_appliedKelvin = -1f;
    static bool s_appliedHead;
    static string s_appliedRoom = "";
    static CameraModelSettings.Version s_appliedVersion;
    static readonly Dictionary<ReflectionProbe, float> probeOrig = new Dictionary<ReflectionProbe, float>();
    /// <summary>조명 모델을 실제로 적용한 횟수(성능 확인용)</summary>
    public static int ApplyCount { get; private set; }
    /// <summary>다른 코드가 조명을 바꿨을 때(방 조명 재캡처 등) 다음 적용을 강제</summary>
    public static void MarkDirty() => s_dirty = true;

    // ── 로봇 라이트 자동 켜기(조도 센서) ──
    /// <summary>true 면 headOn 인자 대신 조도 센서로 로봇 라이트를 정한다(반복 테스트·수동 공통)</summary>
    public static bool AutoHeadLight = true;
    public const float SensorOnLux = 50f, SensorOffLux = 80f;
    /// <summary>마지막으로 잰 로봇 위치 바닥 조도 추정(lx). 로봇 라이트는 프로브에 들어가지 않으므로 '켜기 전' 값</summary>
    public static float SensorLux { get; private set; } = -1f;
    static bool s_sensorOn;

    /// <summary>
    /// 로봇 위치 바닥 조도 추정(lx): 조명 모델의 설계 조도(ApproxLux) × 로봇 위치 상대 밝기.
    /// 상대 밝기 = 로봇 위치 라이트 프로브의 위쪽 밝기 / 방 전체 프로브 평균(현재 값 기준, 0.5~1.5 로 제한, 프로브 밖이면 1).
    /// 로봇 라이트는 실시간 조명이라 프로브에 들어가지 않으므로 '켜기 전' 값.
    /// </summary>
    public static float MeasureLux()
    {
        float lux = ApproxLux(CurrentAmbient), factor = 1f;
        var robot = Object.FindAnyObjectByType<BasicRobotNavMovement>();
        var lp = LightmapSettings.lightProbes;
        if (robot != null && lp != null && lp.count > 0)
        {
            var dirs = new[] { Vector3.up }; var col = new Color[1];
            double sum = 0;
            foreach (var p in lp.bakedProbes) { p.Evaluate(dirs, col); sum += Lum(col[0]); }
            float mean = (float)(sum / lp.count);
            LightProbes.GetInterpolatedProbe(robot.transform.position + Vector3.up * 0.05f, null, out var sh);
            sh.Evaluate(dirs, col);
            float here = Lum(col[0]);
            if (mean > 1e-6f && here > 1e-6f) factor = Mathf.Clamp(here / mean, 0.5f, 1.5f);
        }
        SensorFactor = factor;
        return lux * factor;
    }
    public static float SensorFactor { get; private set; } = 1f;
    static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    /// <summary>센서 판정(되먹임 방지: 50 lx 미만이면 켬, 80 lx 초과면 끔, 사이는 유지)</summary>
    static bool SensorDecide(float lux)
    {
        SensorLux = lux;
        if (lux < SensorOnLux) s_sensorOn = true;
        else if (lux > SensorOffLux) s_sensorOn = false;
        return s_sensorOn;
    }

    /// <summary>주행 중 주기적으로 호출: 로봇 위치 조도를 다시 재고 판정이 바뀌면 라이트만 다시 적용</summary>
    public static void UpdateSensor()
    {
        if (!AutoHeadLight || !HasState || s_suspended || !Application.isPlaying) return;
        bool on = SensorDecide(MeasureLux());
        if (on != CurrentHeadOn) { CurrentHeadOn = on; s_dirty = true; ApplyInternal(AmbientFromSlider(s_slider), on); }
    }

    // 방 씬 로드 뒤 라이트 프로브가 (비동기로) 다시 합쳐지면 배율 전 프로브로 돌아가므로 다시 적용
    static bool s_probeHook;
    static void HookProbeUpdates()
    {
        if (s_probeHook) return;
        s_probeHook = true;
        LightProbes.lightProbesUpdated += () =>
        {
            if (!HasState || s_suspended || !Application.isPlaying) return;
            s_dirty = true;
            ApplyInternal(AmbientFromSlider(s_slider), CurrentHeadOn);
        };
    }

    /// <summary>시작 화면 값 적용(미리보기·주행 공통)</summary>
    public static void Apply(LightingManager lm, float slider01, bool headOn)
    {
        HookProbeUpdates();
        s_lm = lm; s_slider = slider01; if (!AutoHeadLight) CurrentHeadOn = headOn; HasState = true;
        if (!Application.isPlaying || s_suspended) return;
        ApplyInternal(AmbientFromSlider(slider01), AutoHeadLight ? CurrentHeadOn : headOn);
    }

    /// <summary>마지막 값을 다시 적용(방 교체·주행 시작 뒤)</summary>
    public static void Reapply()
    {
        s_suspended = false;
        if (HasState && Application.isPlaying) ApplyInternal(AmbientFromSlider(s_slider), CurrentHeadOn);
    }

    /// <summary>센서 판정을 반영해 마지막 값으로 다시 적용(조명 적용 뒤 프로브가 바뀌므로 적용 → 측정 → 필요 시 재적용)</summary>
    static void ApplySensorAfter(float ambient)
    {
        if (!AutoHeadLight || s_suspended) return;
        bool on = SensorDecide(MeasureLux());
        if (on != s_appliedHead) { CurrentHeadOn = on; s_dirty = true; ApplyInternal(ambient, on); }
    }

    /// <summary>주행 시작 노출 보정을 밝은 기준 조명(배율 1, 라이트 끔)에서 재고 원래 조명으로 되돌린다(데이터 생성과 같은 기준)</summary>
    public static void CalibrateUnderReference(System.Action calibrate)
    {
        if (!HasState || !Application.isPlaying) { calibrate(); return; }
        s_calibrating = true;
        ApplyInternal(1f, false);
        s_calibrating = false;
        try { calibrate(); }
        finally { ApplyInternal(AmbientFromSlider(s_slider), CurrentHeadOn); }
    }

    /// <summary>방 씬 교체 직전: 원래 라이트맵으로 되돌려 둔다(교체 뒤 Reapply)</summary>
    public static void SuspendForRoomSwap()
    {
        if (!HasState) return;
        s_suspended = true; s_dirty = true;
        RestoreProbes();
        CaptureLightingModel.Restore();
    }

    public static void Restore()
    {
        RestoreProbes();
        HasState = false; s_suspended = false; s_lm = null; s_dirty = true;
        CurrentAmbient = 1f; CurrentHeadOn = false;
    }

    static void ApplyInternal(float ambient, bool headOn)
    {
        var lm = s_lm != null ? s_lm : Object.FindAnyObjectByType<LightingManager>();
        float kelvin = lm != null && lm.overrideColorTemperature ? lm.globalColorTemperature
                     : lm != null ? lm.AppliedColorTemperature : 5000f;
        if (kelvin <= 1000f) kelvin = 5000f;
        string room = "";
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (sc.isLoaded && sc.name.StartsWith("Room")) { room = sc.path; break; }
        }
        if (!s_dirty && ambient == s_appliedAmb && headOn == s_appliedHead && kelvin == s_appliedKelvin && room == s_appliedRoom
            && CameraModelSettings.Current == s_appliedVersion) return;
        RestoreProbes();
        // 데이터 생성과 같은 순서: 기준 조명·환경광(ApplyFixedLighting 의 스냅샷 값) → 조명 모델 → 반사 큐브맵
        if (lm != null) lm.ApplyGlobalBrightness(DataGenBrightness);
        Light head = ResolveHeadLight(lm);
        var camCtrl = Object.FindAnyObjectByType<RobotDownCameraController>();
        Camera cam = camCtrl != null ? camCtrl.CaptureCamera : null;
        var s = new CaptureLightingModel.Sample
        {
            dark = ambient < 1f, kelvin = kelvin, ambient = ambient,
            headOn = headOn, headLevel = headOn ? HeadLevel : 0f, causticBand = 0f, awbStrength = 0f
        };
        CaptureLightingModel.Apply(s, head, cam);
        // 헷갈리는 물체 중 조명 얼룩(자체 스포트라이트)도 데이터 생성(ApplyFixedLighting)과 같은 식으로 어두운 장면에서 낮춤
        foreach (var hn in HardNegativeObject.Active) if (hn != null) hn.ApplySceneLight(ambient < 1f, ambient);
        if (cam != null) CaptureLightingModel.RenderReflection(cam);
        if (CameraModelSettings.IsV5 && ambient < 1f)
        {
            // V5: 어두운 단계에서는 환경광·반사도 주변 배율만큼 낮춘다(배율은 한 번만).
            // - 환경광(Flat): 환경 프로브는 ambientLight 색으로 정해지므로 색만 낮춤(세기까지 낮추면 배율 제곱).
            // - 반사: RenderReflection 큐브맵은 이미 배율이 적용된 장면을 렌더하므로 reflectionIntensity 는 그대로(낮추면 배율 제곱).
            // - 방 반사 프로브(큐브맵 사용 중에는 꺼져 있음)는 켜질 때를 대비해 배율 적용.
            RenderSettings.ambientLight *= ambient;
            foreach (var p in Object.FindObjectsByType<ReflectionProbe>())
            {
                if (p.gameObject.name == "Liquid Reflection Probe") continue;   // 메타볼 액체별 실시간 프로브: 어두운 장면을 렌더하므로 배율 안 곱함(데이터 생성과 같음)
                if (!probeOrig.ContainsKey(p)) probeOrig[p] = p.intensity;
                p.intensity = probeOrig[p] * ambient;
            }
            DynamicGI.UpdateEnvironment();
        }
        CurrentAmbient = ambient; CurrentKelvin = kelvin;
        s_appliedVersion = CameraModelSettings.Current;
        s_appliedAmb = ambient; s_appliedHead = headOn; s_appliedKelvin = kelvin; s_appliedRoom = room; s_dirty = false;
        ApplyCount++;
        if (!s_calibrating) ApplySensorAfter(ambient);
    }
    static bool s_calibrating;

    static void RestoreProbes()
    {
        foreach (var kv in probeOrig) if (kv.Key != null) kv.Key.intensity = kv.Value;
        probeOrig.Clear();
    }

    static Light ResolveHeadLight(LightingManager lm)
    {
        if (lm != null && lm.robotHeadLight != null) return lm.robotHeadLight;
        var robot = Object.FindAnyObjectByType<BasicRobotNavMovement>();
        var t = robot != null ? robot.transform.Find("RobotHeadLight") : null;
        var l = t != null ? t.GetComponent<Light>() : null;
        if (lm != null && l != null) lm.robotHeadLight = l;
        return l;
    }
}
