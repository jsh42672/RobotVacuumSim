# SegFormer MCP Handoff - 2026-05-21

## Current status

- Unity MCP connection is currently disconnected.
- The target scene for all recent verification work is `Assets/Scenes/RobotViewSegFormerUnityScene.unity`.
- The scene is currently configured to use:
  - `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset`
- The test bench currently includes an adaptive input policy:
  - default behavior: `RGB / ImageNet`
  - if floor or train sample label contains `wood`: switch to `BGR / ImageNet`

## What was verified

- ONNX output interpretation is correct as:
  - `outputName = liquid_prob`
  - `outputIsLogits = false`
- The main bottlenecks were separated as follows:
  - `Default` floor failures were mainly caused by post-processing thresholds.
  - `Wood Plank` water failures were mainly caused by input preprocessing sensitivity.
- `RGB relaxed` improved `Default` cases.
- `BGR` improved `Wood Plank` cases.
- After adding the adaptive policy and restarting Unity cleanly, the adaptive switch was confirmed in editor logs:
  - `Adaptive preprocess -> BGR for Wood Plank`

## Best verified configurations

### 1. Baseline

- Source config:
  - `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig.asset`
- Main behavior:
  - `RGB / ImageNet`
  - `minLiquidPixelRatio = 0.0025`
  - `maxDetectionAspectRatio = 6`

### 2. BGR candidate

- Source config:
  - `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_Candidate.asset`
- Main behavior:
  - `BGR / ImageNet`
  - `minLiquidPixelRatio = 0.0015`
  - `maxDetectionAspectRatio = 10`

### 3. RGB relaxed

- Source config:
  - `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset`
- Main behavior:
  - `RGB / ImageNet`
  - `minLiquidPixelRatio = 0.0015`
  - `maxDetectionAspectRatio = 10`

### 4. Adaptive hybrid

- Runtime policy in `RobotViewOnnxTestBench.cs`:
  - use `RGB / ImageNet` by default
  - switch to `BGR / ImageNet` for `wood` labels
- This is the current best-performing verified setup.

## Verification results

### Accepted counts

- baseline: `7 / 52`
- BGR candidate: `11 / 52`
- RGB relaxed: `18 / 52`
- adaptive hybrid: `24 / 52`

### Final verified report

- `Library/SegFormerBenchReports/segformer_verification_20260521_200551.json`

### Other important reports

- `Library/SegFormerBenchReports/segformer_verification_20260521_183624.json`
- `Library/SegFormerBenchReports/segformer_verification_20260521_193604.json`
- `Library/SegFormerBenchReports/segformer_verification_20260521_194155.json`
- `Library/SegFormerBenchReports/segformer_root_cause_20260521_185508.json`
- `Library/SegFormerBenchReports/segformer_min_ratio_20260521_191103.json`
- `Library/SegFormerBenchReports/segformer_aspect_ratio_20260521_191550.json`

## Important findings

### Confirmed improvements

- `Default` floor improved when post-processing was relaxed.
- `Wood Plank` water detection improved when switching to `BGR / ImageNet`.
- The adaptive hybrid preserved the `Default` improvements and also recovered the `Wood Plank` improvements.

### Remaining problems

- `Interior Tiles`, `Laminate`, and `Plain` floors still show large raw-mask false positives around `threshold 0.50`.
- Some no-liquid floor cases still become accepted:
  - `Wood Plank` at `thr 0.50`
  - `Default` near case at `thr 0.55`
- The next bottleneck is no longer basic preprocessing selection.
- The next bottleneck is floor-only false positive suppression.

## Files changed during this investigation

### Main runtime / scene files

- `Assets/Scripts/Inference/Sentis/RobotViewOnnxTestBench.cs`
- `Assets/Scenes/RobotViewSegFormerUnityScene.unity`
- `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_Candidate.asset`
- `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_BgrImageNet.asset`
- `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset`

### Editor runners

- `Assets/Editor/SegFormerBenchVerificationRunner.cs`
- `Assets/Editor/SegFormerBenchRootCauseRunner.cs`
- `Assets/Editor/SegFormerMinPixelRatioSweepRunner.cs`
- `Assets/Editor/SegFormerAspectRatioSweepRunner.cs`
- `Assets/Editor/SegFormerCandidateCompareRunner.cs`

## What to do next

### Priority 1

- Reduce floor-only false positives without losing the current adaptive hybrid gains.
- Start with post-processing filters on accepted candidates, not by reverting the adaptive input policy.

### Priority 2

- Inspect accepted false positives in:
  - `Interior Tiles`
  - `Laminate`
  - `Plain Light Gray`
  - `Plain Warm Tan`
  - `Plain Cool Gray`
- Compare:
  - accepted bounds
  - raw bounds
  - aspect ratio
  - bottom position
  - edge proximity
  - candidate area

### Priority 3

- Evaluate adding one or more extra rejection rules in `RobotViewSegmentationPostProcessor.cs`, for example:
  - tighter accepted-bounds shape rule for floor-wide masks
  - stronger rejection when mask spans too much width with very small height
  - stronger rejection when candidate hugs ROI edge patterns typical of floor false positives

### Priority 4

- Re-run the full 52-case verification after each post-processing tweak.
- Treat `24 / 52` as the current benchmark to beat.

## Recommended restart point

If work resumes later:

1. Reconnect Unity MCP.
2. Open `Assets/Scenes/RobotViewSegFormerUnityScene.unity`.
3. Confirm the scene still points to:
   - `Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset`
4. Confirm `RobotViewOnnxTestBench` still has:
   - `useAdaptiveInputPreprocessPolicy = true`
5. Use:
   - `Assets/Editor/SegFormerBenchVerificationRunner.cs`
6. Compare any new run against:
   - `Library/SegFormerBenchReports/segformer_verification_20260521_200551.json`

## Short conclusion

The current best verified direction is:

- `RGB relaxed` as the base config
- `BGR / ImageNet` only for `wood`
- next work should focus on false positive rejection, not on replacing the adaptive preprocessing policy
