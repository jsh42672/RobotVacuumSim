using UnityEngine;
using UnityEditor;

public class CheckBatchSetup
{
    public static string Execute()
    {
        var tb = Object.FindAnyObjectByType<RobotViewOnnxTestBench>();
        if (tb == null) return "TestBench not found";

        string liquidInfo = $"usePlacedSceneLiquid={tb.usePlacedSceneLiquid} | " +
                           $"placedLiquidRoot={(tb.placedLiquidRoot != null ? tb.placedLiquidRoot.name : "NULL")} | " +
                           $"useRuntimeMetaball={tb.useRuntimeMetaballLiquid}";

        // 현재 조명 상태 확인
        var rig = Object.FindAnyObjectByType<PhotoLightingPresetRig>();
        string lightInfo = rig != null ?
            $"LightingRig brightness={rig.brightness}({PhotoLightingPresetRig.BrightnessNames[rig.brightness]}) | CeilingFills={rig.ceilingFills?.Length}" :
            "LightingRig not found";

        // CeilingFill 실제 강도
        string ceilInfo = "";
        if (rig?.ceilingFills != null && rig.ceilingFills.Length > 0 && rig.ceilingFills[0] != null)
            ceilInfo = $" | CeilingFill[0].intensity={rig.ceilingFills[0].intensity:0.000}";

        return $"{liquidInfo}\n{lightInfo}{ceilInfo}\nAmbient={RenderSettings.ambientIntensity:0.0000}";
    }
}
