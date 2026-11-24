using UnityEngine;

/// <summary>
/// 물 룩뎁 전용 씬(LiquidLookdev) 구성요소.
/// - 키 1~4: 바닥 재질 전환 (Play 중)
/// - 웅덩이 마스크는 MaterialPropertyBlock 으로 지정 (머티리얼 에셋은 실제 물 머티리얼 그대로 사용)
/// - CaptureSrgb(): 로봇 카메라와 같은 방식(512 선형 RT + 공유 바닥 Planar Reflection)으로 렌더해 sRGB 텍스처 반환
/// </summary>
[ExecuteAlways]
public sealed class LiquidLookdevRig : MonoBehaviour
{
    public Camera captureCamera;
    public FloorPlanarReflection planarReflection;
    public Renderer floorRenderer;
    public Material[] floorMaterials = new Material[4];
    public string[] floorKeys = { "plank", "tile", "marble", "wood" };
    public int floorIndex = 0;
    public Renderer puddleRenderer;
    public Texture2D puddleMask;
    public int resolution = 512;
    /// <summary>실시간 조명 모드(l1~): 물이 URP 실시간 조명으로 스펙큘러·가장자리 효과를 받음(전용 배열 비움)</summary>
    [System.NonSerialized] public bool allRealtimeLightsForSpec;

    static readonly int MaskTexId = Shader.PropertyToID("_MaskTex");
    static readonly int AddLightSpecId = Shader.PropertyToID("_AddLightSpec");
    MaterialPropertyBlock mpb;

    void OnEnable() { ApplyFloor(floorIndex); ApplyMask(); }
    void OnValidate() { ApplyFloor(floorIndex); ApplyMask(); }

    void Update()
    {
        if (!Application.isPlaying) return;
        for (int i = 0; i < 4; i++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) ApplyFloor(i);
    }

    public void ApplyFloor(int index)
    {
        if (floorRenderer == null || floorMaterials == null || index < 0 || index >= floorMaterials.Length || floorMaterials[index] == null) return;
        floorIndex = index;
        floorRenderer.sharedMaterial = floorMaterials[index];
    }

    public void ApplyMask()
    {
        if (puddleRenderer == null || puddleMask == null) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        puddleRenderer.GetPropertyBlock(mpb);
        mpb.SetTexture(MaskTexId, puddleMask);
        puddleRenderer.SetPropertyBlock(mpb);
    }

    /// <summary>로봇 카메라와 같은 렌더 경로로 1장 캡처 → sRGB 인코딩된 Texture2D (top-origin 은 EncodeToPNG 기준)</summary>
    /// <param name="mainPath">true: MainScene 과 같은 반짝임 경로 — 액체는 실시간 조명 스펙큘러를 끄고(_AddLightSpec 0)
    /// 천장 조명 위치를 전용 스펙큘러 배열(_SpecLightPos/_SpecLightCount)로 받음. 바닥·가구 조명은 그대로.</param>
    public Texture2D CaptureSrgb(bool mainPath = false)
    {
        ApplyMask();
        if (mpb == null) mpb = new MaterialPropertyBlock();
        puddleRenderer.GetPropertyBlock(mpb);
        mpb.SetFloat(AddLightSpecId, mainPath ? 0f : 1f);
        puddleRenderer.SetPropertyBlock(mpb);
        int specCount = 0;
        if (mainPath)
        {
            var arr = new Vector4[16];
            foreach (var l in FindObjectsByType<Light>())
                if (specCount < 16 && l.name.StartsWith("CeilLight_"))
                    arr[specCount++] = new Vector4(l.transform.position.x, l.transform.position.y, l.transform.position.z, l.intensity);
            Shader.SetGlobalVectorArray("_SpecLightPos", arr);
        }
        var rt = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 8 };
        rt.Create();
        var prev = captureCamera.targetTexture;
        captureCamera.targetTexture = rt;
        Shader.SetGlobalFloat("_SpecLightCount", specCount);   // 기본: 실시간 천장 조명이 스펙큘러를 줌
        if (planarReflection != null) planarReflection.Begin(captureCamera);
        try { captureCamera.Render(); }
        finally { if (planarReflection != null) planarReflection.End(); }
        captureCamera.targetTexture = prev;

        var tex = new Texture2D(resolution, resolution, TextureFormat.RGB24, false, true);
        var active = RenderTexture.active;
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = active;
        rt.Release();
        DestroyImmediate(rt);
        if (mainPath)
        {
            Shader.SetGlobalFloat("_SpecLightCount", 0f);
            puddleRenderer.GetPropertyBlock(mpb); mpb.SetFloat(AddLightSpecId, 1f); puddleRenderer.SetPropertyBlock(mpb);
        }

        // 선형 값 → sRGB (평가 세트 저장·디텍터 입력과 같은 변환)
        var data = tex.GetRawTextureData<byte>();
        var lut = new byte[256];
        for (int i = 0; i < 256; i++) lut[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / 255f) * 255f), 0, 255);
        for (int i = 0; i < data.Length; i++) data[i] = lut[data[i]];
        tex.Apply(false, false);
        return tex;
    }

    /// <summary>환경 품질 실험용: 임의 해상도, 16bit float RT 로 렌더 → 선형 Color[] (행 0 = 아래). 반짝임은 항상 MainScene 경로.</summary>
    public Color[] CaptureLinear(int res, int reflRes)
    {
        ApplyMask();
        if (mpb == null) mpb = new MaterialPropertyBlock();
        puddleRenderer.GetPropertyBlock(mpb);
        // l2: 실시간 조명 모드에서는 물이 URP 실시간 조명을 직접 사용(스팟 원뿔·감쇠 포함, 정규화 스펙큘러) → 전용 배열은 비움
        mpb.SetFloat(AddLightSpecId, allRealtimeLightsForSpec ? 1f : 0f);
        puddleRenderer.SetPropertyBlock(mpb);
        var arr = new Vector4[16];
        var cols = new Vector4[16];
        int specCount = 0;
        if (allRealtimeLightsForSpec) { }
        else
        {
            foreach (var l in FindObjectsByType<Light>())
                if (specCount < 16 && l.name.StartsWith("CeilLight_"))
                    arr[specCount++] = new Vector4(l.transform.position.x, l.transform.position.y, l.transform.position.z, l.intensity);
        }
        Shader.SetGlobalVectorArray("_SpecLightPos", arr);
        Shader.SetGlobalVectorArray("_SpecLightCol", cols);
        Shader.SetGlobalFloat("_SpecLightCount", specCount);

        int prevRefl = planarReflection != null ? planarReflection.resolution : 0;
        if (planarReflection != null) planarReflection.resolution = reflRes;
        var rt = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 8 };
        rt.Create();
        var prev = captureCamera.targetTexture;
        captureCamera.targetTexture = rt;
        if (planarReflection != null) planarReflection.Begin(captureCamera);
        try { captureCamera.Render(); }
        finally { if (planarReflection != null) planarReflection.End(); }
        captureCamera.targetTexture = prev;
        if (planarReflection != null) planarReflection.resolution = prevRefl;

        var tex = new Texture2D(res, res, TextureFormat.RGBAHalf, false, true);
        var active = RenderTexture.active;
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = active;
        rt.Release();
        DestroyImmediate(rt);
        var px = tex.GetPixels();
        DestroyImmediate(tex);

        Shader.SetGlobalFloat("_SpecLightCount", 0f);
        puddleRenderer.GetPropertyBlock(mpb); mpb.SetFloat(AddLightSpecId, 1f); puddleRenderer.SetPropertyBlock(mpb);
        return px;
    }
}
