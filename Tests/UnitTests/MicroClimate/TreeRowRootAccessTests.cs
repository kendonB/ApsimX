using System;
using System.Linq;
using Models.Core;
using Models.PMF;
using Models.WaterModel;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowRootAccessTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void NeighbourRootSettingControlsPastureAccessToWaterInTheRow(bool growIntoRow)
    {
        var scenario = new TreeRowPastureScenario();
        scenario.Settings.GRINZ = growIntoRow;
        scenario.Settings.Establish();
        object[] args = [scenario.Plant, EventArgs.Empty];
        new Events(scenario.Roots).PublishToModelAndChildren("PostPhenology", args);

        var canopy = scenario.Plant.Node.FindChild<Organ>("Leaf").Node.FindChild<EnergyBalance>();
        canopy.WaterDemand = canopy.PotentialEP = 2;
        var rowWater = scenario.Row.Node.FindChild<WaterBalance>(recurse: true);
        var alleyWater = scenario.Alley.Node.FindChild<WaterBalance>(recurse: true);
        // Both soils have a 20 mm crop lower limit. Only the neighbouring row has extractable water.
        alleyWater.Water = [20];
        rowWater.Water = [21];
        var arbitration = new Events(scenario.SoilArbitrator);
        arbitration.PublishToModelAndChildren("StartOfSimulation", args);
        arbitration.PublishToModelAndChildren("DoWaterArbitration", args);

        double litresFromRow = (21 - rowWater.SWmm[0]) * 2;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(scenario.Roots.ZoneStates.Select(z => z.Name),
                        Is.EquivalentTo(growIntoRow ? new[] { "Row", "Alley" } : new[] { "Alley" }));
            Assert.That(litresFromRow, growIntoRow ? Is.Positive : Is.Zero, "Water removed from the neighbouring row (L)");
            Assert.That(alleyWater.SWmm[0], Is.EqualTo(20).Within(1e-9), "Alley soil remains at its lower limit (mm)");
            Assert.That(scenario.Plant.Node.FindChild<RootUptakesArbitrator>().WaterUptake.Amount, Is.EqualTo(litresFromRow).Within(1e-9), "Pasture uptake (L)");
            Assert.That(canopy.WaterAllocation, growIntoRow ? Is.Positive : Is.Zero, "Water reaching the leaf (mm)");
        }
    }
}
