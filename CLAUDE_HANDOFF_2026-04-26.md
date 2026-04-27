# Claude Code Handoff

작성일: 2026-04-26  
프로젝트 경로: `C:\Users\jsh42\졸업작품\RobotVacuumSim`  
현재 브랜치: `main`  
마지막 원격 반영 커밋: `39ad3d2` `실내 테스트베드와 로봇/유체 시뮬레이션 기반 정리`

## 1. 현재 전체 상태 요약

이 프로젝트는 Unity 6 기반의 `로봇청소기 + 액체 시뮬레이션 + 하방 카메라 + GT/Prediction 저장 + ONNX 추론 스캐폴드` 상태까지 올라와 있다.

현재 실제로 구현되어 있는 축:

- 액체 프리셋 시스템
- 액체 런타임 제어 시스템
- 로봇청소기 주행 기본 구조
- 하방 카메라 및 `Robot View` 디버그 오버레이
- GT 마스크 / bbox 오버레이
- 프레임 캡처 및 메타데이터 저장
- Sentis 기반 ONNX 추론 스캐폴드
- 조명 프로필 및 액체-조명 연동
- 실내 랜덤 배치 / 실험 시나리오 러너 초안

아직 완성으로 보기 어려운 축:

- 최종 로봇 주행 로직 품질
- 벽 따라가기의 안정성
- 랜덤 배치 규칙 고도화
- 실제 ONNX 모델 연결 후 추론 정확도 검증
- 액체 렌더링/형태 세부 튜닝

## 2. 지금 워킹트리 상태

현재는 **커밋되지 않은 변경사항이 많다.** Claude Code는 아래 변경이 로컬에만 있다는 점을 알고 이어서 작업해야 한다.

현재 수정/추가 상태:

- 수정됨
  - `Assets/Scenes/MainScene.unity`
  - `Assets/ScriptableObjects/Fluid/Aloe.asset`
  - `Assets/ScriptableObjects/Fluid/Honey.asset`
  - `Assets/ScriptableObjects/Fluid/Milk.asset`
  - `Assets/ScriptableObjects/Fluid/Water.asset`
  - `Assets/ScriptableObjects/Lighting/IndoorNeutral.asset`
  - `Assets/ScriptableObjects/Lighting/IndoorWarm.asset`
  - `Assets/Scripts/Core/Managers/SimulationManager.cs`
  - `Assets/Scripts/Environment/Randomization/EnvironmentRandomizer.cs`
  - `Assets/Scripts/Fluid/Authoring/LiquidPreset.cs`
  - `Assets/Scripts/Fluid/Runtime/LiquidInstanceController.cs`
  - `Assets/Scripts/Fluid/Runtime/Solver.cs`
  - `Assets/Scripts/Fluid/Sim.compute`
  - `Assets/Scripts/Lighting/Profiles/LightingProfile.cs`
  - `Assets/Scripts/Lighting/Runtime/LightingManager.cs`
  - `Packages/manifest.json`
  - `Packages/packages-lock.json`
- 신규
  - `Assets/ScriptableObjects/Lighting/LightingDebugCool.asset`
  - `Assets/ScriptableObjects/Lighting/LightingDebugWarm.asset`
  - `Assets/Scripts/Core/Managers/ExperimentScenarioRunner.cs`
  - `Packages/Coplay/`

## 3. 씬/환경 현재 상태

메인 씬:

- `Assets/Scenes/MainScene.unity`

현재 메인 씬에서 중요한 오브젝트:

- `Robot`
- `RobotCamera`
- 여러 개의 `FluidSystem`
- `SimulationSystems`
- `LightingDebugSpot`
- `LightingDebugCeiling`

조명 디버그를 위해 최근에 씬을 이렇게 바꿔둠:

- 기존 `Directional Light`를 `LightingDebugSpot`으로 변경
- 실내 천장 `LightingDebugCeiling` 추가
- `LightingManager`는 랜덤 조명을 끄고, 고정 프로필 비교 모드로 설정
- 목적:
  - 어두운 실내
  - 단일 광원
  - 색온도/밝기 변화가 액체에 주는 영향 확인

## 4. 조명 시스템 상태

핵심 파일:

- `Assets/Scripts/Lighting/Profiles/LightingProfile.cs`
- `Assets/Scripts/Lighting/Runtime/LightingManager.cs`

현재 구현된 것:

- 프로필 단위로 색온도 / 밝기 / 환경광 / 액체 반응값 저장
- `LightingManager`가 `primaryLight`를 제어
- 액체에 대해 다음 반응값을 전달함
  - tint
  - brightness
  - opacity multiplier
  - specular boost
  - frozen proxy opacity multiplier

현재 추가된 비교용 조명 프로필:

- `Assets/ScriptableObjects/Lighting/LightingDebugCool.asset`
- `Assets/ScriptableObjects/Lighting/LightingDebugWarm.asset`

현재 의도:

- `allowRuntimeVariation = Off`
- `randomizeOnApply = Off`
- `synchronizeLiquidAppearance = On`

