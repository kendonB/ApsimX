using Models.WaterModel;
using NUnit.Framework;
using UnitTests.Surface;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowSoilEvaporationTests
{
    [Test]
    public void WiderTreeCrownReducesPotentialSoilEvaporationInTheBareAlley()
    {
        var narrow = MeasureBareAlley(crownWidthMm: 2000);
        var wide = MeasureBareAlley(crownWidthMm: 5000);

        Assert.That(wide.soilLight, Is.Positive.And.LessThan(narrow.soilLight),
                    "Radiation reaching the alley soil (MJ/m²)");
        Assert.That(wide.eos, Is.Positive.And.LessThan(narrow.eos),
                    "Potential alley soil evaporation under the wider crown (mm)");
    }

    private static (double soilLight, double eos) MeasureBareAlley(double crownWidthMm)
    {
        var tree = new TreeRowCanopy
        {
            Name = "Tree", Height = 4000, Depth = 2000, Width = crownWidthMm, LAI = 3, CoverGreen = 0.8
        };
        var scenario = new TreeRowScenario(rowWidth: 2, alleyWidth: 6, tree: tree, alleyVegetation: null);
        var evaporation = scenario.Alley.Node.FindChild<EvaporationModel>(recurse: true);
        Utilities.InjectLink(evaporation, "surfaceOrganicMatter", new MockSurfaceOrganicMatter { Cover = 0 });

        scenario.RunEnergyBalance();
        evaporation.CalcEoReducedDueToShading();

        return (scenario.MicroClimate.SurfaceRS[1], evaporation.Eos);
    }
}
