# Liquid Material Backup — 2026-06-06

이 폴더는 액체 반사 과다(흰색/불투명) 문제 수정 전 현재 상태의 백업입니다.
복원 시 이 폴더의 .mat, .shader, .cs 파일을 원본 위치에 덮어쓰면 됩니다.

## 백업 파일 목록

| 파일 | 원본 경로 |
|------|-----------|
| `Metaball_CheapWater.mat` | `Assets/MetaballLiquid/Runtime/Materials/` |
| `Metaball_CheapWater_Visible.mat` | `Assets/MetaballLiquid/Runtime/Materials/` |
| `Liquid_Water_URP.mat` | `Assets/MetaballLiquid/Runtime/Materials/` |
| `Water_Final_B_*.mat` (5개) | `Assets/MetaballLiquid/Runtime/Materials/` |
| `MetaballCheapWater_URP.shader` | `Assets/MetaballLiquid/Runtime/Shaders/` |
| `MetaballLiquidVariant.cs` | `Assets/MetaballLiquid/Runtime/Scripts/` |
| `MetaballPlanarReflection.cs` | `Assets/MetaballLiquid/Runtime/Scripts/` |
| `LightingManager.cs` | `Assets/Scripts/Lighting/Runtime/` |

---

## Metaball_CheapWater.mat 핵심 속성값 (현재 상태)

### 반사 관련
| 속성 | 값 | 메모 |
|------|----|------|
| `_ReflectionStr` | **3.0** | LightingManager ScaleLiquidReflectionStrength가 brightness=2.0 시 3×2^1.5=**8.485**로 오버라이드함 (문제 원인) |
| `_ReflectionStrength` | 0.48 | |
| `_PlanarReflectionStrength` | 2.08 | |
| `_PlanarReflectionEnabled` | 0.592 | |
| `_PlanarReflectionDistortion` | 0.437 | |
| `_EnvironmentReflectionStrength` | 0 | PropertyBlock에서 설정해도 CBUFFER 없어서 무효 |
| `_ReflectionContrast` | 0 | PropertyBlock에서 설정해도 CBUFFER 없어서 무효 |

### LightingManager 런타임 오버라이드 (CBUFFER에 추가된 속성)
| 속성 | 기본값 | 메모 |
|------|----|------|
| `_LiquidLightingTint` | (1,1,1,1) | |
| `_LiquidLightingBrightness` | 1.0 | finalColor 전체에 곱해져서 반사 포함 과다 증폭됨 (문제 원인) |
| `_LiquidLightingOpacityMultiplier` | 1.0 | |
| `_LiquidLightingSpecularBoost` | 1.0 | |

### 굴절
| 속성 | 값 |
|------|----|
| `_RefractionStr` | 0.11 |
| `_RefractionLensStrength` | 0.098 |
| `_IOR` | 1.33 |

### 알파/투명도
| 속성 | 값 |
|------|----|
| `_AlphaCompensation` | 0.006 |
| `_ContactAlpha` | 0.074 |
| `_MeniscusAlpha` | 0.41 |

---

## 알려진 문제 (수정 예정)

### 1. 액체가 흰색/불투명하게 보이는 문제

**원인 A** — `ScaleLiquidReflectionStrength()` 공식 과대 증폭:
```csharp
// LightingManager.cs
block.SetFloat("_ReflectionStr", mat.GetFloat("_ReflectionStr") * Mathf.Pow(scale, 1.5f));
// brightness=2.0 → _ReflectionStr = 3 × 2^1.5 = 8.485 (기본값 3의 2.83배)
```

**원인 B** — 셰이더에서 finalColor 전체에 brightness 곱하기:
```hlsl
// MetaballCheapWater_URP.shader (수정된 부분)
finalColor = finalColor * _LiquidLightingTint.rgb * _LiquidLightingBrightness;
// finalColor에는 화면 반사색도 포함돼 있어서 반사가 더 과장됨
```

### 2. PropertyBlock이 무효한 속성들
`MetaballLiquidVariant.SetWaterProperties()`에서 설정하는 아래 속성들은
셰이더 CBUFFER에 선언되지 않아 **완전히 무시됨**:
- `_EnvironmentReflectionStrength`
- `_ReflectionContrast`
- `_ReflectionColorSaturation` (셰이더에 있을 수 있으나 CBUFFER 확인 필요)

---

## MetaballPlanarReflection 현재 설정 (Unity Inspector, 런타임 적용)
(코드로 적용됨 — 씬 저장 필요)
- `sourceCamera`: null (모든 카메라에 반사 렌더)
- `planarStrength`: 0.55
- `planarDistortion`: 0.010

---

## LightingManager 현재 스펙

- `globalBrightnessScale` 범위: [0, 2] (이전: [0, 1])
- `ApplyGlobalColorTemperature()`: Unity blackbody 미사용, 커스텀 3-way lerp 색온도 보간 사용
  - 1000K → warm (1.00, 0.76, 0.52)
  - 5500K → neutral (1.00, 0.98, 0.94)
  - 10000K → cool (0.82, 0.90, 1.00)
- `RefreshSingleLiquidObject(Renderer)`: 신규 추가 메서드, OnEnable에서 호출됨
