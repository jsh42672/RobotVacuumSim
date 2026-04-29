using UnityEngine;

/// Attach to any GameObject in the test scene.
/// Automatically adds a Directional Light if none exists.
[ExecuteAlways]
public class DecalSceneLightingSetup : MonoBehaviour
{
    void OnEnable()
    {
        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        bool hasDirectional = false;

        foreach (Light light in lights)
        {
            if (light != null && light.type == LightType.Directional)
            {
                hasDirectional = true;
                break;
            }
        }

        if (hasDirectional)
        {
            return;
        }

        GameObject go = new GameObject("DirectionalLight_PBR");
        Light directionalLight = go.AddComponent<Light>();
        directionalLight.type = LightType.Directional;
        directionalLight.intensity = 3.5f;
        directionalLight.color = new Color(1f, 0.98f, 0.95f);

        // Low side angle makes the water decal specular highlight easier to inspect.
        go.transform.rotation = Quaternion.Euler(35f, -45f, 0f);

        Debug.Log("[DecalSetup] Added Directional Light for PBR specular.");
    }
}