즉, 지금은 랜덤 조명보다 **고정된 두 조건 비교**가 우선이다.

## 5. 액체 시스템 상태

핵심 파일:

- `Assets/Scripts/Fluid/Authoring/LiquidPreset.cs`
- `Assets/Scripts/Fluid/Runtime/LiquidInstanceController.cs`
- `Assets/Scripts/Fluid/Runtime/Solver.cs`
- `Assets/Scripts/Fluid/Sim.compute`

현재 액체 종류:

- `Water`
- `Milk`
- `Honey`
- `Aloe`

프리셋 경로:

- `Assets/ScriptableObjects/Fluid/Water.asset`
- `Assets/ScriptableObjects/Fluid/Milk.asset`
- `Assets/ScriptableObjects/Fluid/Honey.asset`
- `Assets/ScriptableObjects/Fluid/Aloe.asset`

최근 액체 관련 수정 사항:

### 5-1. 도넛형 문제 해결

원인:

- 초기 입자 분포가 외곽 쉘 쪽으로 몰려서 중심이 비는 경향이 있었음

조치:

- `Solver.InitPuddleParticles()`에서 분포를 바꿔 중심도 채워지도록 수정
- 외곽 노이즈 강도도 줄여서 뾰족한 가장자리 완화

현재 목표 형태:

- 전체적으로 타원형
- 외곽만 랜덤하게 울퉁불퉁
- 중심이 비면 안 됨

### 5-2. 천장/잘못된 표면에 액체 생성되는 문제 해결

원인:

- 바닥 탐지가 `Raycast` 1회라 천장/가구 상판을 먼저 집는 경우가 있었음

조치:

- `Solver.TryDetectFloor()`를 `RaycastAll` 기반으로 변경
- 자기 자신 무시
- 위를 향한 표면만 허용
- 후보 중 가장 낮은 표면을 바닥으로 선택

### 5-3. 액체 두께 형태 개선 중

최근에 넣은 것:

- 바깥쪽으로 갈수록 높이가 낮아지도록 `edge height profile` 추가

새 파라미터:

- `edgeHeightDrop`
- `edgeHeightStartNormalized`
- `edgeHeightExponent`

반영 위치:

- `LiquidPreset.cs`
- `LiquidInstanceController.cs`
- `Solver.cs`
- `Sim.compute`

의도:

- 옆에서 봤을 때 원반 절단면처럼 보이지 않고
- 중심이 상대적으로 두껍고
- 외곽이 바닥으로 점점 낮아지는 puddle profile

주의:

- 이 부분은 **아직 시각적으로 추가 검증 필요**하다.
- 사용자가 방금 이 개선을 요구했고, 코드는 반영했지만 Unity에서 최종 확인까지 끝난 상태는 아님.

## 6. 액체 렌더링 쪽 주의점

현재 액체는 단순 메쉬 puddle이 아니라, `Solver` + 커맨드버퍼 + 셰이더 조합으로 렌더링한다.

관련 파일:

- `Assets/Shaders/Fluid/Spheres.shader`
- `Assets/Shaders/Fluid/FrozenPuddle.shader`
- `Assets/Materials/Fluid/Variants/Mat_Water.mat`
- 기타 fluid materials

중요:

- 벽 너머로 보이던 현상은 `잘못된 표면에 생성` 문제 영향이 컸음
- 그래도 남으면 그다음 후보는 `depth / command buffer / transparent composition` 문제

즉, 만약 이후에도 액체가 벽/천장 밖에서 보이면:

1. 먼저 실제 생성 위치가 맞는지 확인
2. 그래도 맞다면
3. `Spheres.shader`와 커맨드버퍼 깊이 합성 검토 필요

## 7. 로봇 시스템 상태

핵심 파일:

- `Assets/Scripts/Robot/Navigation/RobotController.cs`
- `Assets/Scripts/Robot/Camera/RobotDownCameraController.cs`

현재 구현:

- forward-only drive 기반으로 수정
- 대각선 미끄러짐 감소
- startup forward behavior
- obstacle avoidance
- FSM 구조 일부
- stable NavMesh mode

현재 상태 인식:

- “데모/실험용으로는 사용 가능”
- “최종 청소기 주행 품질”로는 아직 부족

현재 중요 포인트:

- `NavMeshSurface` 기반 이동
- fallback 이동은 과거보다 억제
- 벽 따라가기/탐색은 아직 계속 다듬어야 함

## 8. 카메라 / GT / Prediction / 캡처 상태

핵심 파일:

- `Assets/Scripts/Core/Managers/SimulationManager.cs`
- `Assets/Scripts/Detection/Runtime/RobotViewGroundTruthAnalyzer.cs`
- `Assets/Scripts/Logging/Runtime/RobotViewDatasetCaptureService.cs`
- `Assets/Scripts/Inference/Sentis/RobotViewYoloSentisDetector.cs`

현재 구현:

- `Robot View` 우상단 오버레이
- GT bbox / mask 표시
- prediction bbox 표시 구조
- `F8`: 1프레임 저장
- `F9`: 연속 저장

