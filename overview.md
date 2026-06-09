# RobotVacuumSim Overview

## Project Goal

This project is a robot vacuum liquid-recognition simulator built in Unity.

The practical goal is not a physically perfect fluid simulation. The goal is:

- create puddle-like liquids on indoor floors
- make them visible to a robot vacuum's downward-looking camera
- support multiple puddles with different positions, sizes, colors, and viscosity feels
- keep the workflow editable in the Unity Inspector

## Current Direction

The project has moved away from "highly dynamic fluid motion" and toward:

- puddle-shaped liquid presentation
- controllable liquid appearance
- lighter simulation cost where possible
- support for many liquid variants such as water, milk, honey, aloe, etc.

At the same time, the longer-term simulator direction now also includes:

- lighting variation that changes liquid appearance
- robot vacuum movement and downward camera pipeline
- fixed indoor test scenes first
- later randomized but still believable indoor layouts

## Current Core Liquid System

The current liquid system is centered around:

- `Assets/Scripts/Fluid/Solver.cs`
- `Assets/Scripts/Fluid/Sim.compute`
- `Assets/Shaders/Fluid/Spheres.shader`
- `Assets/Shaders/Fluid/FrozenPuddle.shader`
- `Assets/Editor/SolverEditor.cs`

This system currently supports:

- puddle-style spawn preset
- floor detection
- irregular outline generation
- flattening toward a thin puddle
- runtime material color control
- edge fill mask/decal-like support to hide sparse particle gaps
- custom Inspector with simplified quick controls

## Current Asset Organization

The `Assets` folder has already been partially reorganized toward a cleaner final structure:

- `Assets/Scripts/Fluid/`
- `Assets/Scripts/Fluid/Tools/`
- `Assets/Scripts/Environment/`
- `Assets/Scripts/Robot/`
- `Assets/Shaders/Fluid/`
- `Assets/Materials/Fluid/`
- `Assets/Materials/Fluid/Variants/`
- `Assets/Materials/Environment/`
- `Assets/Materials/Robot/`
- `Assets/Prefabs/Fluid/`
- `Assets/Rendering/`

This is not the final cleanup yet, but the fluid system is no longer scattered across the `Assets` root.

## Near-Term Target Architecture

The next stage should introduce data-driven liquid spawning:

- `LiquidPreset.cs`
- `LiquidSpawner.cs`
- `LiquidInstanceController.cs`
- `ScriptableObject` assets for liquid recipes

Alongside that, the surrounding simulator architecture now also needs:

- `LightingProfile.cs`
- `LightingManager.cs`
- `SimulationManager.cs`
- separated robot camera / navigation / environment-randomization folders

That will allow:

- random puddle spawn in multiple places
- different colors and materials
- different viscosity/shape settings
- reusability without editing code for every new liquid

## Important Working Assumption

The final system should prioritize:

1. believable puddle appearance
2. stable recognition by the robot camera
3. simple authoring workflow in Inspector
4. acceptable runtime performance

Not strict scientific fluid realism.

## Current Project Structure Direction

The `Assets` structure is now being organized so that these systems can grow independently:

- fluid authoring/runtime
- lighting profiles/runtime control
- environment authoring/randomization
- robot navigation/camera/sensors
- simulation orchestration
- inference/logging/UI
