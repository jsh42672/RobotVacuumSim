using UnityEngine;

public class LiquidDecalSpawner : MonoBehaviour
{
    public LiquidDecalPuddle puddlePrefab;
    public Material[] decalMaterials;

    public LiquidDecalPuddle Spawn(
        Vector3 worldPos,
        DecalLiquidType type,
        float width = 1.2f,
        float height = 1.0f)
    {
        Vector3 spawnPos = worldPos;
        RaycastHit[] hits = Physics.RaycastAll(
            worldPos + Vector3.up * 2f,
            Vector3.down,
            5f);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.GetComponentInParent<LiquidDecalPuddle>() != null)
            {
                continue;
            }

            spawnPos.y = hit.point.y;
            break;
        }

        LiquidDecalPuddle puddle = Instantiate(puddlePrefab, spawnPos, Quaternion.identity);
        puddle.liquidType = type;
        puddle.width = width;
        puddle.height = height;
        puddle.decalMaterials = decalMaterials;
        puddle.Apply();

        return puddle;
    }
}
