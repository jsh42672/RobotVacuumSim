using NUnit.Framework;
using UnityEngine;

public sealed class PhotoLightingPresetRigTests
{
    GameObject rigObject;
    GameObject ceilingFill;
    GameObject sideLow;

    [TearDown]
    public void TearDown()
    {
        if (rigObject != null) Object.DestroyImmediate(rigObject);
        if (ceilingFill != null) Object.DestroyImmediate(ceilingFill);
        if (sideLow != null) Object.DestroyImmediate(sideLow);
    }

    [Test]
    public void ApplyPreset_SetsIntensityAndColor()
    {
        rigObject  = new GameObject("Rig");
        ceilingFill = new GameObject("CeilingFill_00");
        sideLow    = new GameObject("SideLow");

        var rig = rigObject.AddComponent<PhotoLightingPresetRig>();
        rig.ceilingFills = new[] { ceilingFill.AddComponent<Light>() };
        rig.sideLowSpot  = sideLow.AddComponent<Light>();

        rig.ApplyPreset(1, 2, 2); // SideLow / Bright / Cool

        Assert.AreEqual(10.0f, rig.ceilingFills[0].intensity, 0.01f);
        Assert.IsTrue(sideLow.activeSelf);
        Assert.AreEqual(4.0f, rig.sideLowSpot.intensity, 0.01f);
        Assert.AreEqual(1, rig.CurrentAngle);
        Assert.AreEqual(2, rig.CurrentBrightness);
        Assert.AreEqual(2, rig.CurrentColorTemp);
    }

    [Test]
    public void ApplyPreset_TopAngle_DisablesSideLow()
    {
        rigObject = new GameObject("Rig");
        sideLow   = new GameObject("SideLow");

        var rig = rigObject.AddComponent<PhotoLightingPresetRig>();
        rig.ceilingFills = new Light[0];
        rig.sideLowSpot  = sideLow.AddComponent<Light>();

        rig.ApplyPreset(0, 1, 1); // Top / Normal / Neutral

        Assert.IsFalse(sideLow.activeSelf);
    }

    [Test]
    public void GetPresetName_ReturnsExpectedFormat()
    {
        string name = PhotoLightingPresetRig.GetPresetName(1, 0, 2);
        Assert.AreEqual("Dark_Cool_SideLow", name);
    }
}
