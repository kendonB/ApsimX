using System;
using System.Collections.Generic;
using Models.Core;
using Models.PMF;
using Models.PMF.Interfaces;
using Models.Soils.Arbitrator;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowWaterDemandTests
{
    [Test]
    public void AlleyWaterDemandVolumeScalesWithAlleyArea()
    {
        // With a transparent tree, the 1 m crop edges redirect light from an effective
        // 0.5 m and 0.8 m of row, respectively. Each is one quarter of its alley
        // width, so the crop receives the same radiation per square metre in both.
        var narrow = CalculateAlleyDemand(rowWidth: 0.75, alleyWidth: 2);
        var wide = CalculateAlleyDemand(rowWidth: 2.4, alleyWidth: 3.2);

        // Identical crops, cover and weather: check the light available locally
        // before testing the conversion from crop demand to a volume.
        Assert.That(narrow.soilRadiation, Is.Positive);
        Assert.That(wide.soilRadiation, Is.EqualTo(narrow.soilRadiation).Within(1e-9),
                    "Radiation reaching each square metre of alley soil (MJ/m²).");
        Assert.That(narrow.litres, Is.Positive);
        Assert.That(wide.litres / narrow.litres, Is.EqualTo(3.2 / 2).Within(1e-9),
                    "With the same local demand per square metre, litres should scale with the planted alley area.");
    }

    [Test]
    public void ResowingTheAlleyCropPreservesItsWaterDemandInLitres()
    {
        var leaf = new WaterDemandCanopy { Name = "Leaf", WaterDemand = 2.0 };
        var (plant, arbitrator) = CreateAlleyCrop(leaf);
        var tree = new TreeRowCanopy { Name = "Tree" };
        var scenario = new TreeRowScenario(rowWidth: 2, alleyWidth: 3, tree: tree, alleyVegetation: plant, length: 1);
        var soil = new SoilState(new[] { scenario.Row, scenario.Alley }, plant.Node);
        var clock = plant.Node.Find<MockClock>();
        var events = new Events(plant);
        events.ConnectEvents();
        events.PublishToModelAndChildren("Commencing", new object[] { plant, EventArgs.Empty });

        double SowAndMeasureDemand()
        {
            events.PublishToModelAndChildren("StartOfDay", new object[] { clock, EventArgs.Empty });
            plant.Sow(cultivar: "TestCultivar", population: 1, depth: 20, rowSpacing: 250);
            arbitrator.GetWaterUptakeEstimates(soil);
            return arbitrator.WaterDemand.Amount;
        }

        double firstPlantingLitres = SowAndMeasureDemand();
        plant.EndCrop();
        clock.Today = clock.Today.AddDays(1);
        double secondPlantingLitres = SowAndMeasureDemand();

        Assert.That(firstPlantingLitres, Is.Positive);
        Assert.That(secondPlantingLitres, Is.EqualTo(firstPlantingLitres).Within(1e-9),
                    "The same 2 mm of crop demand in the same alley should request the same litres after resowing.");
    }

    private static (double litres, double soilRadiation) CalculateAlleyDemand(double rowWidth, double alleyWidth)
    {
        var tree = new TreeRowCanopy { Name = "TransparentTree", Height = 3000, Depth = 2000, Width = 2000 };
        var leaf = new WaterDemandCanopy { Name = "Leaf", Height = 1000, Depth = 1000, LAI = 2, CoverGreen = 0.55 };
        var (plant, arbitrator) = CreateAlleyCrop(leaf);
        var scenario = new TreeRowScenario(rowWidth, alleyWidth, tree, plant);

        var events = new Events(plant);
        events.ConnectEvents();
        events.PublishToModelAndChildren("Commencing", new object[] { plant, EventArgs.Empty });
        plant.Sow(cultivar: "TestCultivar", population: 1, depth: 20, rowSpacing: 250);
        scenario.RunEnergyBalance();

        // Demand is recorded before the arbitrator evaluates any soil supply.
        var soilState = new SoilState(new[] { scenario.Row, scenario.Alley }, plant.Node);
        arbitrator.GetWaterUptakeEstimates(soilState);
        return (arbitrator.WaterDemand.Amount, scenario.MicroClimate.SurfaceRS[1]);
    }

    private static (Plant, RootUptakesArbitrator) CreateAlleyCrop(WaterDemandCanopy leaf)
    {
        var arbitrator = new RootUptakesArbitrator { Name = "RootUptakesArbitrator" };
        var plant = new Plant
        {
            Name = "AlleyCrop",
            Children = new List<IModel> { new Cultivar { Name = "TestCultivar" }, leaf, arbitrator }
        };
        return (plant, arbitrator);
    }

    private sealed class WaterDemandCanopy : TreeRowCanopy, IHasWaterDemand
    {
        public double CalculateWaterDemand() => WaterDemand;
        public double WaterAllocation { get; set; }
    }
}
