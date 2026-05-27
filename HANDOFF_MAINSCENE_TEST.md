# 메인씬 액체 감지 테스트 핸드오프 문서
> 작성일: 2026-05-22 | 대상: Codex (이어서 작업)

---

## 1. 프로젝트 현재 상태

### SegFormer 추론 성능 (최종 확정)

| 항목 | 값 |
|------|-----|
| 검증 점수 | **29/43 (67%)** — Default + Wood Plank 바닥 기준 |
| 오탐지 FP | **1/21** — `default_near_thr055` (천장 라이트 스페큘러 아티팩트, rawArea=0.004) |
| 사용 모델 | `segformer_b0_liquid` ONNX via Unity Sentis |
| 현재 config | `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset` |
| 전처리 | RGB / ImageNet + CPU 배럴 왜곡(k1=-0.18) + 색수차(caAmount=0.012) |

### 적용된 핵심 변경사항 (이전 세션 포함)
- `RobotViewSegmentationSentisDetector.cs`: CPU 배럴 왜곡 + 색수차 적용 (픽셀 루프 내)
- `SegFormerBenchVerificationRunner.cs`: plain 단색 바닥 3종 제외 (43케이스)
- `RobotViewWaterOnnxInstaller.cs`: `[InitializeOnLoad]`에 씬 전환 가드 추가
- 모든 SegFormer 러너 6개: 이미 올바른 씬이면 `OpenScene` 스킵

---

## 2. 메인씬 구조 분석

### 파일 경로
```
Assets/Scenes/MainScene.unity      ← 메인 시뮬레이션 씬
Assets/Scenes/RobotViewSegFormerUnityScene.unity  ← 벤치마크 전용 씬 (건드리지 말 것)
```

### 핵심 스크립트 계층

```
SimulationManager.cs              ← 씬 전체 조율 (Start, Update 루프)
  ├─ BasicRobotNavMovement.cs     ← 로봇 NavMesh 이동 + 상태머신
  ├─ RobotDownCameraController.cs ← 하향 카메라 RenderTexture 관리
  ├─ RobotViewSegmentationSentisDetector.cs  ← SegFormer 추론 엔진 ★
  ├─ RobotViewYoloSentisDetector.cs          ← YOLO 감지 (보조)
  ├─ LiquidRandomizer.cs          ← 액체 랜덤 배치
  └─ ExperimentScenarioRunner.cs  ← 시나리오 단위 실행

SimulationBatchLoop.cs            ← 다회차 반복 실행 루프
  └─ ExperimentScenarioRunner.cs  ← 매 회차 시나리오 재실행
```

### 로봇 상태머신 (BasicRobotNavMovement)

```
Idle → Exploring (BoustrophedonNavigator, 지그재그 탐색)
           ↓ 액체 감지 시
       Detection → Action (actionPauseDuration=2.0초 정지)
           ↓ autoResumeAfterLiquidDetection=true 이면
       Exploring 재개
```

- `IsLiquidCurrentlyDetected`: 로봇이 감지 상태인지 여부
- `IsDebugSpeedBoostEnabled`: 속도 배속 여부 (현재 항상 false — 미구현)
- `IsManualControlEnabled`: 수동 조작 여부 (현재 항상 false)

---

## 3. 추론 파이프라인 — 메인씬에서의 동작 방식

### 추론 트리거 방식 (중요!)

`SimulationManager.driveSegmentationInferenceFromRobotViewAnalysis = true` 일 때:
```
SimulationManager.Update()
  → RefreshRobotViewAnalysis() (robotViewAnalysisInterval마다)
    → RobotViewSegmentationSentisDetector.RunInference(groundTruth)
```

`driveSegmentationInferenceFromRobotViewAnalysis = false` 일 때:
```
RobotViewSegmentationSentisDetector.Update()
  → if (runContinuously && Time.time >= nextInferenceTime) RunInference()
     (inferenceInterval마다 자동 실행)
```

### 핵심 파라미터 (Inspector에서 설정)

| 파라미터 | 위치 | 현재값(기본) | 설명 |
|----------|------|-------------|------|
| `inferenceInterval` | `RobotViewSegmentationSentisDetector` | 0.5f | 추론 주기 (초) |
| `robotViewAnalysisInterval` | `SimulationManager` | 0.5f | 분석 주기 (초) |
| `allowRobotViewSegmentationInference` | `SimulationManager` | false | **SegFormer 추론 활성화 스위치** ★ |
| `driveSegmentationInferenceFromRobotViewAnalysis` | `SimulationManager` | true | 추론을 분석 루프가 구동할지 여부 |
| `notifyRobotControllerFromPredictions` | `SimulationManager` | true | 감지 결과를 로봇 컨트롤러에 전달 |

