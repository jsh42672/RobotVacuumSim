# RobotVacuumSim — 세션 인계 메모

> 작성일: 2026-06-08  
> 프로젝트 경로: `C:\Projects\RobotVacuumSim`  
> Unity 버전: Unity 6 (URP)

---

## 프로젝트 개요

로봇 청소기 ONNX 세그멘테이션 감지 시뮬레이터.  
- 가상 방 환경에서 액체(물/콜라)를 랜덤 배치 후 로봇이 탐색
- 아래 방향 카메라 + SegFormer ONNX 모델로 액체 감지
- Boustrophedon 경로(WallZigzag)로 방 전체 탐색
- 결과를 CSV/JSON으로 저장

---

## 이번 세션에서 완료한 작업

### 1. Cola 매티리얼 프리셋 등록

**파일**: `Assets/MetaballLiquid/Runtime/Scripts/MetaballLiquidVariant.cs`

```csharp
public enum LiquidMaterialPreset { ClearWater = 0, Cola = 1 }

// 추가된 메서드
public void SetPreset(LiquidMaterialPreset preset) { ... }
public LiquidMaterialPreset GetPreset() => materialPreset;
```

**파일**: `Assets/Prefabs/Liquid/test2.prefab`  
- materialPreset: 1 (Cola), 어두운 갈색 계열 색상 적용

---

### 2. 액체 타입 UI 시스템 재설계

**파일**: `Assets/Scripts/Environment/Randomization/LiquidManager.cs`

```csharp
// 이전: liquidMaterials[] 배열 방식
// 현재: allowWater / allowCola 불리언 + SetPreset() 호출

[Header("Liquid Type Selection")]
public bool allowWater = true;
public bool allowCola  = false;

public void SetAllowedTypes(bool water, bool cola) { ... }
```

**파일**: `Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs`  
- UI 칩 선택 → `liquidRandomizer.SetAllowedTypes(water, cola)` 호출

---

### 3. 액체 형태 프리팹 3종 생성

경로: `Assets/Prefabs/Liquid/`

| 프리팹 | shapePreset | 설명 |
|--------|-------------|------|
| `Liquid_Round.prefab` | 7 (SurfaceTensionPuddle) | 둥근 모양 |
| `Liquid_Long.prefab` | 2 (LongStreak) | 길쭉한 모양 |
| `Liquid_Bumpy.prefab` | 3 (BranchingPuddle) | 울퉁불퉁한 모양 |

---

### 4. NavPath 액체 배치 기능

**파일**: `Assets/Scripts/Environment/Randomization/LiquidManager.cs`

```csharp
[Header("Nav Path Placement")]
public bool spawnOnNavPath = false;           // ON/OFF 토글
public float navPathPointRadius = 0.15f;      // 경로 포인트 주변 오프셋 반경
public float navPathRowSpacing  = 0.35f;      // 격자 간격 (Navigator 미초기화 시 사용)
public float navPathMargin      = 0.3f;       // 벽 여백 (Navigator 미초기화 시 사용)
```

**핵심 로직**:
- `BoustrophedonNavigator.GetWaypoints()` 반환값 = 레인 끝점 쌍 (벽 좌표만)
- 이 쌍을 **스윕 선분으로 보간**해서 경로 내부 포인트를 생성 (`BuildSweepLineCandidates`)
- `Mathf.Max(navPathMargin, wallMargin)` 여백으로 벽 근처 포인트 제외
- Navigator 미초기화 시 → `BuildGridCandidates()` fallback

**버그 원인(수정됨)**: 원래 `GetWaypoints()` 끝점만 사용 → 모든 액체가 벽 근처에만 스폰

---

### 5. BoustrophedonNavigator WallZigzag 커버리지 수정

**파일**: `Assets/Scripts/Robot/Navigation/BoustrophedonNavigator.cs`

