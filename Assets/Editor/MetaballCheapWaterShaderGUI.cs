using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class MetaballCheapWaterShaderGUI : ShaderGUI
{
    internal static readonly string[] PhotoTuningPropertyNames = {
        "_BodyAlpha",
        "_FresnelMax",
        "_WaterDarkening",
        "_ContactAlpha",
        "_ContactDarkening",
        "_SilhouetteStrength",
        "_VisibilityBoost",
        "_BackgroundContrast",
        "_EdgeAlphaBoost",
        "_SpecularStrength",
        "_ReflectionStr"
    };

    static readonly string[] ReflectionPropertyNames = {
        "_RefractionStr",
        "_RefractionLensStrength",
        "_ReflectionColorSaturation",
        "_ReflectionBodySuppression",
        "_ReflectionHighlightIsolation",
        "_LowLightReflectionFloor",
        "_ReflectedHighlightThreshold",
        "_ReflectedHighlightSoftness",
        "_GlintStrength",
        "_GlintScale",
        "_GlintSharpness",
        "_GlintCoverage",
        "_GlintEdgeBias",
        "_GlintWhiteFloor",
        "_PlanarReflectionTexture",
        "_PlanarReflectionEnabled",
        "_PlanarReflectionStrength",
        "_PlanarReflectionDistortion"
    };

    static readonly string[] SurfacePropertyNames = {
        "_WaterColor",
        "_TintStrength",
        "_BodyColorOverlay",
        "_Smoothness",
        "_FresnelPower",
        "_FresnelMin",
        "_NormalSmoothing",
        "_NormalNoiseStr",
        "_NormalNoiseScale",
        "_MicroRippleStr",
        "_MicroRippleScale"
    };

    static readonly string[] VisibilityPropertyNames = {
        "_LowLightBodyAlpha",
        "_LowLightEdgeVisibility",
        "_LowLightEdgeWhiteFloor",
        "_DirectionalRimStrength",
        "_DirectionalAlphaVariation",
        "_EdgeShadowStrength",
        "_LightVisibilityThreshold",
        "_LightVisibilitySoftness",
        "_DarkAlphaScale",
        "_AlphaCompensation",
        "_BrightSceneDarkening",
        "_DepthFadeDistance",
        "_ShallowBodyTint",
        "_BodyTintStrength",
        "_AbsorptionDistance",
        "_AbsorptionStrength",
        "_ShallowBodyPresence",
        "_ShallowWetDarkening",
        "_MeniscusAlpha",
        "_MeniscusHighlight"
    };

    static bool showPhotoTuning = true;
    static bool showSurface;
    static bool showReflection;
    static bool showVisibility;
    static bool showAllAlphabetical;

    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        if (materialEditor == null || properties == null) {
            return;
        }

        HashSet<string> drawn = new HashSet<string>();

        EditorGUILayout.HelpBox(
            "Photo Tuning contains the values most useful for making liquid visible in captures. Advanced sections keep the rest grouped and searchable.",
            MessageType.Info);

        showPhotoTuning = DrawSection(materialEditor, properties, "Photo Tuning", PhotoTuningPropertyNames, drawn, showPhotoTuning);
        showSurface = DrawSection(materialEditor, properties, "Surface / Base", SurfacePropertyNames, drawn, showSurface);
        showReflection = DrawSection(materialEditor, properties, "Reflection / Highlight", ReflectionPropertyNames, drawn, showReflection);
        showVisibility = DrawSection(materialEditor, properties, "Visibility / Edge / Body", VisibilityPropertyNames, drawn, showVisibility);
        showAllAlphabetical = DrawAlphabeticalSection(materialEditor, properties, drawn, showAllAlphabetical);

        EditorGUILayout.Space();
        materialEditor.RenderQueueField();
        materialEditor.EnableInstancingField();
        materialEditor.DoubleSidedGIField();
    }

    static bool DrawSection(
        MaterialEditor materialEditor,
        MaterialProperty[] properties,
        string label,
        string[] propertyNames,
        HashSet<string> drawn,
        bool expanded)
    {
        expanded = EditorGUILayout.BeginFoldoutHeaderGroup(expanded, label);
        if (expanded) {
            EditorGUI.indentLevel++;
            for (int i = 0; i < propertyNames.Length; i++) {
                MaterialProperty property = FindVisibleProperty(properties, propertyNames[i]);
                if (property == null) {
                    continue;
                }

                materialEditor.ShaderProperty(property, property.displayName);
                drawn.Add(property.name);
            }
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
        return expanded;
    }

    static bool DrawAlphabeticalSection(
        MaterialEditor materialEditor,
        MaterialProperty[] properties,
        HashSet<string> drawn,
        bool expanded)
    {
        expanded = EditorGUILayout.BeginFoldoutHeaderGroup(expanded, "All Other Properties (A-Z)");
        if (expanded) {
            EditorGUI.indentLevel++;
            MaterialProperty[] ordered = GetAlphabeticalProperties(properties, drawn);
            for (int i = 0; i < ordered.Length; i++) {
                MaterialProperty property = ordered[i];
                materialEditor.ShaderProperty(property, property.displayName);
                drawn.Add(property.name);
            }
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
        return expanded;
    }

    static MaterialProperty FindVisibleProperty(MaterialProperty[] properties, string propertyName)
    {
        for (int i = 0; i < properties.Length; i++) {
            MaterialProperty property = properties[i];
            if (property != null && property.name == propertyName && IsVisible(property)) {
                return property;
            }
        }

        return null;
    }

    static MaterialProperty[] GetAlphabeticalProperties(MaterialProperty[] properties, HashSet<string> excludedNames)
    {
        List<MaterialProperty> visible = new List<MaterialProperty>();
        for (int i = 0; i < properties.Length; i++) {
            MaterialProperty property = properties[i];
            if (property == null || !IsVisible(property) || excludedNames.Contains(property.name)) {
                continue;
            }

            visible.Add(property);
        }

        visible.Sort(CompareByDisplayName);
        return visible.ToArray();
    }

    internal static string[] SortDisplayNamesForTests(IEnumerable<string> displayNames)
    {
        List<string> sorted = new List<string>(displayNames);
        sorted.Sort((left, right) => string.Compare(left, right, StringComparison.OrdinalIgnoreCase));
        return sorted.ToArray();
    }

    static int CompareByDisplayName(MaterialProperty left, MaterialProperty right)
    {
        return string.Compare(left.displayName, right.displayName, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsVisible(MaterialProperty property)
    {
        return (property.propertyFlags & ShaderPropertyFlags.HideInInspector) == 0;
    }
}
