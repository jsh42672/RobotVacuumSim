using UnityEngine;

public class SceneAutoLayout : MonoBehaviour
{
    [ContextMenu("Apply Layout")]
    public void ApplyLayout()
    {
        Set("Floor", new Vector3(0, 0, 0), Vector3.zero, new Vector3(1.2f, 1f, 1.2f));

        Set("Wall_North", new Vector3(0, 0.5f, 5), Vector3.zero, new Vector3(10, 1, 0.5f));
        Set("Wall_South", new Vector3(0, 0.5f, -5), Vector3.zero, new Vector3(10, 1, 0.5f));
        Set("Wall_East", new Vector3(5, 0.5f, 0), Vector3.zero, new Vector3(0.5f, 1, 10));
        Set("Wall_West", new Vector3(-5, 0.5f, 0), Vector3.zero, new Vector3(0.5f, 1, 10));

        Set("Robot", new Vector3(-3, 1, -3), Vector3.zero, Vector3.one);

        Set("Obstacle_01", new Vector3(-1, 0.5f, 1), Vector3.zero, Vector3.one);
        Set("Obstacle_02", new Vector3(2, 0.5f, -1), Vector3.zero, Vector3.one);
        Set("Obstacle_03", new Vector3(0, 0.5f, 3), Vector3.zero, Vector3.one);

        Set("Liquid_01", new Vector3(3, 0.05f, 2), new Vector3(90, 0, 0), new Vector3(1.2f, 1f, 1.2f));
        Set("Liquid_02", new Vector3(-2, 0.05f, 2), new Vector3(90, 0, 0), new Vector3(1f, 1f, 0.8f));
    }

    void Set(string name, Vector3 pos, Vector3 rot, Vector3 scale)
    {
        GameObject obj = GameObject.Find(name);
        if (obj == null) return;

        obj.transform.position = pos;
        obj.transform.eulerAngles = rot;
        obj.transform.localScale = scale;
    }
}
