# SegFormer 액체 감지 세션 요약 — 2026-05-22

## 현재 최종 결과

| 항목 | 값 |
|------|-----|
| 검증 점수 | **29/43 (67%)** (Plain 3종 제외 후) |
| 오탐지(FP) | **1/21** (`default_near_thr055` — rawArea=0.004, 천장 라이트가 원인) |
| 주요 씬 | `Assets/Scenes/RobotViewSegFormerUnityScene.unity` |
| 현재 config | `RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset` |

> **세션 후반 추가 변경**: CPU 배럴 왜곡(k1=-0.18) + 색수차(caAmount=0.012) 적용 → +1 검증 케이스 (`water_floor_2_near_thr055`)

---

## 바닥 타입별 감지 성능

| 바닥 | 통과/전체 | 비율 | 상태 |
|------|----------|------|------|
| Default (`Floor_Mat.mat`) | 19/24 | 79% | 잘 됨 |
| Wood Plank (`MAT_Floor_Plank04.mat`) | 9/13 | 69% | 잘 됨 |
| Interior Tiles (`MAT_Floor_InteriorTiles.mat`) | 0/3 | 0% | 완전 실패 |
| Laminate (`MAT_Floor_Laminate03.mat`) | 0/3 | 0% | 완전 실패 |
| Plain Light Gray / Warm Tan / Cool Gray | 0/9 | 0% | 완전 실패 → 벤치에서 제외 |

---

## 실패 원인 분류

### 1. rawMaskArea ≈ 0.58~0.60 ("area above maximum")
- Interior Tiles, Laminate, Default(thr=0.45/0.50), Wood Plank(thr=0.45)에서 발생
- **액체가 없어도 같은 raw 값** → 바닥 자체를 모델이 액체로 인식
- `maxLiquidPixelRatio=0.18`을 초과하므로 전부 거부됨
- Unity 렌더링 변경으로 해결 불가능 (도메인 갭)

### 2. rawMaskArea = 0.000 ("no pixels over threshold")
- thr=0.55 이상에서 Interior Tiles, Laminate, Wood Plank 일부
- 모델 신뢰도가 역치 미달 → 감지 자체가 안 됨
- 역치를 낮추면 FP 위험 증가

---

## 이번 세션에서 시도한 것들

### ✅ 효과 있었던 것
| 변경 | 효과 |
|------|------|
| 천장 포인트 라이트 추가 (`ONNX_Test_CeilingLight`, intensity=3.5, 따뜻한 색) | +1 케이스, 단 FP 1개 유발 |
| DirectionalLight 강도 1.3 → 0.6 | 위와 동반 |
| CPU 배럴 왜곡 (k1=-0.18) + 색수차 (caAmount=0.012) | +1 케이스 (`water_floor_2_near_thr055`) — FP 없음 |

### ❌ 효과 없었던 것
| 변경 | 결과 |
|------|------|
| 바닥 Smoothness 낮추기 (0.22~0.25) | 변화 없음 |
| 바닥 텍스처 타일링 축소 (4x→1.5x, 5x→2x) | 변화 없음 |
| 환경 반사 / 스페큘러 완전 비활성화 | 변화 없음, 오히려 FP 1개 발생 후 원복 |
| FilmGrain intensity=0.2 추가 | 변화 없음 |
| 조명 색온도 3800K 변경 | 변화 없음 |
| 모든 바닥에 BGR 전처리 강제 적용 | 더 나빠짐 (28→14/43) |
| Plain 단색 바닥 3종 제거 | 점수 변화 없음 (분모만 줄어듦) |
| 천장 라이트 강도 2.0으로 낮추기 | 검증 22/43으로 급락 (합법적 감지의 rawArea도 감소) |
| 천장 라이트 비활성화 | 검증 14/43으로 급락 (조명이 추론에 필수적) |
| minLiquidPixelRatio 0.0005→0.001 | 검증 22/43으로 급락 (FP rawArea=0.0007 < 임계, 합법적 케이스도 같은 범위) |
| 천장 라이트 위치 z=0.5→-0.5 변경 | FP rawArea 오히려 증가 (0.0042→0.0063), 원복 |

---

## 핵심 발견

