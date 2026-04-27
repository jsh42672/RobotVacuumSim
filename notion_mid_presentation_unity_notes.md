# 중간발표용 노션 정리 - Unity 개발 파트

## 문서 목적

- 발표자가 Unity 개발 진행 상황을 빠르게 이해하고 슬라이드/노션에 옮길 수 있도록 정리한 메모
- 발표용 문장보다는 현재 구현 상태, 보여줄 수 있는 항목, 아직 미완성인 항목을 구분하는 데 목적이 있음

## 먼저 정정할 점

- 현재 저장소 기준 프로젝트는 `로봇 팔(UR5)` 중심이 아니라 `로봇청소기 기반 액체 감지 시뮬레이터` 방향으로 진행 중임
- 현재 저장소 기준 딥러닝 연동은 `실시간 소켓 통신`보다 `Unity Sentis 기반 ONNX 추론 스캐폴드`가 먼저 들어가 있음
- 따라서 발표 자료에는 `UR5 기본 동작`, `소켓 통신 연동 완료`처럼 쓰기보다 아래 실제 구현 상태에 맞춰 서술하는 것이 안전함

---

## 2. 프로젝트 진행 상황 소개

### 2-a. 제안 발표 대비 간트 변경 사항

#### 1) 우선순위 변경

- 초기에는 액체 물리 정확도와 다양한 환경 랜덤화까지 빠르게 가는 방향이었음
- 실제 개발 과정에서는 `정교한 유체 물리`보다 `인식 가능한 puddle 형태`, `하방 카메라 입력`, `데이터 저장`을 먼저 안정화하는 방향으로 우선순위가 바뀜

#### 2) 고정 실내 테스트베드 우선

- 완전한 랜덤 맵보다 `고정 실내 테스트 환경`을 먼저 구축함
- 이유:
  - 액체 가시성, 조명 영향, 하방 카메라 시야를 먼저 검증해야 했음
  - 랜덤 환경까지 동시에 열면 디버깅 포인트가 너무 많아짐

#### 3) 조명-액체 상호작용 축 추가

- 단순히 액체만 보이게 만드는 수준에서 멈추지 않고, `색온도 / 밝기 / 광원 위치 변화가 액체 외형에 미치는 영향`을 별도 검증 축으로 추가함
- 중간발표 시연을 위해 `LightingDebugCool`, `LightingDebugWarm` 비교 환경도 구성함

#### 4) 추론 파이프라인 방향 변경

- 외부 모델과의 소켓 연결보다는, 현재 프로젝트 안에서 바로 검증 가능한 `Robot View -> Sentis -> ONNX 추론 스캐폴드`를 먼저 구현함
- 현재는 `실제 모델 정확도 검증 완료` 단계가 아니라 `Unity 내부 추론 연결 구조를 먼저 만든 단계`로 보는 것이 맞음

#### 5) 발표용 UI 축 추가

- 중간발표 시연을 위해 실제 제품 UI가 아니라 `발표용 초기 와이어프레임 UI`를 런타임 오버레이 형태로 구현함
- 즉, 연구/시뮬레이션 본체 외에 `시연 전달력`을 위한 보조 개발이 추가됨

### 2-a. 변경된 간트에서 현재까지 진행 상황

#### 완료 또는 시연 가능한 수준

- Unity 메인 씬 기반 실내 테스트 환경 구성
- 액체 4종 프리셋 구조 분리
  - `Water`
  - `Milk`
  - `Honey`
  - `Aloe`
- 액체 puddle 형태 제어
  - 타원형 기반
  - 외곽 irregularity
  - 바닥 탐지 후 생성
  - 외곽으로 갈수록 얇아지는 단면 프로파일 추가
- 조명 프로필 시스템
  - 밝기
  - 색온도
  - 광원 위치/회전 랜덤 variation 구조
  - 액체 외형과 연동
- 로봇청소기 이동 기본 구조
  - NavMesh 기반
  - forward-only 주행 방향 보정
  - 초기 직진
  - 전방 장애물 감지와 회피 회전
- 하방 카메라 캡처 구조
  - `Robot View` RenderTexture
- 데이터셋 저장 구조
  - `rgb`
  - `mask`
  - `meta.json`
  - `prediction.json`
- GT / prediction 디버그 오버레이
- 발표용 초기 UI 오버레이
  - Setup / Simulation / Result 화면

#### 진행 중

- 로봇청소기 주행 로직 고도화
  - 현재는 시연 가능한 수준의 기본 주행
  - 실제 청소기처럼 완성된 coverage 주행은 아님