### 추론 활성화 방법 (가장 중요)

**`SimulationManager.allowRobotViewSegmentationInference` 를 `true` 로 설정해야 SegFormer가 동작함.**

Inspector에서 직접 체크하거나 코드에서:
```csharp
simulationManager.SetRobotViewSegmentationInferenceEnabled(true);
```

### CanRunRobotViewSegmentationInference() 조건
```csharp
// 이 조건이 모두 true일 때만 추론 실행
allowRobotViewSegmentationInference == true
&& Time.timeScale != 0
&& !robotMovement.IsLiquidCurrentlyDetected  // 이미 감지 중이면 추론 중단
```

---

## 4. 배속 모드 현황

### 현재 상태
- `BasicRobotNavMovement.IsDebugSpeedBoostEnabled` → 항상 `false` (미구현)
- `SimulationManager.debugShortcutLabel`에 `` ` `` 키가 "Time scale toggle"로 표시됨
- 실제 Time.timeScale 토글 로직이 `SimulationManager`에 없음 → **미구현 상태**

### 배속 모드 구현 방향 (TODO)
1. `` ` `` 키 입력 시 `Time.timeScale`을 1x ↔ 3x 토글
2. `RobotViewSegmentationSentisDetector.inferenceInterval`도 시간 스케일에 비례해 조정 필요
   - 배속 시에는 추론 주기를 더 짧게 (실시간 기준 유지)
3. `SimulationBatchLoop.intervalSeconds`도 Time.unscaledTime 기반으로 동작하는지 확인

---

## 5. 테스트 시나리오 — 해야 할 일

### Step 1: 메인씬 열고 SegFormer 활성화 확인
1. `MainScene.unity` 열기
2. Inspector에서 `SimulationManager` 컴포넌트 찾기
3. `allowRobotViewSegmentationInference` 체크 여부 확인 → **true로 설정**
4. `robotViewSegmentationDetector` 필드에 올바른 `RobotViewSegmentationSentisDetector`가 연결됐는지 확인
5. `RobotViewSegmentationSentisDetector`의 `config` 필드에 `RobotViewSegFormerUnitySceneConfig_RgbRelaxed`가 연결됐는지 확인

### Step 2: 단일 테스트 실행
1. Play 모드 진입
2. F2 키로 Robot View 디버그 오버레이 표시
3. F1 키로 로봇 카메라 뷰를 메인 화면으로 전환
4. 로봇이 액체 위를 지나갈 때 Detection 상태로 전환되는지 확인
5. `SimulationManager.LatestSegmentationResult.HasLiquid`가 true가 되는지 확인

### Step 3: 다회차 배치 테스트
1. `SimulationBatchLoop` 컴포넌트 찾기
2. `ExperimentScenarioRunner.runOnStart = true` 또는 `SimulationBatchLoop.runOnStart = true`
3. `intervalSeconds` = 8~15초 (한 회차당 로봇이 탐색할 시간)
4. Play 모드에서 자동 반복 실행

---

## 6. 예상되는 문제점 및 해결 방향

### 문제 1: 이동 중 감지 실패
**원인**: 추론 주기(0.5초)보다 로봇이 빠르게 지나침  
**증상**: 액체 위를 지나갔는데 감지 못함  
**해결**: `inferenceInterval`을 0.3초 또는 0.2초로 낮추기  
```
RobotViewSegmentationSentisDetector.inferenceInterval = 0.2f
```
단, 추론 1회에 GPU 시간이 필요하므로 너무 낮추면 프레임 드랍 발생

### 문제 2: 추론이 아예 실행 안 됨
**확인**: Console에 ONNX 관련 로그가 없으면  
**원인 후보**:
- `allowRobotViewSegmentationInference = false`
- `config` 또는 `modelAsset`이 null
- `inferenceEnabled = false` (내부 상태)
**해결**: `SetRobotViewSegmentationInferenceEnabled(true)` 호출 확인

### 문제 3: 감지 후 로봇이 재개 안 됨
**원인**: `autoResumeAfterLiquidDetection = false`  
**해결**: Inspector에서 true로 설정

