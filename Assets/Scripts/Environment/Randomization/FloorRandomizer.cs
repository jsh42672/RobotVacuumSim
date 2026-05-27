using UnityEngine;

public class FloorRandomizer : MonoBehaviour
{
    [Header("Floor Target")]
    public Renderer floorRenderer;

    [Header("Materials")]
    public Material[] floorMaterials;
    public string[] floorDisplayNames = { "실내 타일", "라미네이트", "목재 플랭크", "기본 바닥" };
    [Tooltip("각 바닥 재질의 선택 가중치. 0이면 랜덤 선택에서 제외됩니다.")]
    public float[] floorSelectionWeights = { 1f, 1f, 1f, 0f };

    [Header("Smoothness Range")]
    public float smoothnessMin = 0.1f;
    public float smoothnessMax = 0.5f;

    private MaterialPropertyBlock _mpb;
    private int _lastAppliedIndex = -1;

    public int LastAppliedIndex => _lastAppliedIndex;
    public string CurrentFloorLabel => ResolveFloorLabel(_lastAppliedIndex);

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

        int index = PickWeightedIndex();
        if (index < 0) {
            index = Random.Range(0, floorMaterials.Length);
        }

        ApplyMaterialIndex(index);
    }

    int PickWeightedIndex()
    {
        if (floorSelectionWeights == null || floorSelectionWeights.Length == 0) {
            return -1;
        }

        float total = 0f;
        for (int i = 0; i < floorMaterials.Length && i < floorSelectionWeights.Length; i++) {
            if (floorSelectionWeights[i] > 0f) {
                total += floorSelectionWeights[i];
            }
        }

        if (total <= 0f) {
            return -1;
        }

        float pick = Random.Range(0f, total);
        float cumulative = 0f;
        for (int i = 0; i < floorMaterials.Length && i < floorSelectionWeights.Length; i++) {
            if (floorSelectionWeights[i] <= 0f) {
                continue;
            }

            cumulative += floorSelectionWeights[i];
            if (pick <= cumulative) {
                return i;
            }
        }

        return -1;
    }

    public void ApplyMaterialIndex(int index)
    {
        if (_mpb == null) {
            _mpb = new MaterialPropertyBlock();
        }

        if (floorRenderer == null || floorMaterials == null || floorMaterials.Length == 0) {
            Debug.LogWarning("[FloorRandomizer] floorRenderer or floorMaterials not assigned.");
            return;
        }

        int clampedIndex = Mathf.Clamp(index, 0, floorMaterials.Length - 1);
        Material selectedMaterial = floorMaterials[clampedIndex];
        if (selectedMaterial == null) {
            Debug.LogWarning($"[FloorRandomizer] floorMaterials[{clampedIndex}] is null.");
            return;
        }

        floorRenderer.sharedMaterial = selectedMaterial;
        _lastAppliedIndex = clampedIndex;

        floorRenderer.GetPropertyBlock(_mpb);
        _mpb.SetFloat("_Smoothness", Random.Range(smoothnessMin, smoothnessMax));
        floorRenderer.SetPropertyBlock(_mpb);

        Debug.Log($"[FloorRandomizer] Material={selectedMaterial.name} ({CurrentFloorLabel}), Smoothness set");
    }

    public string ResolveFloorLabel(int materialIndex)
    {
        if (materialIndex >= 0 && floorDisplayNames != null && materialIndex < floorDisplayNames.Length && !string.IsNullOrWhiteSpace(floorDisplayNames[materialIndex])) {
            return floorDisplayNames[materialIndex];
        }

        if (floorMaterials != null && materialIndex >= 0 && materialIndex < floorMaterials.Length && floorMaterials[materialIndex] != null) {
            return HumanizeMaterialName(floorMaterials[materialIndex].name);
        }

        return "바닥";
    }

    static string HumanizeMaterialName(string materialName)
    {
        if (string.IsNullOrWhiteSpace(materialName)) {
            return "바닥";
        }

        return materialName
            .Replace("MAT_Floor_", "")
            .Replace("Floor_Mat", "기본 바닥")
            .Replace("InteriorTiles", "실내 타일")
            .Replace("Laminate03", "라미네이트")
            .Replace("Plank04", "목재 플랭크");
    }

    [ContextMenu("Test Randomize")]
    public void TestRandomize() => Randomize();
}

