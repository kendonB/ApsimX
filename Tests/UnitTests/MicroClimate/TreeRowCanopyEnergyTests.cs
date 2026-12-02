using System;
using System.Collections.Generic;
using System.Linq;
using APSIM.Core;
using APSIM.Shared.Utilities;
using Models;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowCanopyEnergyTests
{
    private const double Tolerance = 1e-8;

    private static TreeRowCanopy Crown(double widthMm = 2000) => new()
    {
        Name = "Tree", Height = 4000, Depth = 2000, Width = widthMm, LAI = 1, CoverGreen = 0.5
    };

    private static TreeRowCanopy Groundcover(string name, double heightMm, double depthMm, double lai = 1) => new()
    {
        Name = name, Height = heightMm, Depth = depthMm, Width = 3000, LAI = lai, CoverGreen = 0.5
    };

    private static double GreenLight(TreeRowCanopy canopy) => canopy.LightProfile.Sum(layer => layer.AmountOnGreen);

    private static List<MicroClimateZone> ZoneClimates(TreeRowScenario scenario) =>
        (List<MicroClimateZone>)ReflectionUtilities.GetValueOfFieldOrProperty("microClimatesZones", scenario.MicroClimate);

    [Test]
    public void CrownAndGroundcoverInTheSameRowAccountForLightMissingFromBothSoils()
    {
        var tree = Crown();
        var grass = Groundcover("Grass", 500, 500);
        var rowPlants = new Folder { Name = "RowPlants", Children = [tree, grass] };
        var scenario = new TreeRowScenario(2, 3, rowPlants, alleyVegetation: null, length: 1);

        scenario.RunEnergyBalance();

        // The groundcover sits below the crown. All material intercepting light is green.
        var soil = scenario.MicroClimate.SurfaceRS;
        double missingFromSoil = 100 - 2 * soil[0] - 3 * soil[1];
        Assert.That(missingFromSoil, Is.Positive);
        Assert.That(GreenLight(tree) + GreenLight(grass), Is.EqualTo(missingFromSoil).Within(Tolerance),
                    "Radiation intercepted in the vegetated row (MJ)");
    }

    [Test]
    public void SeparatingTwoAlleyFoliageLayersPreservesTheLeafAreaOfEachPlant()
    {
        var lower = Groundcover("Lower", 500, 250);
        var upper = Groundcover("Upper", 1000, 300);
        var species = new Folder { Name = "Species", Children = [lower, upper] };
        var scenario = new TreeRowScenario(2, 3, Crown(), species, length: 1);

        scenario.RunEnergyBalance();

        var alley = ZoneClimates(scenario).Single(z => z.Zone == scenario.Alley);
        using (Assert.EnterMultipleScope())
        {
            foreach (var plant in new[] { lower, upper })
            {
                var canopy = alley.Canopies.Single(c => c.Canopy == plant);
                Assert.That(canopy.LAItot.Sum(), Is.EqualTo(plant.LAITotal).Within(Tolerance), plant.Name);
            }
        }
    }

    [Test]
    public void MergingNearbyAlleyCanopyLayersIsIndependentOfPlantOrder()
    {
        (double grassMJ, double cloverMJ, double soilMJPerM2) Measure(bool cloverFirst)
        {
            var grass = Groundcover("Grass", 500, 500);
            var clover = Groundcover("Clover", 580, 580);
            var species = new Folder { Name = "Species", Children = cloverFirst ? [clover, grass] : [grass, clover] };
            var scenario = new TreeRowScenario(2, 3, Crown(), species, length: 1);
            scenario.MicroClimate.MinimumHeightDiffForNewLayer = 0.1;
            scenario.RunEnergyBalance();
            return (GreenLight(grass), GreenLight(clover), scenario.MicroClimate.SurfaceRS[1]);
        }

        var original = Measure(cloverFirst: false);
        var reordered = Measure(cloverFirst: true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(reordered.grassMJ, Is.EqualTo(original.grassMJ).Within(Tolerance), "Grass interception (MJ)");
            Assert.That(reordered.cloverMJ, Is.EqualTo(original.cloverMJ).Within(Tolerance), "Clover interception (MJ)");
            Assert.That(reordered.soilMJPerM2, Is.EqualTo(original.soilMJPerM2).Within(Tolerance), "Alley soil (MJ/m²)");
        }
    }

    [Test]
    public void IntermingledAlleySpeciesWithEqualOpticalAttenuationReceiveEqualLight()
    {
        // Same foliage layer and 50% cover for each species, with different leaf areas.
        var grass = Groundcover("Grass", 500, 500, lai: 1);
        var clover = Groundcover("Clover", 500, 500, lai: 2);
        var species = new Folder { Name = "Species", Children = [grass, clover] };
        var scenario = new TreeRowScenario(2, 3, Crown(), species, length: 1);

        scenario.RunEnergyBalance();

        Assert.That(GreenLight(grass), Is.Positive);
        Assert.That(GreenLight(clover), Is.EqualTo(GreenLight(grass)).Within(Tolerance));
    }

    [Test]
    public void EqualGreenAndDeadLeafAreasWithinOneCrownShareInterceptedLight()
    {
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var leaf = tree.Children.Single(child => child.Name == "Leaf");
        var canopy = leaf.Children.OfType<EnergyBalance>().Single();
        tree.Children = [leaf];
        leaf.Children = [canopy];
        canopy.Height = 4000;
        canopy.Depth = 2000;
        canopy.Width = 4000;
        canopy.LAI = canopy.LAIDead = 1;
        canopy.KDead = Math.Log(2);
        canopy.R50 = 100;
        canopy.Children = [new Constant("GreenExtinctionCoefficient", Math.Log(2)),
                           new Constant("StomatalConductanceCO2Modifier", 1)];
        var scenario = new TreeRowScenario(2, 2, tree, alleyVegetation: null, length: 2);

        scenario.RunEnergyBalance();

        // Each material transmits half of its incident light. One quarter of 160 MJ reaches soil.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(canopy.RadiationIntercepted, Is.EqualTo(60).Within(Tolerance), "Green (MJ)");
            Assert.That(canopy.RadiationInterceptedByDead, Is.EqualTo(60).Within(Tolerance), "Dead (MJ)");
            Assert.That(scenario.MicroClimate.SurfaceRS, Is.EqualTo(new[] { 5d, 5d }).Within(Tolerance), "Soils (MJ/m²)");
        }
    }

    [Test]
    public void RotatingARegularGridOfIsolatedSquareCrownsPreservesDiffuseLightPerTree()
    {
        double Interception(double acrossRowSpacing, double alongRowSpacing)
        {
            var tree = Crown();
            var scenario = new TreeRowScenario(2, acrossRowSpacing - 2, tree, alleyVegetation: null, length: alongRowSpacing);
            scenario.RunEnergyBalance();
            return GreenLight(tree);
        }

        // The same 2 m square crowns on bare ground, at the same density, under diffuse light.
        double original = Interception(acrossRowSpacing: 4, alongRowSpacing: 8);
        Assert.That(original, Is.Positive);
        Assert.That(Interception(acrossRowSpacing: 8, alongRowSpacing: 4), Is.EqualTo(original).Within(Tolerance));
    }

    [Test]
    public void PostCutPastureReportsTheSameLightAndDemandAsPastureStartingAtThatHeight()
    {
        (double lightMJ, double demandLitres) Measure(bool cutAfterFirstDay)
        {
            var pasture = TreeRowScenario.CreateGreenPasture(out var canopy);
            void SetPostCutState()
            {
                canopy.Height = canopy.Depth = 0;
                canopy.LAI = -Math.Log(0.99) / 0.6;
                canopy.Children.OfType<Constant>().Single(c => c.Name == "GreenCover").FixedValue = 0.01;
            }

            if (!cutAfterFirstDay)
                SetPostCutState();
            var report = new ZoneAgregate { Name = "ZoneAgregate" };
            var scenario = new TreeRowScenario(2, 3, Crown(), pasture, length: 1, report: report);
            var events = new Events(report);
            object[] args = [report, EventArgs.Empty];
            events.PublishToModelAndChildren("FinalInitialise", args);
            scenario.RunEnergyBalance();
            if (cutAfterFirstDay)
            {
                Assert.That(canopy.RadiationIntercepted, Is.Positive);
                Assert.That(canopy.PotentialEP, Is.Positive);
                SetPostCutState();
                scenario.RunDailyEnergyArbitration();
            }
            events.PublishToModelAndChildren("DoReportCalculations", args);
            return (report.Ri.AmountByZone[1], report.Eop.AmountByZone[1]);
        }

        var fresh = Measure(cutAfterFirstDay: false);
        var cut = Measure(cutAfterFirstDay: true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cut.lightMJ, Is.EqualTo(fresh.lightMJ).Within(Tolerance), "Alley green interception (MJ)");
            Assert.That(cut.demandLitres, Is.EqualTo(fresh.demandLitres).Within(Tolerance), "Alley potential transpiration (L)");
        }
    }
}
