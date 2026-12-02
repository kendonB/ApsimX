using APSIM.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.SimplePlantModels;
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
        var row = new RectangularZone(1, 1) { Name = "Row" };
        var alley = new RectangularZone(1, 1) { Name = "Alley" };
        var plant = TreeRowScenario.EstablishTree(tree, row, alley);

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
