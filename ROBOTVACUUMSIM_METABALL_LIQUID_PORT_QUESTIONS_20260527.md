# RobotView Metaball Liquid Port Questions - 2026-05-27

## Summary
- RobotVacuumSim 쪽에서 테스트 프로젝트의 `Water Final B - Edge Glint Wet Film` 계열 액체를 가져와 `RobotViewOnnxTestScene`에서 검증 중이다.
- 원래 목표 외형은 여러 source가 만든 metaball puddle처럼 보이는 얇고 투명한 액체였고, 바닥 타일/마루 선 위에 자연스럽게 올라앉아 반사/굴절 단서가 있어야 한다.
- 현재 RobotVacuumSim에 들어온 `MetaballWater_FinalB` 계열은 원본 기대와 달리 source child가 없는 단일 procedural mesh 구조로 보이며, 반사/굴절을 강화할수록 얇은 회색 판/비현실적인 테두리처럼 보이는 문제가 있다.
- 테스트 프로젝트 담당 Codex에게 아래 질문들을 확인받아야 한다.

## Current Observations in RobotVacuumSim
- 현재 prefab `Assets/Prefabs/Liquid/MetaballWater_FinalB.prefab` hierarchy는 root 1개뿐이다.
  - Child `Source 01` ~ `Source 06` 없음.
  - Components: `MeshFilter`, `MeshRenderer`, `MetaballIrregularPuddleMesh`, `MetaballLiquidAppearance`, `MetaballPlanarReflection`, `MetaballLiquidFloorContact`.
- 현재 scene object `ONNX_Placed_MetaballWater_FinalB`도 source child 없이 `MetaballIrregularPuddleMesh`가 `Generated Irregular Puddle Mesh`를 생성한다.
- 기존 목표 이미지/테스트 프로젝트 캡처에서는 다음 구조였던 것으로 보인다.
  - Hierarchy: `Water Final B - Edge Glint Wet Film`
  - Children: `Source 01` ~ `Source 06`
  - Scene view에서 여러 source gizmo가 액체 내부에 배치되고, orange outline이 하나의 puddle 외곽을 이룸.
- RobotVacuumSim 현재 V2 튜닝 액체는 가시성은 조금 올라갔지만, 원래 의도한 metaball source 기반 형상과 다르게 보인다.
  - 낮은 시점에서 측면 림이 얇은 벽/띠처럼 보인다.
  - 위쪽 시점에서는 액체가 얇은 wet film처럼 보이지만 원본 캡처의 둥근 표면장력 볼륨감이 약하다.
  - 반사/굴절을 강화하면 자연스러운 물보다 회색 투명판 또는 흰 테두리 강조처럼 보이는 경향이 있다.

## Key Questions for Test Project Codex
1. `Water Final B - Edge Glint Wet Film`의 원래 구현은 `MCBlob + Source 01~06` 기반 metaball이 맞는가?
   - 맞다면 RobotVacuumSim의 `MetaballWater_FinalB.prefab`가 왜 source child 없는 `MetaballIrregularPuddleMesh` 단일 mesh 구조로 되어 있는지 확인 필요.
   - 원본 prefab 또는 scene object를 export/import할 때 source child들이 누락되었는지 확인해달라.

2. 원본 `Water Final B - Edge Glint Wet Film`에 붙어 있던 정확한 component 목록과 serialized 값이 필요하다.
   - `MCBlob` 값: iso level, domain half extent, smoothing, subdivision, auto update/freeze 상태.
   - 각 source collider 값: local position, radius, local scale, enabled 상태.
   - renderer/material 값: material path, shader name, render queue, transparency/surface settings.
   - reflection/refraction 관련 script 또는 material property 값.

3. 원본 테스트 프로젝트에서 액체 외형을 만든 핵심은 무엇인가?
   - Source 배치로 생성된 metaball mesh 자체인가?
   - 별도 mesh deformation/meniscus script인가?
   - shader의 refraction/reflection인가?
   - reflection probe/planar reflection/light rig 같은 scene environment 설정인가?

4. `Water Final B - Edge Glint Wet Film`은 prefab asset으로 존재했는가, 아니면 scene object 상태에서만 완성된 구성이었는가?
   - prefab asset만 옮기면 되는 구조인지,
   - scene에 배치된 source transforms와 runtime-generated mesh/frozen mesh까지 같이 옮겨야 하는지 확인 필요.

