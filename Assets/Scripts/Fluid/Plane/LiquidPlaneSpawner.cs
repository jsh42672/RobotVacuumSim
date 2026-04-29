using UnityEngine;

public class LiquidPlaneSpawner : MonoBehaviour
{
    public LiquidPlanePuddle puddlePrefab;
    public Material waterMaterial;
    public float raycastHeight = 2f;
    public float raycastDistance = 5f;

    public LiquidPlanePuddle Spawn(Vector3 worldPos, float width = 0.75f, float height = 0.5f)
    {
        Vector3 spawnPos = FindFloorPosition(worldPos);
        LiquidPlanePuddle puddle = CreatePuddle(spawnPos);
        puddle.width = width;
        puddle.height = height;
        puddle.waterMaterial = waterMaterial;
        puddle.Apply();
        return puddle;
    }

    Vector3 FindFloorPosition(Vector3 worldPos)
    {
        Vector3 origin = worldPos + Vector3.up * raycastHeight;
        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            Vector3.down,
            raycastDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        bool found = false;
        float lowestY = worldPos.y;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.GetComponentInParent<LiquidPlanePuddle>() != null)
            {
                continue;
            }

            if (Vector3.Dot(hit.normal, Vector3.up) < 0.55f)
            {
                continue;
            }

            if (!found || hit.point.y < lowestY)
            {
                lowestY = hit.point.y;
                found = true;
            }
        }

        worldPos.y = lowestY;
        return worldPos;
    }

    LiquidPlanePuddle CreatePuddle(Vector3 spawnPos)
    {
        if (puddlePrefab != null)
        {
            return Instantiate(puddlePrefab, spawnPos, Quaternion.identity);
        }

        GameObject go = new GameObject("LiquidPlanePuddle_Water");
        go.transform.position = spawnPos;
        return go.AddComponent<LiquidPlanePuddle>();
    }
}
