using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Functions.SupplyFunctions;
using Models.PMF;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowPastureEstablishmentTests
{
    [TestCase("1-Jan")]
    [TestCase("01/01/2001")]
    public void GrassScheduledAfterNewYearEstablishesOnFirstMatchingDate(string date)
    {
        var scenario = new TreeRowPastureScenario(); // Starts in October 2000.
        scenario.Settings.EstablishDate = date;
        var events = new Events(scenario.Settings);
        object[] args = [scenario.Settings, EventArgs.Empty];
        events.PublishToModelAndChildren("StartOfSimulation", args);
        Assert.That(scenario.Plant.IsAlive, Is.False);
        Utilities.InjectLink(scenario.Clock, "Today", new DateTime(2001, 1, 1));
        events.PublishToModelAndChildren("DoManagement", args);
        Assert.That(scenario.Plant.IsAlive, Is.True);
    }

    [Test]
    public void ImmediateMaturityAtAgeZeroGivesAFiniteRootDepthWithinTheSoil()
    {
        var scenario = new TreeRowPastureScenario();
        scenario.Settings.YearsToMaxDimension = 0;
        scenario.Settings.AgeAtSimulationStart = 0;
        scenario.Settings.Establish();
        Assert.That(scenario.Plant.SowingData.Depth, Is.InRange(0d, 100d));
    }

    [Test]
    public void ReplantedPastureUsesItsNewNeighbourRootSetting()
    {
        var scenario = new TreeRowPastureScenario();
        scenario.Settings.GRINZ = false;
        scenario.Settings.Establish();
        Assert.That(scenario.Roots.ZoneStates.Select(z => z.Name), Is.EquivalentTo(new[] { "Alley" }));

        scenario.Plant.EndCrop();
        scenario.Settings.GRINZ = true;
        scenario.Settings.Establish();
        Assert.That(scenario.Roots.ZoneStates.Select(z => z.Name), Is.EquivalentTo(new[] { "Row", "Alley" }));
    }

    [TestCase(true, 0.5)]
    [TestCase(false, 1.0)]
    public void PastureWaterStressSettingControlsPhotosyntheticResponse(bool waterStress, double expected)
    {
        var scenario = new TreeRowPastureScenario();
        scenario.Settings.WaterStress = waterStress;
        scenario.Settings.Establish();
        var leaf = scenario.Plant.Node.FindChild<Organ>("Leaf");
        var canopy = leaf.Node.FindChild<EnergyBalance>();
        canopy.PotentialEP = 2;
        canopy.WaterAllocation = 1;
        var response = leaf.Node.FindChild<RUEModel>().Node.FindChild<IFunction>("FW");
        Assert.That(canopy.Fw, Is.EqualTo(0.5));
        Assert.That(response.Value(), Is.EqualTo(expected));
    }
}