- 액체 외형 미세 튜닝
  - 특히 물의 가시성, 가장자리 자연스러움, 조명 하 시인성
- 조명 디버그 및 조건 비교 실험
  - 현재 단일 광원/어두운 실내 기준 비교 환경은 있음
  - 수치 튜닝과 결과 정리는 아직 필요
- 랜덤 실내 배치 규칙화
  - 완전 랜덤 배치가 아니라 “기존 구조 유지 + 약간의 변화” 방향으로 초안 구현

#### 미흡 또는 아직 본격화 전

- 실제 ONNX 모델을 연결한 정량 성능 검증
- 최종 탐지 알고리즘 확정
  - 현재 코드는 YOLO 스타일 detector scaffold 쪽이 먼저 들어가 있음
- 완성도 높은 랜덤 환경 생성 규칙
- 최종 발표 수준의 안정적 전체 자동 실험 시나리오
- 실제 연구 결과 비교용 수치 정리

### 2-b. 간트 차트에서 미달성한 부분과 이유

#### 1) 액체의 정밀 물리 시뮬레이션 미달성

- 이유:
  - 현재 목표는 과학적 정확도보다 `인식 가능한 액체 외형`과 `실시간 시연 안정성`
  - 실시간성, 디버깅 난이도, Unity 내 시각 표현 문제 때문에 우선순위를 낮춤

#### 2) 완전한 로봇청소기 행동 모델 미달성

- 이유:
  - NavMesh, FSM, 회피, 카메라, 탐지 이벤트를 동시에 맞춰야 해서 구현 복잡도가 높음
  - 현재는 “움직인다”보다 “시연 가능한 흐름을 보인다”에 초점을 둔 상태

#### 3) 딥러닝 추론 결과 검증 미달성

- 이유:
  - 현재는 `Unity 내부 추론 연결 구조`와 `입출력 저장`을 먼저 만든 단계
  - 실제 모델 파일 연결, 후처리 보정, 정량 평가까지는 아직 추가 검증 필요

#### 4) 랜덤 맵 자동 생성 완성도 부족

- 이유:
  - 발표 전에는 랜덤화보다 고정 실내 테스트와 조명 비교 실험이 더 우선이었음
  - 무작위 배치만으로는 자연스러운 실내 느낌이 깨져서 규칙 기반 재설계가 필요함

---

## 3. 핵심 기능별 흐름도 정리

중간발표용으로는 실제 다이어그램을 그릴 때 아래 흐름을 그대로 박스로 옮기면 됨.

### 핵심기능 1. 액체 생성 및 시각 표현

#### 흐름

- 액체 프리셋 선택
- `LiquidInstanceController`가 프리셋 값을 `Solver`에 적용
- `Solver`가 바닥 탐지
- 바닥 기준 puddle 입자 초기 배치
- 타원형 + 외곽 irregularity + edge height profile 적용
- 조명 프로필 변화 시 `LightingManager`가 액체 머티리얼 반응값 갱신
- 최종 액체 외형 렌더링

#### 발표자가 이해해야 할 포인트

- 핵심은 “실시간 유체 물리”가 아니라 “인식 가능한 puddle 생성”
- 액체별 차이는 프리셋으로 관리함
- 조명 조건이 바뀌면 액체의 색감/투명도/반사감도 바뀌게 설계함

### 핵심기능 2. 로봇청소기 이동 및 하방 카메라 입력 생성

#### 흐름

- 시나리오 초기화
- NavMesh 생성 또는 갱신
- `RobotController` 초기화
- 시작 직진
- 랜덤 탐색 또는 회피 주행
- 전방 장애물 감지
- 회피 회전 후 재이동
- `RobotDownCameraController`가 하방 카메라 뷰 유지
- `Robot View` RenderTexture 생성

#### 발표자가 이해해야 할 포인트

- 현재 단계의 핵심은 “로봇이 액체를 볼 수 있는 입력 생성”
- 완전한 청소 알고리즘보다는 주행 + 시야 + 데이터 수집 파이프라인이 우선임

### 핵심기능 3. 감지 디버그 및 데이터셋 저장

#### 흐름

- 하방 카메라 프레임 입력
- GT mask / bbox 생성
- Sentis 기반 ONNX detector scaffold 실행 가능 구조
- prediction bbox 생성
- 오버레이 UI에 GT / prediction 동시 표시
- `F8` 단일 저장 또는 `F9` 연속 저장
- `rgb`, `mask`, `meta`, `prediction` 파일 출력

