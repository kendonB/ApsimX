using System;
using System.Collections.Generic;
using System.Linq;
using Models.Core;
using Models.PMF;
using Models.PMF.Interfaces;
using Models.Soils.Arbitrator;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowUptakeTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void AlleyOnlyRootReportsWaterAgainstTheRootedZone(bool alleyFirst)
    {
        var crop = new AlleyCrop(rowSupply: null, alleySupply: new[] { 0.25, 0.75 }, alleyFirst: alleyFirst);

        var estimate = crop.Arbitrator.GetWaterUptakeEstimates(crop.Soil);
        crop.Arbitrator.SetActualWaterUptake(estimate);

        // Over the 20 m² alley the two layers supply 5 L and 15 L. The 10 m² row has no roots.
        var alley = estimate.Single(zone => zone.Zone.Name == "Alley");
        Assert.That(alley.Water, Is.EqualTo(new[] { 0.25, 0.75 }));
        AssertNoRowWaterUptake(estimate);
        var expectedLitresByZone = alleyFirst ? new[] { 20d, 0d } : new[] { 0d, 20d };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(crop.Arbitrator.WaterSupply.AmountByZone, Is.EqualTo(expectedLitresByZone).Within(1e-9),
                        "Available litres by zone");
            Assert.That(crop.Arbitrator.WaterUptake.AmountByZone, Is.EqualTo(expectedLitresByZone).Within(1e-9),
                        "Actual litres by zone");
        }
    }

    [Test]
    public void DemandLimitsTheAmountRequestedFromEachAlleyLayer()
    {
        var crop = new AlleyCrop(rowSupply: new double[2], alleySupply: new[] { 0.5, 1.5 });
        crop.SetDemandForNextEstimate(litres: 20);

        // The 20 m² alley can supply 40 L. The crop needs half of this water.
        var estimate = crop.Arbitrator.GetWaterUptakeEstimates(crop.Soil);

        var alley = estimate.Single(zone => zone.Zone.Name == "Alley");
        Assert.That(alley.Water, Is.EqualTo(new[] { 0.25, 0.75 }).Within(1e-9));
        AssertNoRowWaterUptake(estimate);
    }

    [Test]
    public void EqualVolumesFromDifferentSizedZonesMeetTheSameFractionOfDemand()
    {
        // Each crop receives 20 L toward an 80 L demand: 2 mm from 10 m², or 1 mm from 20 m².
        var fromRow = new AlleyCrop(rowSupply: new[] { 2d, 0d }, alleySupply: new double[2]);
        var fromAlley = new AlleyCrop(rowSupply: new double[2], alleySupply: new[] { 1d, 0d });
        foreach (var crop in new[] { fromRow, fromAlley })
        {
            crop.SetDemandForNextEstimate(litres: 80);
            crop.Arbitrator.SetActualWaterUptake(crop.Arbitrator.GetWaterUptakeEstimates(crop.Soil));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromRow.Leaf.WaterAllocation, Is.EqualTo(1.0).Within(1e-9),
                        "Allocation in mm to the 4 mm demanding leaf when the row supplies 20 L");
            Assert.That(fromAlley.Leaf.WaterAllocation, Is.EqualTo(1.0).Within(1e-9),
                        "Allocation in mm to the same leaf when the alley supplies 20 L");
        }
    }

    private static void AssertNoRowWaterUptake(IEnumerable<ZoneWaterAndN> estimate)
    {
        var row = estimate.SingleOrDefault(zone => zone.Zone.Name == "Row");
        if (row != null)
            Assert.That(row.Water, Is.EqualTo(new double[2]), "Water withdrawal from the two row layers (mm)");
    }

    private sealed class AlleyCrop
    {
        public RootUptakesArbitrator Arbitrator { get; } = new() { Name = "RootUptakesArbitrator" };
        public DemandingLeaf Leaf { get; } = new() { Name = "Leaf" };
        public SoilState Soil { get; }
        private readonly int alleyIndex;

        public AlleyCrop(double[] rowSupply, double[] alleySupply, bool alleyFirst = false)
        {
            var root = new FixedSupplyRoot(rowSupply, alleySupply) { Name = "Root" };
            var plant = new Plant
            {
                Name = "AlleyCrop",
                Children = new List<IModel> { new Cultivar { Name = "TestCultivar" }, Leaf, root, Arbitrator }
            };
            var scenario = new TreeRowScenario(rowWidth: 1, alleyWidth: 2, tree: null, alleyVegetation: plant,
                                               length: 10, alleyFirst: alleyFirst);
            var zones = alleyFirst ? new[] { scenario.Alley, scenario.Row } : new[] { scenario.Row, scenario.Alley };
            alleyIndex = Array.IndexOf(zones, scenario.Alley);
            root.WaterTakenUp = new PlantWaterOrNDelta(zones.Select(zone => zone.Area).ToList());
            var events = new Events(plant);
            events.ConnectEvents();
            events.PublishToModelAndChildren("Commencing", new object[] { plant, EventArgs.Empty });
            plant.Sow("TestCultivar", population: 1, depth: 20, rowSpacing: 250);

            Soil = new SoilState(zones, plant.Node);
            foreach (var zone in Soil.Zones)
            {
                zone.Water = new[] { 25d, 50d };
                zone.NO3N = new double[2];
                zone.NH4N = new double[2];
            }
        }

        public void SetDemandForNextEstimate(double litres)
        {
            // The initial estimate normally sets today's total demand. Supply a known volume at
            // that boundary to test the subsequent arbitration independently of canopy scaling.
            Arbitrator.GetWaterUptakeEstimates(Soil);
            Arbitrator.WaterDemand.Reset();
            Arbitrator.WaterDemand.AmountByZone[alleyIndex] = litres;
        }
    }

    private sealed class DemandingLeaf : Model, IHasWaterDemand
    {
        public double CalculateWaterDemand() => 4.0;
        public double WaterAllocation { get; set; }
    }

    private sealed class FixedSupplyRoot(double[] rowSupply, double[] alleySupply) : Model, IWaterNitrogenUptake
    {
        public double[] CalculateWaterSupply(ZoneWaterAndN zone) => zone.Zone.Name == "Alley" ? alleySupply : rowSupply;
        public void DoWaterUptake(double[] amount, string zoneName) { }
        public void CalculateNitrogenSupply(ZoneWaterAndN zone, ref double[] no3Supply, ref double[] nh4Supply) => throw new NotSupportedException();
        public void DoNitrogenUptake(List<ZoneWaterAndN> zones) => throw new NotSupportedException();
        public PlantWaterOrNDelta NitrogenUptakeSupply { get; set; }
        public PlantWaterOrNDelta NitrogenTakenUp { get; set; }
        public PlantWaterOrNDelta WaterUptakeSupply { get; set; }
        public PlantWaterOrNDelta WaterTakenUp { get; set; }
    }
}
