# Fluid System Notes

## Core Files

- `Assets/Scripts/Fluid/Solver.cs`
- `Assets/Scripts/Fluid/Sim.compute`
- `Assets/Shaders/Fluid/Spheres.shader`
- `Assets/Shaders/Fluid/FrozenPuddle.shader`
- `Assets/Editor/SolverEditor.cs`

## What The Current System Does

### `Solver.cs`

Main runtime controller for the particle liquid system.

Responsibilities:

- particle initialization
- puddle preset spawning
- floor detection
- runtime material setup
- outline irregularity setup
- flattening / settling control
- optional freeze-related behavior
- edge fill mask object creation and update

### `Sim.compute`

Main simulation compute shader.

Responsibilities:

- density / pressure / force simulation
- particle stepping
- stronger flattening and puddle settling adjustments
- freeze-related helper behavior such as `FreezeParticles`

### `Spheres.shader`

Main fluid render shader for the particle liquid.

Important notes:

- transparency now depends on color alpha and blend settings
- final composite pass uses alpha blending
- the recent fix removed depth output from the final transparent pass
- if liquid becomes invisible, first check the alpha values of the runtime material colors

### `FrozenPuddle.shader`

Despite the name, this is now also used as an edge fill mask / thin support layer for the puddle outline.

Its job is to help hide sparse particle gaps near the outer boundary.

### `SolverEditor.cs`

Custom Inspector for easier control in Unity.

Quick Controls currently include:

- Liquid Size
- Thickness
- Particle Visual Size
- Particle Count
- Viscosity Feel
- Spread Control
- Outline Irregularity
- Flat Surface
- Settle After
- Liquid Material

Advanced fields still exist for fine tuning.

## Inspector Workflow

The intended user workflow is:

1. use Quick Controls first
2. use Advanced Simulation only for detailed tuning
3. use material colors to control visible tint and transparency

## Transparency Rules

Two layers affect visible transparency:

1. main liquid render
   - controlled mostly by runtime material color alpha
   - especially `Primary Color` and `Secondary Color`

2. edge fill mask
   - controlled by `Mask Opacity`
   - also affected by radius scale and height offset

If the puddle becomes "white and opaque", the likely causes are:

- main render color alpha is too high
- edge fill mask opacity is too high
- mask support layer is too visually dominant

If the puddle becomes "invisible", the likely cause is:

- render alpha is too low

## Shape Direction

The system is being tuned for:

- thinner puddles
- flatter surface height
- irregular outline
- more dramatic boundary variation
- reduced particle-grain appearance on small puddles

## Final Intended Evolution

The current `Solver`-based system should become the rendering/simulation engine underneath a higher-level data-driven system:

- presets define liquid types
- spawner defines where to place liquids
- instance controller applies preset values to each spawned puddle
