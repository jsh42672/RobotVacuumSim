using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class LightingManagerAreaLightTests
{
    GameObject managerObject;
    GameObject areaLightObject;
    GameObject directionalLightObject;
    GameObject realtimeKeyObject;
    GameObject realtimeFillObject;
    LightingProfile profile;
    AmbientMode previousAmbientMode;
    Color previousAmbientLight;
    float previousAmbientIntensity;
    float previousReflectionIntensity;

    [SetUp]
    public void SetUp()
    {
        previousAmbientMode = RenderSettings.ambientMode;
        previousAmbientLight = RenderSettings.ambientLight;
        previousAmbientIntensity = RenderSettings.ambientIntensity;
        previousReflectionIntensity = RenderSettings.reflectionIntensity;
    }

    [TearDown]
    public void TearDown()
    {
        RenderSettings.ambientMode = previousAmbientMode;
        RenderSettings.ambientLight = previousAmbientLight;
        RenderSettings.ambientIntensity = previousAmbientIntensity;
        RenderSettings.reflectionIntensity = previousReflectionIntensity;
        DynamicGI.UpdateEnvironment();

        if (profile != null) {
            Object.DestroyImmediate(profile);
        }

        if (managerObject != null) {
            Object.DestroyImmediate(managerObject);
        }

        if (areaLightObject != null) {
            Object.DestroyImmediate(areaLightObject);
        }

        if (directionalLightObject != null) {
            Object.DestroyImmediate(directionalLightObject);
        }

        if (realtimeKeyObject != null) {
            Object.DestroyImmediate(realtimeKeyObject);
        }

        if (realtimeFillObject != null) {
            Object.DestroyImmediate(realtimeFillObject);
        }
    }

    [Test]
    public void RandomizeLighting_UsesConfiguredAreaLightWithoutReenablingDirectionalLight()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out Light areaLight, out Light directionalLight);

        manager.RandomizeLighting();

        Assert.AreSame(areaLight, manager.primaryLight);
        Assert.AreEqual(LightType.Rectangle, areaLight.type);
        Assert.IsTrue(areaLight.enabled);
        Assert.IsFalse(directionalLight.gameObject.activeSelf);
        Assert.IsFalse(directionalLight.enabled);
    }

    [Test]
    public void ApplyManualBrightness_TargetsAreaLightWhenDirectionalLightReferenceExists()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out Light areaLight, out Light directionalLight);
        manager.directionalLight = directionalLight;

        manager.ApplyManualBrightness(2.25f, 0.6f, 0.4f, Color.gray, false);

        Assert.AreEqual(2.25f, areaLight.intensity, 0.001f);
        Assert.AreEqual(0.1f, directionalLight.intensity, 0.001f);
        Assert.IsFalse(directionalLight.enabled);
    }

    [Test]
    public void ApplyManualBrightness_ScalesNamedRealtimeSpotsFromTheirInitialRatio()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out _, out _);
        CreateRealtimeSpots(out Light keyLight, out Light fillLight);

        manager.ApplyManualBrightness(2f, 0.6f, 0.4f, Color.gray, false);

        Assert.AreEqual(2f, keyLight.intensity, 0.001f);
        Assert.AreEqual(1f, fillLight.intensity, 0.001f);
        Assert.IsTrue(keyLight.enabled);
        Assert.IsTrue(fillLight.enabled);
    }

    [Test]
    public void ApplyManualBrightness_CapsRealtimeSpotIntensityWhenPrimaryAreaLightIsVeryBright()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out _, out _);
        CreateRealtimeSpots(out Light keyLight, out Light fillLight);

        manager.ApplyManualBrightness(56f, 0.6f, 0.4f, Color.gray, false);

        Assert.AreEqual(2f, keyLight.intensity, 0.001f);
        Assert.AreEqual(1f, fillLight.intensity, 0.001f);
    }

    [Test]
    public void ApplyFixedColorTemperature_AppliesTemperatureToNamedRealtimeSpots()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out _, out _);
        CreateRealtimeSpots(out Light keyLight, out Light fillLight);

        manager.ApplyFixedColorTemperature(4200f);

        Assert.IsTrue(keyLight.useColorTemperature);
        Assert.IsTrue(fillLight.useColorTemperature);
        Assert.AreEqual(4200f, keyLight.colorTemperature, 0.001f);
        Assert.AreEqual(4200f, fillLight.colorTemperature, 0.001f);
    }

    [Test]
    public void ApplyCurrentTemperatureMode_TintsAmbientLightWithTemperature()
    {
        LightingManager manager = CreateManagerWithAreaAndDisabledDirectional(out _, out _);
        profile.ambientLightColor = new Color(0.8f, 0.7f, 0.6f, 1f);
        manager.temperatureMode = LightingTemperatureMode.Warm;
        manager.warmTemperatureRange = new Vector2(3000f, 3000f);

        manager.ApplyCurrentTemperatureMode(false);

        Assert.AreEqual(AmbientMode.Flat, RenderSettings.ambientMode);
        Assert.AreEqual(0.8f, RenderSettings.ambientLight.r, 0.001f);
        Assert.AreEqual(0.602f, RenderSettings.ambientLight.g, 0.001f);
        Assert.AreEqual(0.408f, RenderSettings.ambientLight.b, 0.001f);
    }

    LightingManager CreateManagerWithAreaAndDisabledDirectional(out Light areaLight, out Light directionalLight)
    {
        managerObject = new GameObject("LightingManager_Test");
        LightingManager manager = managerObject.AddComponent<LightingManager>();

        areaLightObject = new GameObject("PrimaryAreaLight_Ceiling");
        areaLight = areaLightObject.AddComponent<Light>();
        areaLight.type = LightType.Rectangle;
        areaLight.enabled = false;
        areaLight.intensity = 0.1f;

        directionalLightObject = new GameObject("Directional Light");
        directionalLight = directionalLightObject.AddComponent<Light>();
        directionalLight.type = LightType.Directional;
        directionalLight.enabled = false;
        directionalLight.intensity = 0.1f;
        directionalLightObject.SetActive(false);

        profile = ScriptableObject.CreateInstance<LightingProfile>();
        profile.intensityMin = 1.5f;
        profile.intensityMax = 1.5f;
        profile.colorTempMin = 5000f;
        profile.colorTempMax = 5000f;
        profile.primaryLightLocalPosition = new Vector3(0f, 3.2f, 0f);
        profile.primaryLightEulerAngles = new Vector3(90f, 0f, 0f);
        profile.lightColor = Color.white;
        profile.ambientLightColor = Color.gray;
        profile.ambientIntensity = 0.6f;
        profile.randomizeLocalLights = false;

        manager.profile = profile;
        manager.activeProfile = profile;
        manager.primaryLight = areaLight;
        manager.directionalLight = null;
        manager.applyOnStart = false;
        manager.autoCollectChildLights = false;
        manager.controlledLights.Clear();
        manager.controlledLights.Add(areaLight);
        manager.controlledLights.Add(directionalLight);

        return manager;
    }

    void CreateRealtimeSpots(out Light keyLight, out Light fillLight)
    {
        realtimeKeyObject = new GameObject("RealtimeSpot_Key");
        keyLight = realtimeKeyObject.AddComponent<Light>();
        keyLight.type = LightType.Spot;
        keyLight.enabled = false;
        keyLight.intensity = 3f;
        keyLight.spotAngle = 95f;
        keyLight.innerSpotAngle = 55f;

        realtimeFillObject = new GameObject("RealtimeSpot_Fill");
        fillLight = realtimeFillObject.AddComponent<Light>();
        fillLight.type = LightType.Spot;
        fillLight.enabled = false;
        fillLight.intensity = 1.5f;
        fillLight.spotAngle = 95f;
        fillLight.innerSpotAngle = 55f;
    }
}
