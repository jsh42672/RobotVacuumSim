# Current Issues

## 1. Multi-liquid system is not data-driven yet

Right now the project has a stronger single-system liquid implementation, but not yet the final preset/spawner architecture.

What is still missing:

- `LiquidPreset.cs`
- `LiquidSpawner.cs`
- `LiquidInstanceController.cs`
- liquid preset assets such as water, milk, honey, aloe

Update:

- the first preset/spawner/controller scaffold now exists
- Unity-side validation and scene wiring are still pending

## 1-2. Lighting variation system is only scaffolded

The project now has a folder and script foundation for lighting variation, but not yet the final integrated lighting workflow.

Still missing:

- actual scene light rig hookup
- validation that liquid appearance changes are useful and believable
- parameter tuning for brightness / color temperature / position ranges

## 1-3. Robot movement and camera pipeline are still incomplete

The project structure now reserves `Robot/Navigation`, `Robot/Camera`, and `SimulationManager`, but the final behavior is not implemented yet.

Still missing:

- stable robot state flow
- downward camera capture pipeline
- simulation-driven perception loop

## 1-4. Random indoor environment generation is still future work

The folder scaffold exists, but believable indoor randomization still needs implementation.

Still missing:

- object placement rules
- collision-safe spawn logic
- room naturalness constraints
- scenario random seed / repeatability support

## 2. Asset cleanup is not fully complete

The `Assets` folder was partially reorganized, but some cleanup work is still pending.

Still not fully handled:

- large `Models/` and `Textures/` organization
- `TutorialInfo`
- `New Folder`
- `_Recovery`
- older assets that may be legacy or unused

## 3. Edge fill mask still needs artistic tuning

The mask/decal-style layer helps outer-edge continuity, but it may still need balancing for:

- transparency
- radius scale
- height offset
- visibility under different lighting conditions

## 4. Small puddle realism still needs iteration

Even after improvements, the system may still need additional tuning for:

- very small puddles
- stronger visual cohesion at the outer boundary
- more believable irregular shapes

## 5. Freeze/performance optimization is not the current focus

There was earlier work toward freezing the liquid after a short time to reduce cost, but that path is not the current priority.

For now, appearance and multi-liquid authoring are more important than final optimization.

## 6. Git working tree may still be busy

Because files were moved and the project contains many environment assets, the repository may still have:

- moved files not yet cleanly staged
- user scene changes
- package changes
- untracked assets

Before any major cleanup commit, Git status should be reviewed carefully.

## 7. Unity-side validation is still necessary

Some changes were made by code editing without directly running full in-editor verification after every change.

So the next chat should assume:

- Unity compile check is needed
- scene references should be sanity-checked
- shader/material behavior should be visually tested in Play Mode