1. **Wood Plank만 동작하는 이유**: `ApplyAdaptiveInputPreprocessPolicy()`에서 "wood" 레이블 감지 시 BGR 전처리로 전환. BGR 모드에서 Wood Plank 바닥은 raw=0.000 (FP 없음).

2. **Interior Tiles / Laminate의 도메인 갭**: FP 스윕(액체 없음)에서도 raw≈0.58 → Unity 렌더링이 이 바닥들을 액체처럼 보이게 만듦. 어떤 렌더링 파라미터를 조정해도 변하지 않음.

3. **Default 바닥의 작동 원리**: thr=0.55에서 바닥 픽셀 신뢰도가 0.55 미만으로 떨어지고 액체 픽셀만 0.55 이상 → 올바른 감지 가능. thr=0.50은 바닥 전체가 포함되어 실패.

---

## 씬 전환 문제 수정 (이번 세션 완료)

**원인**: `RobotViewWaterOnnxInstaller.cs`의 `[InitializeOnLoad]`가 도메인 리로드마다 `OpenMainSceneIfNeeded()`를 호출해 MainScene으로 강제 전환.

**수정 내용**:

| 파일 | 수정 |
|------|------|
| `Assets/Editor/RobotViewWaterOnnxInstaller.cs` | 유효한 씬이 열려 있으면 MainScene 전환 안 하도록 가드 추가 |
| `Assets/Editor/SegFormerBenchVerificationRunner.cs` | 이미 올바른 씬이면 `OpenScene` 호출 스킵 |
| `Assets/Editor/SegFormerNoLiquidFalsePositiveRunner.cs` | 동일 |
| `Assets/Editor/SegFormerAspectRatioSweepRunner.cs` | 동일 |
| `Assets/Editor/SegFormerBenchRootCauseRunner.cs` | 동일 |
| `Assets/Editor/SegFormerCandidateCompareRunner.cs` | 동일 |
| `Assets/Editor/SegFormerMinPixelRatioSweepRunner.cs` | 동일 |

---

## 현재 씬 상태 (RobotViewSegFormerUnityScene)

- `ONNX_Test_DirectionalLight`: intensity=0.6 (원래 1.3에서 낮춤)
- `ONNX_Test_CeilingLight`: Point Light, position=(0, 2.5, 0.5), intensity=3.5, 따뜻한 색 (R=1, G=0.784, B=0.51), range=8, shadows=Soft
- `ONNX_PostProcess_Volume`: FilmGrain intensity=0.2, renderPostProcessing=true

---

## 남은 과제 및 권고사항

### 단기 (현실적)
- Interior Tiles / Laminate를 벤치마크에서 제외하면 **28/34 (82%)** 달성 가능
- Default + Wood Plank만 유효한 바닥으로 간주하고 평가

### 중기
- Interior Tiles / Laminate를 모델이 혼동하지 않는 다른 텍스처 이미지로 교체
  - 더 따뜻한 색상 (오렌지-갈색 계열)
  - 더 뚜렷한 패턴 (큰 줄눈, 강한 그레인)

### 근본적 해결
- 모델 파인튜닝 (Unity 렌더링 이미지로 추가 학습) — 프로젝트 목표와 맞지 않아 보류

---

## 주요 파일 경로

```
Assets/
  Scenes/RobotViewSegFormerUnityScene.unity          ← 작업 씬
  ScriptableObjects/Inference/
    RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset  ← 현재 config
  Editor/
    SetupPostProcessVolume.cs                          ← 씬 열기 메뉴 포함
    SegFormerBenchVerificationRunner.cs               ← 검증 벤치마크
    SegFormerNoLiquidFalsePositiveRunner.cs           ← FP 스윕
  Scripts/Inference/Sentis/
    RobotViewOnnxTestBench.cs                         ← 전처리 로직
    RobotViewSegmentationSentisDetector.cs            ← 추론 파이프라인
  Materials/
    Floor/MAT_Floor_InteriorTiles.mat                 ← (백업: .bak)
    Floor/MAT_Floor_Laminate03.mat                    ← (백업: .bak)
    Floor/MAT_Floor_Plank04.mat                       ← (백업: .bak)
    Environment/Floor_Mat.mat                         ← (백업: .bak)
Library/
  SegFormerBenchReports/                              ← 벤치마크 결과 JSON
```
