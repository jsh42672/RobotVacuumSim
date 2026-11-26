using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 로봇 카메라 후처리(전역 Volume, 우선순위 1000). 후처리를 켠 카메라(로봇 카메라)에만 적용 → 캡처·실시간 추론 공통.
/// - 노출(EV): 베이크 조명은 실행 중 세기를 바꿀 수 없으므로 밝기 다양성은 노출로 만든다(결정 1a).
/// - M1(11/24): ACES 톤매핑 + 블룸(임계 3, 세기 0.15) — 룩뎁 보정 기준. 학습 데이터와 실시간 추론 입력 분포를 같게 하려고 로봇 카메라 전체에 적용.
///   eval_set_run3 는 ACES 없이 찍힘(비교용), eval_set_v2 부터 ACES 기준.
/// - 부분 자동 화이트밸런스: ColorAdjustments.colorFilter (톤매핑 전 선형 곱)
/// </summary>
public static class CaptureExposure
{
    public const string VolumeName = "CaptureExposureVolume";
    static Volume volume;
    static ColorAdjustments colorAdjustments;
    static Tonemapping tonemapping;
    static readonly int s_MulId = Shader.PropertyToID("_CaptureExposureMul");

    /// <summary>확인용: ACES 톤매핑 켬/끔</summary>
    public static void SetTonemapping(bool on) { Ensure(); tonemapping.active = on; }

    /// <summary>
    /// 기준 노출 보정(EV). 로봇 카메라 이미지(모델 입력 sRGB 기준) 평균 밝기를 밝은 실사 사진(평균 50~107)에 맞춤.
    /// 보정 전 Unity 평균 ~190, -5 EV + 헤드라이트 0.4 에서 78~85 (11/24 측정, ACES 이전). 캡처의 다양성 EV 는 이 위에 더하는 상대값.
    /// </summary>
    public const float BaseEv = -5.0f;

    /// <summary>ACES 적용으로 중간 밝기가 어두워지는 만큼 보정(M1 측정값)</summary>
    public static float AcesEvOffset = 0f;

    /// <summary>상대 EV (BaseEv 기준)</summary>
    public static float CurrentEv { get; private set; }

    public static void Set(float relativeEv)
    {
        Ensure();
        colorAdjustments.postExposure.Override(BaseEv + AcesEvOffset + relativeEv);
        Shader.SetGlobalFloat(s_MulId, Mathf.Pow(2f, BaseEv + AcesEvOffset + relativeEv));   // 액체 셰이더 하이라이트 상한용
        CurrentEv = relativeEv;
    }

    public static void Clear() => Set(0f);

    /// <summary>볼륨이 살아 있을 때만 기준값으로 되돌림(종료 중 OnDestroy 에서 새 볼륨을 만들지 않게)</summary>
    public static void ResetIfAlive()
    {
        AcesEvOffset = 0f;
        if (volume != null && colorAdjustments != null) Set(0f);
    }

    /// <summary>볼륨·프로필 제거(Play 종료 시). 다음 Set 에서 다시 만든다</summary>
    public static void Release()
    {
        AcesEvOffset = 0f; CurrentEv = 0f;
        Shader.SetGlobalFloat(s_MulId, 0f);
        if (volume != null)
        {
            var profile = volume.sharedProfile;
            Object.DestroyImmediate(volume.gameObject);
            if (profile != null) Object.DestroyImmediate(profile);
        }
        volume = null; colorAdjustments = null; tonemapping = null;
    }

    /// <summary>선형 채널 게인 (부분 자동 WB). (1,1,1) = 보정 없음</summary>
    public static void SetWhiteBalanceGains(Color linearGains)
    {
        Ensure();
        // URP 는 colorFilter.value.linear 를 곱함 → 선형 게인을 감마로 넘김
        colorAdjustments.colorFilter.Override(new Color(linearGains.r, linearGains.g, linearGains.b, 1f).gamma);
    }

    static void Ensure()
    {
        if (volume != null && colorAdjustments != null) return;
        // Play 에서는 DontSave 를 쓰지 않는다(DontSave 오브젝트는 Play 를 끝내도 남아 전역 볼륨이 쌓임)
        var go = new GameObject(VolumeName);
        if (Application.isPlaying) Object.DontDestroyOnLoad(go); else go.hideFlags = HideFlags.DontSave;
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1000f;
        volume.weight = 1f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        colorAdjustments = profile.Add<ColorAdjustments>(true);
        colorAdjustments.postExposure.Override(0f);
        colorAdjustments.colorFilter.Override(Color.white);
        tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(3f);
        bloom.intensity.Override(0.15f);
        bloom.scatter.Override(0.6f);
        volume.sharedProfile = profile;
    }
}
