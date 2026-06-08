using UnityEngine;

public class SceneAutoLayout : MonoBehaviour
{
    public enum LayoutPreset
    {
        LivingRoom = 0,
        Corridor = 1,
    }

    [Header("Preset")]
    [SerializeField] LayoutPreset configuredPreset = LayoutPreset.LivingRoom;
    [SerializeField] LayoutPreset lastAppliedPreset = LayoutPreset.LivingRoom;

    public LayoutPreset ConfiguredPreset => configuredPreset;
    public LayoutPreset LastAppliedPreset => lastAppliedPreset;
    public string ConfiguredPresetLabel => GetPresetLabel(configuredPreset);
    public string CurrentPresetLabel => GetPresetLabel(lastAppliedPreset);

    public void ConfigurePreset(LayoutPreset preset)
    {
        configuredPreset = preset;
    }

    public LayoutPreset ApplyRandomLayout()
    {
        LayoutPreset preset = (LayoutPreset)Random.Range(0, 2);
        ApplyLayout(preset);
        return preset;
    }

    [ContextMenu("Apply Layout")]
    public void ApplyLayout()
    {
        ApplyLayout(configuredPreset);
    }

    public void ApplyLayout(LayoutPreset preset)
    {
        configuredPreset = preset;
        lastAppliedPreset = preset;

        switch (preset) {
            case LayoutPreset.Corridor:
                ApplyCorridorLayout();
                break;
            default:
                ApplyLivingRoomLayout();
                break;
        }
    }

    public static string GetPresetLabel(LayoutPreset preset)
    {
        switch (preset) {
            case LayoutPreset.Corridor:
                return "맵 B (복도형)";
            default:
                return "맵 A (거실형)";
        }
    }

    void ApplyLivingRoomLayout()
    {
        Set("Floor", new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(1.2f, 1f, 1.2f));

        Set("Wall_North", new Vector3(0f, 0.5f, 5f), Vector3.zero, new Vector3(10f, 1f, 0.5f));
        Set("Wall_South", new Vector3(0f, 0.5f, -5f), Vector3.zero, new Vector3(10f, 1f, 0.5f));
        Set("Wall_East", new Vector3(5f, 0.5f, 0f), Vector3.zero, new Vector3(0.5f, 1f, 10f));
        Set("Wall_West", new Vector3(-5f, 0.5f, 0f), Vector3.zero, new Vector3(0.5f, 1f, 10f));

        Set("Robot", new Vector3(-3f, 1f, -3f), Vector3.zero, Vector3.one);

        Set("Obstacle_01", new Vector3(-1f, 0.5f, 1f), Vector3.zero, new Vector3(1f, 1f, 1f));
        Set("Obstacle_02", new Vector3(2f, 0.5f, -1f), Vector3.zero, new Vector3(1f, 1f, 1f));
        Set("Obstacle_03", new Vector3(0f, 0.5f, 3f), Vector3.zero, new Vector3(1f, 1f, 1f));

        Set("Liquid_01", new Vector3(3f, 0.05f, 2f), new Vector3(90f, 0f, 0f), new Vector3(1.2f, 1f, 1.2f));
        Set("Liquid_02", new Vector3(-2f, 0.05f, 2f), new Vector3(90f, 0f, 0f), new Vector3(1f, 1f, 0.8f));
    }

    void ApplyCorridorLayout()
    {
        Set("Floor", new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(0.8f, 1f, 1.45f));

        Set("Wall_North", new Vector3(0f, 0.5f, 6.6f), Vector3.zero, new Vector3(5.4f, 1f, 0.5f));
        Set("Wall_South", new Vector3(0f, 0.5f, -6.6f), Vector3.zero, new Vector3(5.4f, 1f, 0.5f));
        Set("Wall_East", new Vector3(2.3f, 0.5f, 0f), Vector3.zero, new Vector3(0.5f, 1f, 13.2f));
        Set("Wall_West", new Vector3(-2.3f, 0.5f, 0f), Vector3.zero, new Vector3(0.5f, 1f, 13.2f));

        Set("Robot", new Vector3(0f, 1f, -4.8f), Vector3.zero, Vector3.one);

        Set("Obstacle_01", new Vector3(-0.7f, 0.5f, -1.6f), Vector3.zero, new Vector3(0.8f, 1f, 1.6f));
        Set("Obstacle_02", new Vector3(0.8f, 0.5f, 1.5f), Vector3.zero, new Vector3(0.9f, 1f, 1.4f));
        Set("Obstacle_03", new Vector3(-0.3f, 0.5f, 4.1f), Vector3.zero, new Vector3(0.7f, 1f, 1.2f));

        Set("Liquid_01", new Vector3(0.7f, 0.05f, -0.2f), new Vector3(90f, 0f, 0f), new Vector3(1f, 1f, 1.3f));
        Set("Liquid_02", new Vector3(-0.9f, 0.05f, 3.1f), new Vector3(90f, 0f, 0f), new Vector3(0.85f, 1f, 1.1f));
    }

    void Set(string name, Vector3 pos, Vector3 rot, Vector3 scale)
    {
        GameObject obj = SceneSearchUtils.Find(name);
        if (obj == null) {
            return;
        }

        obj.transform.position = pos;
        obj.transform.eulerAngles = rot;
        obj.transform.localScale = scale;
    }
}
