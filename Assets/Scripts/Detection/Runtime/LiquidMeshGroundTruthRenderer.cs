using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class LiquidMeshGroundTruthRenderer : IDisposable
{
    const string LiquidTag = "Liquid";
    const string ShaderName = "Hidden/LiquidGroundTruthMask";

    Material maskMaterial;
    RenderTexture maskRenderTexture;
    Texture2D readbackTexture;
    readonly List<Renderer> rendererBuffer = new List<Renderer>(16);

    public Texture2D Render(Camera sourceCamera, int width, int height)
    {
        if (sourceCamera == null || width <= 0 || height <= 0)
            return null;

        EnsureResources(width, height);
        if (maskMaterial == null)
            return null;

        CollectLiquidRenderers();

        CommandBuffer cmd = new CommandBuffer { name = "LiquidGroundTruthMask" };
        try {
            cmd.SetRenderTarget(maskRenderTexture);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(
                sourceCamera.worldToCameraMatrix,
                GL.GetGPUProjectionMatrix(sourceCamera.projectionMatrix, true)
            );

            foreach (Renderer r in rendererBuffer) {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                int subCount = GetSubMeshCount(r);
                for (int sm = 0; sm < subCount; sm++)
                    cmd.DrawRenderer(r, maskMaterial, sm, 0);
            }

            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally {
            cmd.Dispose();
        }

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = maskRenderTexture;
        readbackTexture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        readbackTexture.Apply(false, false);
        RenderTexture.active = prev;

        FlipTextureY(readbackTexture, width, height);

        return readbackTexture;
    }

    void CollectLiquidRenderers()
    {
        rendererBuffer.Clear();
        try {
            GameObject[] liquidObjects = GameObject.FindGameObjectsWithTag(LiquidTag);
            foreach (GameObject go in liquidObjects) {
                if (go == null || !go.activeInHierarchy) continue;
                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(false);
                foreach (Renderer r in renderers) {
                    if (r != null && r.enabled)
                        rendererBuffer.Add(r);
                }
            }
        }
        catch (UnityException) { }
    }

    void EnsureResources(int width, int height)
    {
        if (maskMaterial == null) {
            Shader shader = Shader.Find(ShaderName);
            if (shader != null)
                maskMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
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

    static void FlipTextureY(Texture2D tex, int width, int height)
    {
        Color32[] pixels = tex.GetPixels32();
        for (int y = 0; y < height / 2; y++) {
            int rowA = y * width;
            int rowB = (height - 1 - y) * width;
            for (int x = 0; x < width; x++) {
                Color32 tmp = pixels[rowA + x];
                pixels[rowA + x] = pixels[rowB + x];
                pixels[rowB + x] = tmp;
            }
        }
        tex.SetPixels32(pixels);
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
        DestroyObject(maskMaterial);
        maskMaterial = null;
        DestroyObject(maskRenderTexture, releaseRT: true);
        maskRenderTexture = null;
        DestroyObject(readbackTexture);
        readbackTexture = null;
    }
}
