using UnityEngine;

/// <summary>
/// 플랫 액체 메시 컨트롤러 — 마스크 텍스처 랜덤화 및 XZ 스케일/회전 랜덤화.
/// </summary>
public class FlatLiquidController : MonoBehaviour
{
    public enum LiquidType { Water, Cola }

    [SerializeField] public LiquidType liquidType = LiquidType.Water;
    [SerializeField] public Texture2D[] maskTextures;

    static readonly int MaskTexId = Shader.PropertyToID("_MaskTex");

    Renderer cachedRenderer;

    void Awake()
    {
        cachedRenderer = GetComponentInChildren<Renderer>();
    }

    public void RandomizeMask(System.Random rng)
    {
        if (maskTextures == null || maskTextures.Length == 0) return;
        int idx = rng.Next(maskTextures.Length);
        if (cachedRenderer == null) cachedRenderer = GetComponentInChildren<Renderer>();
        if (cachedRenderer != null)
        {
            cachedRenderer.material.SetTexture(MaskTexId, maskTextures[idx]);
        }
    }

    public void RandomizeTransform(System.Random rng)
    {
        float rotY = (float)(rng.NextDouble() * 360.0);
        transform.localRotation = Quaternion.Euler(0f, rotY, 0f);

        float scaleBase = liquidType == LiquidType.Cola
            ? Mathf.Lerp(0.12f, 0.28f, (float)rng.NextDouble())
            : Mathf.Lerp(0.18f, 0.42f, (float)rng.NextDouble());

        float aspect = Mathf.Lerp(0.7f, 1.4f, (float)rng.NextDouble());
        transform.localScale = new Vector3(scaleBase * aspect, 1f, scaleBase / aspect);
    }
}
