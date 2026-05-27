using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public static class SetupPostProcessVolume
{
    [MenuItem("Tools/Robot Vacuum/Setup Post Process Volume")]
    public static void Run()
    {
        var camGo = GameObject.Find("ONNX_Test_RobotCamera");
        if (camGo == null) { Debug.LogError("[PP Setup] Camera not found"); return; }

        var urd = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urd == null) { Debug.LogError("[PP Setup] No URP camera data"); return; }
        urd.renderPostProcessing = true;
        EditorUtility.SetDirty(camGo);

        var existing = GameObject.Find("ONNX_PostProcess_Volume");
        if (existing != null) GameObject.DestroyImmediate(existing);

        var volGo = new GameObject("ONNX_PostProcess_Volume");
        var volume = volGo.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "ONNX_PostProcess_Profile";

        var grain = profile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.35f);
        grain.response.Override(0.5f);

        // 광각 렌즈 배럴 왜곡 (실제 로봇 카메라 모사)
        var lens = profile.Add<LensDistortion>(true);
        lens.intensity.Override(-0.45f);
        lens.xMultiplier.Override(1f);
        lens.yMultiplier.Override(1f);
        lens.scale.Override(1.05f);

        // 색수차 (렌즈 색 분리 현상)
        var ca = profile.Add<ChromaticAberration>(true);
        ca.intensity.Override(0.25f);

        // 화이트밸런스 (실내 형광등 환경)
        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(-10f);
        wb.tint.Override(5f);

        volume.profile = profile;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[PP Setup] Done: LensDistortion=-0.45, ChromaticAberration=0.25, FilmGrain=0.35, WhiteBalance temp=-10");
    }

    [MenuItem("Tools/Robot Vacuum/Open TestBench Scene")]
    public static void OpenScene()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/RobotViewSegFormerUnityScene.unity",
            OpenSceneMode.Single);
        Debug.Log("[PP Setup] Opened RobotViewSegFormerUnityScene");
    }

    [MenuItem("Tools/Robot Vacuum/Remove Post Process Volume")]
    public static void Remove()
    {
        var camGo = GameObject.Find("ONNX_Test_RobotCamera");
        if (camGo != null)
        {
            var urd = camGo.GetComponent<UniversalAdditionalCameraData>();
            if (urd != null) { urd.renderPostProcessing = false; EditorUtility.SetDirty(camGo); }
        }

        var vol = GameObject.Find("ONNX_PostProcess_Volume");
        if (vol != null) GameObject.DestroyImmediate(vol);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[PP Setup] Removed post process volume");
    }
}
