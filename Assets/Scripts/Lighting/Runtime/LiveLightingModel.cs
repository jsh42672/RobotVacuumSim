using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 실시간 주행 조명: 시작 화면 밝기 슬라이더를 데이터 생성과 같은 CaptureLightingModel 의 '주변(천장) 배율'로 바꿔 적용한다.
/// - 구운 라이트맵·Light Probe·천장 발광·Key 스팟을 같은 배율로 낮춘다(예전에는 실시간 조명만 낮춰 구운 조명이 그대로 남았음).
/// - 로봇 라이트는 데이터 생성의 헤드라이트(휴대폰 라이트형, '매우 강')와 같은 세기·위치.
/// - 방 반사 프로브 세기와 평면 환경광도 같은 배율.
/// - 노출: 주행 시작 보정은 데이터 생성처럼 밝은 기준 조명에서 재고(CalibrateUnderReference), 주행 중 자동 노출은 그대로.
/// Play 종료 때 PlayModeLightingGuard 가 Restore.
/// </summary>
public static class LiveLightingModel
{
    /// <summary>밝은 기준(주변 배율 1)일 때의 바닥 조도 가정값. 라벨의 lx 는 이 값 × 배율(헤드라이트 제외)</summary>
    public const float ReferenceLux = 300f;
    /// <summary>로봇 라이트 세기: CaptureLightingModel 헤드라이트 배율('매우 강' = 1)</summary>
    public const float HeadLevel = 1f;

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

    public static int ApproxLux(float ambient) => Mathf.RoundToInt(ReferenceLux * ambient);

    public static bool HasState { get; private set; }
    public static float CurrentAmbient { get; private set; } = 1f;
    public static bool CurrentHeadOn { get; private set; }
    public static float CurrentKelvin { get; private set; } = 5000f;

    static LightingManager s_lm;
    static float s_slider = 0.7f;
    static readonly Dictionary<ReflectionProbe, float> probeOrig = new Dictionary<ReflectionProbe, float>();
    static bool s_suspended;
    // 마지막으로 적용한 값. 같으면 다시 적용하지 않음(시작 화면 Refresh 가 매 프레임 부르므로)
    static bool s_dirty = true;
    static float s_appliedAmb = -1f, s_appliedKelvin = -1f;
    static bool s_appliedHead;
    static string s_appliedRoom = "";
    /// <summary>조명 모델을 실제로 적용한 횟수(성능 확인용)</summary>
    public static int ApplyCount { get; private set; }
    /// <summary>다른 코드가 조명을 바꿨을 때(방 조명 재캡처 등) 다음 적용을 강제</summary>
    public static void MarkDirty() => s_dirty = true;

    /// <summary>시작 화면 값 적용(미리보기·주행 공통)</summary>
    public static void Apply(LightingManager lm, float slider01, bool headOn)
    {
        s_lm = lm; s_slider = slider01; CurrentHeadOn = headOn; HasState = true;
        if (!Application.isPlaying || s_suspended) return;
        ApplyInternal(AmbientFromSlider(slider01), headOn);
    }

    /// <summary>마지막 값을 다시 적용(방 교체·주행 시작 뒤)</summary>
    public static void Reapply()
    {
        s_suspended = false;
        if (HasState && Application.isPlaying) ApplyInternal(AmbientFromSlider(s_slider), CurrentHeadOn);
    }

    /// <summary>주행 시작 노출 보정을 밝은 기준 조명(배율 1, 라이트 끔)에서 재고 원래 조명으로 되돌린다(데이터 생성과 같은 기준)</summary>
    public static void CalibrateUnderReference(System.Action calibrate)
    {
        if (!HasState || !Application.isPlaying) { calibrate(); return; }
        ApplyInternal(1f, false);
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
        if (!s_dirty && ambient == s_appliedAmb && headOn == s_appliedHead && kelvin == s_appliedKelvin && room == s_appliedRoom) return;
        // 실시간 조명·환경광을 기준(1배)으로 되돌린 뒤 모델 배율을 곱한다(배율이 두 번 곱해지지 않게)
        if (lm != null) lm.ApplyGlobalBrightness(1f);
        Light head = ResolveHeadLight(lm);
        var camCtrl = Object.FindAnyObjectByType<RobotDownCameraController>();
        Camera cam = camCtrl != null ? camCtrl.CaptureCamera : null;
        var s = new CaptureLightingModel.Sample
        {
            dark = ambient < 1f, kelvin = kelvin, ambient = ambient,
            headOn = headOn, headLevel = headOn ? HeadLevel : 0f, causticBand = 0f, awbStrength = 0f
        };
        CaptureLightingModel.Apply(s, head, cam);
        // 평면 환경광·반사(방 반사 프로브)도 같은 배율
        RenderSettings.ambientLight *= ambient;
        RenderSettings.ambientIntensity *= ambient;
        RenderSettings.reflectionIntensity = Mathf.Min(1f, ambient);
        foreach (var p in Object.FindObjectsByType<ReflectionProbe>())
        {
            if (!probeOrig.ContainsKey(p)) probeOrig[p] = p.intensity;
            p.intensity = probeOrig[p] * ambient;
        }
        DynamicGI.UpdateEnvironment();
        CurrentAmbient = ambient; CurrentKelvin = kelvin;
        s_appliedAmb = ambient; s_appliedHead = headOn; s_appliedKelvin = kelvin; s_appliedRoom = room; s_dirty = false;
        ApplyCount++;
    }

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
