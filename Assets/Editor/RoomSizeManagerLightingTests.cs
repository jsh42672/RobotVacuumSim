using NUnit.Framework;
using UnityEngine;

public sealed class RoomSizeManagerLightingTests
{
    GameObject managerObject;
    GameObject lightsRootObject;

    [TearDown]
    public void TearDown()
    {
        if (managerObject != null)
            Object.DestroyImmediate(managerObject);
        if (lightsRootObject != null)
            Object.DestroyImmediate(lightsRootObject);
    }

    [Test]
    public void ApplySize_RemovesExistingGeneratedCeilLightsBeforeCreatingNewGrid()
    {
        managerObject = new GameObject("RoomSizeManager_Test");
        var manager = managerObject.AddComponent<RoomSizeManager>();
        lightsRootObject = new GameObject("Lights");
        manager.lightsRoot = lightsRootObject.transform;

        CreateExistingCeilLight("CeilLight_0_0");
        CreateExistingCeilLight("CeilLight_0_1");

        manager.ApplySize(RoomSizeManager.RoomSize.Medium8x8);

        Light[] lights = lightsRootObject.GetComponentsInChildren<Light>(true);
        int generatedCount = 0;
        foreach (Light light in lights) {
            if (light != null && light.name.StartsWith("CeilLight_"))
                generatedCount++;
        }

        Assert.AreEqual(9, generatedCount);
    }

    void CreateExistingCeilLight(string name)
    {
        var lightObject = new GameObject(name);
        lightObject.transform.SetParent(lightsRootObject.transform, false);
        lightObject.AddComponent<Light>();
    }
}
