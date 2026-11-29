/// <summary>
/// 로봇 카메라·조명 모델 버전 (실험 R0).
/// V4: 학습 데이터 v4 와 같은 경로(선형 8bit RT → 추론 전처리에서 sRGB·노이즈·블러). 옵션.
/// V5: 실제 카메라형 — HDR(ARGBHalf) 렌더 → 노출·ACES(URP 후처리) → 노이즈·블러 → 마지막에만 sRGB 8bit.
///     화면 표시도 같은 결과. 어두운 단계에서 아래쪽 가운데(라이트가 비추는 바닥) 가중 측광, 노출 상한 V5AeMax,
///     환경광·반사 세기·반사 프로브도 주변 배율만큼 낮춤. 기본값(R0 채택).
/// </summary>
public static class CameraModelSettings
{
    public enum Version { V4, V5 }

    public static Version Current = Version.V5;
    public static bool IsV5 => Current == Version.V5;

    /// <summary>V5 자동 노출 상한(상대 EV, 어두운 단계에만 적용). V4·밝은 단계는 +3</summary>
    public static float V5AeMax = 2f;
    /// <summary>V5 측광에서 아래쪽 가운데 영역 가중(0 = 화면 평균, 1 = 영역만)</summary>
    public static float V5SpotWeight = 0.8f;
    /// <summary>V5 노이즈 잠시 끄기(데이터 생성 가시성 미리보기용, v4 미리보기에도 노이즈 없음)</summary>
    public static bool SuppressNoise;
}
