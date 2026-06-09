using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public sealed class MetaballPlanarReflection : MonoBehaviour
{
    [Header("Source")]
    [SerializeField] private Camera sourceCamera;
    [SerializeField] private LayerMask reflectionMask = ~0;
    [SerializeField] private bool renderInEditMode = true;

    [Header("Reflection Surface")]
    [SerializeField, Range(64, 1024)] private int textureSize = 512;
    [SerializeField, Range(-0.05f, 0.08f)] private float planeHeightOffset = 0f;
    [SerializeField, Range(0.001f, 0.1f)] private float clipPlaneOffset = 0.012f;
    [SerializeField, Range(0f, 2f)] private float planarStrength = 0.82f;
    [SerializeField, Range(0f, 0.05f)] private float planarDistortion = 0.012f;

    private static readonly int PlanarReflectionTextureId = Shader.PropertyToID("_PlanarReflectionTexture");
    private static readonly int PlanarReflectionEnabledId = Shader.PropertyToID("_PlanarReflectionEnabled");
    private static readonly int PlanarReflectionStrengthId = Shader.PropertyToID("_PlanarReflectionStrength");
    private static readonly int PlanarReflectionDistortionId = Shader.PropertyToID("_PlanarReflectionDistortion");

    private Renderer targetRenderer;
    private Camera reflectionCamera;
    private RenderTexture reflectionTexture;
    private MaterialPropertyBlock propertyBlock;
    private bool renderingReflection;

    private void OnEnable()
    {
        targetRenderer = GetComponent<Renderer>();
        RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
        EnsureResources();
        ApplyShaderProperties();
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
        ClearShaderProperties();
        ReleaseResources();
    }

    private void OnValidate()
    {
        textureSize = Mathf.Clamp(textureSize, 64, 1024);
        clipPlaneOffset = Mathf.Clamp(clipPlaneOffset, 0.001f, 0.1f);
        planarStrength = Mathf.Clamp(planarStrength, 0f, 2f);
        planarDistortion = Mathf.Clamp(planarDistortion, 0f, 0.05f);

        if (!isActiveAndEnabled)
        {
            return;
        }

        targetRenderer = GetComponent<Renderer>();
        ApplyShaderProperties();
    }

    public void Configure(
        Camera reflectionSource,
        int resolution,
        float strength,
        float distortion,
        float heightOffset = 0f)
    {
        sourceCamera = reflectionSource;
        textureSize = Mathf.Clamp(resolution, 64, 1024);
        planarStrength = Mathf.Clamp(strength, 0f, 2f);
        planarDistortion = Mathf.Clamp(distortion, 0f, 0.05f);
        planeHeightOffset = Mathf.Clamp(heightOffset, -0.05f, 0.08f);
        EnsureResources();
        ApplyShaderProperties();
    }

    private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (!ShouldRenderForCamera(camera))
        {
            return;
        }

        RenderReflection(context, camera);
    }

    private bool ShouldRenderForCamera(Camera camera)
    {
        if (!isActiveAndEnabled || renderingReflection || camera == null || camera == reflectionCamera)
        {
            return false;
        }

        if (!Application.isPlaying && !renderInEditMode)
        {
            return false;
        }

        if (camera.cameraType == CameraType.Reflection || camera.cameraType == CameraType.Preview)
        {
            return false;
        }

        // Orthographic 카메라(탑뷰 등)는 평면 반사 계산 시 뷰 프러스텀 밖 좌표를 생성하므로 제외
        if (camera.orthographic)
        {
            return false;
        }

        if (sourceCamera != null)
        {
            if (camera == sourceCamera)
            {
                return true;
            }

            return !Application.isPlaying
                && renderInEditMode
                && camera.cameraType == CameraType.SceneView;
        }

        return camera.cameraType == CameraType.Game
            || (!Application.isPlaying
                && renderInEditMode
                && camera.cameraType == CameraType.SceneView);
    }

    private void RenderReflection(ScriptableRenderContext context, Camera source)
    {
        EnsureResources();
        if (reflectionCamera == null || reflectionTexture == null || targetRenderer == null)
        {
            return;
        }

        ConfigureReflectionCamera(source);

        float planeHeight = targetRenderer.bounds.max.y + planeHeightOffset;
        Vector3 planePosition = new(transform.position.x, planeHeight, transform.position.z);
        Vector3 planeNormal = Vector3.up;
        Vector4 reflectionPlane = new(
            planeNormal.x,
            planeNormal.y,
            planeNormal.z,
            -Vector3.Dot(planeNormal, planePosition) - clipPlaneOffset);
        Matrix4x4 reflectionMatrix = CalculateReflectionMatrix(reflectionPlane);

        reflectionCamera.worldToCameraMatrix = source.worldToCameraMatrix * reflectionMatrix;
        Vector4 clipPlane = CameraSpacePlane(
            reflectionCamera,
            planePosition,
            planeNormal,
            1f);
        reflectionCamera.projectionMatrix = source.CalculateObliqueMatrix(clipPlane);

        bool previouslyForcedOff = targetRenderer.forceRenderingOff;
        bool previousInvertCulling = GL.invertCulling;
        renderingReflection = true;
        targetRenderer.forceRenderingOff = true;
        try
        {
            GL.invertCulling = !previousInvertCulling;
#pragma warning disable CS0618
            UniversalRenderPipeline.RenderSingleCamera(context, reflectionCamera);
#pragma warning restore CS0618
        }
        finally
        {
            GL.invertCulling = previousInvertCulling;
            targetRenderer.forceRenderingOff = previouslyForcedOff;
            renderingReflection = false;
        }

        ApplyShaderProperties();
    }

    private void ConfigureReflectionCamera(Camera source)
    {
        reflectionCamera.CopyFrom(source);
        reflectionCamera.enabled = false;
        reflectionCamera.cameraType = CameraType.Reflection;
        reflectionCamera.targetTexture = reflectionTexture;
        reflectionCamera.farClipPlane = Mathf.Min(source.farClipPlane, 500f);
        reflectionCamera.depth = source.depth - 1f;
        reflectionCamera.cullingMask = reflectionMask;
        reflectionCamera.useOcclusionCulling = false;
        reflectionCamera.allowMSAA = false;

        UniversalAdditionalCameraData cameraData = reflectionCamera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = false;
        cameraData.renderShadows = true;
    }

    private void EnsureResources()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }

        if (reflectionCamera == null)
        {
            GameObject cameraObject = new($"Planar Reflection Camera ({name})");
            cameraObject.hideFlags = HideFlags.HideAndDontSave;
            reflectionCamera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<UniversalAdditionalCameraData>();
            reflectionCamera.enabled = false;
        }

        if (reflectionTexture != null
            && reflectionTexture.width == textureSize
            && reflectionTexture.height == textureSize)
        {
            return;
        }

        ReleaseTexture();
        reflectionTexture = new RenderTexture(textureSize, textureSize, 24, RenderTextureFormat.ARGBHalf)
        {
            name = $"{name} Planar Reflection {textureSize}",
            hideFlags = HideFlags.HideAndDontSave,
            antiAliasing = 1,
            useMipMap = false,
            autoGenerateMips = false
        };
        reflectionTexture.Create();
    }

    private void ApplyShaderProperties()
    {
        if (targetRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        if (reflectionTexture != null)
        {
            propertyBlock.SetTexture(PlanarReflectionTextureId, reflectionTexture);
        }
        propertyBlock.SetFloat(PlanarReflectionEnabledId, reflectionTexture != null ? 1f : 0f);
        propertyBlock.SetFloat(PlanarReflectionStrengthId, planarStrength);
        propertyBlock.SetFloat(PlanarReflectionDistortionId, planarDistortion);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void ClearShaderProperties()
    {
        if (targetRenderer == null)
        {
            return;
        }

        propertyBlock ??= new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetFloat(PlanarReflectionEnabledId, 0f);
        targetRenderer.SetPropertyBlock(propertyBlock);
    }

    private void ReleaseResources()
    {
        ReleaseTexture();
        if (reflectionCamera == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(reflectionCamera.gameObject);
        }
        else
        {
            DestroyImmediate(reflectionCamera.gameObject);
        }

        reflectionCamera = null;
    }

    private void ReleaseTexture()
    {
        if (reflectionTexture == null)
        {
            return;
        }

        reflectionTexture.Release();
        if (Application.isPlaying)
        {
            Destroy(reflectionTexture);
        }
        else
        {
            DestroyImmediate(reflectionTexture);
        }

        reflectionTexture = null;
    }

    private static Vector4 CameraSpacePlane(
        Camera camera,
        Vector3 position,
        Vector3 normal,
        float sideSign)
    {
        Vector3 offsetPosition = position + normal * 0.01f;
        Matrix4x4 matrix = camera.worldToCameraMatrix;
        Vector3 cameraPosition = matrix.MultiplyPoint(offsetPosition);
        Vector3 cameraNormal = matrix.MultiplyVector(normal).normalized * sideSign;
        return new Vector4(
            cameraNormal.x,
            cameraNormal.y,
            cameraNormal.z,
            -Vector3.Dot(cameraPosition, cameraNormal));
    }

    private static Matrix4x4 CalculateReflectionMatrix(Vector4 plane)
    {
        Matrix4x4 matrix = Matrix4x4.identity;
        matrix.m00 = 1f - 2f * plane[0] * plane[0];
        matrix.m01 = -2f * plane[0] * plane[1];
        matrix.m02 = -2f * plane[0] * plane[2];
        matrix.m03 = -2f * plane[3] * plane[0];
        matrix.m10 = -2f * plane[1] * plane[0];
        matrix.m11 = 1f - 2f * plane[1] * plane[1];
        matrix.m12 = -2f * plane[1] * plane[2];
        matrix.m13 = -2f * plane[3] * plane[1];
        matrix.m20 = -2f * plane[2] * plane[0];
        matrix.m21 = -2f * plane[2] * plane[1];
        matrix.m22 = 1f - 2f * plane[2] * plane[2];
        matrix.m23 = -2f * plane[3] * plane[2];
        return matrix;
    }
}
