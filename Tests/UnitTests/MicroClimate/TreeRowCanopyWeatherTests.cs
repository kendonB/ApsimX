using System.Collections.Generic;
using System.Linq;
using APSIM.Shared.Utilities;
using Models;
using Models.WaterModel;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowCanopyWeatherTests
{
    private const double Tolerance = 1e-8;

    private static TreeRowScenario CreateOrchard(double alleyWidth = 3, double crownWidthMm = 2000)
    {
        var crown = new TreeRowCanopy
        {
            Name = "Tree", Height = 4000, Depth = 2000, Width = crownWidthMm, LAI = 1, CoverGreen = 0.5
        };
        return new TreeRowScenario(2, alleyWidth, crown, alleyVegetation: null, length: 1);
    }

    // Multi-zone energy fluxes are available on each MicroClimateZone.
    private static List<MicroClimateZone> ZoneClimates(TreeRowScenario scenario) =>
        (List<MicroClimateZone>)ReflectionUtilities.GetValueOfFieldOrProperty("microClimatesZones", scenario.MicroClimate);

    [Test]
    public void HeatAbsorbedByBareAlleySoilTracksTheLightReachingIt()
    {
        (double irradiance, double heat) Measure(double crownWidthMm)
        {
            var scenario = CreateOrchard(alleyWidth: 3, crownWidthMm: crownWidthMm);
            scenario.MicroClimate.SoilHeatFluxFraction = 0.02; // Below the 10% incident shortwave cap.
            scenario.RunEnergyBalance();
            var alley = ZoneClimates(scenario).Single(z => z.Zone == scenario.Alley);
            return (alley.SurfaceRs, -alley.SoilHeatFlux);
        }

        var narrow = Measure(2000);
        var wide = Measure(5000);
        Assert.That(wide.irradiance, Is.Positive.And.LessThan(narrow.irradiance));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(narrow.heat, Is.EqualTo(0.02 * narrow.irradiance).Within(Tolerance), "Narrow crown (MJ/m²)");
            Assert.That(wide.heat, Is.EqualTo(0.02 * wide.irradiance).Within(Tolerance), "Wide crown (MJ/m²)");
        }
    }

    [Test]
    public void UniformSoilAndCanopyAlbedoReflectsTheSameFractionAcrossTheOrchard()
    {
        var scenario = CreateOrchard(alleyWidth: 3);
        // TreeRowCanopy and both ground surfaces reflect 20% of the light reaching them.
        foreach (var zone in new[] { scenario.Row, scenario.Alley })
            zone.Node.FindChild<WaterBalance>(recurse: true).Salb = 0.2;

        scenario.RunEnergyBalance();

        var climates = ZoneClimates(scenario);
        double rowNet = climates.Single(z => z.Zone == scenario.Row).NetShortWaveRadiation;
        double alleyNet = climates.Single(z => z.Zone == scenario.Alley).NetShortWaveRadiation;
        Assert.That(2 * rowNet + 3 * alleyNet, Is.EqualTo(80).Within(Tolerance),
                    "Net shortwave from 100 MJ incident over the 5 m² cell (MJ)");
    }
}
