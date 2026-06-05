using NUnit.Framework;
using UnityEngine;

public class SimulationDashboardUIFloorSelectionTests
{
    [Test]
    public void ManualStartKeepsSelectedFloorWhenAutoStartOverrideIsEnabled()
    {
        GameObject host = new("Dashboard floor selection test");
        try
        {
            SimulationDashboardUI dashboard = host.AddComponent<SimulationDashboardUI>();
            dashboard.autoBindSceneReferences = false;
            dashboard.overrideFloorSelectionOnAutoStart = true;
            dashboard.autoStartFloorIndexOverride = 0;
            dashboard.floorLabels = new[] { "Random", "Tile", "Laminate", "Wood", "Default" };
            dashboard.selectedFloorIndex = 4;

            dashboard.StartConfiguredSimulation();

            Assert.AreEqual(4, dashboard.selectedFloorIndex);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }
}
