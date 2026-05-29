# Area Light 전환 작업 인계 메모 - 2026-05-29

## 현재 목표

교수님 피드백에 따라 기존 Directional Light 중심 조명을 실내 환경에 맞는 Area Light 중심 조명으로 전환한다.

핵심 피드백:

- Directional Light를 쓰지 말 것.
- 오브젝트 그림자가 너무 검고 외곽이 뚜렷하지 않게 할 것.
- 현실 실내처럼 그림자 외곽은 부드럽고, 색은 연한 회색에 가깝게 만들 것.

## 역할 분담

사용자가 직접 하면 빠른 영역:

- Area Light 위치/크기/방향 배치
- Scene View에서 눈으로 보고 그림자 미감 조정
- 교수님 피드백 기준으로 화면이 자연스러운지 판단

Codex가 하면 효율적인 영역:

- `LightingManager`가 Directional Light를 다시 켜는 코드 제거/전환
- Area Light를 주 조명으로 연결
- 밝기 4단계 버튼과 색온도 버튼을 Area Light에 연결
- MCP로 Setting UI / Simulation Page / Result Page 캡처 검증
- 빌드, 콘솔 에러, 런타임 참조 깨짐 확인

추천 작업 흐름:

1. 사용자: `PrimaryAreaLight_Ceiling` 이름으로 Area/Rectangle Light 배치
2. Codex: MCP로 실제 씬 상태와 라이트 타입/활성 여부 검토
3. 사용자: 그림자 외곽/진하기/위치 시각 조정
4. Codex: `LightingManager`를 Area Light 중심으로 수정
5. Codex: 밝기/색온도 UI 연동 검증
6. 사용자: 최종 시각 확인
7. Codex: 프리셋 수치 고정 및 최종 빌드 검증

## 현재 확인된 문제

### 1. MCP 연결 상태

마지막 확인 시 Unity MCP 연결 실패.

오류 요약:

```text
http://127.0.0.1:8085/mcp initialize request failed
```

따라서 마지막 점검은 실시간 Unity 씬 상태가 아니라 파일/코드 기준 정적 점검으로 수행했다.

새 세션에서 먼저 해야 할 것:

1. Unity Editor가 열려 있는지 확인
2. MCP for Unity 서버가 켜져 있는지 확인
3. `mcpforunity://editor/state`로 연결 확인

### 2. Directional Light가 다시 켜지는 원인

`Assets/Scripts/Lighting/Runtime/LightingManager.cs`가 아직 Directional Light 중심 구조다.

중요 흐름:

```csharp
EnsureDirectionalLightBinding();
directionalLight.gameObject.SetActive(true);
directionalLight.enabled = true;
directionalLight.type = LightType.Directional;
```

즉, 사용자가 Inspector에서 `Directional Light`를 꺼도 시뮬레이션 시작 시 `LightingManager.RandomizeLighting()`이 다시 찾아서 켜고 Directional 타입으로 강제한다.

관련 호출 경로:

- `SimulationDashboardUI.StartConfiguredSimulation()`
- `SimulationManager.InitializeScenario()`
- `SimulationManager.RandomizeLighting()`
- `LightingManager.ApplyProfile()`
- `LightingManager.RandomizeLighting()`

프리팹 상태:

- `Assets/Prefabs/Managers/SimulationSystems.prefab`
- `applyLightingOnStart: 1`
- `LightingManager.applyOnStart: 1`
- `primaryLight: null`
- `directionalLight: null`

`directionalLight` 참조가 null이어도 `EnsureDirectionalLightBinding()`이 씬에서 Directional Light를 찾아 다시 바인딩한다.

### 3. Area Light를 지워도 씬이 어둡지 않은 이유

씬 밝기는 라이트 오브젝트만으로 결정되지 않는다.

`Assets/Scenes/MainScene.unity`의 RenderSettings에 이미 밝은 Ambient/Reflection 설정이 있다.

