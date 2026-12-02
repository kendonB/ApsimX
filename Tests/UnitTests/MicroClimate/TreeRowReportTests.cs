using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.Soils.Arbitrator;
using Models.Zones;
using NUnit.Framework;
using UnitTests.Weather;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowReportTests
{
    [Test]
    public void ReportedGreenAlleyInterceptionAccountsForLightMissingFromBothSoils()
    {
        var grass = TreeRowScenario.CreateGreenPasture(out _);

        var tree = new TreeRowCanopy { Name = "TransparentTree", Height = 3000, Depth = 2000, Width = 2000 };
        var report = new ZoneAgregate { Name = "ZoneAgregate" };
        var scenario = new TreeRowScenario(2, 3, tree, grass, length: 1, report: report);
        var events = new Events(report);
        object[] args = [report, EventArgs.Empty];
        events.PublishToModelAndChildren("FinalInitialise", args);
        scenario.RunEnergyBalance();
        events.PublishToModelAndChildren("DoReportCalculations", args);

        // With a transparent tree and green grass, only the grass intercepts light above the soil.
        var soil = scenario.MicroClimate.SurfaceRS;
        double grassMJ = 100 - 2 * soil[0] - 3 * soil[1];
        Assert.That(report.Ro.AmountByZone, Is.EqualTo(new[] { 40d, 60d }).Within(1e-8));
        Assert.That(grassMJ, Is.Positive);
        Assert.That(report.Ri.AmountByZone[1], Is.EqualTo(grassMJ).Within(1e-8),
                    "Green alley interception reported for the 100 MJ orchard cell (MJ)");
    }

    [Test]
    public void ReportedTreeWaterDemandMatchesThePlantRequestWhenTheRowBoundaryMoves()
    {
        // The same tree occupies a 5 m² orchard cell. Only the boundary between the two soils moves.
        var narrow = MeasureTreeWaterDemand(rowWidth: 2, alleyWidth: 3);
        var wide = MeasureTreeWaterDemand(rowWidth: 4, alleyWidth: 1);
        Assert.That(narrow.interceptedMJ, Is.Positive);
        Assert.That(wide.interceptedMJ, Is.EqualTo(narrow.interceptedMJ).Within(1e-9), "Tree interception (MJ)");
        Assert.That(narrow.requestedLitres, Is.Positive);
        Assert.That(wide.requestedLitres, Is.EqualTo(narrow.requestedLitres).Within(1e-9), "Tree water request (L)");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(narrow.reportedLitres, Is.EqualTo(narrow.requestedLitres).Within(1e-9), "Reported tree demand in the 2 m² row (L)");
            Assert.That(wide.reportedLitres, Is.EqualTo(wide.requestedLitres).Within(1e-9), "Reported tree demand in the 4 m² row (L)");
        }
    }

    private static (double interceptedMJ, double requestedLitres, double reportedLitres) MeasureTreeWaterDemand(
        double rowWidth, double alleyWidth)
    {
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var leaf = tree.Children.Single(child => child.Name == "Leaf");
        var canopy = leaf.Children.OfType<EnergyBalance>().Single();
        var arbitrator = tree.Children.OfType<RootUptakesArbitrator>().Single();
        tree.Children = [new Cultivar { Name = "TestCultivar" }, leaf, arbitrator];
        leaf.Children = [canopy];
        canopy.Height = 4000;
        canopy.Depth = 2000;
        canopy.Width = 3000;
        canopy.LAI = 1;
        canopy.R50 = 100;
        canopy.Children = [new Constant("GreenExtinctionCoefficient", Math.Log(2)), new Constant("StomatalConductanceCO2Modifier", 1)];

        var report = new ZoneAgregate { Name = "ZoneAgregate" };
        var scenario = new TreeRowScenario(rowWidth, alleyWidth, tree, alleyVegetation: null, length: 1, report: report);
        object[] args = [tree, EventArgs.Empty];
        var plantEvents = new Events(arbitrator);
        plantEvents.ConnectEvents();
        plantEvents.PublishToModelAndChildren("Commencing", args);
        tree.Sow("TestCultivar", population: 1, depth: 20, rowSpacing: 250);
        var reportEvents = new Events(report);
        reportEvents.PublishToModelAndChildren("FinalInitialise", args);

        scenario.RunEnergyBalance();
        arbitrator.GetWaterUptakeEstimates(new SoilState([scenario.Row, scenario.Alley], tree.Node));
        reportEvents.PublishToModelAndChildren("DoReportCalculations", args);
        return (canopy.RadiationIntercepted, arbitrator.WaterDemand.Amount, report.Eop.AmountByZone[0]);
    }

    [Test]
    public void OrchardReportIncludesLightInterceptedByStrumWood()
    {
        var (tree, report, events) = CreateTreeReport();

        // Supply the wood's light profile at the reporting boundary in the 5 m² orchard.
        var wood = tree.Node.FindChild<Organ>("Wood").Node.FindChild<EnergyBalance>();
        wood.LightProfile = [new() { AmountOnDead = 3.5 }];

        events.PublishToModelAndChildren("DoReportCalculations", [report, EventArgs.Empty]);

        Assert.That(wood.RadiationInterceptedByDead, Is.EqualTo(3.5));
        Assert.That(report.Ro.Amount, Is.EqualTo(72.5).Within(1e-9));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Rid.AmountByZone[0], Is.EqualTo(3.5).Within(1e-9), "Row dead interception (MJ)");
            Assert.That(report.FintTreeDead, Is.EqualTo(3.5 / 72.5).Within(1e-9), "Tree dead fraction of incident light");
        }
    }

    [Test]
    public void RowTranspirationIncludesWaterAllocatedToWoodWhenLeavesTranspireNothing()
    {
        var (tree, report, events) = CreateTreeReport();
        var leaf = tree.Node.FindChild<Organ>("Leaf").Node.FindChild<EnergyBalance>();
        var wood = tree.Node.FindChild<Organ>("Wood").Node.FindChild<EnergyBalance>();
        object[] args = [report, EventArgs.Empty];

        // Moving the same allocation between organs of one tree must preserve its reported litres.
        leaf.WaterAllocation = 0.5;
        wood.WaterAllocation = 0;
        events.PublishToModelAndChildren("DoReportCalculations", args);
        double leafOnlyLitres = report.Et.AmountByZone[0];
        Assert.That(leafOnlyLitres, Is.Positive);

        leaf.WaterAllocation = 0;
        wood.WaterAllocation = 0.5;
        events.PublishToModelAndChildren("DoReportCalculations", args);
        Assert.That(wood.Transpiration, Is.EqualTo(0.5));
        Assert.That(report.Et.AmountByZone[0], Is.EqualTo(leafOnlyLitres).Within(1e-9),
                    "Row transpiration with the same 0.5 mm allocated to wood (L)");
    }

    private static (Plant tree, ZoneAgregate report, Events events) CreateTreeReport()
    {
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var report = new ZoneAgregate { Name = "ZoneAgregate" };
        var simulation = new Simulation
        {
            Children = [
                new MockWeather { Name = "Weather", Radn = 14.5 },
                new RectangularZone(length: 1, width: 2) { Name = "Row", Children = [tree] },
                new RectangularZone(length: 1, width: 3) { Name = "Alley" },
                report
            ]
        };
        Node.Create(simulation);
        var events = new Events(report);
        events.PublishToModelAndChildren("FinalInitialise", [simulation, EventArgs.Empty]);
        return (tree, report, events);
    }
}