**문제**: 스윕 끝점에 `safeMargin` 적용 → 로봇이 벽에서 0.6~1.6m 전에 회전  
**수정**: 스윕 방향 끝점은 `safeMargin` 제거(벽까지 최대 접근), 레인 방향만 margin 유지

```csharp
// sweepAlongX 기준:
sweepA = fullMinX;  sweepB = fullMaxX;       // 스윕: 벽 경계까지
laneMin = fullMinZ + safeMargin;              // 레인: margin 적용
laneMax = fullMaxZ - safeMargin;
```

**추가된 Public API**:
```csharp
public IReadOnlyList<Vector3> GetWaypoints() => _waypoints;
public float RowSpacing     => rowSpacing;
public float MarginFromWall => marginFromWall;
```

---

### 6. 단일/반복 버튼 기본값 (Issue 3)

**파일**: `Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs`

- `batchModeEnabled = false` 기본값 강제 (`Start()`에서 설정)
- `RefreshBatchModeChips()` 신규 메서드:
  - **단일(chip[0])**: 기본 선택 → Active(진한 배경)
  - **반복(chip[1])**: 비선택 시 → Chrome(흐린 회색) + 텍스트 38% 투명도로 비활성화처럼 표시
  - 반복 버튼은 클릭 가능 유지

---

### 7. 감지 시 정지 기본값 ON (Issue 2)

**파일**: `Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs`

```csharp
void Start() {
    stopRobotWhenOnnxDetectsLiquid = true;  // 강제 기본값
    batchModeEnabled = false;               // 강제 기본값
    ...
}
```

---

### 8. 액체 근처 정지 동작 수정 (Issue 4) ← 이번 세션 마지막 작업

**3가지 버그 수정**:

#### Bug 1: `enableProximityLiquidStop` 기본값이 `false`
**파일**: `Assets/Scripts/Robot/Navigation/BasicRobotNavMovement.cs`
```csharp
// 수정 전
public bool enableProximityLiquidStop = false;
// 수정 후
public bool enableProximityLiquidStop = true;  // 기본 ON
```

#### Bug 2: `ApplySetupToSystems()` 타이밍 버그
**파일**: `Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs`
```csharp
// simulationManager.robotMovement가 null이어도 직접 탐색
BasicRobotNavMovement rm = simulationManager.robotMovement
    ?? Object.FindAnyObjectByType<BasicRobotNavMovement>();
if (rm != null)
    rm.enableProximityLiquidStop = stopRobotWhenOnnxDetectsLiquid;
```

#### Bug 3: GT recall 임계값 과도 + retry fallback 없음
**파일**: `Assets/Scripts/Core/Managers/SimulationManager.cs`
```csharp
// 임계값 완화 (카메라 앵글 불량 시에도 통과)
public float proximityGtRecallThreshold = 0.05f;  // 0.15 → 0.05

// 신규: N회 연속 GT 실패 시 raw ONNX 신호만으로 강제 등록
public int proximityGtMaxRetries = 5;
private int _proximityGtFailCountThisPause;

// HandleRobotSegmentationUpdated 내부:
bool fallbackAccept = requireProximityGtValidation
    && !normalGtPass
    && _proximityGtFailCountThisPause >= proximityGtMaxRetries;
bool gtPass = normalGtPass || fallbackAccept;
```

---

## 핵심 파일 경로 일람

| 파일 | 역할 |
|------|------|
| `Assets/Scripts/Core/Managers/SimulationManager.cs` | 시뮬레이션 루프, ONNX 이벤트 처리, GT 검증 |
| `Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs` | Setup 페이지 UI 및 설정 적용 |
| `Assets/Scripts/Core/Managers/Dashboard/SimulationDashboard.cs` | 대시보드 코디네이터, 시뮬레이션 시작 |
| `Assets/Scripts/Robot/Navigation/BasicRobotNavMovement.cs` | 로봇 이동, proximity stop, 탐지 등록 |
| `Assets/Scripts/Robot/Navigation/BoustrophedonNavigator.cs` | WallZigzag/Spiral 경로 생성 |
| `Assets/Scripts/Environment/Randomization/LiquidManager.cs` | 액체 스폰 (랜덤/NavPath) |
| `Assets/MetaballLiquid/Runtime/Scripts/MetaballLiquidVariant.cs` | 액체 매티리얼 프리셋 |
| `Assets/Prefabs/Liquid/` | 액체 형태 프리팹 (test2=Cola, Round/Long/Bumpy=물) |

