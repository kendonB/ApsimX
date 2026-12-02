using System;
using System.Collections.Generic;
using System.Linq;
using APSIM.Shared.Utilities;
using Models;
using Models.Core;
using Models.PMF;
using Models.Soils.Arbitrator;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowAlleyWaterTests
{
    private EnergyBalance canopy;
    private RootUptakesArbitrator arbitrator;
    private ZoneAgregate report;

    [SetUp]
    public void SupplyHalfTheWaterDemandedByTheAlleyPasture()
    {
        var pasture = TreeRowScenario.CreateGreenPasture(out canopy);
        arbitrator = new RootUptakesArbitrator { Name = "RootUptakesArbitrator" };
        pasture.Children.AddRange([new Cultivar { Name = "TestCultivar" }, arbitrator]);

        report = new ZoneAgregate { Name = "ZoneAgregate" };
        var tree = new TreeRowCanopy { Name = "TransparentTree", Height = 3000, Depth = 2000, Width = 2000 };
        var scenario = new TreeRowScenario(rowWidth: 2, alleyWidth: 3, tree: tree, alleyVegetation: pasture,
                                           length: 1, report: report);
        object[] args = [pasture, EventArgs.Empty];
        var plantEvents = new Events(arbitrator);
        plantEvents.ConnectEvents();
        plantEvents.PublishToModelAndChildren("Commencing", args);
        pasture.Sow("TestCultivar", population: 1, depth: 20, rowSpacing: 250);

        scenario.RunEnergyBalance();
        var zones = (List<MicroClimateZone>)ReflectionUtilities.GetValueOfFieldOrProperty("microClimatesZones", scenario.MicroClimate);
        var alleyClimate = zones.Single(zone => zone.Zone == scenario.Alley);
        // Prescribe 2 mm for the single grass layer, before MicroClimate publishes demand to the canopy.
        alleyClimate.Canopies.Single().PET[0] = 2;
        alleyClimate.SetCanopyEnergyTerms();
        var soil = new SoilState([scenario.Row, scenario.Alley], pasture.Node);
        arbitrator.GetWaterUptakeEstimates(soil);

        // Supply the soil arbitrator's decision in mm per layer: 0 L from the row, 3 L from the alley.
        arbitrator.SetActualWaterUptake([
            new ZoneWaterAndN(scenario.Row) { Water = [0] },
            new ZoneWaterAndN(scenario.Alley) { Water = [1] }
        ]);
        var reportEvents = new Events(report);
        reportEvents.PublishToModelAndChildren("FinalInitialise", args);
        reportEvents.PublishToModelAndChildren("DoReportCalculations", args);
    }

    [Test]
    public void PastureRequestAndOrchardReportGiveSixLitresOfAlleyDemand()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Eop.AmountByZone[1], Is.EqualTo(6).Within(1e-9), "Reported alley potential transpiration (L)");
            Assert.That(arbitrator.WaterDemand.Amount, Is.EqualTo(6).Within(1e-9), "Pasture water request (L)");
            Assert.That(arbitrator.WaterDemand.AmountByZone[0], Is.Zero.Within(1e-9), "Pasture demand attributed to the row (L)");
            Assert.That(arbitrator.WaterDemand.AmountByZone[1], Is.EqualTo(6).Within(1e-9), "Pasture demand attributed to the alley (L)");
        }
    }

    [Test]
    public void ThreeLitresMeetHalfThePastureDemandInTheThreeSquareMetreAlley()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(canopy.Transpiration, Is.EqualTo(1).Within(1e-9), "Pasture transpiration (mm)");
            Assert.That(canopy.Fw, Is.EqualTo(0.5).Within(1e-9), "Pasture water stress factor");
            Assert.That(report.Et.AmountByZone[1], Is.EqualTo(3).Within(1e-9), "Reported alley transpiration (L)");
        }
    }
}
