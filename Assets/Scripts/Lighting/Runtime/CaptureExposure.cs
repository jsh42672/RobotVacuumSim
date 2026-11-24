using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 후처리 노출(EV) 전역 설정 — 베이크 조명은 실행 중 세기를 바꿀 수 없으므로 밝기 다양성은 노출로 만든다(결정 1a).
/// 우선순위 높은 전역 Volume 의 ColorAdjustments.postExposure 를 덮어쓴다. 후처리를 켠 카메라(로봇 카메라)에만 적용.
/// </summary>
public static class CaptureExposure
{
    static Volume volume;
    static ColorAdjustments colorAdjustments;

    /// <summary>
    /// 기준 노출 보정(EV). 로봇 카메라 이미지(모델 입력 sRGB 기준) 평균 밝기를 밝은 실사 사진(평균 50~107)에 맞춤.
    /// 보정 전 Unity 평균 ~190, -5 EV + 헤드라이트 0.4 에서 78~85 (11/24 측정). 캡처의 다양성 EV 는 이 위에 더하는 상대값.
    /// </summary>
    public const float BaseEv = -5.0f;

    /// <summary>상대 EV (BaseEv 기준)</summary>
    public static float CurrentEv { get; private set; }

    public static void Set(float relativeEv)
    {
        Ensure();
        colorAdjustments.postExposure.Override(BaseEv + relativeEv);
        CurrentEv = relativeEv;
    }

    public static void Clear() => Set(0f);

    static void Ensure()
    {
        if (volume != null && colorAdjustments != null) return;
        var go = new GameObject("CaptureExposureVolume") { hideFlags = HideFlags.DontSave };
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1000f;
        volume.weight = 1f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        colorAdjustments = profile.Add<ColorAdjustments>(true);
        colorAdjustments.postExposure.Override(0f);
        volume.sharedProfile = profile;
    }
}