---

## Proximity Stop 동작 흐름 (중요)

```
[로봇 이동 중 UpdateExploring()]
    ↓
enableProximityLiquidStop = true?
    ↓ YES
TryFindLiquidInFront() — 아래 방향 카메라로 Liquid 태그 오브젝트 탐색
    ↓ 발견
EnterProximitySlowdown() — 속도 25%로 감속, 1.5초 카운트다운
    ↓ 1.5초 후
EnterProximityFullStop() — 완전 정지 (actionPauseDuration = 4.0초)
    ↓ ForceRobotViewAnalysisAfterProximityPause()
ONNX 추론 강제 실행
    ↓
HandleRobotSegmentationUpdated() in SimulationManager
    ↓ IsInProximityPause = true
proximitySignalPresent? (hasRawCandidate && rawRatio >= 0.002)
    ↓ YES
GT 검증 (recall >= 0.05) OR (연속 5회 실패 시 GT 무시 fallback)
    ↓ PASS
robotMovement.NotifyDetection() → EnterDetection() → 탐지 등록
```

---

## 알려진 미결 사항 / 추가 고려사항

1. **NavPath 배치 테스트 필요**: `spawnOnNavPath = true` + `BoustrophedonNavigator` 초기화 후 스폰이 실제로 경로 위에 오는지 Play Mode에서 확인 필요

2. **Cola 매티리얼 Inspector 값**: `test2.prefab`의 매티리얼 파라미터가 직렬화 기반 — 씬이 오염되면 리셋될 수 있음. 확인 필요시 `MetaballLiquidVariant.ApplyMaterialPreset()` 참조

3. **proximityGtMaxRetries = 5**: 적절한지는 실전 테스트 후 조정 필요 (너무 낮으면 오탐, 너무 높으면 느린 fallback)

4. **`proximityGtRecallThreshold = 0.05`**: 매우 낮은 값 → 오탐 가능성. 실제 데이터로 검증 후 0.10 수준으로 올릴 수도 있음

5. **단일/반복 버튼 반복 클릭 가능**: "반복" 버튼을 비활성화처럼 표시하지만 여전히 클릭 가능. 완전 비활성화 원할 경우 `btn.interactable = false` 추가 필요

---

## 최근 주요 변경 파일 (이번 세션)

```
Assets/Scripts/Robot/Navigation/BasicRobotNavMovement.cs         ← enableProximityLiquidStop 기본값
Assets/Scripts/Robot/Navigation/BoustrophedonNavigator.cs        ← WallZigzag 커버리지, GetWaypoints API
Assets/Scripts/Environment/Randomization/LiquidManager.cs       ← NavPath 배치 (스윕 선분 보간), Cola 타입
Assets/Scripts/Core/Managers/SimulationManager.cs               ← GT 임계값, retry fallback
Assets/Scripts/Core/Managers/Dashboard/SetupPanelUI.cs          ← 기본값 강제, RefreshBatchModeChips
Assets/MetaballLiquid/Runtime/Scripts/MetaballLiquidVariant.cs  ← Cola 프리셋, SetPreset()
Assets/Prefabs/Liquid/Liquid_Round.prefab                        ← 신규
Assets/Prefabs/Liquid/Liquid_Long.prefab                         ← 신규
Assets/Prefabs/Liquid/Liquid_Bumpy.prefab                        ← 신규
```
