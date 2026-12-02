using System;
using System.Linq;
using APSIM.Core;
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
        var pasture = (Plant)Resource.Instance.GetModel("SPRUM");
        var leaf = pasture.Children.Single(child => child.Name == "Leaf");
        canopy = leaf.Children.OfType<EnergyBalance>().Single();
        arbitrator = pasture.Children.OfType<RootUptakesArbitrator>().Single();
        pasture.Children = [new Cultivar { Name = "TestCultivar" }, leaf, arbitrator];
        leaf.Children = [canopy];

        report = new ZoneAgregate { Name = "ZoneAgregate" };
        var scenario = new TreeRowScenario(rowWidth: 2, alleyWidth: 3, tree: null, alleyVegetation: pasture,
                                           length: 1, report: report);
        object[] args = [pasture, EventArgs.Empty];
        var plantEvents = new Events(arbitrator);
        plantEvents.ConnectEvents();
        plantEvents.PublishToModelAndChildren("Commencing", args);
        pasture.Sow("TestCultivar", population: 1, depth: 20, rowSpacing: 250);

        // MicroClimate supplies both values in mm. The pasture occupies 3 m² of the 5 m² cell.
        canopy.PotentialEP = 2;
        canopy.WaterDemand = 2;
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
