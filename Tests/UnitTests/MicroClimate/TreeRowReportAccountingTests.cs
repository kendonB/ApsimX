using System;
using APSIM.Core;
using Models;
using Models.Core;
using Models.Zones;
using NUnit.Framework;
using UnitTests.Weather;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowReportAccountingTests
{
    private ZoneAgregate orchard;
    private Events events;
    private Irrigation rowIrrigation;
    private Irrigation alleyIrrigation;
    private Fertiliser rowFertiliser;

    [SetUp]
    public void CreateFiveSquareMetreOrchard()
    {
        rowIrrigation = new Irrigation { Name = "Irrigation" };
        alleyIrrigation = new Irrigation { Name = "Irrigation" };
        rowFertiliser = new Fertiliser { Name = "Fertiliser" };
        orchard = new ZoneAgregate { Name = "ZoneAgregate" };
        var simulation = new Simulation
        {
            Children = [
                new MockWeather { Name = "Weather", Radn = 14.5 },
                new RectangularZone(1, 2) { Name = "Row", Children = [rowIrrigation, rowFertiliser] },
                new RectangularZone(1, 3) { Name = "Alley", Children = [alleyIrrigation, new Fertiliser { Name = "Fertiliser" }] },
                orchard
            ]
        };
        Node.Create(simulation);
        events = new Events(orchard);
        events.PublishToModelAndChildren("FinalInitialise", [orchard, EventArgs.Empty]);
    }

    [Test]
    public void ReportedAreaInSquareMetresIncludesBothSoils()
    {
        Assert.That(orchard.SimulationArea, Is.EqualTo(5).Within(1e-9));
    }

    [Test]
    public void ReportColumnDescribesIncidentEnergyInMegajoules()
    {
        ReportDay();
        var column = Column("Ro.Amount");
        Assert.That(orchard.Ro.Amount, Is.EqualTo(72.5).Within(1e-9));
        Assert.That(column.Units, Is.EqualTo("MJ").IgnoreCase);
    }

    [Test]
    public void AppliedNitrogenIsReportedAsMassOverTheTreatedRow()
    {
        // Fertiliser publishes a local rate in kg N/ha. Supply that rate at the reporting boundary.
        Utilities.InjectLink(rowFertiliser, nameof(Fertiliser.NitrogenApplied), 50d);
        ReportDay();
        string units = Column("AccumulatedNitrogen.Amount").Units;
        Assert.That(units, Is.AnyOf("kg", "g"), "Reported nitrogen mass unit");
        double expected = units == "kg" ? 0.01 : 10;
        Assert.That(orchard.AccumulatedNitrogen.Amount, Is.EqualTo(expected).Within(1e-9), $"Nitrogen from the 2 m² row ({units})");
    }

    [Test]
    public void CumulativeIrrigationCarriesEachZonesLitresAcrossDryDays()
    {
        void CheckDay(double rowMm, double alleyMm, double rowTotalLitres, double alleyTotalLitres)
        {
            Utilities.InjectLink(rowIrrigation, nameof(Irrigation.IrrigationApplied), rowMm);
            Utilities.InjectLink(alleyIrrigation, nameof(Irrigation.IrrigationApplied), alleyMm);
            ReportDay();
            Assert.That(orchard.AccumulatedIrrigation.AmountByZone,
                        Is.EqualTo(new[] { rowTotalLitres, alleyTotalLitres }).Within(1e-9));
        }

        CheckDay(5, 0, 10, 0);
        CheckDay(0, 0, 10, 0);
        CheckDay(0, 2, 10, 6);
    }

    private void ReportDay() =>
        events.PublishToModelAndChildren("DoReportCalculations", [orchard, EventArgs.Empty]);

    private ReportColumn Column(string property) =>
        new($"[ZoneAgregate].{property}", new MockClock(), orchard.Node, events, null, null, null);
}