#### 발표자가 이해해야 할 포인트

- 지금 당장 보여줄 수 있는 것은 “추론 완성”보다는 “추론 실험 기반”
- 즉, 데이터 수집과 GT / prediction 비교가 가능한 구조가 이미 들어가 있다는 점을 강조하면 됨

---

## 4. 핵심 기능별 구현 사항

### 4-a. 구현 사항을 설명할 때의 큰 구조

발표자에게는 구현을 다음 5개 덩어리로 설명하면 이해가 빠름.

#### 1) 액체 시스템

- `LiquidPreset.cs`
- `LiquidInstanceController.cs`
- `LiquidSpawner.cs`
- `Solver.cs`
- `Sim.compute`

설명 포인트:

- 액체를 코드 하드코딩이 아니라 프리셋 기반으로 관리
- 액체별 색, 두께, 점성 느낌, 외곽 irregularity 조정 가능
- 바닥 탐지 후 생성되도록 보정
- 단면이 원반처럼 보이지 않도록 외곽 높이 감소 로직 추가

#### 2) 조명 시스템

- `LightingProfile.cs`
- `LightingManager.cs`

설명 포인트:

- 조명의 색온도, 밝기, 위치/회전을 프로필로 관리
- 조명 변화가 액체의 tint, brightness, opacity, specular에 반영되도록 구현
- 실내를 어둡게 만들고 단일 광원으로 비교 가능한 디버그 환경 구성

#### 3) 로봇청소기 이동 및 카메라

- `RobotController.cs`
- `RobotDownCameraController.cs`
- `SimulationManager.cs`

설명 포인트:

- 로봇청소기가 하방 카메라로 액체를 보게 하는 구조
- 초기 직진, forward-only 이동, 장애물 회피
- 아직 완전한 청소 패턴은 아니지만 시연 가능한 기본 동작은 구현됨

#### 4) 감지/저장/추론 스캐폴드

- `RobotViewGroundTruthAnalyzer.cs`
- `RobotViewDatasetCaptureService.cs`
- `RobotViewYoloSentisDetector.cs`
- `YoloDetectionPostProcessor.cs`

설명 포인트:

- 하방 시점 기준 GT 생성
- 프레임 캡처 및 메타데이터 저장
- Sentis 기반 ONNX 추론 연결 구조 구현
- prediction 표시까지 가능한 디버그 파이프라인 보유

#### 5) 발표용 UI 및 시연 보조

- `PresentationWireframeUI.cs`
- `SimulationManager.cs`

설명 포인트:

- Setup / Simulation / Result 화면을 와이어프레임 기반으로 구현
- 실제 최종 제품 UI가 아니라 발표 시연용 구조
- 현재 상태를 “보여주기 쉽게” 정리하는 목적

### 4-b. 발표자가 꼭 받아야 하는 스크린샷 리스트

아래 이미지는 노션/슬라이드에 넣기 좋음.

#### 1) 메인 씬 전체 구성 스크린샷

- Hierarchy에서 다음이 보이게 캡처
  - `Robot`
  - `RobotCamera`
  - `FluidSystem`
  - `SimulationSystems`
  - `LightingDebugSpot`
  - `LightingDebugCeiling`

강조 목적:

- Unity 씬 전체 구조를 한 장으로 설명

#### 2) 액체 4종 비교 스크린샷

- `Water / Milk / Honey / Aloe`를 한 화면 또는 여러 장으로 비교
- 가능하면 같은 바닥/같은 조명 조건에서 비교

강조 목적:

- 액체별 시각적 차이와 프리셋 기반 구조 설명

#### 3) 액체 측면 스크린샷

- 액체 옆면이 보이는 장면
- 바깥쪽으로 갈수록 얇아지는지 보이는 장면

강조 목적:

- “도넛형 문제 해결”, “원반 단면 보정”, “외곽 taper 적용” 설명

#### 4) 조명 비교 스크린샷

- `LightingDebugCool`
- `LightingDebugWarm`

같은 액체를 두 조건에서 나란히 비교

강조 목적:

- 색온도/밝기가 액체 외형에 실제로 영향을 준다는 점 시각화

#### 5) Robot View 디버그 오버레이 스크린샷

- 하방 카메라 영상
- GT mask / bbox
- prediction bbox
- 상태 라벨

강조 목적:

- “로봇이 실제로 무엇을 보고 있는지”를 한 번에 설명

#### 6) 데이터셋 저장 결과 폴더 스크린샷

- `rgb`
- `mask`
- `meta.json`
- `prediction.json`

