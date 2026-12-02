using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Interfaces;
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
        var (treeLitres, cropLitres, rowWater, alleyWater) = ArbitrateWater(treeRootsInAlley);
        double removedLitres = (21 - alleyWater) * 20;
        using (Assert.EnterMultipleScope())
        {
            if (treeRootsInAlley)
                Assert.That(treeLitres, Is.Positive, "Tree uptake in litres");
            else
                Assert.That(treeLitres, Is.Zero, "Tree uptake in litres");
            Assert.That(cropLitres, Is.Positive, "Alley crop uptake in litres");
            Assert.That(rowWater, Is.EqualTo(20).Within(1e-9), "Row soil at the extraction limit");
            Assert.That(removedLitres, Is.LessThanOrEqualTo(20 + 1e-9), "Litres withdrawn from the alley");
            Assert.That(treeLitres + cropLitres,
                        Is.EqualTo(removedLitres).Within(1e-9), "Total reported plant uptake in litres");
        }
    }

    [Test]
    public void SharedSoilWithdrawalsAreIndependentOfPlantRegistrationOrder()
    {
        var first = ArbitrateWater(treeRootsInAlley: true, treeKL: 0.1, cropKL: 0.9, treeFirst: true);
        var second = ArbitrateWater(treeRootsInAlley: true, treeKL: 0.1, cropKL: 0.9, treeFirst: false);
        Assert.That(first.treeLitres, Is.Positive);
        Assert.That(first.cropLitres, Is.Positive);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.treeLitres, Is.EqualTo(first.treeLitres).Within(1e-9), "Tree uptake (L)");
            Assert.That(second.cropLitres, Is.EqualTo(first.cropLitres).Within(1e-9), "Alley crop uptake (L)");
            Assert.That(second.alleyWater, Is.EqualTo(first.alleyWater).Within(1e-9), "Remaining alley soil water (mm)");
        }
    }

    private static (double treeLitres, double cropLitres, double rowWater, double alleyWater)
        ArbitrateWater(bool treeRootsInAlley, double treeKL = 1, double cropKL = 1, bool? treeFirst = null)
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

        var treeUptake = InitialisePlant(tree, row, treeRootsInAlley ? [row, alley] : [row], treeKL);
        var cropUptake = InitialisePlant(crop, alley, [alley], cropKL);
        var rowWater = row.Node.FindChild<WaterBalance>(recurse: true);
        var alleyWater = alley.Node.FindChild<WaterBalance>(recurse: true);
        // Both plants stop extracting at 20 mm. The 20 m² alley has 1 mm (20 L) above that limit.
        rowWater.Water = [20];
        alleyWater.Water = [21];
        var events = new Events(arbitrator);
        events.PublishToModelAndChildren("StartOfSimulation", [simulation, EventArgs.Empty]);
        if (treeFirst.HasValue)
        {
            // Change the order of the two registered plants without changing either soil's index.
            IUptake[] plants = treeFirst.Value ? [treeUptake, cropUptake] : [cropUptake, treeUptake];
            Utilities.InjectLink(arbitrator, "uptakeModels", plants);
        }
        events.PublishToModelAndChildren("DoWaterArbitration", [simulation, EventArgs.Empty]);

        return (treeUptake.WaterUptake.Amount, cropUptake.WaterUptake.Amount, rowWater.SWmm[0], alleyWater.SWmm[0]);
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
                                                         RectangularZone[] rootedZones, double kl)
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
        roots.klByLayer = [kl];
        roots.WaterTakenUp = new PlantWaterOrNDelta(rootedZones.Select(zone => zone.Area).ToList());
        return uptake;
    }

    private sealed class DemandingLeaf : Model, IHasWaterDemand
    {
        public double CalculateWaterDemand() => 4;
        public double WaterAllocation { get; set; }
    }
}
