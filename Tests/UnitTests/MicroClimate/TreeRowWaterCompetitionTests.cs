using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.PMF;
using Models.PMF.Interfaces;
using Models.PMF.Organs;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowWaterCompetitionTests
{
    [TestCase(true, TestName = "TreeAndCropShareTheExtractableWaterInTheAlley")]
    [TestCase(false, TestName = "TreeConfinedToTheDryRowLeavesTheAlleyWaterToTheCrop")]
    public void UptakeRespectsRootAccessAndTheSharedAlleyWaterBudget(bool treeRootsInAlley)
    {
        var tree = CreatePlant("Tree");
        var crop = CreatePlant("AlleyCrop");
        var row = CreateZone("Row", width: 1, tree);
        var alley = CreateZone("Alley", width: 2, crop);
        var arbitrator = new SoilArbitrator();
        var simulation = new Simulation
        {
            Children = [new MockClock(), new MockSummary(), arbitrator, alley, row]
        };
        Node.Create(simulation);
        new Links().Resolve(simulation, allLinks: true);

        var treeUptake = InitialisePlant(tree, row, treeRootsInAlley ? [row, alley] : [row]);
        var cropUptake = InitialisePlant(crop, alley, [alley]);
        var rowWater = row.Node.FindChild<WaterBalance>(recurse: true);
        var alleyWater = alley.Node.FindChild<WaterBalance>(recurse: true);
        // Both plants stop extracting at 20 mm. The 20 m² alley has 1 mm (20 L) above that limit.
        rowWater.Water = [20];
        alleyWater.Water = [21];
        var events = new Events(arbitrator);
        events.PublishToModelAndChildren("StartOfSimulation", [simulation, EventArgs.Empty]);
        events.PublishToModelAndChildren("DoWaterArbitration", [simulation, EventArgs.Empty]);

        double removedLitres = (21 - alleyWater.SWmm[0]) * 20;
        using (Assert.EnterMultipleScope())
        {
            if (treeRootsInAlley)
                Assert.That(treeUptake.WaterUptake.Amount, Is.Positive, "Tree uptake in litres");
            else
                Assert.That(treeUptake.WaterUptake.Amount, Is.Zero, "Tree uptake in litres");
            Assert.That(cropUptake.WaterUptake.Amount, Is.Positive, "Alley crop uptake in litres");
            Assert.That(rowWater.SWmm[0], Is.EqualTo(20).Within(1e-9), "Row soil at the extraction limit");
            Assert.That(removedLitres, Is.LessThanOrEqualTo(20 + 1e-9), "Litres withdrawn from the alley");
            Assert.That(treeUptake.WaterUptake.Amount + cropUptake.WaterUptake.Amount,
                        Is.EqualTo(removedLitres).Within(1e-9), "Total reported plant uptake in litres");
        }
    }

    private static Plant CreatePlant(string name) => new()
    {
        Name = name,
        Children = [new Cultivar { Name = "TestCultivar" }, new DemandingLeaf(),
                    new Organ { Name = "Root", Children = [new RootNetwork()] }, new RootUptakesArbitrator()]
    };

    private static RectangularZone CreateZone(string name, double width, Plant plant)
    {
        var physical = new Physical
        {
            Thickness = [100],
            Children = [new SoilCrop { Name = "TreeSoil", LL = [0.2] },
                        new SoilCrop { Name = "AlleyCropSoil", LL = [0.2] }]
        };
        var soil = new Soil
        {
            Children = [physical, new Water(), new WaterBalance(), new Solute("NO3", [0]), new Solute("NH4", [0])]
        };
        return new RectangularZone(10, width) { Name = name, CanopyType = "TreeRow", Children = [soil, plant] };
    }

    private static RootUptakesArbitrator InitialisePlant(Plant plant, RectangularZone plantedZone,
                                                         RectangularZone[] rootedZones)
    {
        var roots = plant.Node.FindChild<RootNetwork>(recurse: true);
        var uptake = plant.Node.FindChild<RootUptakesArbitrator>();
        var events = new Events(uptake);
        events.ConnectEvents();
        events.PublishToModelAndChildren("Commencing", [plant, EventArgs.Empty]);
        plant.Sow("TestCultivar", population: 1, depth: 100, rowSpacing: 250);
        foreach (var zone in rootedZones)
        {
            var state = new NetworkZoneState(plant, zone.Node.FindChild<Soil>(), plant.Node) { Depth = 100 };
            state.CalculateRootProportionThroughLayer();
            roots.ZoneStates.Add(state);
            if (zone == plantedZone)
                roots.PlantZone = state;
        }
        roots.klByLayer = [1];
        roots.WaterTakenUp = new PlantWaterOrNDelta(rootedZones.Select(zone => zone.Area).ToList());
        return uptake;
    }

    private sealed class DemandingLeaf : Model, IHasWaterDemand
    {
        public double CalculateWaterDemand() => 4;
        public double WaterAllocation { get; set; }
    }
}
