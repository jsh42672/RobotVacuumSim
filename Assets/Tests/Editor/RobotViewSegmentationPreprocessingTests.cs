using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class RobotViewSegmentationPreprocessingTests
{
    const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

    [Test]
    public void FullFrameSourceBottomMapsToModelBottom()
    {
        MethodInfo method = typeof(RobotViewSegmentationPostProcessor).GetMethod(
            "TryMapSourcePixelToOutput",
            StaticPrivate);
        object roiInfo = CreateRoiInfo(100, 100);
        object[] args = { 0, 0, 100, 100, 100, 100, false, roiInfo, false, 0, 0 };

        Assert.That(method, Is.Not.Null);
        Assert.That(method.Invoke(null, args), Is.True);
        Assert.That((int)args[9], Is.EqualTo(0));
        Assert.That((int)args[10], Is.EqualTo(99));
    }

    [Test]
    public void FullFrameModelTopMapsToSourceTop()
    {
        MethodInfo method = typeof(RobotViewSegmentationPostProcessor).GetMethod(
            "TryMapOutputPixelToSource",
            StaticPrivate);
        object roiInfo = CreateRoiInfo(100, 100);
        object[] args = { 0, 0, 100, 100, false, roiInfo, false, 0, 0 };

        Assert.That(method, Is.Not.Null);
        Assert.That(method.Invoke(null, args), Is.True);
        Assert.That((int)args[7], Is.EqualTo(0));
        Assert.That((int)args[8], Is.EqualTo(99));
    }

    [Test]
    public void ConfigAndShaderExposeExplicitLinearToSrgbConversion()
    {
        FieldInfo field = typeof(RobotViewSegmentationSentisConfig).GetField(
            "convertLinearToSrgb",
            BindingFlags.Public | BindingFlags.Instance);
        Shader shader = Shader.Find("Hidden/RobotViewOnnxInputPreprocess");

        Assert.That(field, Is.Not.Null);
        Assert.That(shader, Is.Not.Null);
        var material = new Material(shader);
        try {
            Assert.That(material.HasProperty("_ConvertLinearToSrgb"), Is.True);
        }
        finally {
            UnityEngine.Object.DestroyImmediate(material);
        }
    }

    [TestCase("Assets/ScriptableObjects/Inference/RobotViewSegFormerExistingConfig.asset")]
    [TestCase("Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset")]
    [TestCase("Assets/ScriptableObjects/Inference/RobotViewDeepLabV3Roi40TransferConfig.asset")]
    public void ProductionModelConfigEnablesExplicitLinearToSrgbConversion(string assetPath)
    {
        var config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(assetPath);

        Assert.That(config, Is.Not.Null, assetPath);
        Assert.That(config.convertLinearToSrgb, Is.True, assetPath);
        Assert.That(config.flipVerticalOutput, Is.False, assetPath);
    }

    [Test]
    public void NewSegFormerUsesValidatedProbabilityThreshold()
    {
        const string assetPath = "Assets/ScriptableObjects/Inference/RobotViewSegFormerUnitySceneConfig_RgbRelaxed.asset";
        var config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(assetPath);

        Assert.That(config, Is.Not.Null);
        Assert.That(config.probabilityThreshold, Is.EqualTo(0.70f).Within(0.0001f));
    }

    [Test]
    public void ExistingSegFormerUsesUnityCompatibleHalfPixelModel()
    {
        const string assetPath = "Assets/ScriptableObjects/Inference/RobotViewSegFormerExistingConfig.asset";
        var config = AssetDatabase.LoadAssetAtPath<RobotViewSegmentationSentisConfig>(assetPath);

        Assert.That(config, Is.Not.Null);
        Assert.That(config.modelAsset, Is.Not.Null);
        Assert.That(config.modelAsset.name, Is.EqualTo("segformer_b0_liquid_unity_half_pixel"));
    }

    static object CreateRoiInfo(int sourceWidth, int sourceHeight)
    {
        Type roiType = typeof(RobotViewSegmentationPostProcessor).GetNestedType(
            "RoiLetterboxInfo",
            BindingFlags.NonPublic);
        Assert.That(roiType, Is.Not.Null);

        object value = Activator.CreateInstance(roiType);
        roiType.GetField("sourceWidth", BindingFlags.Public | BindingFlags.Instance)?.SetValue(value, sourceWidth);
        roiType.GetField("sourceHeight", BindingFlags.Public | BindingFlags.Instance)?.SetValue(value, sourceHeight);
        return value;
    }
}