저장 위치:

- `Assets/StreamingAssets/Logs/RobotViewCaptures/...`

현재 상태:

- 데이터셋용 RGB / mask / meta / prediction 저장 구조는 있음
- 실제 ONNX 모델 연결 및 추론 정확도 검증은 아직 본격화 전

## 9. 추론 시스템 상태

핵심 파일:

- `Assets/Scripts/Inference/Sentis/RobotViewYoloSentisConfig.cs`
- `Assets/Scripts/Inference/Sentis/RobotViewYoloSentisDetector.cs`
- `Assets/Scripts/Inference/Sentis/YoloDetectionPostProcessor.cs`

현재 상태:

- Sentis 패키지 기반 ONNX 추론 스캐폴드 있음
- `Robot View RenderTexture` 입력 구조 있음
- YOLO 스타일 post-process 구조 있음
- 실제 모델 연결/튜닝은 아직 미완

주의:

- 프로젝트 목표가 최종적으로 bbox detector인지 segmentation인지 아직 고정되지 않은 상태였음
- 과거 대화에서는 segmentation 쪽도 검토했지만, 현재 코드 기준으로는 YOLO-style detector scaffold가 먼저 들어가 있음

## 10. 랜덤 배치 / 실험 시나리오 상태

핵심 파일:

- `Assets/Scripts/Environment/Randomization/EnvironmentRandomizer.cs`
- `Assets/Scripts/Core/Managers/ExperimentScenarioRunner.cs`

현재 구현:

- 가구 위치 랜덤화 초안
- 너무 마구잡이 배치되지 않도록 anchor 기반 로직 추가
- `ExperimentScenarioRunner`로 환경/액체/조명/NavMesh/로봇 초기화를 묶는 구조 있음

현재 사용자 의도:

- 최종 버전에서는
  - 시작 시 무작위 맵 1회 설정
  - 실행 중 `F7`로 맵 바꾸는 기능은 필요 없음
- 지금은 디버그 중이라 `F7`은 임시로 유지 가능

## 11. 현재 사용자 요구 방향

최근 대화 기준으로 특히 중요한 요구:

1. 조명 랜덤 위치보다 우선, 조명 변화가 액체에 미치는 영향부터 확실히 확인
2. 액체는
   - 타원형
   - 외곽 불규칙
   - 중심이 비면 안 됨
   - 바깥으로 갈수록 높이가 낮아져야 함
3. 액체가 천장/잘못된 표면에 생성되면 안 됨
4. 로봇은 실제 청소기 느낌의 이동이어야 함
5. 랜덤 환경은 나중에 고도화하되, 규칙 있는 로그라이크 느낌이어야 함

## 12. 바로 확인해야 할 것

Claude Code가 이어받자마자 가장 먼저 확인하면 좋은 것:

### 액체 높이 프로파일 검증

- 최근에 넣은 `edge height profile`이 실제로 옆면을 완만하게 만들었는지
- 특히 `Water` 기준으로 확인

### 벽/천장 너머 액체 가시성 재검증

- 스폰 위치가 바닥으로 제대로 고정됐는지
- 그래도 보이면 렌더 합성(depth) 문제로 넘어가기

### 조명 비교 실험 재검증

- `LightingDebugCool`
- `LightingDebugWarm`
- 두 프로필 전환 시 액체가 실제로 다르게 보이는지

## 13. 추천 다음 작업

우선순위 순:

1. `Water` 형태 최종 튜닝
   - 가장자리 높이 감소
   - 너무 두껍거나 너무 밝지 않게
2. 액체 렌더 깊이 문제 최종 확인
3. 조명 비교 캡처 샘플 확보
4. 로봇 이동 품질 다듬기
5. 랜덤 환경 배치 규칙 고도화

## 14. 빌드 상태

다음 명령 기준으로 빌드는 통과한다.

```powershell
dotnet build "C:\Users\jsh42\졸업작품\RobotVacuumSim\Assembly-CSharp.csproj"
```

현재 남아 있는 것은 오류가 아니라 경고 2개:

- `System.IO.Compression`
- `System.Net.Http`

둘 다 외부 MSBuild 참조 경고이고, 현재 사용자 스크립트 오류는 아님.

## 15. 참고 문서

기존 handoff 문서:

- `C:\Users\jsh42\졸업작품\RobotVacuumSim\overview.md`
- `C:\Users\jsh42\졸업작품\RobotVacuumSim\fluid_system.md`
- `C:\Users\jsh42\졸업작품\RobotVacuumSim\progress.md`
- `C:\Users\jsh42\졸업작품\RobotVacuumSim\issues.md`
- `C:\Users\jsh42\졸업작품\RobotVacuumSim\next_steps.md`
- `C:\Users\jsh42\졸업작품\RobotVacuumSim\folder_structure.md`

이 파일은 위 문서들을 전부 다시 읽지 않고도 현재 상태를 빠르게 이어가기 위한 최신 단일 handoff 문서다.
