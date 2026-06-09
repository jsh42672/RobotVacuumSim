using NUnit.Framework;

public sealed class MetaballCheapWaterShaderGUITests
{
    [Test]
    public void PhotoTuning_ContainsCommonCaptureControls()
    {
        CollectionAssert.AreEqual(
            new[] {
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
            },
            MetaballCheapWaterShaderGUI.PhotoTuningPropertyNames);
    }

    [Test]
    public void SortDisplayNamesForTests_OrdersNamesAlphabeticallyIgnoringCase()
    {
        string[] sorted = MetaballCheapWaterShaderGUI.SortDisplayNamesForTests(new[] {
            "Wet Darkening",
            "alpha max",
            "Body Alpha",
            "Contact Alpha"
        });

        CollectionAssert.AreEqual(
            new[] { "alpha max", "Body Alpha", "Contact Alpha", "Wet Darkening" },
            sorted);
    }
}
