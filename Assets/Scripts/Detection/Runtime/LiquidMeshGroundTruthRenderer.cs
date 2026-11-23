using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class LiquidMeshGroundTruthRenderer : IDisposable
{
    const string LiquidTag = "Liquid";
    const string ShaderName = "Hidden/LiquidGroundTruthMask";

    static readonly int GTMaskTexId  = Shader.PropertyToID("_GTMaskTex");
    static readonly int GTUseMaskId  = Shader.PropertyToID("_GTUseMask");
    static readonly int MaskTexId    = Shader.PropertyToID("_MaskTex");

    Material maskMaterial;
    RenderTexture maskRenderTexture;
    Texture2D readbackTexture;
    readonly List<Renderer> rendererBuffer    = new List<Renderer>(16);
    // 플랫 액체 렌더러: (Renderer, 마스크 텍스처) 쌍
    readonly List<(Renderer r, Texture mask)> flatRenderers = new List<(Renderer, Texture)>(8);
    bool warnedMissingShader;
    float lastRenderDebugLogTime = float.NegativeInfinity;
    bool isReadbackPending;
    bool readbackReady;

    // 가장 최근에 readback이 완료된 Unity 프레임 번호 (-1 = 아직 없음)
    public int LastReadbackFrame { get; private set; } = -1;

    public Texture2D Render(Camera sourceCamera, int width, int height, bool logEnabled = false)
    {
        if (sourceCamera == null || width <= 0 || height <= 0) {
            Debug.LogWarning($"[GTMask] Skip render: invalid input camera={(sourceCamera != null)} size={width}x{height}");
            return null;
        }

        EnsureResources(width, height);
        if (maskMaterial == null) {
            Debug.LogWarning($"[GTMask] Mask material unavailable. shader='{ShaderName}' editor={Application.isEditor} devBuild={Debug.isDebugBuild}");
            return null;
        }

        CollectLiquidRenderers();

        CommandBuffer cmd = new CommandBuffer { name = "LiquidGroundTruthMask" };
        try {
            cmd.SetRenderTarget(maskRenderTexture);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(
                sourceCamera.worldToCameraMatrix,
                GL.GetGPUProjectionMatrix(sourceCamera.projectionMatrix, true)
            );

            // ── Metaball 렌더러: 마스크 없이 흰색 전체 ──────────────────────────
            cmd.SetGlobalFloat(GTUseMaskId, 0f);
            foreach (Renderer r in rendererBuffer) {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                int subCount = GetSubMeshCount(r);
                for (int sm = 0; sm < subCount; sm++)
                    cmd.DrawRenderer(r, maskMaterial, sm, 0);
            }

            // ── FlatLiquid 렌더러: 마스크 텍스처로 클립 ─────────────────────────
            foreach ((Renderer r, Texture mask) in flatRenderers) {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                if (mask != null) {
                    cmd.SetGlobalTexture(GTMaskTexId, mask);
                    cmd.SetGlobalFloat(GTUseMaskId, 1f);
                } else {
                    cmd.SetGlobalFloat(GTUseMaskId, 0f);
                }
                int subCount = GetSubMeshCount(r);
                for (int sm = 0; sm < subCount; sm++)
                    cmd.DrawRenderer(r, maskMaterial, sm, 0);
            }
            cmd.SetGlobalFloat(GTUseMaskId, 0f);

            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally {
            cmd.Dispose();
        }

        // GPU 렌더는 같은 프레임에서 완료 — CPU readback만 비동기로 지연
        if (!isReadbackPending) {
            isReadbackPending = true;
            int capturedW = width;
            int capturedH = height;
            AsyncGPUReadback.Request(maskRenderTexture, 0, TextureFormat.RGBA32, request => {
                isReadbackPending = false;
                if (request.hasError) return;
                if (readbackTexture == null
                    || readbackTexture.width  != capturedW
                    || readbackTexture.height != capturedH) return;
                readbackTexture.LoadRawTextureData(request.GetData<Color32>());
                readbackTexture.Apply(false, false);
                FlipTextureY(readbackTexture, capturedW, capturedH);
                readbackReady = true;
                LastReadbackFrame = Time.frameCount;
            });
        }

        if (logEnabled) LogRenderSummary(width, height);

        // 이전 프레임의 readback 결과를 즉시 반환 (첫 프레임은 null)
        return readbackReady ? readbackTexture : null;
    }

    void CollectLiquidRenderers()
    {
        rendererBuffer.Clear();
        flatRenderers.Clear();
        try {
            GameObject[] liquidObjects = GameObject.FindGameObjectsWithTag(LiquidTag);
            foreach (GameObject go in liquidObjects) {
                if (go == null || !go.activeInHierarchy) continue;
                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(false);
                foreach (Renderer r in renderers) {
                    if (r == null || !r.enabled) continue;

                    // FlatLiquidController가 있으면 별도 목록에 마스크와 함께 보관
                    FlatLiquidController flatCtrl = r.GetComponentInParent<FlatLiquidController>();
                    if (flatCtrl != null) {
                        // RandomizeMask가 r.material로 인스턴스를 만들어 두었으므로
                        // sharedMaterial에서 현재 마스크를 읽는다.
                        Texture mask = r.sharedMaterial != null
                            ? r.sharedMaterial.GetTexture(MaskTexId)
                            : null;
                        flatRenderers.Add((r, mask));
                    } else {
                        rendererBuffer.Add(r);
                    }
                }
            }
        }
        catch (UnityException) { }
    }

    void EnsureResources(int width, int height)
    {
        if (maskMaterial == null) {
            Shader shader = Shader.Find(ShaderName);
            if (shader != null) {
                maskMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                warnedMissingShader = false;
                Debug.Log($"[GTMask] Shader ready: '{ShaderName}'");
            }
            else if (!warnedMissingShader) {
                warnedMissingShader = true;
                Debug.LogWarning($"[GTMask] Shader.Find failed: '{ShaderName}'. Build may have stripped the hidden shader.");
            }
        }

        if (maskRenderTexture == null || maskRenderTexture.width != width || maskRenderTexture.height != height) {
            DestroyObject(maskRenderTexture, releaseRT: true);
            maskRenderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) {
                name = "LiquidGroundTruthMaskRT",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            maskRenderTexture.Create();
        }

        if (readbackTexture == null || readbackTexture.width != width || readbackTexture.height != height) {
            DestroyObject(readbackTexture);
            readbackTexture = new Texture2D(width, height, TextureFormat.RGBA32, false, false) {
                name = "LiquidGroundTruthMaskReadback",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
        }
    }

    void LogRenderSummary(int width, int height)
    {
        float now = Time.realtimeSinceStartup;
        if (now - lastRenderDebugLogTime < 1f)
            return;

        lastRenderDebugLogTime = now;
        int paintedPixels = CountPaintedPixels(readbackTexture);
        Debug.Log($"[GTMask] Rendered size={width}x{height} metaball={rendererBuffer.Count} flat={flatRenderers.Count} paintedPixels={paintedPixels} shaderReady={(maskMaterial != null)}");
    }

    static int CountPaintedPixels(Texture2D tex)
    {
        if (tex == null)
            return 0;

        // readbackTexture는 항상 RGBA32 (EnsureResources 참조) → 힙 할당 없는 NativeArray 경로
        if (tex.format == TextureFormat.RGBA32) {
            var pixels = tex.GetRawTextureData<Color32>();
            int count = 0;
            for (int i = 0; i < pixels.Length; i++) {
                if (pixels[i].a > 0)
                    count++;
            }
            return count;
        }

        Color32[] pixelsFallback = tex.GetPixels32();
        int countFallback = 0;
        for (int i = 0; i < pixelsFallback.Length; i++) {
            if (pixelsFallback[i].a > 0)
                countFallback++;
        }
        return countFallback;
    }

    static void FlipTextureY(Texture2D tex, int width, int height)
    {
        // readbackTexture는 항상 RGBA32 → NativeArray 인플레이스 반전 (Color32[] 배열 할당 없음)
        if (tex.format == TextureFormat.RGBA32) {
            var pixels = tex.GetRawTextureData<Color32>();
            for (int y = 0; y < height / 2; y++) {
                int rowA = y * width;
                int rowB = (height - 1 - y) * width;
                for (int x = 0; x < width; x++) {
                    Color32 tmp = pixels[rowA + x];
                    pixels[rowA + x] = pixels[rowB + x];
                    pixels[rowB + x] = tmp;
                }
            }
            tex.Apply(false, false);
            return;
        }

        Color32[] pixelsFallback = tex.GetPixels32();
        for (int y = 0; y < height / 2; y++) {
            int rowA = y * width;
            int rowB = (height - 1 - y) * width;
            for (int x = 0; x < width; x++) {
                Color32 tmp = pixelsFallback[rowA + x];
                pixelsFallback[rowA + x] = pixelsFallback[rowB + x];
                pixelsFallback[rowB + x] = tmp;
            }
        }
        tex.SetPixels32(pixelsFallback);
        tex.Apply(false, false);
    }

    static int GetSubMeshCount(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer smr)
            return smr.sharedMesh != null ? Mathf.Max(1, smr.sharedMesh.subMeshCount) : 1;

        MeshFilter mf = renderer.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return 1;
        return Mathf.Max(1, mf.sharedMesh.subMeshCount);
    }

    static void DestroyObject(UnityEngine.Object obj, bool releaseRT = false)
    {
        if (obj == null) return;
        if (releaseRT && obj is RenderTexture rt) rt.Release();
        if (Application.isPlaying)
            UnityEngine.Object.Destroy(obj);
        else
            UnityEngine.Object.DestroyImmediate(obj);
    }

    public void Dispose()
    {
        isReadbackPending = false;
        readbackReady = false;
        DestroyObject(maskMaterial);
        maskMaterial = null;
        DestroyObject(maskRenderTexture, releaseRT: true);
        maskRenderTexture = null;
        DestroyObject(readbackTexture);
        readbackTexture = null;
    }
}
