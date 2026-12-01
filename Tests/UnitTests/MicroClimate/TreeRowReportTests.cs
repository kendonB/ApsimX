using System;
using APSIM.Core;
using Models.Core;
using Models.PMF;
using Models.Zones;
using NUnit.Framework;
using UnitTests.Weather;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowReportTests
{
    [Test]
    public void OrchardReportIncludesLightInterceptedByStrumWood()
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

        // Supply the wood's light profile at the reporting boundary in the 5 m² orchard.
        var wood = tree.Node.FindChild<Organ>("Wood").Node.FindChild<EnergyBalance>();
        wood.LightProfile = [new() { AmountOnDead = 3.5 }];

        var events = new Events(report);
        object[] args = [simulation, EventArgs.Empty];
        events.PublishToModelAndChildren("FinalInitialise", args);
        events.PublishToModelAndChildren("DoReportCalculations", args);

        Assert.That(wood.RadiationInterceptedByDead, Is.EqualTo(3.5));
        Assert.That(report.Ro.Amount, Is.EqualTo(72.5).Within(1e-9));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Rid.AmountByZone[0], Is.EqualTo(3.5).Within(1e-9), "Row dead interception (MJ)");
            Assert.That(report.FintTreeDead, Is.EqualTo(3.5 / 72.5).Within(1e-9), "Tree dead fraction of incident light");
        }
    }
}
