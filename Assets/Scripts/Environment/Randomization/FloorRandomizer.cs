using UnityEngine;

public class FloorRandomizer : MonoBehaviour
{
    [Header("Floor Target")]
    public Renderer floorRenderer;

    [Header("Materials")]
    public Material[] floorMaterials;

    [Header("Smoothness Range")]
    public float smoothnessMin = 0.1f;
    public float smoothnessMax = 0.5f;

    private MaterialPropertyBlock _mpb;

    void Awake()
    {
        _mpb = new MaterialPropertyBlock();
    }

    public void Randomize()
    {
        if (_mpb == null) {
            _mpb = new MaterialPropertyBlock();
        }

        if (floorRenderer == null || floorMaterials == null || floorMaterials.Length == 0) {
            Debug.LogWarning("[FloorRandomizer] floorRenderer or floorMaterials not assigned.");
            return;
        }

        int idx = Random.Range(0, floorMaterials.Length);
        floorRenderer.sharedMaterial = floorMaterials[idx];

        floorRenderer.GetPropertyBlock(_mpb);
        _mpb.SetFloat("_Smoothness", Random.Range(smoothnessMin, smoothnessMax));
        floorRenderer.SetPropertyBlock(_mpb);

        Debug.Log($"[FloorRandomizer] Material={floorMaterials[idx].name}, Smoothness set");
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();
}

