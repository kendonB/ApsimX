using System;
using System.Linq;
using APSIM.Core;
using Models;
using Models.Core;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.Soils.Nutrients;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowRootAccessTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void NeighbourRootSettingControlsPastureAccessToWaterInTheRow(bool growIntoRow)
    {
        var pasture = Utilities.GetModelFromResource<Plant>("SPRUM");
        var settings = new SprumPastureInstance { Name = "Grass", GRINZ = growIntoRow };
        var row = CreateZone("Row", 2);
        var alley = CreateZone("Alley", 3);
        alley.Children.AddRange([pasture, settings]);
        var soilArbitrator = new SoilArbitrator();
        var day = new DateTime(2000, 10, 3);
        var clock = new Clock { Name = "Clock", StartDate = day, EndDate = day };
        var simulation = new Simulation
        {
            Name = "Simulation", Children = [clock, new MockSummary(), soilArbitrator, row, alley]
        };
        Node.Create(simulation);
        Utilities.ResolveLinks(simulation);
        var root = pasture.Node.FindChild<Organ>("Root");
        var uptake = pasture.Node.FindChild<RootUptakesArbitrator>();
        object[] args = [simulation, EventArgs.Empty];
        Utilities.CallEvent(clock, "SimulationCommencing");
        Utilities.CallEvent(pasture, "SimulationCommencing");
        foreach (var component in new Model[] { root, uptake })
        {
            var events = new Events(component);
            events.ConnectEvents();
            events.PublishToModelAndChildren("Commencing", args);
        }
        settings.Establish();
        var network = root.Node.FindChild<RootNetwork>();
        new Events(network).PublishToModelAndChildren("PostPhenology", args);

        var canopy = pasture.Node.FindChild<Organ>("Leaf").Node.FindChild<EnergyBalance>();
        canopy.WaterDemand = canopy.PotentialEP = 2;
        var rowWater = row.Node.FindChild<WaterBalance>(recurse: true);
        var alleyWater = alley.Node.FindChild<WaterBalance>(recurse: true);
        // Both soils have a 20 mm crop lower limit. Only the neighbouring row has extractable water.
        alleyWater.Water = [20];
        rowWater.Water = [21];
        var arbitration = new Events(soilArbitrator);
        arbitration.PublishToModelAndChildren("StartOfSimulation", args);
        arbitration.PublishToModelAndChildren("DoWaterArbitration", args);

        double litresFromRow = (21 - rowWater.SWmm[0]) * 2;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(network.ZoneStates.Select(z => z.Name),
                        Is.EquivalentTo(growIntoRow ? new[] { "Row", "Alley" } : new[] { "Alley" }));
            Assert.That(litresFromRow, growIntoRow ? Is.Positive : Is.Zero, "Water removed from the neighbouring row (L)");
            Assert.That(alleyWater.SWmm[0], Is.EqualTo(20).Within(1e-9), "Alley soil remains at its lower limit (mm)");
            Assert.That(uptake.WaterUptake.Amount, Is.EqualTo(litresFromRow).Within(1e-9), "Pasture uptake (L)");
            Assert.That(canopy.WaterAllocation, growIntoRow ? Is.Positive : Is.Zero, "Water reaching the leaf (mm)");
        }
    }

    private static RectangularZone CreateZone(string name, double width)
    {
        var physical = new Physical
        {
            Name = "Physical", Thickness = [100],
            Children = [new SoilCrop { Name = "SPRUMSoil", LL = [0.2], XF = [1], KL = [1] }]
        };
        var soil = new Soil
        {
            Children = [physical, new Water(), new WaterBalance(), new Nutrient(),
                        new Solute("NO3", [0]), new Solute("NH4", [0])]
        };
        return new RectangularZone(1, width) { Name = name, CanopyType = "TreeRow", Children = [soil] };
    }
}
