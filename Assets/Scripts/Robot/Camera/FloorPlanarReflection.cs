using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 로봇 카메라 전용 공유 바닥 Planar Reflection (모든 액체가 같은 텍스처 사용).
/// RobotDownCameraController.RenderNow() 가 로봇 카메라 렌더 직전 Begin(), 직후 End() 를 호출한다.
/// → 추론·평가 캡처(EvalSetCaptureRunner)·학습 데이터 캡처가 모두 같은 경로를 지나므로 외형이 같다.
/// 렌더 순간에만 전역 _FloorPlanarReflActive=1, 그 외(메인·탑뷰 카메라)는 0 → 셰이더는 반사 프로브 사용.
/// </summary>
[DisallowMultipleComponent]
public sealed class FloorPlanarReflection : MonoBehaviour
{
    public static readonly int ReflTexId    = Shader.PropertyToID("_FloorPlanarReflTex");
    public static readonly int ReflActiveId = Shader.PropertyToID("_FloorPlanarReflActive");

    [Tooltip("반사 텍스처 해상도 (Realtime 512, Offline 은 품질 프리셋에서 상향)")]
    public int resolution = 512;
    [Tooltip("바닥 평면 높이 (월드 y). 액체 평면(0.005) 바로 아래")]
    public float planeHeight = 0.0f;
    [Tooltip("오블리크 클립 평면 오프셋 (평면 아래 물체 잘라냄)")]
    public float clipPlaneOffset = 0.002f;
    [Tooltip("반사에서 제외할 태그 (액체 자신이 반사에 찍히지 않게)")]
    public string excludeTag = "Liquid";
    public bool reflectionEnabled = true;

    Camera reflCam;
    RenderTexture reflRT;
    Renderer[] hidden = new Renderer[0];

    public RenderTexture Texture => reflRT;
    public static int RenderCount { get; private set; }

    void OnDisable()
    {
        Shader.SetGlobalFloat(ReflActiveId, 0f);
    }

    void OnDestroy()
    {
        if (reflRT != null) { reflRT.Release(); Destroy(reflRT); }
        if (reflCam != null) Destroy(reflCam.gameObject);
    }

    void EnsureResources(Camera src)
    {
        int res = Mathf.Clamp(resolution, 64, 4096);
        if (reflRT == null || reflRT.width != res)
        {
            if (reflRT != null) { reflRT.Release(); Destroy(reflRT); }
            reflRT = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBHalf)
            {
                // 밉맵: 액체 셰이더가 거칠기만큼 흐린 반사를 읽음(_ReflectionBlur), 렌더 후 자동 생성
                name = "FloorPlanarReflRT", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = true, autoGenerateMips = true
            };
            reflRT.Create();
        }
        if (reflCam == null)
        {
            var go = new GameObject("FloorReflectionCamera") { hideFlags = HideFlags.HideAndDontSave };
            reflCam = go.AddComponent<Camera>();
            reflCam.enabled = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.antialiasing = AntialiasingMode.None;
        }
        reflCam.CopyFrom(src);
        reflCam.enabled = false;
        reflCam.targetTexture = reflRT;
        reflCam.clearFlags = CameraClearFlags.SolidColor;
        reflCam.backgroundColor = Color.black;
        reflCam.useOcclusionCulling = false;
    }

    /// <summary>로봇 카메라 렌더 직전 호출. 반사 RT 를 렌더하고 전역 텍스처/플래그 설정.</summary>
    public void Begin(Camera src)
    {
        if (!reflectionEnabled || src == null || !isActiveAndEnabled) { Shader.SetGlobalFloat(ReflActiveId, 0f); return; }
        EnsureResources(src);

        // 평면 대칭 뷰 행렬
        Vector3 n = Vector3.up;
        Vector3 p = new Vector3(0f, planeHeight, 0f);
        float d = -Vector3.Dot(n, p);
        Matrix4x4 R = ReflectionMatrix(new Vector4(n.x, n.y, n.z, d));
        reflCam.worldToCameraMatrix = src.worldToCameraMatrix * R;
        // 반사 카메라 위치(컬링·LOD 용)
        Vector3 camPos = src.transform.position;
        reflCam.transform.position = R.MultiplyPoint(camPos);

        // 오블리크 투영: 평면 아래(=반사된 세계에서 평면 위쪽 실제 물체만) 렌더
        Vector4 clip = CameraSpacePlane(reflCam.worldToCameraMatrix, p, n, clipPlaneOffset);
        reflCam.projectionMatrix = src.CalculateObliqueMatrix(clip);

        // 액체 숨김
        HideExcluded(true);
        bool prevInvert = GL.invertCulling;
        GL.invertCulling = !prevInvert;
        Shader.SetGlobalFloat(ReflActiveId, 0f);   // 반사 카메라 렌더 중에는 액체가 반사 사용 안 함
        reflCam.Render();
        GL.invertCulling = prevInvert;
        HideExcluded(false);

        Shader.SetGlobalTexture(ReflTexId, reflRT);
        Shader.SetGlobalFloat(ReflActiveId, 1f);
        RenderCount++;
    }

    /// <summary>로봇 카메라 렌더 직후 호출. 다른 카메라는 반사 프로브 사용.</summary>
    public void End()
    {
        Shader.SetGlobalFloat(ReflActiveId, 0f);
    }

    void HideExcluded(bool hide)
    {
        if (hide)
        {
            if (string.IsNullOrEmpty(excludeTag)) { hidden = new Renderer[0]; return; }
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var go in GameObject.FindGameObjectsWithTag(excludeTag))
                foreach (var r in go.GetComponentsInChildren<Renderer>(false))
                    if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; list.Add(r); }
            foreach (var hn in HardNegativeObject.Active)
                if (hn.HideInReflection)
                    foreach (var r in hn.GetComponentsInChildren<Renderer>(false))
                        if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; list.Add(r); }
            hidden = list.ToArray();
        }
        else
        {
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            hidden = new Renderer[0];
        }
    }

    static Matrix4x4 ReflectionMatrix(Vector4 plane)
    {
        var m = Matrix4x4.identity;
        m.m00 = 1f - 2f * plane[0] * plane[0]; m.m01 = -2f * plane[0] * plane[1]; m.m02 = -2f * plane[0] * plane[2]; m.m03 = -2f * plane[3] * plane[0];
        m.m10 = -2f * plane[1] * plane[0]; m.m11 = 1f - 2f * plane[1] * plane[1]; m.m12 = -2f * plane[1] * plane[2]; m.m13 = -2f * plane[3] * plane[1];
        m.m20 = -2f * plane[2] * plane[0]; m.m21 = -2f * plane[2] * plane[1]; m.m22 = 1f - 2f * plane[2] * plane[2]; m.m23 = -2f * plane[3] * plane[2];
        m.m30 = 0f; m.m31 = 0f; m.m32 = 0f; m.m33 = 1f;
        return m;
    }

    static Vector4 CameraSpacePlane(Matrix4x4 worldToCamera, Vector3 pos, Vector3 normal, float offset)
    {
        Vector3 offsetPos = pos + normal * offset;
        Vector3 cpos = worldToCamera.MultiplyPoint(offsetPos);
        Vector3 cnormal = worldToCamera.MultiplyVector(normal).normalized;
        return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
    }
}
