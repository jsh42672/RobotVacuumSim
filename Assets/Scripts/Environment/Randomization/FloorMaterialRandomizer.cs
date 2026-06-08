using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("RobotVacuumSim/Environment/Floor Material Randomizer")]
public class FloorMaterialRandomizer : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Renderer[] floorRenderers;
    [SerializeField] private bool autoFindDefaultFloorRenderers = true;
    [SerializeField] private string[] defaultFloorObjectNames = { "Plane", "Plane (1)" };

    [Header("Material Variants")]
    [SerializeField] private Material[] materialVariants = new Material[0];
    [SerializeField] private bool instantiateRuntimeMaterials = true;

    [Header("Color Variation")]
    [SerializeField] private Color warmTint = new Color(0.92f, 0.88f, 0.80f, 1f);
    [SerializeField] private Color coolTint = new Color(0.76f, 0.84f, 0.92f, 1f);
    [SerializeField, Range(0f, 1f)] private float tintStrength = 0.18f;
    [SerializeField] private Vector2 brightnessRange = new Vector2(0.82f, 1.12f);

    [Header("Reflectance Variation")]
    [SerializeField] private Vector2 smoothnessRange = new Vector2(0.25f, 0.62f);
    [SerializeField] private Vector2 specularRange = new Vector2(0.12f, 0.34f);
    [SerializeField] private Vector2 normalStrengthRange = new Vector2(0.65f, 1.25f);

    [Header("Texture Scale Variation")]
    [SerializeField] private Vector2 textureTilingRange = new Vector2(3.2f, 5.6f);
    [SerializeField] private bool randomizeTextureOffset = true;

    private readonly List<Material> runtimeMaterials = new List<Material>();
    private Material[] originalSharedMaterials;

    [ContextMenu("Randomize Floor Materials")]
    public void RandomizeFloorMaterials()
    {
        ResolveTargetsIfNeeded();

        if (floorRenderers == null || floorRenderers.Length == 0) {
            Debug.LogWarning($"{name}: FloorMaterialRandomizer has no floor renderers.");
            return;
        }

        CacheOriginalMaterialsIfNeeded();
        ClearRuntimeMaterials();

        Material selectedVariant = SelectMaterialVariant();
        float brightness = Random.Range(
            Mathf.Min(brightnessRange.x, brightnessRange.y),
            Mathf.Max(brightnessRange.x, brightnessRange.y)
        );
        float smoothness = Random.Range(
            Mathf.Min(smoothnessRange.x, smoothnessRange.y),
            Mathf.Max(smoothnessRange.x, smoothnessRange.y)
        );
        float specular = Random.Range(
            Mathf.Min(specularRange.x, specularRange.y),
            Mathf.Max(specularRange.x, specularRange.y)
        );
        float normalStrength = Random.Range(
            Mathf.Min(normalStrengthRange.x, normalStrengthRange.y),
            Mathf.Max(normalStrengthRange.x, normalStrengthRange.y)
        );
        float tiling = Random.Range(
            Mathf.Min(textureTilingRange.x, textureTilingRange.y),
            Mathf.Max(textureTilingRange.x, textureTilingRange.y)
        );
        Color tint = Color.Lerp(warmTint, coolTint, Random.value);

        for (int i = 0; i < floorRenderers.Length; i++) {
            Renderer floorRenderer = floorRenderers[i];
            if (floorRenderer == null) {
                continue;
            }

            Material sourceMaterial = selectedVariant != null
                ? selectedVariant
                : GetOriginalOrCurrentMaterial(floorRenderer, i);
            if (sourceMaterial == null) {
                continue;
            }

            Material appliedMaterial = instantiateRuntimeMaterials
                ? new Material(sourceMaterial)
                : sourceMaterial;

            if (instantiateRuntimeMaterials) {
                appliedMaterial.name = $"{sourceMaterial.name}_RuntimeFloor_{i + 1}";
                runtimeMaterials.Add(appliedMaterial);
            }

            ApplyMaterialVariation(appliedMaterial, tint, brightness, smoothness, specular, normalStrength, tiling);
            floorRenderer.sharedMaterial = appliedMaterial;
        }
    }

    private void OnDestroy()
    {
        RestoreOriginalMaterials();
        ClearRuntimeMaterials();
    }

    [ContextMenu("Restore Original Floor Materials")]
    public void RestoreOriginalMaterials()
    {
        if (floorRenderers == null || originalSharedMaterials == null) {
            return;
        }

        int count = Mathf.Min(floorRenderers.Length, originalSharedMaterials.Length);
        for (int i = 0; i < count; i++) {
            if (floorRenderers[i] != null && originalSharedMaterials[i] != null) {
                floorRenderers[i].sharedMaterial = originalSharedMaterials[i];
            }
        }
    }

    private void ResolveTargetsIfNeeded()
    {
        if (!autoFindDefaultFloorRenderers || floorRenderers != null && floorRenderers.Length > 0) {
            return;
        }

        List<Renderer> renderers = new List<Renderer>();
        for (int i = 0; i < defaultFloorObjectNames.Length; i++) {
            if (string.IsNullOrWhiteSpace(defaultFloorObjectNames[i])) {
                continue;
            }

            GameObject floorObject = SceneSearchUtils.Find(defaultFloorObjectNames[i]);
            if (floorObject != null && floorObject.TryGetComponent(out Renderer floorRenderer)) {
                renderers.Add(floorRenderer);
            }
        }

        floorRenderers = renderers.ToArray();
        originalSharedMaterials = null;
    }

    private void CacheOriginalMaterialsIfNeeded()
    {
        if (originalSharedMaterials != null && originalSharedMaterials.Length == floorRenderers.Length) {
            return;
        }

        originalSharedMaterials = new Material[floorRenderers.Length];
        for (int i = 0; i < floorRenderers.Length; i++) {
            originalSharedMaterials[i] = floorRenderers[i] != null ? floorRenderers[i].sharedMaterial : null;
        }
    }

    private Material SelectMaterialVariant()
    {
        if (materialVariants == null || materialVariants.Length == 0) {
            return null;
        }

        List<Material> validMaterials = new List<Material>();
        for (int i = 0; i < materialVariants.Length; i++) {
            if (materialVariants[i] != null) {
                validMaterials.Add(materialVariants[i]);
            }
        }

        return validMaterials.Count > 0
            ? validMaterials[Random.Range(0, validMaterials.Count)]
            : null;
    }

    private Material GetOriginalOrCurrentMaterial(Renderer floorRenderer, int index)
    {
        if (originalSharedMaterials != null && index >= 0 && index < originalSharedMaterials.Length && originalSharedMaterials[index] != null) {
            return originalSharedMaterials[index];
        }

        return floorRenderer != null ? floorRenderer.sharedMaterial : null;
    }

    private void ApplyMaterialVariation(
        Material material,
        Color tint,
        float brightness,
        float smoothness,
        float specular,
        float normalStrength,
        float tiling)
    {
        Color baseColor = Color.white;
        if (material.HasProperty("_BaseColor")) {
            baseColor = material.GetColor("_BaseColor");
        }
        else if (material.HasProperty("_Color")) {
            baseColor = material.GetColor("_Color");
        }

        Color nextColor = Color.Lerp(baseColor, tint, tintStrength) * brightness;
        nextColor.a = baseColor.a;
        SetColorIfPresent(material, "_BaseColor", nextColor);
        SetColorIfPresent(material, "_Color", nextColor);

        SetFloatIfPresent(material, "_Smoothness", smoothness);
        SetFloatIfPresent(material, "_Glossiness", smoothness);
        SetFloatIfPresent(material, "_BumpScale", normalStrength);
        SetColorIfPresent(material, "_SpecColor", new Color(specular, specular, specular, 1f));

        SetTextureScaleIfPresent(material, "_BaseMap", tiling);
        SetTextureScaleIfPresent(material, "_MainTex", tiling);
        SetTextureScaleIfPresent(material, "_EmissionMap", tiling);

        if (randomizeTextureOffset) {
            Vector2 offset = new Vector2(Random.value, Random.value);
            SetTextureOffsetIfPresent(material, "_BaseMap", offset);
            SetTextureOffsetIfPresent(material, "_MainTex", offset);
        }
    }

    private static void SetFloatIfPresent(Material material, string propertyName, float value)
    {
        if (material.HasProperty(propertyName)) {
            material.SetFloat(propertyName, value);
        }
    }

    private static void SetColorIfPresent(Material material, string propertyName, Color value)
    {
        if (material.HasProperty(propertyName)) {
            material.SetColor(propertyName, value);
        }
    }

    private static void SetTextureScaleIfPresent(Material material, string propertyName, float tiling)
    {
        if (material.HasProperty(propertyName)) {
            material.SetTextureScale(propertyName, Vector2.one * tiling);
        }
    }

    private static void SetTextureOffsetIfPresent(Material material, string propertyName, Vector2 offset)
    {
        if (material.HasProperty(propertyName)) {
            material.SetTextureOffset(propertyName, offset);
        }
    }

    private void ClearRuntimeMaterials()
    {
        for (int i = runtimeMaterials.Count - 1; i >= 0; i--) {
            Material material = runtimeMaterials[i];
            if (material == null) {
                runtimeMaterials.RemoveAt(i);
                continue;
            }

            if (Application.isPlaying) {
                Destroy(material);
            }
            else {
                DestroyImmediate(material);
            }

            runtimeMaterials.RemoveAt(i);
        }
    }
}
