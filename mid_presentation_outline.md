# 중간발표 준비 초안

## 1. 프로젝트 주제 소개

### a. 주제 소개
- 프로젝트명: 로봇청소기 기반 액체 탐지 시뮬레이션
- 목표: Unity 실내 환경에서 로봇청소기가 이동하면서 바닥의 액체를 탐지하고, 조명/환경 변화에 따른 인식 성능을 검증하는 시스템 구현

### b. 핵심기능 소개
- 핵심기능 1: 다양한 액체를 물리/시각적으로 다르게 표현하는 액체 시뮬레이션
- 핵심기능 2: 로봇청소기의 순찰, 하방 카메라 촬영, 액체 탐지 흐름 구현
- 핵심기능 3: 조명/환경 조건 변화에 따른 감지 결과 비교 및 데이터 기록

### c. 전체 시스템 구조 안내
- 환경 레이어: 실내 씬, 바닥, 벽, 가구, 조명
- 시뮬레이션 레이어: 액체 프리셋, Solver, LiquidInstanceController
- 로봇 레이어: RobotController, NavMesh, 하방 카메라
- 인식 레이어: Robot View, GT/Prediction, ONNX 추론 스캐폴드
- 기록 레이어: RGB/mask/meta/prediction 저장

## 2. 프로젝트 진행 상황 소개

### a. 간트 차트로 진행 상황 소개
- 제안 발표 대비 변경 사항
  - UI/시연 구조를 앞당겨 구현
  - 조명-액체 상호작용 디버그를 별도 축으로 추가
  - 랜덤 환경보다 고정 실내 테스트베드 안정화를 우선
- 현재까지 진행 상황
  - 액체 시뮬레이션: 구현 및 형태 튜닝 중
  - 로봇 이동: 기본 주행 가능, 품질 보완 중
  - 카메라/오버레이/저장: 시연 가능 수준
  - ONNX 추론: 스캐폴드 완료, 실제 모델 검증은 진행 예정

### b. 미달성 부분과 이유
- 최종 주행 품질 미완
  - 이유: NavMesh/FSM 안정화와 실제 청소기다운 움직임 보정 필요
- 추론 성능 비교 미완
  - 이유: 실제 ONNX 모델 적용 및 후처리 검증이 남아 있음
- 랜덤 환경 최종화 미완
  - 이유: 현재는 시연 안정성을 위해 고정 환경 우선

## 3. 핵심 기능별 흐름도

### a. 핵심기능 1: 액체 시뮬레이션
- 프리셋 선택
- Solver 초기화
- 바닥 감지 후 액체 생성
- 정착 형태 보정
- 조명 반응 반영

### b. 핵심기능 2: 로봇 탐색 및 감지
- 시작
- NavMesh 기반 순찰
- 하방 카메라 촬영
- 액체 후보 감지
- 정지 및 기록
- 탐색 복귀

### c. 핵심기능 3: 결과 저장 및 비교
- Robot View 생성
- GT mask/bbox 생성
- prediction bbox 표시
- 프레임 캡처
- 결과 지표 비교

## 4. 핵심 기능별 구현 사항

### a. 구현된 UI, 주요 코드, 진행 사항
- 발표용 초기 UI 오버레이
  - `Assets/Scripts/Core/Managers/PresentationWireframeUI.cs`
- 액체 시스템
  - `Assets/Scripts/Fluid/Runtime/Solver.cs`
  - `Assets/Scripts/Fluid/Runtime/LiquidInstanceController.cs`
  - `Assets/Scripts/Fluid/Sim.compute`
- 로봇 시스템
  - `Assets/Scripts/Robot/Navigation/RobotController.cs`
- 조명 시스템
  - `Assets/Scripts/Lighting/Runtime/LightingManager.cs`
  - `Assets/Scripts/Lighting/Profiles/LightingProfile.cs`
- 시각화 및 캡처
  - `Assets/Scripts/Core/Managers/SimulationManager.cs`

## 5. 추후 진행 사항

### a. 최종 발표까지 개발 예정 사항
- 액체 가장자리 높이/두께 최종 튜닝
- 로봇청소기 주행 품질 향상
- 실제 ONNX 모델 연동 및 검증
- 랜덤 환경 생성 규칙 고도화
- 결과 비교 UI/로그 정리

## 6. 시연

### 시연 순서 제안
- Setup 화면 소개
  - 모델, 환경, 액체 조건
- Simulation 화면 소개
  - 로봇 이동
  - Robot View 또는 탐지 로그
- 조명 변화 시연
  - Cool / Warm 프로필 비교
- Result 화면 소개
  - mIoU, Precision, Recall 등 지표 예시

## 시연용 현재 우선 구현 항목
- 발표용 초기 UI 오버레이
- 고정 실내 환경
- 액체 4종 시각 차이
- 조명 비교
- 로봇 이동 및 탐지 로그 표시

## 메모
- 중간발표는 완성도보다 “구조가 보이고, 다음 계획이 명확한가”가 중요
- 따라서 현재는 UI/시연 흐름을 먼저 확보하고, 세부 알고리즘은 진행 중 상태로 설명하는 전략이 적합
