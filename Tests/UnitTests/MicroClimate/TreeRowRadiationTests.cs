using System.Linq;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowRadiationTests
{
    [Test]
    public void BareRowAndAlleyReceiveTheIncidentRadiation()
    {
        var scenario = new TreeRowScenario(2, 6, tree: null, alleyVegetation: null);

        scenario.RunEnergyBalance();

        Assert.That(scenario.MicroClimate.SurfaceRS, Is.EqualTo(new[] { scenario.Weather.Radn, scenario.Weather.Radn }));
    }

    [Test]
    public void FullWidthCrownInterceptsHalfTheLightInARowWithoutAnAlleyZone()
    {
        var crown = CreateTree(crownWidth: 2000, leafy: true);
        crown.CoverGreen = 0.5;
        var scenario = new TreeRowScenario(rowWidth: 2, alleyWidth: null, tree: crown, alleyVegetation: null, length: 2);

        scenario.RunEnergyBalance();

        // The only soil surface is 4 m². Of the incident 80 MJ, 40 MJ reaches the soil.
        Assert.Multiple(() =>
        {
            Assert.That(InterceptedRadiation(crown), Is.EqualTo(40).Within(1e-8));
            Assert.That(scenario.MicroClimate.SurfaceRS, Is.EqualTo(new[] { 10.0 }).Within(1e-8));
        });
    }

    [Test]
    public void ATreeCrownAboveBareGroundInterceptsRadiation()
    {
        var tree = CreateTree(3000, leafy: true);
        var scenario = new TreeRowScenario(2, 6, tree, alleyVegetation: null);

        scenario.RunEnergyBalance();

        Assert.That(InterceptedRadiation(tree), Is.GreaterThan(0));
        Assert.That(scenario.MicroClimate.SurfaceRS[1], Is.GreaterThanOrEqualTo(0.0).And.LessThan(scenario.Weather.Radn));
        AssertRadiationBalance(scenario, tree);
    }

    [Test]
    public void WiderTreeCrownsShadeMoreOfTheBareAlley()
    {
        var narrowTree = CreateTree(2000, leafy: true);
        var wideTree = CreateTree(5000, leafy: true);
        var narrow = new TreeRowScenario(2, 6, narrowTree, alleyVegetation: null);
        var wide = new TreeRowScenario(2, 6, wideTree, alleyVegetation: null);

        narrow.RunEnergyBalance();
        wide.RunEnergyBalance();

        Assert.That(InterceptedRadiation(wideTree), Is.GreaterThan(InterceptedRadiation(narrowTree)));
        Assert.That(wide.MicroClimate.SurfaceRS[1], Is.LessThan(narrow.MicroClimate.SurfaceRS[1]));
        AssertRadiationBalance(narrow, narrowTree);
        AssertRadiationBalance(wide, wideTree);
    }

    [TestCase(2, 3, true)]
    [TestCase(4, 4, true)]
    [TestCase(2, 3, false)]
    public void TreeRowWithAnAlleyCropConservesShortwaveRadiation(double rowWidth, double alleyWidth, bool leafy)
    {
        var tree = CreateTree(5000, leafy);
        var crop = new TreeRowCanopy
        {
            Name = "AlleyCrop",
            Height = 500,
            Depth = 500,
            LAI = 2,
            CoverGreen = 0.6
        };
        var scenario = new TreeRowScenario(rowWidth, alleyWidth, tree, crop);

        scenario.RunEnergyBalance();

        Assert.That(InterceptedRadiation(crop), Is.GreaterThan(0), "The alley crop should intercept light.");
        Assert.That(InterceptedRadiation(tree), leafy ? Is.GreaterThan(0) : Is.Zero,
                    "The tree should intercept light only when it has leaves.");
        AssertRadiationBalance(scenario, tree, crop);
    }

    private static TreeRowCanopy CreateTree(double crownWidth, bool leafy)
    {
        return new TreeRowCanopy
        {
            Name = "Tree",
            Height = 4000,
            Depth = 2000,
            Width = crownWidth,
            LAI = leafy ? 3 : 0,
            CoverGreen = leafy ? 0.8 : 0
        };
    }

    private static double InterceptedRadiation(TreeRowCanopy canopy)
    {
        return canopy.LightProfile.Sum(layer => layer.AmountOnGreen + layer.AmountOnDead);
    }

    private static void AssertRadiationBalance(TreeRowScenario scenario, params TreeRowCanopy[] canopies)
    {
        double rowArea = scenario.Row.Length * scenario.Row.Width;
        double alleyArea = scenario.Alley.Length * scenario.Alley.Width;
        double incident = scenario.Weather.Radn * (rowArea + alleyArea);
        double[] surface = scenario.MicroClimate.SurfaceRS;
        double soil = surface[0] * rowArea + surface[1] * alleyArea;
        double intercepted = canopies.Sum(InterceptedRadiation);

        Assert.That(soil + intercepted, Is.EqualTo(incident).Within(1e-8),
                    "Canopy interception and radiation reaching the two soil surfaces should account for the incident energy (MJ).");
    }
}
