using System;
using System.IO;
using System.Linq;
using APSIM.Core;
using APSIM.Shared.Utilities;
using Models;
using Models.Core;
using Models.PMF;
using Models.PMF.Phen;
using Models.Soils;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowIrrigationTests
{
    private Models.Manager manager;
    private WaterBalance soilWater;
    private Irrigation rowIrrigation;
    private Irrigation alleyIrrigation;

    private string managerCode;

    [OneTimeSetUp]
    public void ReadExampleIrrigator()
    {
        string path = PathUtilities.GetAbsolutePath(Path.Combine("%root%", "Examples", "STRUM.apsimx"), null);
        var example = FileFormat.ReadFromFile<Simulations>(path);
        var orchard = example.FindChild<Simulation>("Decidious5mRowGrassAlley");
        managerCode = orchard.Node.FindChild<Models.Manager>("AutoIrrigationDeficitBased").Code;
    }

    [SetUp]
    public void SetUp()
    {
        // Compile the example manager in a one-layer orchard with 100 mm available capacity.
        manager = new Models.Manager { Name = "AutoIrrigationDeficitBased", Code = managerCode };
        var physical = new Physical { Thickness = [500], DUL = [0.4], LL15 = [0.2] };
        soilWater = new WaterBalance();
        var summary = new MockSummary();
        rowIrrigation = new Irrigation { Name = "Irrigation" };
        alleyIrrigation = new Irrigation { Name = "Irrigation" };
        var tree = new Plant { Name = "STRUM", Children = [new Phenology { Name = "Phenology", Stage = 4 }] };
        var row = new RectangularZone(1, 2) { Name = "Row", Children = [tree, rowIrrigation] };
        var alley = new RectangularZone(1, 3) { Name = "Alley", Children = [alleyIrrigation] };
        var simulation = new Simulation { Children = [row, alley, manager] };
        Node.Create(simulation);

        Utilities.InjectLink(soilWater, "soilPhysical", physical);
        Utilities.InjectLink(manager.Script, "Row", row);
        Utilities.InjectLink(manager.Script, "Alley", alley);
        Utilities.InjectLink(manager.Script, "soilPhysical", physical);
        Utilities.InjectLink(manager.Script, "waterBalance", soilWater);
        foreach (var irrigation in new[] { rowIrrigation, alleyIrrigation })
        {
            Utilities.InjectLink(irrigation, "soilPhysical", physical);
            Utilities.InjectLink(irrigation, "summary", summary);
            // Irrigation applies a dose when a receiver is subscribed.
            irrigation.Irrigated += (_, _) => { };
        }
    }

    [Test]
    public void ThirtyPercentDeficitTriggersIrrigationWhenFortyPercentOfCapacityIsMissing()
    {
        StartIrrigator(triggerPercent: 30, irrigateAlley: false);
        Assert.That(IrrigateDay(deficit: 20).row, Is.Zero);
        Assert.That(IrrigateDay(deficit: 40).row, Is.EqualTo(15));
    }

    [TestCase(false, 0)]
    [TestCase(true, 15)]
    public void WaterIsAppliedToTheSelectedZones(bool irrigateAlley, double expectedAlleyDepth)
    {
        StartIrrigator(triggerPercent: 50, irrigateAlley: irrigateAlley);
        Assert.That(IrrigateDay(deficit: 90), Is.EqualTo((15d, expectedAlleyDepth)));
    }

    [Test]
    public void WetDayCountsTowardsTheReturnInterval()
    {
        StartIrrigator(triggerPercent: 50, irrigateAlley: true, returnDays: 3);
        // Start with the irrigator available after three wet days.
        for (int day = 0; day < 3; day++)
            IrrigateDay(deficit: 0);

        var doses = new[] { 90d, 90d, 0d, 90d }.Select(IrrigateDay).ToArray();
        Assert.That(doses, Is.EqualTo(new[] { (15d, 15d), (0d, 0d), (0d, 0d), (15d, 15d) }));
    }

    private void StartIrrigator(double triggerPercent, bool irrigateAlley, int returnDays = 0)
    {
        manager.Node.Set("Script.AllowIrrigation", true);
        manager.Node.Set("Script.depthPAWC", 500d);
        manager.Node.Set("Script.triggerDeficit", triggerPercent);
        manager.Node.Set("Script.irrigateAmount", 15d);
        manager.Node.Set("Script.returndays", (double)returnDays);
        manager.Node.Set("Script.IrrigateAlley", irrigateAlley);
        new Events(manager.Script).PublishToModelAndChildren("StartOfSimulation", [manager.Script, EventArgs.Empty]);
    }

    private (double row, double alley) IrrigateDay(double deficit)
    {
        object[] args = [manager.Script, EventArgs.Empty];
        new Events(rowIrrigation).PublishToModelAndChildren("DoDailyInitialisation", args);
        new Events(alleyIrrigation).PublishToModelAndChildren("DoDailyInitialisation", args);
        soilWater.Water = [200 - deficit];
        new Events(manager.Script).PublishToModelAndChildren("StartOfDay", args);
        return (rowIrrigation.IrrigationApplied, alleyIrrigation.IrrigationApplied);
    }
}