확인된 값:

```yaml
m_AmbientIntensity: 1.08
m_AmbientMode: 3
m_ReflectionIntensity: 0.6
m_SkyboxMaterial: ...
```

또한 Dashboard 밝기 버튼은 `SimulationDashboardUI.ApplyLightOverride()`에서 다음 값을 다시 설정한다.

- primary light intensity
- ambient intensity
- reflection intensity
- ambient light color
- liquid scene exposure

따라서 Area Light를 지워도 Ambient/Reflection/Skybox 때문에 씬이 계속 밝게 보일 수 있다.

## Area Light 설정 기준

사용자에게 안내한 시작값:

```text
Name: PrimaryAreaLight_Ceiling
Type: Area (baked only)
Shape: Rectangle
Position: 0, 3.0 ~ 3.3, 0
Rotation: 90, 0, 0
Width: 8
Height: 8
Intensity: 3
Indirect Multiplier: 0.8
Range: 12
Cast Shadows: On
```

주의:

- Unity Inspector에서 `Area (baked only)`로 보인다.
- 실시간 즉시 반영이 제한될 수 있으므로 베이크/URP 제약을 확인해야 한다.
- Unity enum 기준 `LightType.Area`는 obsolete로 표시됨.
- 코드 구현 시 Rectangle 기반 Area Light를 우선 고려한다.

## 기존 계획 요약

Area Light 전환 범위는 사용자가 선택한 대로 **메인 런타임(MainScene + LightingManager)** 으로 제한한다.

이번 단계에서 건드리지 않을 것:

- `RobotViewOnnxTestBench`
- 테스트 전용 씬
- 실험용 Directional Light 생성 코드

변경 방향:

- `LightingManager`의 `directionalLight` 중심 흐름을 `primaryLight` 또는 `primaryAreaLight` 중심으로 전환
- `EnsureDirectionalLightBinding()`을 `EnsurePrimaryLightBinding()` 개념으로 변경
- Directional Light 자동 탐색/강제 활성화 제거
- 기존 `directionalLight` 필드는 바로 삭제하지 않고 마이그레이션 fallback으로 유지
- 밝기/색온도 UI는 새 주 조명에 적용

## 구현 시 주의할 점

- 기존 `Directional Light` 오브젝트는 바로 삭제하지 말고 비활성화 또는 이름 변경 후 검증한다.
- `RobotCamera` RenderTexture, ONNX 흐름은 조명 전환 후 반드시 확인한다.
- Area Light만 끄고도 씬이 밝으면 Ambient/Reflection 설정이 원인일 수 있으므로 별도로 검토한다.
- 그림자를 자연스럽게 만드는 핵심은 조명 타입뿐 아니라 다음 값의 조합이다.
  - Area Size 증가: 그림자 외곽 부드러움
  - Shadow Strength 감소: 검정 그림자 완화
  - Ambient 유지/조정: 검은 그림자 방지
  - Reflection 조정: 바닥/액체 과노출 방지

## 새 세션 시작 체크리스트

1. MCP 연결 확인
   - `mcpforunity://editor/state`
2. 현재 MainScene의 Light 오브젝트 목록 확인
   - `Directional Light`
   - `DirectionalLight_PBR`
   - `PrimaryAreaLight_Ceiling`
   - Ceiling Spot Lights
3. 각 Light의 상태 확인
   - active
   - enabled
   - type
   - intensity
   - shadows
   - area size
4. 시뮬레이션 시작 전/후 라이트 상태 비교
5. Directional Light가 다시 켜지면 `LightingManager.RandomizeLighting()` 경로 수정
6. 수정 후 빌드
   - `dotnet build Assembly-CSharp.csproj --no-restore`
   - `dotnet build Assembly-CSharp-Editor.csproj --no-restore`
7. Unity 콘솔 에러 확인
8. UI 3개 화면 캡처 검증
   - Setting UI
   - Simulation Page
   - Result Page

