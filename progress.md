# Progress Log

## Completed So Far

### 1. Puddle-style liquid behavior

The liquid was adjusted away from explosive spreading behavior and toward a smaller puddle-like form.

Changes included:

- stronger floor interaction
- more settling
- more drag and flattening
- reduced uncontrolled outward spread

### 2. Inspector usability improvements

A custom Inspector was added and repeatedly refined so the most important controls are easier to use.

This included:

- quick sliders for major liquid controls
- hiding many advanced parameters behind foldouts
- better slider ranges for the current project use case

### 3. Smaller and flatter puddle tuning

The liquid was tuned so that:

- thickness can be reduced more easily
- particle visual size can go smaller than before
- the center rises less aggressively
- the puddle behaves more like a thin spill

### 4. Irregular outline work

The puddle outline was changed from a mostly circular shape toward more variation.

Work included:

- ellipse distortion
- noise-based irregularity
- more jagged / less perfectly smooth edge behavior

### 5. Edge fill support

Because the outer edge still showed sparse particle gaps, a thin mask/decal-like support layer was introduced to help visually connect the puddle outline.

### 6. Transparency fixes

There was a long debugging pass around visibility and transparency.

Resolved points:

- main render shader now blends with alpha
- incorrect shader property names in code were corrected
- final transparent pass no longer writes depth in the way that caused disappearance

Practical conclusion:

- puddle visibility now depends heavily on material alpha settings

### 7. Asset structure cleanup

The `Assets` folder was partially reorganized.

Fluid-related content is now grouped more cleanly under:

- `Assets/Scripts/Fluid`
- `Assets/Shaders/Fluid`
- `Assets/Materials/Fluid`
- `Assets/Prefabs/Fluid`

Other related code was also separated into:

- `Assets/Scripts/Environment`
- `Assets/Scripts/Robot`

## Current Result

The current result is no longer an uncontrolled fluid burst.

It is now closer to:

- a controllable puddle system
- shape-tunable liquid appearance
- a workflow that can evolve into a multi-liquid spawning system

## Newly Added In This Handoff

### 8. Data-driven liquid architecture scaffold

The next-stage liquid authoring structure has now been created:

- `Assets/Scripts/Fluid/LiquidPreset.cs`
- `Assets/Scripts/Fluid/LiquidInstanceController.cs`
- `Assets/Scripts/Fluid/LiquidSpawner.cs`

This means the project now has a proper split between:

- liquid recipe data
- per-instance preset application
- multi-puddle spawning workflow

### 9. Initial preset assets

Initial `ScriptableObject` presets were added under:

- `Assets/ScriptableObjects/Fluid/`

Current starter assets:

- `Water.asset`
- `Milk.asset`
- `Honey.asset`
- `Aloe.asset`

These are initial authoring presets, not final tuned values.

### 10. Reusable liquid system prefab

A reusable prefab scaffold was also added:

- `Assets/Prefabs/Fluid/LiquidSystem.prefab`

This prefab includes:

- `Solver`
- `LiquidInstanceController`

It is intended to become the standard spawn target for `LiquidSpawner`.

### 11. Folder-based runtime system split

Several existing scripts were moved into their intended long-term folders:

- robot camera
- robot navigation
- environment authoring
- environment randomization
- fluid authoring/runtime

This was done with `.meta` continuity so Unity references can stay stable.

### 12. Scene-side manager wiring started

`MainScene` now has a first pass of the new runtime wiring:

- `FluidSystem` now also has `LiquidInstanceController`
- a `SimulationSystems` object was added
- `SimulationSystems` currently includes `LightingManager`
- `SimulationSystems` currently includes `SimulationManager`

This means the fixed indoor testbed scene now has a clear place for:

- lighting profile application
- future environment randomization control
- future robot/camera orchestration

### 13. Robot movement and downward camera foundation

The fixed testbed now also has a first usable robot-side runtime structure:

- `RobotController` was upgraded for patrol-area based movement
- the visible robot-vacuum model can now sync to the logic root
- `RobotDownCameraController` was added for downward render capture
- `SimulationManager` can now trigger robot autonomy and robot-camera setup

This is not the final perception loop yet, but the simulator now has a cleaner input side for later liquid detection work.

## Important Practical Note

The project is in a transition stage.

The liquid system now has the first pass of the data-driven multi-liquid architecture, but Unity-side wiring and validation are still needed before it can be treated as final.

## 2026-11-27 P2 모델 통합 및 주행 비교

- C3를 기본 모델로 지정하고 C2_v4 선택을 유지했다. v4 평가 이미지 200장에서 Sentis GPUCompute mIoU 0.911239, ORT mIoU 0.911517로 차이 0.000278을 확인했다.
- C3로 12×12 검증 1회를 수행했다. 시드 3000, 가구 2개, 잡동사니 3개 조건에서 순회율 98.0%로 완료했다.
- 두 모델을 시드 2000~2009, 잡동사니 0~5개, 2배속 일반 모드, 시뮬레이션 초당 추론 목표 20회, 예측 기반 판단과 시간 일관성 필터 켬으로 10회씩 시험했다.

| 모델 | 평균 순회율 | 종료 사유 | 평균 IoU | 감지율 전체 / 시야 | 원본 / 필터 오탐률 | 맞은 / 틀린 확정 | 틀린 확정 정지 합계(시뮬레이션 초) |
|---|---:|---|---:|---:|---:|---:|---:|
| C3 | 87.70% | 완료 8, 갇힘 2 | 0.651 | 80% / 100% | 0.72% / 0.43% | 23 / 1 | 1.20 |
| C2_v4 | 87.50% | 완료 8, 갇힘 2 | 0.693 | 80% / 100% | 4.14% / 2.73% | 21 / 8 | 9.40 |

- 두 모델 모두 12×12 시드 2006과 2008에서 갇혔다. 배치 기록은 8쌍이 일치했고, 시드 2001은 로봇의 시작 좌표, 시드 2007은 로봇 시작 위치와 물체·액체 배치가 달랐다.
- 배치가 일치한 8쌍의 비교에서도 C2_v4에서 C3로 바꾸면 IoU 0.735 → 0.660, 필터 오탐률 2.40% → 0.51%, 틀린 확정 8 → 1이었다.
- 로컬 결과는 `outputs/p2_validation/summary_p2.md`, C3 화면 캡처는 `outputs/ui_v2/p2_c3_live.png`에 있다.
