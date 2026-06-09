# RobotVacuumSim Folder Structure

## Goal

This project now needs to support more than a single fixed liquid demo.

The folder structure should support:

- fixed indoor test scenes first
- later randomized indoor environment generation
- runtime lighting variation such as position, brightness, and color temperature
- robot vacuum movement, navigation, and downward camera pipeline
- liquid authoring and multi-puddle spawning
- later Sentis inference, logging, and experiment batch runs

To avoid breaking existing Unity references, the current step only adds the target folder scaffold.
Existing files are not force-moved yet.

## Recommended Top-Level Layout

```text
Assets/
  Scenes/
    Testbeds/
      IndoorFixed/
    Generated/
    Validation/

  Scripts/
    Core/
      Managers/
      System/
    Fluid/
      Authoring/
      Runtime/
      Tools/
    Lighting/
      Runtime/
      Profiles/
    Environment/
      Authoring/
      Randomization/
      Spawning/
    Robot/
      Control/
      Navigation/
      Camera/
      Sensors/
    Detection/
      Runtime/
      Visualization/
    Inference/
      Sentis/
      Preprocessing/
    Logging/
    UI/

  ScriptableObjects/
    Fluid/
    Lighting/
    Environment/
    Robot/
    Simulation/
    Detection/

  Prefabs/
    Fluid/
    Lighting/
    Robot/
    Environment/
      Architecture/
      Furniture/
      Props/
      SpawnPoints/
    Managers/
    UI/

  Rendering/
    Lighting/
    Cameras/
    PostProcessing/

  Materials/
    Fluid/
      Variants/
    Environment/
      Floors/
      Walls/
      Furniture/
    Robot/

  Models/
    Environment/
    Robot/
    Props/

  Textures/
    Environment/
    Robot/
    Props/

  StreamingAssets/
    ML/
      ONNX/
      Labels/
    Logs/
```

## Why This Structure

### 1. Fixed indoor testbed and randomized indoor generation are separated

- `Assets/Scenes/Testbeds/IndoorFixed/`
  - stable evaluation scene
  - used first while liquid, robot, and camera features are being stabilized

- `Assets/Scenes/Generated/`
  - future scenes produced from randomized furniture/object placement
  - useful for batch tests and synthetic-data style variation

- `Assets/Scenes/Validation/`
  - small isolated scenes for lighting tests, camera tests, liquid tests, and inference checks

### 2. Lighting variation becomes a first-class system

- `Assets/Scripts/Lighting/Runtime/`
  - runtime light control
  - light intensity, color temperature, color, shadow settings

- `Assets/Scripts/Lighting/Profiles/`
  - reusable presets and lighting scenario logic

- `Assets/ScriptableObjects/Lighting/`
  - indoor day/night or bright/dim preset assets

- `Assets/Prefabs/Lighting/`
  - reusable light rigs for rooms and test scenes

- `Assets/Rendering/Lighting/`
  - lighting-related render settings and helpers

This directly supports the requirement that the same liquid should look different under different lighting conditions.

### 3. Robot movement and camera are split cleanly

- `Assets/Scripts/Robot/Control/`
  - state machine, movement controller, patrol logic

- `Assets/Scripts/Robot/Navigation/`
  - NavMesh pathing, waypoint selection, obstacle handling

- `Assets/Scripts/Robot/Camera/`
  - downward camera, render texture capture, camera calibration

- `Assets/Scripts/Robot/Sensors/`
  - future sensor abstraction, collision or floor/liquid sensing hooks

This keeps movement logic separate from perception/camera logic.

### 4. Environment authoring and randomization are separated

- `Assets/Scripts/Environment/Authoring/`
  - room assembly helpers and editor-facing placement tools

- `Assets/Scripts/Environment/Randomization/`
  - furniture shuffling, obstacle layout variation, lighting/environment random seeds

- `Assets/Scripts/Environment/Spawning/`
  - runtime object placement and spawn-point driven generation

This supports the current "fixed indoor environment first" plan while preparing for later natural random layouts.

### 5. Simulation, liquid, detection, inference, and logging each have their own lane

- `Assets/Scripts/Fluid/`
  - puddle system and liquid authoring

- `Assets/Scripts/Detection/`
  - liquid decision logic and visualization

- `Assets/Scripts/Inference/`
  - Sentis runtime and preprocess pipeline

- `Assets/Scripts/Logging/`
  - CSV, JSON, experiment logs, scenario capture

- `Assets/Scripts/Core/Managers/`
  - future `SimulationManager`, run orchestration, batch setup

This matches the WBS direction:

- `CAM`
- `SIM`
- `ENV`
- `DET`
- `INF`
- `UI`
- `LOG`

## Current File Migration Guide

The following moves are already aligned with the new structure:

- `Assets/Scripts/Fluid/Runtime/Solver.cs`
- `Assets/Scripts/Fluid/Runtime/LiquidInstanceController.cs`
- `Assets/Scripts/Fluid/Authoring/LiquidPreset.cs`
- `Assets/Scripts/Fluid/Authoring/LiquidSpawner.cs`

- `Assets/Scripts/Robot/Camera/CameraController.cs`
- `Assets/Scripts/Robot/Navigation/RobotController.cs`

- `Assets/Scripts/Environment/Authoring/RoomBuilder.cs`
- `Assets/Scripts/Environment/Randomization/SceneAutoLayout.cs`

The following foundation scripts were also added:

- `Assets/Scripts/Lighting/Profiles/LightingProfile.cs`
- `Assets/Scripts/Lighting/Runtime/LightingManager.cs`
- `Assets/Scripts/Core/Managers/SimulationManager.cs`

Remaining future cleanup:

- separate robot control logic from navigation into different scripts
- move `PrefixSumTest.cs` if it later becomes a pure validation/debug script
- continue prefab/material/model cleanup toward the same folder boundaries

## Immediate Use Rules

1. Keep the main evaluation scene under a fixed indoor testbed workflow first.
2. Put all new lighting-control scripts into `Assets/Scripts/Lighting/`.
3. Put all robot-camera related scripts into `Assets/Scripts/Robot/Camera/`.
4. Put all random indoor layout logic into `Assets/Scripts/Environment/Randomization/`.
5. Put future experiment presets into `Assets/ScriptableObjects/Simulation/`.
6. Put ONNX files and label metadata into `Assets/StreamingAssets/ML/`.
7. Use `LightingManager` plus `LightingProfile` assets for brightness/color-temperature/light-position experiments.
8. Use `SimulationManager` as the future entry point for fixed-testbed vs randomized-environment scenario setup.

## Important Note

The new empty folders were created on disk first.
Unity will generate and normalize folder metadata on the next editor refresh/import cycle.
