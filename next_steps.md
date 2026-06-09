# Next Steps

## Immediate Recommended Plan

### Step 0. Use the new folder scaffold as the base layout

Reference:

- `folder_structure.md`

Use it as the destination map for all new work in:

- lighting variation
- robot movement and navigation
- downward camera pipeline
- random indoor object placement
- inference/logging/batch simulation

### Step 0-1. Start wiring managers, not just folders

New foundation scripts now exist:

- `Assets/Scripts/Lighting/Profiles/LightingProfile.cs`
- `Assets/Scripts/Lighting/Runtime/LightingManager.cs`
- `Assets/Scripts/Core/Managers/SimulationManager.cs`

Immediate Unity task:

- place a scene light rig under `LightingManager`
- assign `IndoorNeutral` or `IndoorWarm`
- connect `SimulationManager` to room/liquid systems

Update:

- `MainScene` now already contains a first `SimulationSystems` object
- `LightingManager` is connected to the current directional light
- `FluidSystem` now has `LiquidInstanceController`

### Step 1. Wire the new architecture in Unity

Use and verify:

- `Assets/Prefabs/Fluid/LiquidSystem.prefab`
- `Assets/Scripts/Fluid/LiquidInstanceController.cs`
- `Assets/Scripts/Fluid/LiquidSpawner.cs`
- `Assets/ScriptableObjects/Fluid/*.asset`

Practical goal:

- confirm the new scripts compile inside Unity
- confirm `MainScene` references survived the folder moves
- verify `FluidSystem` applies the `Water` preset correctly
- assign a `LiquidSystem` prefab to a scene spawner later

### Step 2. Replace direct single-instance scene setup

Current note:

- the old main liquid setup is still scene-object-centric
- the new flow should move toward prefab/spawner-driven liquid placement
- lighting and simulation setup should also move toward manager-driven control

Recommended action:

- decide whether to keep the existing `FluidSystem` scene object
- or replace it with one `LiquidSpawner` plus spawned `LiquidSystem` instances
- for the fixed testbed phase, keeping the scene object is acceptable

### Step 3. Validate preset differences visually

Check in Play Mode:

- water should appear thin and more transparent
- milk should appear whiter and more opaque
- honey should feel tighter / less spread
- aloe should look semi-translucent with stronger green tint

Tune if needed:

- `primaryColor` / `secondaryColor`
- `frozenProxyOpacity`
- `viscosity`
- `radialOutwardDrag`
- `surfaceFlattenStrength`

### Step 4. Add scene-side spawn points

Goal:

- several puddles in one scene
- different locations
- different colors
- different apparent thickness/viscosity
- stable downward-camera recognition

Recommended action:

- create explicit spawn point transforms in `MainScene`
- or use area-based random spawn from `LiquidSpawner`

### Step 5. Begin robot and camera separation

Now that folders exist:

- keep camera-specific behavior under `Assets/Scripts/Robot/Camera/`
- move navigation/pathing behavior under `Assets/Scripts/Robot/Navigation/`
- later add higher-level robot state logic under `Assets/Scripts/Robot/Control/`

Update:

- `RobotController` now supports a fixed-testbed patrol area and visual-root sync
- `RobotDownCameraController` now manages downward capture pose and render settings

### Step 6. Verify the robot input loop in the fixed testbed

Immediate checks:

- robot logic root and visible vacuum model should move together
- `RobotCamera` should stay under the robot, not far in front of it
- `Robot View.renderTexture` should receive a stable top-down floor image
- puddles should be visible in the robot camera when the robot passes nearby

## Suggested Implementation Order For The Next Chat

1. verify Unity compile state after the new preset/spawner scripts
2. add `LiquidSpawner` to `MainScene`
3. assign `Assets/Prefabs/Fluid/LiquidSystem.prefab`
4. assign `Water/Milk/Honey/Aloe` presets
5. test multi-puddle spawn in Play Mode
6. adjust preset values for visibility and robot-camera recognition
7. decide whether the legacy single `FluidSystem` scene object should remain

## Short Handoff Summary

If starting a new chat, the shortest good summary is:

"This is a Unity robot vacuum liquid-recognition simulator. The liquid system is centered on `Solver.cs`, `Sim.compute`, `Spheres.shader`, `FrozenPuddle.shader`, and `SolverEditor.cs`. We already added the first pass of the data-driven multi-liquid architecture with `LiquidPreset`, `LiquidInstanceController`, `LiquidSpawner`, starter preset assets under `Assets/ScriptableObjects/Fluid/`, and a reusable `Assets/Prefabs/Fluid/LiquidSystem.prefab`. The next task is Unity-side validation: wire the spawner into `MainScene`, verify compile state, test multi-puddle spawning, and tune preset values for believable puddles and robot-camera recognition."
