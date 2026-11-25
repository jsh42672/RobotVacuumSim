using UnityEngine;

/// <summary>마스크 표시 방식. GroundWarp = 바닥 평면 호모그래피로 현재 화면에 맞춤(영상은 실시간), Synced = 추론에 쓴 그림과 함께 표시, Raw = 보정 없음</summary>
public enum MaskDisplayMode { GroundWarp, Synced, Raw }

/// <summary>추론 프레임 마스크를 현재 로봇 카메라 자세에 맞춰 옮기는 머티리얼 설정</summary>
public static class MaskGroundWarp
{
    public const string ShaderName = "Hidden/MaskGroundWarp", BinaryShaderName = "Hidden/MaskGroundWarpBinary";
    static readonly int CurInv = Shader.PropertyToID("_CurInvViewProj"), CapVP = Shader.PropertyToID("_CapViewProj"),
        CamPos = Shader.PropertyToID("_CurCamPos"), PlaneY = Shader.PropertyToID("_PlaneY"), WarpOn = Shader.PropertyToID("_WarpOn");

    public static Material CreateMaterial(bool binary = false)
    {
        Shader s = Shader.Find(binary ? BinaryShaderName : ShaderName);
        return s != null ? new Material(s) { hideFlags = HideFlags.HideAndDontSave } : null;
    }

    public static Matrix4x4 ViewProj(Camera cam) => cam.projectionMatrix * cam.worldToCameraMatrix;

    /// <param name="captureViewProj">추론 프레임의 projection*view (detector.LatestResultViewProj)</param>
    public static void Apply(Material m, Camera current, Matrix4x4 captureViewProj, float planeY, bool warp)
    {
        if (m == null) return;
        m.SetFloat(WarpOn, warp && current != null ? 1f : 0f);
        if (current == null) return;
        m.SetMatrix(CurInv, ViewProj(current).inverse);
        m.SetMatrix(CapVP, captureViewProj);
        m.SetVector(CamPos, current.transform.position);
        m.SetFloat(PlaneY, planeY);
    }
}
