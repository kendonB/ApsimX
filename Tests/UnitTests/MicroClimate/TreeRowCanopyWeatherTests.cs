using System;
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

    private static TreeRowScenario CreateOrchard(double? alleyWidth = null, double crownWidthMm = 2000)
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
    public void RainReachesBothBareSoilsWhenRainDependentCanopyInterceptionIsEnabled()
    {
        var scenario = new TreeRowScenario(2, 3, tree: null, alleyVegetation: null, length: 1);
        scenario.MicroClimate.a_interception = 0.3;
        scenario.MicroClimate.b_interception = 1;
        scenario.Weather.Rain = 10;

        scenario.RunEnergyBalance();

        using (Assert.EnterMultipleScope())
        {
            foreach (var zone in new[] { scenario.Row, scenario.Alley })
            {
                var soil = zone.Node.FindChild<WaterBalance>(recurse: true);
                Assert.That(soil.PrecipitationInterception, Is.Zero.Within(Tolerance), $"{zone.Name} interception (mm)");
                Assert.That(soil.PotentialInfiltration, Is.EqualTo(10).Within(Tolerance), $"{zone.Name} throughfall (mm)");
            }
        }
    }

    [Test]
    public void EvaporatingInterceptedRainAtNightLeavesMoreDaylightForTranspiration()
    {
        (double dryFraction, double demandMm) Measure(double fractionEvaporatedAtNight)
        {
            var scenario = CreateOrchard();
            scenario.Weather.Rain = 2;
            scenario.MicroClimate.a_interception = 0.5;
            scenario.MicroClimate.b_interception = 1;
            scenario.MicroClimate.NightInterceptionFraction = fractionEvaporatedAtNight;
            scenario.RunEnergyBalance();
            return (scenario.MicroClimate.DryLeafTimeFraction, scenario.MicroClimate.PetTotal);
        }

        var daytime = Measure(0);
        var overnight = Measure(1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(daytime.dryFraction, Is.LessThan(1));
            Assert.That(overnight.dryFraction, Is.EqualTo(1).Within(Tolerance));
            Assert.That(overnight.demandMm, Is.GreaterThan(daytime.demandMm));
        }
    }

    [Test]
    public void SaturatedAirRemovesTheAerodynamicTermFromPotentialTranspirationOnASunnyDay()
    {
        var scenario = CreateOrchard();
        scenario.Weather.VP = 35; // hPa, above saturation even at the 25 °C daily maximum.

        scenario.RunEnergyBalance();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scenario.MicroClimate.PetAerodynamicTerm, Is.Zero.Within(Tolerance));
            Assert.That(scenario.MicroClimate.PetRadiationTerm, Is.Positive);
        }
    }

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

    [Test]
    public void CoverReadBeforeDailyArbitrationUsesWeatherFromTheSameDayAsInterception()
    {
        var scenario = CreateOrchard();
        scenario.RunEnergyBalance();
        Assert.That(scenario.MicroClimate.CanopyCover, Is.EqualTo(0.5).Within(Tolerance));

        // Management can query yesterday's completed canopy calculation after today's weather arrives.
        scenario.Weather.Radn = 5;
        Assert.That(scenario.MicroClimate.CanopyCover, Is.EqualTo(0.5).Within(Tolerance));
    }

    [Test]
    public void CanopyCoverRemainsAFractionWhenNoShortwaveRadiationArrives()
    {
        var scenario = CreateOrchard();
        scenario.Weather.Radn = 0;

        scenario.RunEnergyBalance();

        Assert.That(scenario.MicroClimate.CanopyCover, Is.InRange(0d, 1d),
                    "The public cover fraction on a dark day");
    }
}
