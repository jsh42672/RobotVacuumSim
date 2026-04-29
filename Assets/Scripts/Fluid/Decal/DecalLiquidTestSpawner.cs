using UnityEngine;

public class DecalLiquidTestSpawner : MonoBehaviour
{
    public LiquidDecalSpawner spawner;
    public Transform spawnPoint;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            spawner.Spawn(spawnPoint.position, DecalLiquidType.Water);
        }

        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            spawner.Spawn(spawnPoint.position, DecalLiquidType.Milk);
        }

        if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            spawner.Spawn(spawnPoint.position, DecalLiquidType.Honey);
        }

        if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            spawner.Spawn(spawnPoint.position, DecalLiquidType.Aloe);
        }
    }
}
