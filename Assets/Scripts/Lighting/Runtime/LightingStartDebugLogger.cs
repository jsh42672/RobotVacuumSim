using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LightingStartDebugLogger : MonoBehaviour
{
    static LightingStartDebugLogger instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) {
            instance.BeginSceneLogSequence();
            return;
        }

        GameObject go = new GameObject("LightingStartDebugLogger");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<LightingStartDebugLogger>();
        instance.BeginSceneLogSequence();
    }

    void BeginSceneLogSequence()
    {
        StopAllCoroutines();
        StartCoroutine(LogSequence());
    }

    IEnumerator LogSequence()
    {
        LogLightingState("AfterSceneLoad:immediate");
        yield return null;
        LogLightingState("AfterSceneLoad:next-frame");
        yield return new WaitForEndOfFrame();
        LogLightingState("AfterSceneLoad:end-of-frame");
        yield return new WaitForSeconds(0.5f);
        LogLightingState("AfterSceneLoad:0.5s");
    }

    static void LogLightingState(string phase)
    {
        LightingManager lightingManager = Object.FindAnyObjectByType<LightingManager>();
        Light[] allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int enabledCount = 0;
        float enabledIntensitySum = 0f;

        for (int i = 0; i < allLights.Length; i++) {
            Light light = allLights[i];
            if (light != null && light.enabled && light.gameObject.activeInHierarchy) {
                enabledCount++;
                enabledIntensitySum += light.intensity;
            }
        }

        var builder = new StringBuilder(1536);
        builder.Append("[LightingStartDebug] ");
        builder.Append("phase=").Append(phase);
        builder.Append(" frame=").Append(Time.frameCount);
        builder.Append(" scene=").Append(SceneManager.GetActiveScene().path);
        builder.Append(" enabledLights=").Append(enabledCount).Append("/").Append(allLights.Length);
        builder.Append(" enabledIntensitySum=").Append(enabledIntensitySum.ToString("F3"));
        builder.Append(" ambientIntensity=").Append(RenderSettings.ambientIntensity.ToString("F3"));
        builder.Append(" reflectionIntensity=").Append(RenderSettings.reflectionIntensity.ToString("F3"));
        builder.Append(" ambientLight=").Append(ColorToLog(RenderSettings.ambientLight));

        if (lightingManager == null) {
            builder.Append(" lightingManager=null");
            Debug.Log(builder.ToString());
            return;
        }

        builder.Append(" lightingManager=").Append(lightingManager.name);
        builder.Append(" applyOnStart=").Append(lightingManager.applyOnStart);
        builder.Append(" randomizeOnApply=").Append(lightingManager.randomizeOnApply);
        builder.Append(" overrideColorTemperature=").Append(lightingManager.overrideColorTemperature);
        builder.Append(" globalBrightnessScale=").Append(lightingManager.globalBrightnessScale.ToString("F3"));
        builder.Append(" globalColorTemperature=").Append(lightingManager.globalColorTemperature.ToString("F0"));
        builder.Append(" activeTemperatureMode=").Append(lightingManager.ActiveTemperatureMode);
        builder.Append(" appliedColorTemperature=").Append(lightingManager.AppliedColorTemperature.ToString("F0"));
        builder.Append(" primary=").Append(LightToLog(lightingManager.primaryLight));
        builder.Append(" directional=").Append(LightToLog(lightingManager.directionalLight));
        builder.Append(" robotHead=").Append(LightToLog(lightingManager.robotHeadLight));
        builder.Append(" profile=").Append(lightingManager.profile != null ? lightingManager.profile.name : "null");
        builder.Append(" activeProfile=").Append(lightingManager.activeProfile != null ? lightingManager.activeProfile.name : "null");

        if (lightingManager.realtimeLights != null && lightingManager.realtimeLights.Count > 0) {
            builder.Append(" realtime=[");
            for (int i = 0; i < lightingManager.realtimeLights.Count; i++) {
                if (i > 0) builder.Append("; ");
                builder.Append(LightToLog(lightingManager.realtimeLights[i]));
            }
            builder.Append("]");
        }

        Debug.Log(builder.ToString());
    }

    static string LightToLog(Light light)
    {
        if (light == null) {
            return "null";
        }

        Transform t = light.transform;
        return $"{light.name}(active={light.gameObject.activeInHierarchy},enabled={light.enabled},type={light.type},int={light.intensity:F3},color={ColorToLog(light.color)},temp={light.colorTemperature:F0},useTemp={light.useColorTemperature},pos=({t.position.x:F2},{t.position.y:F2},{t.position.z:F2}),rot=({t.eulerAngles.x:F1},{t.eulerAngles.y:F1},{t.eulerAngles.z:F1}))";
    }

    static string ColorToLog(Color color)
    {
        return $"({color.r:F3},{color.g:F3},{color.b:F3},{color.a:F3})";
    }
}
