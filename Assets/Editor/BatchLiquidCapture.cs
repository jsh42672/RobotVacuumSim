using UnityEditor;
using UnityEngine;

public static class BatchLiquidCapture
{
    static readonly (int angle, int brightness, int colorTemp)[] Lights =
    {
        (0, 0, 0),  // Top_Dark_Warm
        (0, 1, 1),  // Top_Normal_Neutral
        (0, 2, 2),  // Top_Bright_Cool
        (1, 0, 0),  // FrontLow_Dark_Warm
        (1, 1, 1),  // FrontLow_Normal_Neutral
        (1, 2, 2),  // FrontLow_Bright_Cool
    };

    static readonly string[] ShapeMenus =
    {
        "Small Round",
        "Wide Streak",
        "Branched Puddle",
        "Two Clusters",
        "Six Splats",
        "Impact Scatter",
    };

    static int _li, _si, _frames;
    static bool _running;

    [MenuItem("RobotVacuumSim/Capture/Batch Capture 36")]
    static void Run()
    {
        if (_running) { Debug.LogWarning("[Batch] Already running."); return; }
        _li = _si = 0;
        _running = true;
        EditorApplication.playModeStateChanged += OnPlayMode;
        PrepareAndPlay();
    }

    static void PrepareAndPlay()
    {
        var rig = Object.FindFirstObjectByType<PhotoLightingPresetRig>(FindObjectsInactive.Include);
        if (rig == null) { Debug.LogError("[Batch] PhotoLightingPresetRig not found. Aborting."); Cleanup(); return; }

        var (a, b, c) = Lights[_li];
        var so = new SerializedObject(rig);
        so.FindProperty("angle").intValue = a;
        so.FindProperty("brightness").intValue = b;
        so.FindProperty("colorTemp").intValue = c;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorApplication.ExecuteMenuItem("RobotVacuumSim/Lighting/Apply Current Preset");

        string shape = ShapeMenus[_si];
        EditorApplication.ExecuteMenuItem($"RobotVacuumSim/Liquid/Apply Variant/{shape}");

        int shotNum = _li * ShapeMenus.Length + _si + 1;
        Debug.Log($"[Batch] Shot {shotNum}/36  lighting=({a},{b},{c})  shape={shape}");
        EditorApplication.isPlaying = true;
    }

    static void OnPlayMode(PlayModeStateChange s)
    {
        if (!_running) return;

        if (s == PlayModeStateChange.EnteredPlayMode)
        {
            _frames = 0;
            EditorApplication.update += TickCapture;
        }
        else if (s == PlayModeStateChange.EnteredEditMode)
        {
            _si++;
            if (_si >= ShapeMenus.Length) { _si = 0; _li++; }

            if (_li >= Lights.Length)
            {
                Cleanup();
                Debug.Log("[Batch] All 36 shots complete!");
                return;
            }
            EditorApplication.delayCall += PrepareAndPlay;
        }
    }

    static void TickCapture()
    {
        if (++_frames < 5) return;
        EditorApplication.update -= TickCapture;
        EditorApplication.ExecuteMenuItem("RobotVacuumSim/Capture/Capture 2048 Photo (Play Mode)");
        EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
    }

    static void Cleanup()
    {
        _running = false;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.update -= TickCapture;
    }
}