강조 목적:

- 시뮬레이터가 단순 시각화가 아니라 학습/검증용 데이터 생산 도구라는 점 설명

#### 7) 발표용 초기 UI 스크린샷

- `Setup`
- `Simulation`
- `Result`

세 화면 각각 한 장씩

강조 목적:

- 시연 흐름 설명
- 중간발표에서 구현 완성도가 부족해도 전체 구조를 전달 가능

### 4-c. 발표자가 꼭 받아야 하는 코드 캡처 리스트

슬라이드에는 긴 코드보다 “기능을 대표하는 짧은 부분”이 더 좋음.

#### 1) 액체 프리셋 구조

추천 파일:

- [LiquidPreset.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Fluid/Authoring/LiquidPreset.cs)
- [LiquidInstanceController.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Fluid/Runtime/LiquidInstanceController.cs)

강조할 내용:

- 액체 종류별 설정이 `ScriptableObject`로 분리되어 있다는 점
- 하나의 Solver를 여러 액체 타입에 재사용할 수 있다는 점

#### 2) 액체 생성/바닥 탐지 로직

추천 파일:

- [Solver.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Fluid/Runtime/Solver.cs)

강조할 내용:

- `TryDetectFloor`
- puddle spawn
- edge height 관련 파라미터

강조 이유:

- “천장에 액체가 생기던 문제를 해결했다”는 개발 포인트를 설명하기 좋음

#### 3) 조명-액체 연동 로직

추천 파일:

- [LightingManager.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Lighting/Runtime/LightingManager.cs)
- [LightingProfile.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Lighting/Profiles/LightingProfile.cs)

강조할 내용:

- 조명 프로필 적용
- 랜덤 variation
- 액체 appearance 동기화

강조 이유:

- 이 프로젝트가 단순 오브젝트 배치가 아니라 실험 조건 제어가 가능한 시뮬레이터라는 점을 보여줌

#### 4) 로봇 이동 로직

추천 파일:

- [RobotController.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Robot/Navigation/RobotController.cs)

강조할 내용:

- 상태 enum
- startup forward
- obstacle avoidance
- forward-only drive

강조 이유:

- “대각선 미끄러짐 제거”, “장애물 앞 회피” 같은 시행착오를 설명하기 좋음

#### 5) 전체 시뮬레이션 orchestration

추천 파일:

- [SimulationManager.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Core/Managers/SimulationManager.cs)

강조할 내용:

- 조명 적용
- 액체 스폰
- 하방 카메라
- 디버그 오버레이
- 데이터 저장

강조 이유:

- 발표자가 “Unity 안에서 모든 기능을 누가 묶고 있는지” 설명할 때 가장 유용함

#### 6) 데이터셋 저장 로직

추천 파일:

- [RobotViewDatasetCaptureService.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Logging/Runtime/RobotViewDatasetCaptureService.cs)

강조할 내용:

- 프레임 저장 형식
- 메타데이터 저장 구조

강조 이유:

- 연구용 활용성과 연결되는 포인트

#### 7) 발표용 UI

추천 파일:

- [PresentationWireframeUI.cs](/C:/Users/jsh42/졸업작품/RobotVacuumSim/Assets/Scripts/Core/Managers/PresentationWireframeUI.cs)

강조할 내용:

- Setup / Simulation / Result 페이지 구성
- 키 입력 기반 전환

강조 이유:

- “미완성이더라도 발표 시연은 가능하게 만들었다”는 메시지 전달에 적합

---

## 발표자에게 전달할 때 같이 말해둘 메모

- 현재 Unity 파트는 “최종 완성”보다 “시연 가능한 구조 확보 + 실험 기반 구축” 단계로 설명하는 것이 맞음
- 특히 강하게 말해도 되는 부분:
  - 액체 프리셋 구조
  - 조명 변화와 액체 외형 연동
  - 하방 카메라와 데이터셋 저장
  - 발표용 UI와 시연 가능성
- 조심해서 말해야 하는 부분:
  - 실제 모델 인식 성능
  - 완성형 로봇청소기 탐색 알고리즘
  - 자연스러운 랜덤 실내 생성 완성도

## 발표 자료용 한 줄 요약

- Unity 파트는 현재 `액체 생성/표현`, `조명 조건 변화`, `로봇 하방 카메라 입력`, `GT/Prediction 저장`, `발표용 시연 UI`까지 연결된 상태이며, 최종적으로는 이를 기반으로 ONNX 추론 검증과 환경 다양화까지 확장하는 단계에 있음.