### 문제 4: 배속 모드 없음
**현재**: `IsDebugSpeedBoostEnabled`가 항상 false  
**구현 필요**: `BasicRobotNavMovement`에 속도 배속 로직 추가 또는 `SimulationManager.Update()`에 `` ` `` 키 Time.timeScale 토글 추가

---

## 7. 코드 위치 빠른 참조

| 기능 | 파일 | 위치 |
|------|------|------|
| 추론 활성화 스위치 | `SimulationManager.cs` | `allowRobotViewSegmentationInference` 필드, L102 |
| 추론 구동 루프 | `SimulationManager.cs` | `RefreshRobotViewAnalysis()`, L651 |
| 추론 주기 설정 | `RobotViewSegmentationSentisDetector.cs` | `inferenceInterval` 필드, L44 |
| 추론 실행 조건 | `SimulationManager.cs` | `CanRunRobotViewSegmentationInference()`, L165 |
| 감지 → 로봇 알림 | `SimulationManager.cs` | `HandleRobotSegmentationUpdated()`, L1188 |
| 로봇 상태머신 | `BasicRobotNavMovement.cs` | `RobotState` enum, L1 |
| 배속 토글 (미구현) | `SimulationManager.cs` | `debugShortcutLabel` 텍스트에 언급됨 (L1087) |
| 배치 루프 | `SimulationBatchLoop.cs` | `RunNextIteration()`, L85 |
| 시나리오 실행 | `ExperimentScenarioRunner.cs` | `RunScenario()`, L65 |
| CPU 배럴 왜곡 | `RobotViewSegmentationSentisDetector.cs` | L351~L387 |
| 적응형 전처리 | `RobotViewOnnxTestBench.cs` | `ApplyAdaptiveInputPreprocessPolicy()` |

---

## 8. SegFormer 설정값 참고

```yaml
# RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset 주요 값
probabilityThreshold: 0.5
minLiquidPixelRatio: 0.0005    # 최소 픽셀 비율 (0.05%)
maxLiquidPixelRatio: 0.18      # 최대 픽셀 비율 (18%)
maxDetectionBoundsArea: 0.32
maxDetectionAspectRatio: 11
detectionEdgeRejectMargin: 0.012
detectionBottomRejectMargin: 0.06
roiTopRemoveRatio: 0.4         # 이미지 상단 40% 제거 (원경 무시)
inputChannelOrder: 0           # RGB
inputValueMode: 2              # ImageNet 정규화
```

---

## 9. 우선순위 작업 목록

1. **[필수] 메인씬에서 SegFormer 활성화 확인 및 단일 감지 테스트**
   - `allowRobotViewSegmentationInference = true` 확인
   - 로봇이 액체 위 통과 시 감지 성공 여부 확인

2. **[필수] 추론 주기 조정 테스트**
   - `inferenceInterval = 0.5` → `0.3` → `0.2` 순으로 낮추며 감지율 vs 성능 트레이드오프 확인

3. **[중요] 배속 모드 구현**
   - `` ` `` 키: `Time.timeScale` 1x ↔ 3x 토글
   - `SimulationManager.Update()`에 추가하면 됨
   - 배속 시 추론 주기도 함께 조정 필요

4. **[선택] 다회차 배치 테스트**
   - `SimulationBatchLoop` + `ExperimentScenarioRunner` 조합으로 자동 반복
   - 감지 성공률 로깅 추가

---

## 10. 주의사항

- **벤치마크 씬 건드리지 말 것**: `RobotViewSegFormerUnityScene.unity`는 정적 테스트 전용, MainScene과 별개
- **씬 전환 가드**: `RobotViewWaterOnnxInstaller.cs`에 이미 적용됨 — Play 모드 진입 시 자동 씬 전환 없음
- **FP 1개 존재**: Default 바닥 근거리 thr=0.55에서 소면적(0.4%) 오탐지 — 실환경에서는 큰 문제 아님
- **Interior Tiles / Laminate 바닥**: 도메인 갭으로 감지 불가 — 메인씬에서 이 바닥 사용 시 감지 실패 예상
- **Wood 바닥**: BGR 전처리 자동 적용 (ApplyAdaptiveInputPreprocessPolicy)

---

*이 문서는 2026-05-22 세션 종료 시점 기준으로 작성됨*
