using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Play 종료 때 런타임 조명 상태가 편집 모드로 새지 않게 되돌린다.
/// - ExitingPlayMode(씬이 아직 살아 있을 때): 캡처 조명 모델 원복, 노출 볼륨·반사 큐브맵 제거
/// - EnteredEditMode: Play 가 남긴 전역 셰이더 값과 DontSave 오브젝트 정리
/// </summary>
[InitializeOnLoad]
static class PlayModeLightingGuard
{
    static PlayModeLightingGuard()
    {
        EditorApplication.playModeStateChanged -= OnState;
        EditorApplication.playModeStateChanged += OnState;
    }

    static void OnState(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.ExitingPlayMode)
        {
            LiveLightingModel.Restore();
            CaptureLightingModel.Restore();
            CaptureLightingModel.ReleaseResources();
            CaptureExposure.Release();
            LiveExposureCalibrator.ResetAuto();
            LiveExposureCalibrator.ReleaseAuto();
        }
        else if (s == PlayModeStateChange.EnteredEditMode)
        {
            Shader.SetGlobalFloat("_SpecLightCount", 0f);
            Shader.SetGlobalFloat("_FloorPlanarReflActive", 0f);
            Shader.SetGlobalFloat("_GTUseMask", 0f);
            CleanLeftovers();
        }
    }

    /// <summary>이전 버전이 남긴 것까지 포함해, 씬에 속하지 않는 노출 볼륨·프로브 카메라 제거</summary>
    public static int CleanLeftovers()
    {
        int n = 0;
        foreach (var v in Resources.FindObjectsOfTypeAll<Volume>())
            if (!EditorUtility.IsPersistent(v) && v.name == CaptureExposure.VolumeName) { Object.DestroyImmediate(v.gameObject); n++; }
        foreach (var c in Resources.FindObjectsOfTypeAll<Camera>())
            if (!EditorUtility.IsPersistent(c) && c.name == CaptureLightingModel.ProbeCamName) { Object.DestroyImmediate(c.gameObject); n++; }
        if (n > 0) Debug.Log("[PlayModeLightingGuard] Play 잔여 오브젝트 " + n + "개 정리");
        return n;
    }
}
