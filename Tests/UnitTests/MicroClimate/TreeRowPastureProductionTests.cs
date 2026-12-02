using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Functions;
using Models.Functions.SupplyFunctions;
using Models.PMF;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowPastureProductionTests
{
    [Test]
    public void PastureProductionUsesOnlyLightInterceptedInTheAlley()
    {
        var (scenario, photosynthesis, _) = GrowPasture(legumeFraction: 0);
        double[] soil = scenario.MicroClimate.SurfaceRS;
        // 100 MJ enters this 5 m² cell. The tree is transparent, so only the grass intercepts light.
        double grassMJ = 100 - (2 * soil[0] + 3 * soil[1]);
        Assert.That(grassMJ, Is.Positive.And.LessThan(100));
        Assert.That(photosynthesis.Value(), Is.EqualTo(2 * grassMJ).Within(1e-8), "Potential dry matter (g)");
    }

    [TestCase(0.0)]
    [TestCase(0.5)]
    public void PotentialNoduleFixationTracksTheLegumeShareOfPastureProduction(double legumeFraction)
    {
        var (_, photosynthesis, fixation) = GrowPasture(legumeFraction);
        double production = photosynthesis.Value();
        Assert.That(production, Is.Positive);
        Assert.That(fixation.Value(), Is.EqualTo(0.03 * legumeFraction * production).Within(1e-8), "Potential N fixation (g)");
    }

    private static (TreeRowScenario scenario, RUEModel photosynthesis, IFunction fixation) GrowPasture(double legumeFraction)
    {
        var pasture = TreeRowScenario.CreateGreenPasture(out _);
        var resource = (Plant)Resource.Instance.GetModel("SPRUM");
        var photosynthesis = resource.Children.Single(c => c.Name == "Leaf").Children.OfType<RUEModel>().Single();
        // Retain SPRUM's connection to the light profile and control the conversion and stress factors.
        photosynthesis.Children.RemoveAll(c => c.Name != "RadnInt");
        photosynthesis.Children.Add(new Constant("RUE", 2));
        foreach (string factor in new[] { "FT", "FN", "FVPD", "FW", "FCO2" })
            photosynthesis.Children.Add(new Constant(factor, 1));
        pasture.Children.Single(c => c.Name == "Leaf").Children.Add(photosynthesis);

        var nodule = resource.Children.Single(c => c.Name == "Nodule");
        var nitrogen = nodule.Children.Single(c => c.Name == "Nitrogen");
        var supply = nitrogen.Children.Single(c => c.Name == "SupplyFunctions");
        var fixation = supply.Children.Single(c => c.Name == "Fixation");
        nodule.Children = [nitrogen];
        nitrogen.Children = [supply];
        supply.Children = [fixation];
        pasture.Children.AddRange([nodule, new Constant("LegumePropn", legumeFraction)]);

        var tree = new TreeRowCanopy { Name = "TransparentTree", Width = 2000, Height = 3000, Depth = 2000 };
        var scenario = new TreeRowScenario(2, 3, tree, pasture, length: 1);
        scenario.RunEnergyBalance();
        return (scenario, photosynthesis, (IFunction)fixation);
    }
}
