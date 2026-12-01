using System;
using APSIM.Core;
using APSIM.Shared.Utilities;
using Models;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Soils;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowYieldTests
{
    [TestCase(5, 0.4, 1000, 5000)]
    [TestCase(5, 0.8, 1000, 5000)]
    [TestCase(10, 0.4, 500, 2500)]
    public void FreshYieldPerHectareUsesWholeOrchardTreeDensity(
        double rowSpacing, double alleyFraction, double expectedTreesPerHa, double expectedKgPerHa)
    {
        var tree = new StrumTreeInstance
        {
            Name = "Apple", TreeType = "Deciduous", DateMaxBloom = "15-Oct",
            RowSpacing = rowSpacing, InterRowSpacing = 2, AlleyZoneWidthFrac = alleyFraction, DMC = 0.2
        };
        var plant = Utilities.GetModelFromResource<Plant>("STRUM");
        var soil = new Soil
        {
            Name = "Soil", Children = [new Physical
            {
                Name = "Physical", Thickness = [300],
                Children = [new SoilCrop { Name = "STRUMSoil", XF = [1], KL = [1] }]
            }]
        };
        var row = new RectangularZone(1, 1) { Name = "Row", Children = [tree, plant, soil] };
        var alley = new RectangularZone(1, 1) { Name = "Alley" };
        var solstice = new DateTime(2001, 6, 21);
        var clock = new Clock { Name = "Clock", StartDate = solstice, EndDate = solstice };
        var weather = new Models.Climate.Weather { Name = "Weather" };
        var simulation = new Simulation
        {
            Name = "Simulation", Children = [clock, weather, new MockSummary { Name = "Summary" }, row, alley]
        };
        Node.Create(simulation);
        Utilities.ResolveLinks(simulation);
        // Establishment uses latitude to determine the winter solstice.
        var weatherHeader = new ApsimTextFile();
        weatherHeader.AddConstant("latitude", "-40", "degrees", "");
        Utilities.InjectLink(weather, "reader", weatherHeader);
        Utilities.CallEvent(clock, "SimulationCommencing");
        Utilities.CallEvent(plant, "SimulationCommencing");
        new Events(tree).PublishToModelAndChildren("StartOfSimulation", [tree, EventArgs.Empty]);

        // Set a known fruit load after establishment has applied the orchard cultivar.
        var fruit = plant.Node.FindChild<Organ>("Fruit");
        fruit.Node.FindChild<Constant>("InitialWt").FixedValue = 1000; // g dry matter per tree
        fruit.initialiseBiomass();
        var freshYield = fruit.Node.FindChild<IFunction>("FreshYield_kgPerHa");

        Assert.That(alley.Width, Is.EqualTo(rowSpacing * alleyFraction).Within(1e-10));
        Assert.That(plant.Population, Is.EqualTo(expectedTreesPerHa));
        Assert.That(freshYield.Value(), Is.EqualTo(expectedKgPerHa).Within(1e-8));
    }
}