5. 원본에서 `Source 01~06`은 runtime에 자동 생성되는가, 아니면 prefab에 저장되어 있어야 하는가?
   - `MetaballLiquidVariant.GenerateSources()` 같은 tool/script가 필요한지.
   - import 후 `GenerateSources`, `RefreshBlobSources`, `FreezeMesh` 같은 editor/runtime 호출이 필요했는지.

6. RobotVacuumSim에서 현재 `MetaballIrregularPuddleMesh`로 바꾼 것은 의도된 포팅인가, 임시 대체인가?
   - 임시 대체라면 원래 source 기반 prefab을 다시 가져오는 것이 우선이다.
   - 의도된 포팅이라면 source 기반 원본과 시각적으로 달라지는 것을 감수해야 하는지 확인 필요.

7. 원본 이미지처럼 둥근 표면장력/볼륨감을 만들던 설정이 무엇인지 알려달라.
   - source의 y 위치 또는 radius 차이인지.
   - mesh normal/smoothing 값인지.
   - shader fresnel/specular 값인지.
   - 별도 `surface tension` preset 또는 source arrangement가 있었는지.

8. 반사/굴절 검증 환경에서 필요한 필수 scene 조건이 있었는가?
   - URP Opaque Texture / Depth Texture / HDR 설정.
   - reflection probe 또는 planar reflection camera.
   - ceiling/side white strip, dark panel, light bar 같은 반사용 dummy object.
   - directional light intensity/rotation, ambient 값.

9. 원본 액체에서 카메라 저각도 시 “벽처럼 솟은 림”이 보이지 않게 하던 처리 방식은 무엇인가?
   - 실제 metaball source mesh가 자연스럽게 둥근 edge를 만든 것인지.
   - shader cull/depth/alpha 처리인지.
   - mesh skirt 또는 floor contact offset 설정인지.

10. 원본 `Water Final B`와 함께 사용한 material/shader asset 전체 목록을 알려달라.
    - `Water_Final_B_EdgeGlintWetFilm.mat`
    - shader file
    - normal/noise texture가 있었는지
    - reflection texture/probe 관련 asset이 있었는지

11. 원본 프로젝트에서 Fine Granite 바닥은 어떤 방식으로 구성했는가?
    - 현재 RobotVacuumSim에서는 `Fine Granite Clean Tile Grid`를 7x7 cube tile + grout base로 재구성했다.
    - 원본처럼 바깥 흐린 부분을 제외하고 1x1 tile stripe를 넣는 방식이 맞는지 확인 필요.
    - tile size, grout thickness, material tiling/offset 값을 알려달라.

12. 원본 액체를 RobotView ONNX 테스트에 쓰려면 어떤 형태로 전달받는 것이 가장 안전한가?
    - UnityPackage로 prefab/material/shader/scripts/textures 일괄 전달.
    - scene object를 prefab variant로 저장해 전달.
    - source transforms와 serialized parameter를 md/json으로 전달.
    - generated/frozen mesh asset까지 포함해야 하는지.

## Evidence from Current RobotVacuumSim State
- `Assets/Prefabs/Liquid/MetaballWater_FinalB.prefab`
  - Prefab hierarchy currently reports only 1 root object.
  - No `Source 01~06` children are present.
- `ONNX_Placed_MetaballWater_FinalB`
  - `MetaballIrregularPuddleMesh` values currently observed:
    - `rimHeight = 0`
    - `rimWidth = 0.01`
    - `centerSag = 0`
    - `surfaceNoise = 0`
    - `skirtDepth = 0`
  - This explains why the original placed FinalB looked flat.
- `ONNX_Placed_MetaballWater_FinalB_ONNXVisualTunedV2`
  - Tuned for visibility, not confirmed as faithful port.
  - Uses `MetaballIrregularPuddleMesh`, not source child metaballs.
  - Current V2 mesh parameters:
    - `rimHeight = 0.010`
    - `rimWidth = 0.045`
    - `centerSag = 0.003`
    - `surfaceNoise = 0.0025`
    - `skirtDepth = 0.006`

## Request for Answer Back
Please answer in a separate markdown file with:
- Whether the original liquid was source-based metaball or procedural mesh.
- Exact original hierarchy and component list.
- Exact source transform/radius values if source-based.
- Exact material/shader/reflection settings.
- Required import steps for RobotVacuumSim.
- Whether RobotVacuumSim should discard the current `MetaballIrregularPuddleMesh` version and re-port the original source-based object.

Suggested answer file name:
`TEST_PROJECT_METABALL_LIQUID_ANSWER_20260527.md`
