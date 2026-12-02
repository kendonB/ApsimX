using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.Organs;
using Models.PMF.Phen;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowNitrogenTests
{
    [TestCase(false, 0, 2, 0, TestName = "RowRootsSupplyTwoGramsTowardsFourGramsOfNitrogenDemand")]
    [TestCase(true, 3, 1.6, 2.4, TestName = "RootsInBothZonesMeetFourGramsOfDemandFromFiveGramsAvailable")]
    public void NitrateSupplyAndUptakeReflectRootedArea(bool rootsInAlley, double alleySupplyG,
                                                        double rowUptakeG, double alleyUptakeG)
    {
        var row = CreateZone("Row", 2, [100], [20]);
        var alley = CreateZone("Alley", 3, [100], [20]);
        var scenario = new NitrogenBudget(row, alley, rootsInAlley);
        scenario.Arbitrate(demandG: 4);
        var uptake = scenario.Uptake;
        var leaf = scenario.Leaf;

        // 1 kg/ha is 0.1 g/m². Reconcile the plant's reported kg with the loss
        // from each soil, including the alley when roots are confined to the row.
        double rowLossG = (20 - row.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.1 * 2;
        double alleyLossG = (20 - alley.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.1 * 3;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(uptake.NitrogenDemand.Amount * 1000, Is.EqualTo(4).Within(1e-9), "Plant demand (g N)");
            Assert.That(uptake.NitrogenSupply.AmountByZone.Select(kg => kg * 1000),
                        Is.EqualTo(new[] { 2d, alleySupplyG }).Within(1e-9), "Available supply by zone (g N)");
            Assert.That(rowLossG, Is.EqualTo(rowUptakeG).Within(1e-9), "Loss from row soil (g N)");
            Assert.That(alleyLossG, Is.EqualTo(alleyUptakeG).Within(1e-9), "Loss from alley soil (g N)");
            Assert.That(uptake.NitrogenUptake.AmountByZone.Select(kg => kg * 1000),
                        Is.EqualTo(new[] { rowLossG, alleyLossG }).Within(1e-9), "Plant uptake by zone (g N)");
            Assert.That(leaf.Nitrogen.DemandsAllocated.Total, Is.EqualTo(rowUptakeG + alleyUptakeG).Within(1e-9),
                        "N allocated to the leaf (g)");
        }
    }

    [Test]
    public void NitrogenUptakeCannotExceedTheNitrateStockInEitherSoil()
    {
        // 8 kg/ha across two and three square metres gives only 4 g in the whole cell.
        var row = CreateZone("Row", 2, [10], [8]);
        var alley = CreateZone("Alley", 3, [10], [8]);
        var scenario = new NitrogenBudget(row, alley, nitrateCoefficient: 0.02);
        scenario.Arbitrate(demandG: 6);

        double rowRemaining = row.Node.FindChild<Solute>("NO3", recurse: true).kgha[0];
        double alleyRemaining = alley.Node.FindChild<Solute>("NO3", recurse: true).kgha[0];
        double allocation = scenario.Leaf.Nitrogen.DemandsAllocated.Total;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(rowRemaining, Is.GreaterThanOrEqualTo(-1e-9), "Row nitrate (kg/ha)");
            Assert.That(alleyRemaining, Is.GreaterThanOrEqualTo(-1e-9), "Alley nitrate (kg/ha)");
            Assert.That(allocation, Is.Positive.And.LessThanOrEqualTo(4 + 1e-9), "Leaf allocation (g N)");
            Assert.That(allocation, Is.EqualTo(4 - 0.2 * rowRemaining - 0.3 * alleyRemaining).Within(1e-9));
        }
    }

    [Test]
    public void DeepAlleyRootsCanTakeNitrateBelowTheRowRootFront()
    {
        var row = CreateZone("Row", 2, [100, 100], [0, 0]);
        var alley = CreateZone("Alley", 3, [100, 100], [0, 20]);
        var scenario = new NitrogenBudget(row, alley, nitrateCoefficient: 0.02);
        scenario.Roots.PlantZone.Depth = 100;
        scenario.Roots.PlantZone.LayerLive[1].Clear();
        scenario.Arbitrate(demandG: 4);

        var alleyNitrate = alley.Node.FindChild<Solute>("NO3", recurse: true).kgha;
        double deepAlleyLossG = (20 - alleyNitrate[1]) * 0.3;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deepAlleyLossG, Is.Positive, "N extracted from the rooted 100–200 mm alley layer (g)");
            Assert.That(scenario.Leaf.Nitrogen.DemandsAllocated.Total, Is.EqualTo(deepAlleyLossG).Within(1e-9));
            Assert.That(scenario.Uptake.NitrogenUptake.AmountByZone[0], Is.Zero.Within(1e-9));
            Assert.That(alleyNitrate[0], Is.Zero.Within(1e-9));
        }
    }

    [Test]
    public void NitrateAndAmmoniumShareTheDailyUptakeLimit()
    {
        var row = CreateZone("Row", 2, [100], [0]);
        var alley = CreateZone("Alley", 3, [100], [20], ammonium: [20]);
        var scenario = new NitrogenBudget(row, alley, nitrateCoefficient: 0.01, ammoniumCoefficient: 0.02);
        scenario.Arbitrate(demandG: 4);

        // Both ions are available. The joint 10 kg N/ha extraction limit is 3 g across the alley.
        double nitrateLossG = (20 - alley.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.3;
        double ammoniumLossG = (20 - alley.Node.FindChild<Solute>("NH4", recurse: true).kgha[0]) * 0.3;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(nitrateLossG, Is.Positive);
            Assert.That(ammoniumLossG, Is.Positive);
            Assert.That(nitrateLossG + ammoniumLossG, Is.EqualTo(3).Within(1e-8), "Combined soil loss (g N)");
            Assert.That(scenario.Leaf.Nitrogen.DemandsAllocated.Total, Is.EqualTo(nitrateLossG + ammoniumLossG).Within(1e-8));
        }
    }

    [Test]
    public void NitrogenAlreadyAllocatedToTheLeafReducesAlleySoilWithdrawal()
    {
        var row = CreateZone("Row", 2, [100], [0]);
        var alley = CreateZone("Alley", 3, [100], [20]);
        var scenario = new NitrogenBudget(row, alley);
        scenario.Leaf.Nitrogen.DemandsAllocated = new NutrientPoolsState(3, 0, 0);
        scenario.Arbitrate(demandG: 4);

        double soilLossG = (20 - alley.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.3;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(soilLossG, Is.EqualTo(1).Within(1e-8), "Outstanding 1 g N supplied from soil");
            Assert.That(scenario.Leaf.Nitrogen.DemandsAllocated.Total, Is.EqualTo(4).Within(1e-8));
        }
    }

    private sealed class NitrogenBudget
    {
        public Organ Leaf { get; }
        public RootNetwork Roots { get; }
        public RootUptakesArbitrator Uptake { get; }
        private readonly Simulation simulation;
        private readonly SoilArbitrator soilArbitrator;

        public NitrogenBudget(RectangularZone row, RectangularZone alley, bool rootsInAlley = true,
                              double nitrateCoefficient = 1, double ammoniumCoefficient = 0)
        {
            var tree = (Plant)Resource.Instance.GetModel("STRUM");
            var biomass = tree.Children.OfType<BiomassArbitrator>().Single();
            Uptake = tree.Children.OfType<RootUptakesArbitrator>().Single();
            Leaf = new Organ { Name = "Leaf", Children = [new OrganNutrientDelta { Name = "Nitrogen" }] };
            var roots = new RootNetwork
            {
                Children = [new Constant("kno3", nitrateCoefficient), new Constant("knh4", ammoniumCoefficient),
                            new Constant("nUptakeSWFactor", 1), new Constant("maxDailyNUptake", 10)]
            };
            var root = new Organ { Name = "Root", Cconc = 0.4, Children = [roots, new OrganNutrientDelta { Name = "Nitrogen" }] };
            var phenology = new Phenology { Children = [new GenericPhase { Name = "Growing", IsEmerged = true }] };
            tree.Children = [new Cultivar { Name = "TestCultivar" }, phenology, Leaf, root, biomass, Uptake];
            biomass.Children = [new PlantNutrientsDelta { Name = "Nitrogen" }];

            row.Children.Add(tree);
            soilArbitrator = new SoilArbitrator();
            simulation = new Simulation { Children = [new MockClock(), new MockSummary(), soilArbitrator, row, alley] };
            Node.Create(simulation);
            new Links().Resolve(simulation, allLinks: true);
            object[] args = [simulation, EventArgs.Empty];
            new Events(biomass).PublishToModelAndChildren("Commencing", args);
            var plantEvents = new Events(Uptake);
            plantEvents.ConnectEvents();
            plantEvents.PublishToModelAndChildren("Commencing", args);
            tree.Sow("TestCultivar", population: 1, depth: row.Node.FindChild<Physical>(recurse: true).Thickness[0], rowSpacing: 250);

            foreach (var zone in new[] { row, alley })
            {
                var physical = zone.Node.FindChild<Physical>(recurse: true);
                zone.Node.FindChild<WaterBalance>(recurse: true).Water = physical.DULmm;
                if (zone == alley && !rootsInAlley)
                    continue;
                var state = new NetworkZoneState(tree, zone.Node.FindChild<Soil>(), tree.Node) { Depth = physical.Thickness.Sum() };
                foreach (var layer in state.LayerLive)
                    layer.Set(new NutrientPoolsState(1, 0, 0), new NutrientPoolsState());
                roots.ZoneStates.Add(state);
                if (zone == row)
                    roots.PlantZone = state;
            }
            Roots = roots;
            var areas = roots.ZoneStates.Select(z => z.Area).ToList();
            roots.NitrogenUptakeSupply = new PlantWaterOrNDelta(areas);
            roots.NitrogenTakenUp = new PlantWaterOrNDelta(areas);
        }

        public void Arbitrate(double demandG)
        {
            Leaf.Nitrogen.Demands = new NutrientPoolsState(demandG, 0, 0);
            Leaf.Nitrogen.PriorityScaledDemand = Leaf.Nitrogen.Demands;
            var events = new Events(soilArbitrator);
            object[] args = [simulation, EventArgs.Empty];
            events.PublishToModelAndChildren("StartOfSimulation", args);
            events.PublishToModelAndChildren("DoNutrientArbitration", args);
        }
    }

    private static RectangularZone CreateZone(string name, double width, double[] thickness, double[] nitrate,
                                               double[] ammonium = null)
    {
        var soil = new Soil
        {
            Children = [new Physical
                        {
                            Thickness = thickness, BD = Enumerable.Repeat(1d, thickness.Length).ToArray(),
                            LL15 = Enumerable.Repeat(0.1, thickness.Length).ToArray(),
                            DUL = Enumerable.Repeat(0.3, thickness.Length).ToArray()
                        },
                        new Water(), new WaterBalance(), new Solute("NO3", nitrate),
                        new Solute("NH4", ammonium ?? new double[thickness.Length])]
        };
        return new RectangularZone(1, width) { Name = name, CanopyType = "TreeRow", Children = [soil] };
    }
}
